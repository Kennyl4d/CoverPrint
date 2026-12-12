using CoverPrint.Core;
using CoverPrint.Linux;
using SkiaSharp;
using Xunit;

namespace CoverPrint.Tests;

public class SkiaDecoderTests
{
    [Fact]
    public void Png_with_alpha_decodes_over_white()
    {
        string file = Path.Combine(Path.GetTempPath(), $"cp-{Guid.NewGuid():N}.png");
        try
        {
            using (var bmp = new SKBitmap(new SKImageInfo(4, 2, SKColorType.Rgba8888, SKAlphaType.Unpremul)))
            {
                bmp.Erase(SKColors.Transparent);
                bmp.SetPixel(0, 0, new SKColor(255, 0, 0, 255));
                using SKData data = bmp.Encode(SKEncodedImageFormat.Png, 100);
                File.WriteAllBytes(file, data.ToArray());
            }
            RasterImage image = SkiaImageDecoder.Instance.Decode(file);
            Assert.Equal((4, 2), (image.Width, image.Height));
            Assert.Equal(new byte[] { 255, 0, 0, 255, 255, 255 }, image.Rgb[..6]);
            Assert.IsType<RasterCoverImage>(CoverImage.Load(file, SkiaImageDecoder.Instance));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Real_jpeg_is_embedded_directly()
    {
        string file = Path.Combine(Path.GetTempPath(), $"cp-{Guid.NewGuid():N}.jpg");
        try
        {
            using (var bmp = new SKBitmap(new SKImageInfo(120, 80)))
            {
                bmp.Erase(SKColors.CornflowerBlue);
                using SKData data = bmp.Encode(SKEncodedImageFormat.Jpeg, 90);
                File.WriteAllBytes(file, data.ToArray());
            }
            CoverImage image = CoverImage.Load(file, SkiaImageDecoder.Instance);
            Assert.IsType<JpegCoverImage>(image);
            Assert.Equal((120, 80), (image.Width, image.Height));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Unsupported_files_are_rejected()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "not an image");
            Assert.Throws<InvalidDataException>(() => SkiaImageDecoder.Instance.Decode(file));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
