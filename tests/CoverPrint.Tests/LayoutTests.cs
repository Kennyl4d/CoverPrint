using CoverPrint.Core;
using Xunit;

namespace CoverPrint.Tests;

public class LayoutTests
{
    [Theory]
    [InlineData("dvd-standard", 273, 183)]
    [InlineData("dvd-slim", 266, 183)]
    [InlineData("bluray-12", 264, 148)]
    [InlineData("bluray-14", 266, 148)]
    [InlineData("bluray-5", 257, 148)]
    public void Presets_have_exact_dimensions_and_are_centred(string id, double w, double h)
    {
        CasePreset preset = CasePreset.FromId(id);
        Assert.Equal(id, preset.Id);
        RectMm area = CoverLayout.CoverArea(preset);
        Assert.Equal(w, area.Width);
        Assert.Equal(h, area.Height);
        Assert.Equal(297 - area.Right, area.X, 9);
        Assert.Equal(210 - area.Bottom, area.Y, 9);
    }

    [Fact]
    public void Unknown_preset_falls_back_to_dvd_standard() =>
        Assert.Equal("dvd-standard", CasePreset.FromId("nope").Id);

    [Fact]
    public void Exact_mode_stretches_to_area()
    {
        var area = new RectMm(10, 20, 200, 100);
        Assert.Equal(area, CoverLayout.ImageRect(area, 50, 50, FitMode.Exact));
    }

    [Fact]
    public void Contain_mode_keeps_ratio_inside_area()
    {
        var area = new RectMm(0, 0, 200, 100);
        RectMm r = CoverLayout.ImageRect(area, 100, 100, FitMode.Contain);
        Assert.Equal(new RectMm(50, 0, 100, 100), r);
    }

    [Fact]
    public void Cover_mode_fills_area_and_overflows()
    {
        var area = new RectMm(0, 0, 200, 100);
        RectMm r = CoverLayout.ImageRect(area, 100, 100, FitMode.Cover);
        Assert.Equal(new RectMm(0, -50, 200, 200), r);
    }

    [Fact]
    public void Crop_marks_sit_outside_each_corner()
    {
        var area = new RectMm(12, 13.5, 273, 183);
        IReadOnlyList<LineMm> marks = CoverLayout.CropMarks(area);
        Assert.Equal(8, marks.Count);
        Assert.Contains(new LineMm(8, 13.5, 3, 13.5), marks);       // top-left horizontal
        Assert.Contains(new LineMm(12, 9.5, 12, 4.5), marks);       // top-left vertical
        Assert.Contains(new LineMm(289, 196.5, 294, 196.5), marks); // bottom-right horizontal
        Assert.Contains(new LineMm(285, 200.5, 285, 205.5), marks); // bottom-right vertical
        Assert.All(marks, m => Assert.True(m.X1 >= 0 && m.X2 <= 297 && Math.Min(m.Y1, m.Y2) >= 0 && Math.Max(m.Y1, m.Y2) <= 210));
    }

    [Fact]
    public void Effective_dpi_uses_the_lower_axis()
    {
        var drawn = new RectMm(0, 0, 254, 127); // 10 × 5 inches
        Assert.Equal(300, CoverLayout.EffectiveDpi(drawn, 3000, 1600));
    }

    [Theory]
    [InlineData("exact", FitMode.Exact)]
    [InlineData("contain", FitMode.Contain)]
    [InlineData("cover", FitMode.Cover)]
    [InlineData("garbage", FitMode.Exact)]
    public void Fit_mode_ids_round_trip(string id, FitMode mode)
    {
        Assert.Equal(mode, FitModes.FromId(id));
        if (id != "garbage")
        {
            Assert.Equal(id, mode.ToId());
        }
    }
}
