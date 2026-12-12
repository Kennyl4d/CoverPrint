namespace CoverPrint.Core;

/// <summary>Axis-aligned rectangle; origin at the top-left of the page, units in millimetres.</summary>
public readonly record struct RectMm(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>A straight line segment in page millimetres.</summary>
public readonly record struct LineMm(double X1, double Y1, double X2, double Y2);

/// <summary>
/// Page geometry shared by the PDF writer and the on-screen preview, so both always agree.
/// </summary>
public static class CoverLayout
{
    public const double PageWidthMm = 297;   // A4 landscape
    public const double PageHeightMm = 210;
    public const double CropMarkGapMm = 4;
    public const double CropMarkLengthMm = 5;
    public const double CropMarkWidthPt = 0.35;
    public const double PointsPerMm = 72.0 / 25.4;

    /// <summary>The cover rectangle, centred on the page.</summary>
    public static RectMm CoverArea(CasePreset preset) => new(
        (PageWidthMm - preset.WidthMm) / 2,
        (PageHeightMm - preset.HeightMm) / 2,
        preset.WidthMm,
        preset.HeightMm);

    /// <summary>Where the image is drawn; it is clipped to <paramref name="area"/>.</summary>
    public static RectMm ImageRect(RectMm area, int imageWidth, int imageHeight, FitMode mode)
    {
        if (imageWidth <= 0 || imageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(imageWidth), "Image dimensions must be positive.");
        }

        double width = area.Width;
        double height = area.Height;
        if (mode != FitMode.Exact)
        {
            double sx = area.Width / imageWidth;
            double sy = area.Height / imageHeight;
            double scale = mode == FitMode.Contain ? Math.Min(sx, sy) : Math.Max(sx, sy);
            width = imageWidth * scale;
            height = imageHeight * scale;
        }
        return new RectMm(area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height);
    }

    /// <summary>Eight short lines outside the four corners of <paramref name="area"/>.</summary>
    public static IReadOnlyList<LineMm> CropMarks(RectMm area)
    {
        var lines = new List<LineMm>(8);
        const double near = CropMarkGapMm;
        const double far = CropMarkGapMm + CropMarkLengthMm;
        foreach ((double cx, int dx) in new[] { (area.X, -1), (area.Right, 1) })
        {
            foreach ((double cy, int dy) in new[] { (area.Y, -1), (area.Bottom, 1) })
            {
                lines.Add(new LineMm(cx + dx * near, cy, cx + dx * far, cy));
                lines.Add(new LineMm(cx, cy + dy * near, cx, cy + dy * far));
            }
        }
        return lines;
    }

    /// <summary>Lowest resolution of the image once printed at <paramref name="drawn"/> size.</summary>
    public static int EffectiveDpi(RectMm drawn, int imageWidth, int imageHeight)
    {
        double dpiX = imageWidth / (drawn.Width / 25.4);
        double dpiY = imageHeight / (drawn.Height / 25.4);
        return (int)Math.Round(Math.Min(dpiX, dpiY));
    }
}
