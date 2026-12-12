using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CoverPrint.Core;

namespace CoverPrint.Linux;

public sealed partial class MainWindow : Window
{
    private const int PreviewMaxSide = 1600;

    private readonly AppSettings _settings;
    private readonly bool _ready;
    private string? _imagePath;
    private int _imageWidth;
    private int _imageHeight;
    private CoverImage? _prepared;      // full-resolution image, reused across exports
    private string? _preparedPath;
    private bool _busy;
    private int _loadGeneration;

    public MainWindow() : this(new AppSettings())
    {
    }

    public MainWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();

        Subtitle.Text = Loc.Get("AppSubtitle");
        EmptyHint.Text = Loc.Get("EmptyHint");
        EmptyOpenButton.Content = Loc.Get("OpenCover");
        OpenButton.Content = Loc.Get("OpenCover");
        FileName.Text = Loc.Get("NoImage");
        CaseLabel.Text = Loc.Get("CaseFormat");
        FitLabel.Text = Loc.Get("ImageFitting");
        MarksToggle.Content = Loc.Get("CropMarks");
        PageInfo.Text = Loc.Get("PageInfo") + " " + Loc.Get("PrintAdvice");
        ExportButton.Content = Loc.Get("ExportPdf");
        ToolTip.SetTip(MenuButton, Loc.Get("MoreOptions"));
        AppearanceMenu.Header = Loc.Get("Appearance");
        ThemeSystemItem.Header = Loc.Get("ThemeSystem");
        ThemeLightItem.Header = Loc.Get("ThemeLight");
        ThemeDarkItem.Header = Loc.Get("ThemeDark");
        AboutItem.Header = Loc.Get("About");

        CaseCombo.ItemsSource = CasePreset.All.Select(p => p.DisplayName).ToArray();
        FitCombo.ItemsSource = FitModes.All.Select(m => m.DisplayName()).ToArray();
        CaseCombo.SelectedIndex = IndexOf(CasePreset.All, _settings.Preset);
        FitCombo.SelectedIndex = IndexOf(FitModes.All, _settings.Fit);
        MarksToggle.IsChecked = _settings.CropMarks;
        UpdateThemeChecks();

        // Keep the window open until an export finishes writing the file.
        Closing += (_, e) => e.Cancel = ExportProgress.IsVisible;
        _ready = true;
        UpdatePreview();
    }

    private static int IndexOf<T>(IReadOnlyList<T> list, T item)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (EqualityComparer<T>.Default.Equals(list[i], item))
            {
                return i;
            }
        }
        return 0;
    }

    private CasePreset SelectedPreset => CasePreset.All[Math.Max(0, CaseCombo.SelectedIndex)];
    private FitMode SelectedFit => FitModes.All[Math.Max(0, FitCombo.SelectedIndex)];
    private bool CropMarks => MarksToggle.IsChecked == true;

    private void OnOptionChanged(object? sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }
        _settings.Preset = SelectedPreset;
        _settings.Fit = SelectedFit;
        _settings.CropMarks = CropMarks;
        _settings.Save();
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        Preview.SetOptions(SelectedPreset, SelectedFit, CropMarks);
        if (_imagePath is not null)
        {
            RectMm drawn = CoverLayout.ImageRect(CoverLayout.CoverArea(SelectedPreset), _imageWidth, _imageHeight, SelectedFit);
            FileDetails.Text = Loc.Format("ImageDetails", _imageWidth, _imageHeight,
                CoverLayout.EffectiveDpi(drawn, _imageWidth, _imageHeight));
            FileDetails.IsVisible = true;
        }
    }

    private async void OnOpenClick(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.Get("SelectCover"),
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(Loc.Get("ImageFilter"))
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.PNG", "*.JPG", "*.JPEG"],
                    MimeTypes = ["image/png", "image/jpeg"],
                },
            ],
        });
        string? path = files.Count > 0 ? files[0].TryGetLocalPath() : null;
        if (path is not null)
        {
            await LoadImageAsync(path);
        }
    }

    internal async Task LoadImageAsync(string path)
    {
        int generation = ++_loadGeneration;
        SetBusy(true, loading: true);
        HideStatus();
        try
        {
            (Bitmap preview, int width, int height) = await Task.Run(() => SkiaImageDecoder.LoadPreview(path, PreviewMaxSide));
            if (generation != _loadGeneration)
            {
                preview.Dispose();
                return;
            }
            _imagePath = path;
            _imageWidth = width;
            _imageHeight = height;
            _prepared = null;
            _preparedPath = null;
            Preview.SetImage(preview, width, height);
            EmptyState.IsVisible = false;
            FileName.Text = Path.GetFileName(path);
            UpdatePreview();
            ShowStatus(Loc.Get("CoverLoaded"), StatusKind.Info);
        }
        catch (Exception ex)
        {
            ShowStatus(Loc.Format("OpenFailed", ex.Message), StatusKind.Error);
        }
        finally
        {
            SetBusy(false, loading: true);
        }
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }
        if (_imagePath is null)
        {
            ShowStatus(Loc.Get("SelectFirst"), StatusKind.Error);
            return;
        }

        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.Get("SavePdf"),
            SuggestedFileName = Loc.Get("DefaultFileName") + ".pdf",
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            FileTypeChoices =
            [
                new FilePickerFileType(Loc.Get("PdfFilter")) { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] },
            ],
        });
        string? chosen = file?.TryGetLocalPath();
        if (chosen is null || _busy)
        {
            return;
        }

        string destination = CoverExporter.EnsurePdfExtension(chosen);
        string source = _imagePath;
        var options = new ExportOptions(SelectedPreset, SelectedFit, CropMarks);
        CoverImage? cached = _preparedPath == source ? _prepared : null;

        SetBusy(true, loading: false);
        ShowStatus(Loc.Get("Exporting"), StatusKind.Info);
        try
        {
            CoverImage image = await Task.Run(() =>
            {
                CoverImage prepared = cached ?? CoverImage.Load(source, SkiaImageDecoder.Instance);
                CoverExporter.ExportAtomically(destination, prepared, options);
                return prepared;
            });
            if (_imagePath == source)
            {
                _prepared = image;
                _preparedPath = source;
            }
            ShowStatus(Loc.Format("PdfCreated", destination) + "\n" + Loc.Get("PrintAdvice"), StatusKind.Success);
        }
        catch (Exception ex)
        {
            ShowStatus(Loc.Format("ExportFailed", ex.Message), StatusKind.Error);
        }
        finally
        {
            SetBusy(false, loading: false);
        }
    }

    private void SetBusy(bool busy, bool loading)
    {
        _busy = busy;
        (loading ? LoadingBar : ExportProgress).IsVisible = busy;
        OpenButton.IsEnabled = !busy;
        EmptyOpenButton.IsEnabled = !busy;
        CaseCombo.IsEnabled = !busy;
        FitCombo.IsEnabled = !busy;
        MarksToggle.IsEnabled = !busy;
        ExportButton.IsEnabled = !busy;
    }

    private enum StatusKind { Info, Success, Error }

    private void ShowStatus(string text, StatusKind kind)
    {
        StatusText.Text = text;
        StatusAccent.Background = new SolidColorBrush(kind switch
        {
            StatusKind.Success => Color.FromRgb(0x0F, 0x7B, 0x0F),
            StatusKind.Error => Color.FromRgb(0xC4, 0x2B, 0x1C),
            _ => Color.FromRgb(0x00, 0x67, 0xC0),
        });
        StatusCard.IsVisible = true;
    }

    private void HideStatus() => StatusCard.IsVisible = false;

    private void UpdateThemeChecks()
    {
        ThemeSystemItem.IsChecked = _settings.AppTheme == AppTheme.System;
        ThemeLightItem.IsChecked = _settings.AppTheme == AppTheme.Light;
        ThemeDarkItem.IsChecked = _settings.AppTheme == AppTheme.Dark;
    }

    private void OnThemeClick(object? sender, RoutedEventArgs e)
    {
        _settings.AppTheme = sender == ThemeLightItem ? AppTheme.Light
            : sender == ThemeDarkItem ? AppTheme.Dark
            : AppTheme.System;
        _settings.Save();
        App.ApplyTheme(_settings.AppTheme);
        Dispatcher.UIThread.Post(UpdateThemeChecks);
    }

    private async void OnAboutClick(object? sender, RoutedEventArgs e) => await new AboutWindow().ShowDialog(this);
}
