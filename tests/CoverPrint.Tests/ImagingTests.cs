using CoverPrint.Core;
using Xunit;

namespace CoverPrint.Tests;

public class ImagingTests
{
    // 3 × 2 source, each pixel's red channel holds its index (0..5).
    private static byte[] Source()
    {
        byte[] px = new byte[3 * 2 * 4];
        for (int i = 0; i < 6; i++)
        {
            px[i * 4] = (byte)i;
            px[i * 4 + 3] = 255;
        }
        return px;
    }

    [Theory]
    [InlineData(1, 3, 2, new byte[] { 0, 1, 2, 3, 4, 5 })]
    [InlineData(2, 3, 2, new byte[] { 2, 1, 0, 5, 4, 3 })]
    [InlineData(3, 3, 2, new byte[] { 5, 4, 3, 2, 1, 0 })]
    [InlineData(4, 3, 2, new byte[] { 3, 4, 5, 0, 1, 2 })]
    [InlineData(5, 2, 3, new byte[] { 0, 3, 1, 4, 2, 5 })]
    [InlineData(6, 2, 3, new byte[] { 3, 0, 4, 1, 5, 2 })]
    [InlineData(7, 2, 3, new byte[] { 5, 2, 4, 1, 3, 0 })]
    [InlineData(8, 2, 3, new byte[] { 2, 5, 1, 4, 0, 3 })]
    public void Exif_orientations_produce_upright_pixels(int orientation, int w, int h, byte[] expected)
    {
        byte[] rgb = PixelOps.Flatten(Source(), 3, 2, 12, orientation, false, 3, out int ow, out int oh);
        Assert.Equal((w, h), (ow, oh));
        Assert.Equal(expected, Enumerable.Range(0, w * h).Select(i => rgb[i * 3]).ToArray());
    }

    [Fact]
    public void Transparency_is_composited_over_white()
    {
        byte[] px = [0, 0, 0, 0, 255, 0, 0, 128, 128, 0, 0, 128];
        byte[] straight = PixelOps.Flatten(px, 3, 1, 12, 1, premultiplied: false, 3, out _, out _);
        Assert.Equal(new byte[] { 255, 255, 255 }, straight[..3]);
        Assert.Equal(new byte[] { 255, 127, 127 }, straight[3..6]);
        byte[] premul = PixelOps.Flatten(px, 3, 1, 12, 1, premultiplied: true, 4, out _, out _);
        Assert.Equal(new byte[] { 255, 127, 127, 255 }, premul[8..12]);
    }

    [Fact]
    public void Jpeg_probe_reads_size_components_and_orientation()
    {
        JpegInfo info = JpegProbe.Read(SampleJpeg.Build(640, 480, 3, orientation: 6))!;
        Assert.Equal((640, 480, 3, 6), (info.Width, info.Height, info.Components, info.Orientation));
        Assert.False(info.CanEmbedDirectly);

        JpegInfo upright = JpegProbe.Read(SampleJpeg.Build(10, 20, 1, orientation: null, bigEndianExif: false))!;
        Assert.Equal(1, upright.Orientation);
        Assert.True(upright.CanEmbedDirectly);

        Assert.False(JpegProbe.Read(SampleJpeg.Build(10, 20, 4, orientation: 1))!.CanEmbedDirectly);
        Assert.Null(JpegProbe.Read([0x89, 0x50, 0x4E, 0x47]));
        Assert.Null(JpegProbe.Read([0xFF, 0xD8, 0xFF]));
    }

    [Fact]
    public void Non_embeddable_images_go_through_the_decoder()
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, SampleJpeg.Build(10, 20, 3, orientation: 8));
            var decoder = new FakeDecoder();
            CoverImage image = CoverImage.Load(file, decoder);
            Assert.IsType<RasterCoverImage>(image);
            Assert.True(decoder.Called);

            File.WriteAllBytes(file, SampleJpeg.Build(10, 20, 3, orientation: 1));
            decoder = new FakeDecoder();
            Assert.IsType<JpegCoverImage>(CoverImage.Load(file, decoder));
            Assert.False(decoder.Called);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private sealed class FakeDecoder : IImageDecoder
    {
        public bool Called { get; private set; }

        public RasterImage Decode(string path)
        {
            Called = true;
            return new RasterImage(1, 1, [0, 0, 0]);
        }
    }
}

/// <summary>Builds JPEG headers (no real scan data) for probe tests.</summary>
internal static class SampleJpeg
{
    public static byte[] Build(int width, int height, int components, int? orientation, bool bigEndianExif = true)
    {
        var b = new List<byte> { 0xFF, 0xD8 };
        if (orientation is int o)
        {
            var tiff = new List<byte>();
            if (bigEndianExif)
            {
                tiff.AddRange([(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)o, 0, 0, 0, 0, 0, 0]);
            }
            else
            {
                tiff.AddRange([(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, (byte)o, 0, 0, 0, 0, 0, 0, 0]);
            }
            byte[] payload = [.. "Exif\0\0"u8.ToArray(), .. tiff];
            b.AddRange([0xFF, 0xE1, (byte)((payload.Length + 2) >> 8), (byte)(payload.Length + 2)]);
            b.AddRange(payload);
        }
        else if (!bigEndianExif)
        {
            b.AddRange([0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        }
        int sofLength = 8 + components * 3;
        b.AddRange([0xFF, 0xC0, 0, (byte)sofLength, 8, (byte)(height >> 8), (byte)height, (byte)(width >> 8), (byte)width, (byte)components]);
        for (int c = 0; c < components; c++)
        {
            b.AddRange([(byte)(c + 1), 0x11, 0]);
        }
        b.AddRange([0xFF, 0xDA, 0, 2, 0xFF, 0xD9]);
        return [.. b];
    }
}
