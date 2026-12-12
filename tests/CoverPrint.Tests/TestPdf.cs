using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace CoverPrint.Tests;

/// <summary>Just enough PDF reading to check what the writer produced.</summary>
internal sealed partial class TestPdf
{
    public TestPdf(byte[] bytes)
    {
        Bytes = bytes;
        Text = Encoding.Latin1.GetString(bytes);
    }

    public byte[] Bytes { get; }
    public string Text { get; }

    public string ObjectBody(int number)
    {
        int start = Text.IndexOf($"\n{number} 0 obj\n", StringComparison.Ordinal);
        if (start < 0)
        {
            throw new InvalidDataException($"object {number} not found");
        }
        start += $"\n{number} 0 obj\n".Length;
        int end = Text.IndexOf("\nendobj", start, StringComparison.Ordinal);
        return Text[start..end];
    }

    public byte[] StreamData(int number, int length)
    {
        int start = Text.IndexOf($"\n{number} 0 obj\n", StringComparison.Ordinal);
        int data = Text.IndexOf("stream\n", start, StringComparison.Ordinal) + "stream\n".Length;
        return Bytes.AsSpan(data, length).ToArray();
    }

    /// <summary>Every xref entry must point exactly at "N 0 obj".</summary>
    public void VerifyXref()
    {
        int startxref = int.Parse(XrefPointer().Match(Text).Groups[1].Value);
        if (!Text.AsSpan(startxref).StartsWith("xref\n"))
        {
            throw new InvalidDataException("startxref does not point at xref");
        }
        string[] lines = Text[startxref..].Split('\n');
        int count = int.Parse(lines[1].Split(' ')[1]);
        for (int i = 1; i < count; i++)
        {
            int offset = int.Parse(lines[2 + i][..10]);
            if (!Text.AsSpan(offset).StartsWith($"{i} 0 obj\n"))
            {
                throw new InvalidDataException($"xref entry {i} is wrong");
            }
        }
    }

    public static byte[] Inflate(byte[] data)
    {
        using var z = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
        using var o = new MemoryStream();
        z.CopyTo(o);
        return o.ToArray();
    }

    /// <summary>Reverses PNG Paeth prediction (as a PDF reader does with /Predictor 15).</summary>
    public static byte[] Unpredict(byte[] data, int width, int height)
    {
        int rowBytes = width * 3;
        byte[] result = new byte[rowBytes * height];
        for (int y = 0; y < height; y++)
        {
            int src = y * (rowBytes + 1);
            if (data[src] != 4)
            {
                throw new InvalidDataException("unexpected filter");
            }
            for (int i = 0; i < rowBytes; i++)
            {
                int a = i >= 3 ? result[y * rowBytes + i - 3] : 0;
                int b = y > 0 ? result[(y - 1) * rowBytes + i] : 0;
                int c = i >= 3 && y > 0 ? result[(y - 1) * rowBytes + i - 3] : 0;
                int p = a + b - c;
                int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                int pred = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                result[y * rowBytes + i] = (byte)(data[src + 1 + i] + pred);
            }
        }
        return result;
    }

    [GeneratedRegex(@"startxref\n(\d+)\n%%EOF\n$")]
    private static partial Regex XrefPointer();
}
