using System.Globalization;
using CoverPrint.Core;
using Xunit;

namespace CoverPrint.Tests;

public class PdfTests
{
    private static RasterImage Gradient(int w, int h)
    {
        byte[] px = new byte[w * h * 3];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 3;
                px[i] = (byte)(x * 7);
                px[i + 1] = (byte)(y * 13);
                px[i + 2] = (byte)((x * y) ^ 0x5A);
            }
        }
        return new RasterImage(w, h, px);
    }

    private static TestPdf Write(CoverImage image, ExportOptions options)
    {
        using var ms = new MemoryStream();
        PdfCoverWriter.Write(ms, image, options, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)));
        return new TestPdf(ms.ToArray());
    }

    [Fact]
    public void Raster_image_is_stored_losslessly_on_an_a4_landscape_page()
    {
        RasterImage raster = Gradient(37, 23);
        TestPdf pdf = Write(new RasterCoverImage(raster), new ExportOptions(CasePreset.Default, FitMode.Exact, true));

        Assert.StartsWith("%PDF-1.4", pdf.Text);
        pdf.VerifyXref();
        Assert.Contains("/MediaBox [0 0 841.8898 595.2756]", pdf.ObjectBody(3));
        Assert.Contains("/Title (CoverPrint)", pdf.ObjectBody(7));
        Assert.Contains("D:20260102030405+01'00'", pdf.ObjectBody(7));

        string image = pdf.ObjectBody(5);
        Assert.Contains("/Width 37 /Height 23", image);
        Assert.Contains("/FlateDecode", image);
        int length = int.Parse(pdf.ObjectBody(6), CultureInfo.InvariantCulture);
        byte[] pixels = TestPdf.Unpredict(TestPdf.Inflate(pdf.StreamData(5, length)), 37, 23);
        Assert.Equal(raster.Rgb, pixels);
    }

    [Fact]
    public void Content_places_cover_at_physical_size_with_crop_marks()
    {
        TestPdf pdf = Write(new RasterCoverImage(Gradient(4, 4)), new ExportOptions(CasePreset.Default, FitMode.Exact, true));
        string content = pdf.ObjectBody(4);
        const double k = 72 / 25.4;
        string N(double v) => v.ToString("0.####", CultureInfo.InvariantCulture);
        // 273 × 183 mm, centred: x = 12 mm, y = 13.5 mm.
        Assert.Contains($"{N(12 * k)} {N(13.5 * k)} {N(273 * k)} {N(183 * k)} re W n", content);
        Assert.Contains($"{N(273 * k)} 0 0 {N(183 * k)} {N(12 * k)} {N(13.5 * k)} cm /Im0 Do", content);
        Assert.Contains("0.35 w", content);
        Assert.Equal(8, content.Split(" l\n").Length - 1);
    }

    [Fact]
    public void Crop_marks_can_be_disabled()
    {
        TestPdf pdf = Write(new RasterCoverImage(Gradient(4, 4)), new ExportOptions(CasePreset.Default, FitMode.Contain, false));
        Assert.DoesNotContain(" l\n", pdf.ObjectBody(4));
    }

    [Fact]
    public void Jpeg_bytes_are_embedded_unchanged()
    {
        byte[] jpeg = SampleJpeg.Build(64, 48, components: 3, orientation: null);
        JpegInfo info = JpegProbe.Read(jpeg)!;
        TestPdf pdf = Write(new JpegCoverImage(jpeg, info), new ExportOptions(CasePreset.FromId("bluray-12"), FitMode.Cover, true));
        pdf.VerifyXref();
        string image = pdf.ObjectBody(5);
        Assert.Contains("/DCTDecode", image);
        Assert.Contains("/DeviceRGB", image);
        int length = int.Parse(pdf.ObjectBody(6), CultureInfo.InvariantCulture);
        Assert.Equal(jpeg, pdf.StreamData(5, length));
    }

    [Fact]
    public void Export_replaces_destination_atomically_and_leaves_no_temporary_files()
    {
        string dir = Directory.CreateTempSubdirectory("cp-export").FullName;
        try
        {
            string target = Path.Combine(dir, "cover.pdf");
            File.WriteAllText(target, "old");
            CoverExporter.ExportAtomically(target, new RasterCoverImage(Gradient(8, 8)), new ExportOptions(CasePreset.Default, FitMode.Exact, true));
            Assert.StartsWith("%PDF", File.ReadAllText(target));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void Failed_export_keeps_the_existing_file()
    {
        string dir = Directory.CreateTempSubdirectory("cp-export").FullName;
        try
        {
            string target = Path.Combine(dir, "cover.pdf");
            File.WriteAllText(target, "old");
            Assert.ThrowsAny<Exception>(() =>
                CoverExporter.ExportAtomically(target, new BrokenImage(), new ExportOptions(CasePreset.Default, FitMode.Exact, true)));
            Assert.Equal("old", File.ReadAllText(target));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData("cover", "cover.pdf")]
    [InlineData("cover.PDF", "cover.PDF")]
    [InlineData("a.b", "a.b.pdf")]
    public void Pdf_extension_is_added_when_missing(string input, string expected) =>
        Assert.Equal(expected, CoverExporter.EnsurePdfExtension(input));

    private sealed class BrokenImage : CoverImage
    {
        public override int Width => 10;
        public override int Height => 10;
    }
}
