using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CoverPrint.Core;
using SkiaSharp;

namespace CoverPrint.Linux;

/// <summary>Image decoding through Skia, which Avalonia already ships with.</summary>
internal sealed class SkiaImageDecoder : IImageDecoder
{
    public static SkiaImageDecoder Instance { get; } = new();

    public RasterImage Decode(string path)
    {
        using SKCodec codec = Open(path);
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        Check(codec.GetPixels(info, bitmap.GetPixels()));
        byte[] rgb = PixelOps.Flatten(bitmap.GetPixelSpan(), info.Width, info.Height, bitmap.RowBytes,
            Orientation(codec), premultiplied: false, outputChannels: 3, out int width, out int height);
        return new RasterImage(width, height, rgb);
    }

    /// <summary>
    /// Decodes a reduced, upright copy for the on-screen preview and reports the
    /// full-resolution upright size used for the page layout.
    /// </summary>
    public static (Bitmap Preview, int Width, int Height) LoadPreview(string path, int maxSide)
    {
        using SKCodec codec = Open(path);
        int orientation = Orientation(codec);
        int srcW = codec.Info.Width;
        int srcH = codec.Info.Height;
        bool swap = orientation >= 5;
        int fullW = swap ? srcH : srcW;
        int fullH = swap ? srcW : srcH;

        float scale = Math.Min(1f, maxSide / (float)Math.Max(srcW, srcH));
        int targetW = Math.Max(1, (int)Math.Round(srcW * scale));
        int targetH = Math.Max(1, (int)Math.Round(srcH * scale));

        // JPEG can decode directly at a reduced size, which is much faster than a full decode.
        SKSizeI native = codec.GetScaledDimensions(scale);
        var nativeInfo = new SKImageInfo(native.Width, native.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var decoded = new SKBitmap(nativeInfo);
        SKCodecResult result = codec.GetPixels(nativeInfo, decoded.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            decoded.Dispose();
            var fullInfo = new SKImageInfo(srcW, srcH, SKColorType.Bgra8888, SKAlphaType.Premul);
            decoded = new SKBitmap(fullInfo);
            Check(codec.GetPixels(fullInfo, decoded.GetPixels()));
        }

        try
        {
            if (decoded.Width != targetW || decoded.Height != targetH)
            {
                SKBitmap resized = decoded.Resize(new SKImageInfo(targetW, targetH, SKColorType.Bgra8888, SKAlphaType.Premul),
                    SKFilterQuality.Medium) ?? throw new InvalidDataException("Unable to scale the image.");
                decoded.Dispose();
                decoded = resized;
            }

            byte[] bgra = PixelOps.Flatten(decoded.GetPixelSpan(), decoded.Width, decoded.Height, decoded.RowBytes,
                orientation, premultiplied: true, outputChannels: 4, out int w, out int h);
            var bitmap = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            using (ILockedFramebuffer frame = bitmap.Lock())
            {
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(bgra, y * w * 4, frame.Address + y * frame.RowBytes, w * 4);
                }
            }
            return (bitmap, fullW, fullH);
        }
        finally
        {
            decoded.Dispose();
        }
    }

    private static SKCodec Open(string path)
    {
        SKCodec? codec = SKCodec.Create(path, out SKCodecResult result);
        if (codec is null)
        {
            throw new InvalidDataException(result == SKCodecResult.Success ? "Unsupported image format." : $"Unsupported image format ({result}).");
        }
        if (codec.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg))
        {
            codec.Dispose();
            throw new InvalidDataException("Only PNG and JPEG images are supported.");
        }
        return codec;
    }

    private static int Orientation(SKCodec codec)
    {
        int value = (int)codec.EncodedOrigin;
        return value is >= 1 and <= 8 ? value : 1;
    }

    private static void Check(SKCodecResult result)
    {
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            throw new InvalidDataException($"Unable to decode the image ({result}).");
        }
    }
}
