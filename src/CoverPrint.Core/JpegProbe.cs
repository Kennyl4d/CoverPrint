using System.Buffers.Binary;

namespace CoverPrint.Core;

/// <summary>Header facts about a JPEG file, read without decoding pixels.</summary>
public sealed record JpegInfo(int Width, int Height, int Components, int Precision, byte FrameMarker, int Orientation)
{
    /// <summary>
    /// True when the compressed bytes can be embedded in a PDF unchanged (DCTDecode):
    /// 8-bit Huffman baseline/extended/progressive, grayscale or colour, upright.
    /// </summary>
    public bool CanEmbedDirectly =>
        Precision == 8
        && FrameMarker is 0xC0 or 0xC1 or 0xC2
        && Components is 1 or 3
        && Orientation == 1
        && Width > 0 && Height > 0;
}

public static class JpegProbe
{
    /// <summary>Returns header information, or null if <paramref name="data"/> is not a readable JPEG.</summary>
    public static JpegInfo? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return null;
        }

        int orientation = 1;
        int pos = 2;
        while (pos + 4 <= data.Length)
        {
            if (data[pos] != 0xFF)
            {
                return null;
            }
            byte marker = data[pos + 1];
            if (marker == 0xFF)
            {
                pos++; // fill byte
                continue;
            }
            pos += 2;
            if (marker == 0x01 || marker is >= 0xD0 and <= 0xD7)
            {
                continue; // markers without a payload
            }
            if (marker is 0xD9 or 0xDA)
            {
                return null; // reached image data or end before a frame header
            }

            int length = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(pos, 2));
            if (length < 2 || pos + length > data.Length)
            {
                return null;
            }
            ReadOnlySpan<byte> segment = data.Slice(pos + 2, length - 2);

            if (marker == 0xE1)
            {
                orientation = ReadExifOrientation(segment) ?? orientation;
            }
            else if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
            {
                if (segment.Length < 6)
                {
                    return null;
                }
                int precision = segment[0];
                int height = BinaryPrimitives.ReadUInt16BigEndian(segment.Slice(1, 2));
                int width = BinaryPrimitives.ReadUInt16BigEndian(segment.Slice(3, 2));
                int components = segment[5];
                return new JpegInfo(width, height, components, precision, marker, orientation);
            }
            pos += length;
        }
        return null;
    }

    /// <summary>Reads tag 0x0112 from IFD0 of an APP1 "Exif" payload.</summary>
    internal static int? ReadExifOrientation(ReadOnlySpan<byte> app1)
    {
        if (app1.Length < 14 || !app1[..6].SequenceEqual("Exif\0\0"u8))
        {
            return null;
        }
        ReadOnlySpan<byte> tiff = app1[6..];
        bool little;
        if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I')
        {
            little = true;
        }
        else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M')
        {
            little = false;
        }
        else
        {
            return null;
        }

        uint ifd = U32(tiff, 4, little);
        if (ifd > (uint)tiff.Length - 2)
        {
            return null;
        }
        int count = U16(tiff, (int)ifd, little);
        for (int i = 0; i < count; i++)
        {
            int entry = (int)ifd + 2 + i * 12;
            if (entry + 12 > tiff.Length)
            {
                return null;
            }
            if (U16(tiff, entry, little) == 0x0112)
            {
                int value = U16(tiff, entry + 8, little);
                return value is >= 1 and <= 8 ? value : null;
            }
        }
        return null;
    }

    private static ushort U16(ReadOnlySpan<byte> s, int offset, bool little) => little
        ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(offset, 2))
        : BinaryPrimitives.ReadUInt16BigEndian(s.Slice(offset, 2));

    private static uint U32(ReadOnlySpan<byte> s, int offset, bool little) => little
        ? BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(offset, 4))
        : BinaryPrimitives.ReadUInt32BigEndian(s.Slice(offset, 4));
}
