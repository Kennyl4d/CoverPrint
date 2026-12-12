using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CoverPrint.Core;

namespace CoverPrint.Linux;

/// <summary>Draws the A4 sheet exactly as the PDF will lay it out.</summary>
internal sealed class PagePreview : Control
{
    private static readonly IBrush Paper = Brushes.White;
    private static readonly IPen PaperEdge = new Pen(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), 1);
    private static readonly IPen Guide = new Pen(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), 1, new DashStyle([4, 4], 0));
    private static readonly IPen Mark = new Pen(Brushes.Black, 1);
    private static readonly BoxShadows Shadow = BoxShadows.Parse("0 2 12 0 #40000000");

    private Bitmap? _image;
    private int _imageWidth;
    private int _imageHeight;
    private CasePreset _preset = CasePreset.Default;
    private FitMode _mode;
    private bool _cropMarks = true;

    public PagePreview()
    {
        RenderOptions.SetBitmapInterpolationMode(this, Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        ClipToBounds = true;
    }

    public void SetImage(Bitmap? image, int fullWidth, int fullHeight)
    {
        _image = image;
        _imageWidth = fullWidth;
        _imageHeight = fullHeight;
        InvalidateVisual();
    }

    public void SetOptions(CasePreset preset, FitMode mode, bool cropMarks)
    {
        _preset = preset;
        _mode = mode;
        _cropMarks = cropMarks;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        const double margin = 28;
        double available = Math.Max(0, Bounds.Width - 2 * margin);
        double availableH = Math.Max(0, Bounds.Height - 2 * margin);
        double scale = Math.Min(available / CoverLayout.PageWidthMm, availableH / CoverLayout.PageHeightMm);
        if (scale <= 0)
        {
            return;
        }

        double originX = Math.Round((Bounds.Width - CoverLayout.PageWidthMm * scale) / 2);
        double originY = Math.Round((Bounds.Height - CoverLayout.PageHeightMm * scale) / 2);
        Rect ToScreen(RectMm r) => new(originX + r.X * scale, originY + r.Y * scale, r.Width * scale, r.Height * scale);

        var page = new Rect(originX, originY, CoverLayout.PageWidthMm * scale, CoverLayout.PageHeightMm * scale);
        context.DrawRectangle(Paper, PaperEdge, new RoundedRect(page, 2), Shadow);

        RectMm area = CoverLayout.CoverArea(_preset);
        Rect areaRect = ToScreen(area);
        if (_image is not null && _imageWidth > 0 && _imageHeight > 0)
        {
            Rect drawn = ToScreen(CoverLayout.ImageRect(area, _imageWidth, _imageHeight, _mode));
            using (context.PushClip(areaRect))
            {
                context.DrawImage(_image, new Rect(_image.Size), drawn);
            }
        }
        else
        {
            context.DrawRectangle(null, Guide, areaRect.Deflate(0.5));
        }

        if (_cropMarks)
        {
            foreach (LineMm line in CoverLayout.CropMarks(area))
            {
                // Snap to half pixels so 1 px lines stay crisp.
                var a = new Point(Math.Round(originX + line.X1 * scale) + 0.5, Math.Round(originY + line.Y1 * scale) + 0.5);
                var b = new Point(Math.Round(originX + line.X2 * scale) + 0.5, Math.Round(originY + line.Y2 * scale) + 0.5);
                context.DrawLine(Mark, a, b);
            }
        }
    }
}
