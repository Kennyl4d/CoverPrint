using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CoverPrint.Core;

/// <summary>Print options for one export.</summary>
public sealed record ExportOptions(CasePreset Preset, FitMode Mode, bool CropMarks);

/// <summary>
/// Writes a single-page A4 landscape PDF containing the cover. The writer is self-contained:
/// JPEG data is embedded as-is (DCTDecode) and other images are stored losslessly (Flate with PNG prediction).
/// </summary>
public static class PdfCoverWriter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static void Write(Stream output, CoverImage image, ExportOptions options, DateTimeOffset? created = null)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(options);
        if (!output.CanSeek)
        {
            throw new ArgumentException("The output stream must be seekable.", nameof(output));
        }

        var pdf = new PdfStreamWriter(output);
        pdf.Raw("%PDF-1.4\n%âãÏÓ\n"u8);

        double pageW = CoverLayout.PageWidthMm * CoverLayout.PointsPerMm;
        double pageH = CoverLayout.PageHeightMm * CoverLayout.PointsPerMm;

        pdf.BeginObject(1);
        pdf.Text("<< /Type /Catalog /Pages 2 0 R >>");
        pdf.EndObject();

        pdf.BeginObject(2);
        pdf.Text("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.EndObject();

        pdf.BeginObject(3);
        pdf.Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(pageW)} {N(pageH)}] " +
                 "/Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R >>");
        pdf.EndObject();

        byte[] content = Encoding.ASCII.GetBytes(BuildContent(image, options, pageH));
        pdf.BeginObject(4);
        pdf.Text($"<< /Length {content.Length} >>\nstream\n");
        pdf.Raw(content);
        pdf.Text("\nendstream");
        pdf.EndObject();

        long imageLength = WriteImage(pdf, image);

        pdf.BeginObject(6);
        pdf.Text(imageLength.ToString(Inv));
        pdf.EndObject();

        DateTimeOffset when = created ?? DateTimeOffset.Now;
        TimeSpan off = when.Offset;
        string date = $"D:{when:yyyyMMddHHmmss}{(off < TimeSpan.Zero ? '-' : '+')}{Math.Abs(off.Hours):00}'{Math.Abs(off.Minutes):00}'";
        pdf.BeginObject(7);
        pdf.Text($"<< /Title (CoverPrint) /Creator (CoverPrint {AppInfo.Version}) /Producer (CoverPrint) /CreationDate ({date}) >>");
        pdf.EndObject();

        pdf.Finish(rootObject: 1, infoObject: 7);
    }

    private static string BuildContent(CoverImage image, ExportOptions options, double pageH)
    {
        const double k = CoverLayout.PointsPerMm;
        RectMm area = CoverLayout.CoverArea(options.Preset);
        RectMm drawn = CoverLayout.ImageRect(area, image.Width, image.Height, options.Mode);
        var sb = new StringBuilder(512);

        // White page background, then the image clipped to the cover area.
        sb.Append("q 1 g 0 0 ").Append(N(CoverLayout.PageWidthMm * k)).Append(' ').Append(N(pageH)).Append(" re f Q\n");
        sb.Append("q ")
          .Append(N(area.X * k)).Append(' ').Append(N(pageH - area.Bottom * k)).Append(' ')
          .Append(N(area.Width * k)).Append(' ').Append(N(area.Height * k)).Append(" re W n\n");
        sb.Append(N(drawn.Width * k)).Append(" 0 0 ").Append(N(drawn.Height * k)).Append(' ')
          .Append(N(drawn.X * k)).Append(' ').Append(N(pageH - drawn.Bottom * k)).Append(" cm /Im0 Do Q\n");

        if (options.CropMarks)
        {
            sb.Append("q 0 G ").Append(N(CoverLayout.CropMarkWidthPt)).Append(" w\n");
            foreach (LineMm line in CoverLayout.CropMarks(area))
            {
                sb.Append(N(line.X1 * k)).Append(' ').Append(N(pageH - line.Y1 * k)).Append(" m ")
                  .Append(N(line.X2 * k)).Append(' ').Append(N(pageH - line.Y2 * k)).Append(" l\n");
            }
            sb.Append("S Q\n");
        }
        return sb.ToString();
    }

    /// <summary>Writes object 5 (the image XObject) and returns its stream length for object 6.</summary>
    private static long WriteImage(PdfStreamWriter pdf, CoverImage image)
    {
        pdf.BeginObject(5);
        long start;
        switch (image)
        {
            case JpegCoverImage jpeg:
                string space = jpeg.Info.Components == 1 ? "/DeviceGray" : "/DeviceRGB";
                pdf.Text($"<< /Type /XObject /Subtype /Image /Width {jpeg.Width} /Height {jpeg.Height} " +
                         $"/ColorSpace {space} /BitsPerComponent 8 /Filter /DCTDecode /Length 6 0 R >>\nstream\n");
                start = pdf.Position;
                pdf.Raw(jpeg.Data);
                break;

            case RasterCoverImage raster:
                RasterImage r = raster.Raster;
                pdf.Text($"<< /Type /XObject /Subtype /Image /Width {r.Width} /Height {r.Height} " +
                         "/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode " +
                         $"/DecodeParms << /Predictor 15 /Colors 3 /BitsPerComponent 8 /Columns {r.Width} >> " +
                         "/Length 6 0 R >>\nstream\n");
                start = pdf.Position;
                pdf.Flush();
                using (var z = new ZLibStream(pdf.BaseStream, CompressionLevel.Fastest, leaveOpen: true))
                {
                    WritePaethRows(z, r);
                }
                break;

            default:
                throw new NotSupportedException("Unknown image type.");
        }
        long length = pdf.Position - start;
        pdf.Text("\nendstream");
        pdf.EndObject();
        return length;
    }

    /// <summary>PNG Paeth prediction per row: lossless, and compresses photos and artwork well.</summary>
    internal static void WritePaethRows(Stream z, RasterImage r)
    {
        int rowBytes = r.Width * 3;
        byte[] row = new byte[rowBytes + 1];
        row[0] = 4; // Paeth
        ReadOnlySpan<byte> px = r.Rgb;
        for (int y = 0; y < r.Height; y++)
        {
            ReadOnlySpan<byte> cur = px.Slice(y * rowBytes, rowBytes);
            ReadOnlySpan<byte> up = y > 0 ? px.Slice((y - 1) * rowBytes, rowBytes) : default;
            for (int i = 0; i < rowBytes; i++)
            {
                int a = i >= 3 ? cur[i - 3] : 0;
                int b = y > 0 ? up[i] : 0;
                int c = i >= 3 && y > 0 ? up[i - 3] : 0;
                int p = a + b - c;
                int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                int pred = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                row[i + 1] = (byte)(cur[i] - pred);
            }
            z.Write(row);
        }
    }

    private static string N(double value) => value.ToString("0.####", Inv);

    /// <summary>Tracks object offsets and writes the cross-reference table.</summary>
    private sealed class PdfStreamWriter(Stream stream)
    {
        private readonly BufferedStream _out = new(stream, 1 << 16);
        private readonly long _origin = stream.Position;
        private readonly SortedDictionary<int, long> _offsets = [];

        public Stream BaseStream => stream;
        public long Position => _out.Position - _origin;

        public void Raw(ReadOnlySpan<byte> bytes) => _out.Write(bytes);
        public void Text(string s) => Raw(Encoding.ASCII.GetBytes(s));
        public void Flush() => _out.Flush();

        public void BeginObject(int number)
        {
            _offsets[number] = Position;
            Text($"{number} 0 obj\n");
        }

        public void EndObject() => Text("\nendobj\n");

        public void Finish(int rootObject, int infoObject)
        {
            long xref = Position;
            int size = _offsets.Count + 1;
            var sb = new StringBuilder();
            sb.Append("xref\n0 ").Append(size).Append('\n');
            sb.Append("0000000000 65535 f \n");
            for (int i = 1; i < size; i++)
            {
                sb.Append(_offsets[i].ToString("0000000000", Inv)).Append(" 00000 n \n");
            }
            sb.Append("trailer\n<< /Size ").Append(size).Append(" /Root ").Append(rootObject)
              .Append(" 0 R /Info ").Append(infoObject).Append(" 0 R >>\nstartxref\n")
              .Append(xref).Append("\n%%EOF\n");
            Text(sb.ToString());
            _out.Flush();
        }
    }
}
