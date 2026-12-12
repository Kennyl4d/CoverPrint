namespace CoverPrint.Core;

/// <summary>Opaque 8-bit RGB pixels, rows top to bottom, no padding.</summary>
public sealed class RasterImage
{
    public RasterImage(int width, int height, byte[] rgb)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        }
        if (rgb.Length != (long)width * height * 3)
        {
            throw new ArgumentException("Pixel buffer size does not match the dimensions.", nameof(rgb));
        }
        Width = width;
        Height = height;
        Rgb = rgb;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Rgb { get; }
}

/// <summary>Platform image decoder (Skia on Linux, Windows Imaging Component on Windows).</summary>
public interface IImageDecoder
{
    /// <summary>
    /// Decodes the full-resolution image upright (EXIF orientation applied) with any
    /// transparency composited over white.
    /// </summary>
    RasterImage Decode(string path);
}

public static class PixelOps
{
    /// <summary>
    /// Converts RGBA pixels to an upright, opaque buffer composited over white.
    /// </summary>
    /// <param name="rgba">Source pixels, 4 bytes each, rows of <paramref name="stride"/> bytes.</param>
    /// <param name="orientation">EXIF orientation 1–8 of the source.</param>
    /// <param name="premultiplied">Whether colour channels are already multiplied by alpha.</param>
    /// <param name="outputChannels">3 for RGB, 4 for RGBA with alpha 255.</param>
    /// <remarks>Channel order is preserved, so BGRA input yields BGR(A) output.</remarks>
    public static byte[] Flatten(ReadOnlySpan<byte> rgba, int width, int height, int stride, int orientation,
        bool premultiplied, int outputChannels, out int outWidth, out int outHeight)
    {
        if (outputChannels is not (3 or 4))
        {
            throw new ArgumentOutOfRangeException(nameof(outputChannels));
        }
        if (width <= 0 || height <= 0 || stride < width * 4 || rgba.Length < (long)stride * (height - 1) + width * 4)
        {
            throw new ArgumentException("Pixel buffer does not match the dimensions.", nameof(rgba));
        }
        bool swap = orientation is >= 5 and <= 8;
        int outW = swap ? height : width;
        int outH = swap ? width : height;
        outWidth = outW;
        outHeight = outH;

        byte[] result = new byte[checked(outW * outH * outputChannels)];
        int o = 0;
        for (int y = 0; y < outH; y++)
        {
            for (int x = 0; x < outW; x++)
            {
                (int sx, int sy) = orientation switch
                {
                    2 => (width - 1 - x, y),
                    3 => (width - 1 - x, height - 1 - y),
                    4 => (x, height - 1 - y),
                    5 => (y, x),
                    6 => (y, height - 1 - x),
                    7 => (width - 1 - y, height - 1 - x),
                    8 => (width - 1 - y, x),
                    _ => (x, y),
                };
                int i = sy * stride + sx * 4;
                int a = rgba[i + 3];
                for (int c = 0; c < 3; c++)
                {
                    int v = rgba[i + c];
                    result[o + c] = a == 255
                        ? (byte)v
                        : premultiplied
                            ? (byte)Math.Min(255, v + 255 - a)
                            : (byte)((v * a + 255 * (255 - a) + 127) / 255);
                }
                if (outputChannels == 4)
                {
                    result[o + 3] = 255;
                }
                o += outputChannels;
            }
        }
        return result;
    }
}

/// <summary>A cover image ready to be written to a PDF.</summary>
public abstract class CoverImage
{
    public abstract int Width { get; }
    public abstract int Height { get; }

    /// <summary>
    /// Loads <paramref name="path"/>. Eligible JPEG files keep their original compressed
    /// bytes (no quality loss, no re-encoding); everything else is decoded once at full resolution.
    /// </summary>
    public static CoverImage Load(string path, IImageDecoder decoder)
    {
        byte[] head = ReadHead(path);
        JpegInfo? info = JpegProbe.Read(head);
        if (info is { CanEmbedDirectly: true })
        {
            return new JpegCoverImage(File.ReadAllBytes(path), info);
        }
        return new RasterCoverImage(decoder.Decode(path));
    }

    private static byte[] ReadHead(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.None);
        byte[] buffer = new byte[(int)Math.Min(stream.Length, 256 * 1024)];
        stream.ReadExactly(buffer);
        return buffer;
    }
}

public sealed class JpegCoverImage(byte[] data, JpegInfo info) : CoverImage
{
    public byte[] Data { get; } = data;
    public JpegInfo Info { get; } = info;
    public override int Width => Info.Width;
    public override int Height => Info.Height;
}

public sealed class RasterCoverImage(RasterImage raster) : CoverImage
{
    public RasterImage Raster { get; } = raster;
    public override int Width => Raster.Width;
    public override int Height => Raster.Height;
}
