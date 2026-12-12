using System.Diagnostics;
using System.Runtime.InteropServices;
using CoverPrint.Core;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.UI;

namespace CoverPrint.WinUI;

public sealed partial class MainWindow : Window
{
    private const int PreviewMaxSide = 1600;

    private readonly AppSettings _settings = AppSettings.Load();
    private readonly nint _hwnd;
    private readonly bool _ready;
    private readonly UpdateController _updates;
    private readonly Button _statusAction = new();
    private readonly ProgressBar _statusProgress = new() { IsIndeterminate = true, Margin = new Thickness(0, 0, 0, 12) };
    private UpdateAction _statusActionKind;
    private string? _imagePath;
    private int _imageWidth;
    private int _imageHeight;
    private CoverImage? _prepared;      // full-resolution image, reused across exports
    private string? _preparedPath;
    private bool _busy;
    private bool _exporting;
    private int _loadGeneration;

    public MainWindow()
    {
        InitializeComponent();
        _hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);

        SetupWindow();
        ApplyTheme(_settings.AppTheme);
        LocalizeUi();

        CaseCombo.ItemsSource = CasePreset.All.Select(p => p.DisplayName).ToList();
        FitCombo.ItemsSource = FitModes.All.Select(m => m.DisplayName()).ToList();
        CaseCombo.SelectedIndex = IndexOf(CasePreset.All, _settings.Preset);
        FitCombo.SelectedIndex = IndexOf(FitModes.All, _settings.Fit);
        MarksToggle.IsOn = _settings.CropMarks;

        _updates = new UpdateController(_settings, ApplyUpdate, () => Application.Current.Exit(),
            () => _imagePath is null && !_busy);
        _updates.StatusChanged += ShowUpdateStatus;
        _statusAction.Click += OnStatusActionClick;
        UpdateUpdateChecks();
        Activated += CheckUpdatesOnFirstActivation;
        async void CheckUpdatesOnFirstActivation(object sender, WindowActivatedEventArgs e)
        {
            Activated -= CheckUpdatesOnFirstActivation;
            await _updates.CheckIfDueAsync();
        }

        _ready = true;
        UpdatePreview();

        // "Open with CoverPrint" passes the image path on the command line.
        string[] args = Environment.GetCommandLineArgs();
        if (args.Length > 1 && File.Exists(args[1]))
        {
            string path = Path.GetFullPath(args[1]);
            Activated += OpenOnFirstActivation;
            async void OpenOnFirstActivation(object sender, WindowActivatedEventArgs e)
            {
                Activated -= OpenOnFirstActivation;
                await LoadImageAsync(path);
            }
        }
    }

    private void SetupWindow()
    {
        // Mica where the system supports it (Windows 11); a solid Fluent background elsewhere.
        bool mica = false;
        try
        {
            if (Microsoft.UI.Composition.SystemBackdrops.MicaController.IsSupported())
            {
                SystemBackdrop = new MicaBackdrop();
                mica = true;
            }
        }
        catch (COMException)
        {
        }
        if (!mica)
        {
            Root.Background = (Brush)Application.Current.Resources["SolidBackgroundFillColorBaseBrush"];
        }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "coverprint.ico");
        if (File.Exists(iconPath))
        {
            AppWindow.SetIcon(iconPath);
        }
        var logo = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "coverprint.png")));
        TitleIcon.Source = logo;
        HeaderIcon.Source = logo;

        double scale = GetDpiForWindow(_hwnd) / 96.0;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(780 * scale);
            presenter.PreferredMinimumHeight = (int)(540 * scale);
        }
        var size = new SizeInt32((int)(1060 * scale), (int)(720 * scale));
        RectInt32 work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        size.Width = Math.Min(size.Width, work.Width);
        size.Height = Math.Min(size.Height, work.Height);
        AppWindow.MoveAndResize(new RectInt32(
            work.X + (work.Width - size.Width) / 2, work.Y + (work.Height - size.Height) / 2, size.Width, size.Height));

        // Keep the window open until an export has finished writing the file.
        AppWindow.Closing += (_, e) =>
        {
            e.Cancel = _exporting;
            if (!e.Cancel)
            {
                _updates.InstallPendingOnExit();
            }
        };
        Root.ActualThemeChanged += (_, _) => UpdateCaptionButtons();
    }

    private void LocalizeUi()
    {
        Subtitle.Text = Loc.Get("AppSubtitle");
        EmptyHint.Text = Loc.Get("EmptyHint");
        EmptyOpenButton.Content = Loc.Get("OpenCover");
        OpenButtonText.Text = Loc.Get("OpenCover");
        FileName.Text = Loc.Get("NoImage");
        CaseCombo.Header = Loc.Get("CaseFormat");
        FitCombo.Header = Loc.Get("ImageFitting");
        MarksToggle.Header = Loc.Get("CropMarks");
        PageInfo.Text = Loc.Get("PageInfo") + " " + Loc.Get("PrintAdvice");
        ExportButtonText.Text = Loc.Get("ExportPdf");
        ToolTipService.SetToolTip(MenuButton, Loc.Get("MoreOptions"));
        AppearanceMenu.Text = Loc.Get("Appearance");
        ThemeSystemItem.Text = Loc.Get("ThemeSystem");
        ThemeLightItem.Text = Loc.Get("ThemeLight");
        ThemeDarkItem.Text = Loc.Get("ThemeDark");
        AboutItem.Text = Loc.Get("About");
        UpdatesMenu.Text = Loc.Get("Updates");
        CheckUpdatesItem.Text = Loc.Get("UpdCheck");
        AutoCheckItem.Text = Loc.Get("UpdAutoCheck");
        AutoInstallItem.Text = Loc.Get("UpdAutoInstall");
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

    private void OnOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }
        _settings.Preset = SelectedPreset;
        _settings.Fit = SelectedFit;
        _settings.CropMarks = MarksToggle.IsOn;
        _settings.Save();
        UpdatePreview();
    }

    /// <summary>Lays the preview out in page millimetres, using the same geometry as the PDF.</summary>
    private void UpdatePreview()
    {
        RectMm area = CoverLayout.CoverArea(SelectedPreset);
        Canvas.SetLeft(Guide, area.X);
        Canvas.SetTop(Guide, area.Y);
        Guide.Width = area.Width;
        Guide.Height = area.Height;
        Guide.Visibility = _imagePath is null ? Visibility.Visible : Visibility.Collapsed;

        Canvas.SetLeft(CoverArea, area.X);
        Canvas.SetTop(CoverArea, area.Y);
        CoverClip.Rect = new Windows.Foundation.Rect(0, 0, area.Width, area.Height);

        if (_imagePath is not null)
        {
            RectMm drawn = CoverLayout.ImageRect(area, _imageWidth, _imageHeight, SelectedFit);
            Canvas.SetLeft(CoverPicture, drawn.X - area.X);
            Canvas.SetTop(CoverPicture, drawn.Y - area.Y);
            CoverPicture.Width = drawn.Width;
            CoverPicture.Height = drawn.Height;
            FileDetails.Text = Loc.Format("ImageDetails", _imageWidth, _imageHeight,
                CoverLayout.EffectiveDpi(drawn, _imageWidth, _imageHeight));
            FileDetails.Visibility = Visibility.Visible;
        }

        var marks = new GeometryGroup();
        if (MarksToggle.IsOn)
        {
            foreach (LineMm line in CoverLayout.CropMarks(area))
            {
                marks.Children.Add(new LineGeometry
                {
                    StartPoint = new Windows.Foundation.Point(line.X1, line.Y1),
                    EndPoint = new Windows.Foundation.Point(line.X2, line.Y2),
                });
            }
        }
        CropMarksPath.Data = marks;
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
        };
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".jpeg");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
        StorageFile? file = await picker.PickSingleFileAsync();
        if (file is not null)
        {
            await LoadImageAsync(file.Path);
        }
    }

    private async Task LoadImageAsync(string path)
    {
        int generation = ++_loadGeneration;
        SetBusy(true, LoadingBar);
        Status.IsOpen = false;
        try
        {
            (SoftwareBitmap preview, int width, int height) =
                await Task.Run(() => WinImageDecoder.LoadPreviewAsync(path, PreviewMaxSide));
            if (generation != _loadGeneration)
            {
                preview.Dispose();
                return;
            }
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(preview);
            preview.Dispose();

            _imagePath = path;
            _imageWidth = width;
            _imageHeight = height;
            _prepared = null;
            _preparedPath = null;
            CoverPicture.Source = source;
            EmptyState.Visibility = Visibility.Collapsed;
            FileName.Text = Path.GetFileName(path);
            UpdatePreview();
            ShowStatus(Loc.Get("CoverLoaded"), InfoBarSeverity.Informational);
        }
        catch (Exception ex)
        {
            ShowStatus(Loc.Format("OpenFailed", ex.Message), InfoBarSeverity.Error);
        }
        finally
        {
            SetBusy(false, LoadingBar);
        }
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        if (_busy)
        {
            return;
        }
        if (_imagePath is null)
        {
            ShowStatus(Loc.Get("SelectFirst"), InfoBarSeverity.Warning);
            return;
        }

        var picker = new FileSavePicker
        {
            SuggestedFileName = Loc.Get("DefaultFileName"),
            DefaultFileExtension = ".pdf",
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        picker.FileTypeChoices.Add(Loc.Get("PdfFilter"), [".pdf"]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, _hwnd);
        StorageFile? file = await picker.PickSaveFileAsync();
        if (file is null || _busy)
        {
            return;
        }

        string destination = CoverExporter.EnsurePdfExtension(file.Path);
        string source = _imagePath;
        var options = new ExportOptions(SelectedPreset, SelectedFit, MarksToggle.IsOn);
        CoverImage? cached = _preparedPath == source ? _prepared : null;

        _exporting = true;
        SetBusy(true, ExportProgress);
        ShowStatus(Loc.Get("Exporting"), InfoBarSeverity.Informational);
        try
        {
            CoverImage image = await Task.Run(() =>
            {
                CoverImage prepared = cached ?? CoverImage.Load(source, WinImageDecoder.Instance);
                CoverExporter.ExportAtomically(destination, prepared, options);
                return prepared;
            });
            if (_imagePath == source)
            {
                _prepared = image;
                _preparedPath = source;
            }
            ShowStatus(Loc.Format("PdfCreated", destination) + "\n" + Loc.Get("PrintAdvice"), InfoBarSeverity.Success);
        }
        catch (Exception ex)
        {
            ShowStatus(Loc.Format("ExportFailed", ex.Message), InfoBarSeverity.Error);
        }
        finally
        {
            _exporting = false;
            SetBusy(false, ExportProgress);
        }
    }

    private void SetBusy(bool busy, ProgressBar indicator)
    {
        _busy = busy;
        indicator.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        OpenButton.IsEnabled = !busy;
        EmptyOpenButton.IsEnabled = !busy;
        CaseCombo.IsEnabled = !busy;
        FitCombo.IsEnabled = !busy;
        MarksToggle.IsEnabled = !busy;
        ExportButton.IsEnabled = !busy;
    }

    private void ShowUpdateStatus(UpdateStatus status)
    {
        ShowStatus(status.Message, status.Severity switch
        {
            UpdateSeverity.Success => InfoBarSeverity.Success,
            UpdateSeverity.Error => InfoBarSeverity.Error,
            _ => InfoBarSeverity.Informational,
        });
        _statusActionKind = status.Action;
        if (status.ActionLabel is { } label)
        {
            _statusAction.Content = label;
            Status.ActionButton = _statusAction;
        }
        Status.IsClosable = !status.Busy;
        Status.Content = status.Busy ? _statusProgress : null;
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e) => await _updates.CheckAsync(manual: true);

    private async void OnStatusActionClick(object sender, RoutedEventArgs e)
    {
        if (_statusActionKind == UpdateAction.Install)
        {
            await _updates.InstallAsync();
        }
        else if (_statusActionKind == UpdateAction.OpenPage)
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri(_updates.Available?.PageUrl ?? Updater.ReleasesPage));
        }
    }

    private void OnUpdatePreferenceClick(object sender, RoutedEventArgs e)
    {
        _settings.CheckUpdates = AutoCheckItem.IsChecked;
        _settings.AutoInstallUpdates = AutoInstallItem.IsChecked;
        _settings.Save();
        UpdateUpdateChecks();
    }

    private void UpdateUpdateChecks()
    {
        AutoCheckItem.IsChecked = _settings.CheckUpdates;
        AutoInstallItem.IsChecked = _settings.AutoInstallUpdates;
        AutoInstallItem.IsEnabled = _settings.CheckUpdates && Updater.Channel != UpdateChannel.Manual;
    }

    /// <summary>Runs the verified installer silently; it replaces the files and, if asked, starts CoverPrint again.</summary>
    private static void ApplyUpdate(string setup, bool relaunch)
    {
        string arguments = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-" + (relaunch ? "" : " /NOLAUNCH");
        Process.Start(new ProcessStartInfo(setup, arguments) { UseShellExecute = true })?.Dispose();
    }

    private void ShowStatus(string message, InfoBarSeverity severity)
    {
        Status.ActionButton = null;
        Status.Content = null;
        Status.IsClosable = true;
        Status.Message = message;
        Status.Severity = severity;
        Status.IsOpen = true;
    }

    private void ApplyTheme(AppTheme theme)
    {
        Root.RequestedTheme = theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        ThemeSystemItem.IsChecked = theme == AppTheme.System;
        ThemeLightItem.IsChecked = theme == AppTheme.Light;
        ThemeDarkItem.IsChecked = theme == AppTheme.Dark;
        UpdateCaptionButtons();
    }

    /// <summary>Matches the minimize/maximize/close glyphs to the current theme.</summary>
    private void UpdateCaptionButtons()
    {
        bool dark = Root.ActualTheme == ElementTheme.Dark;
        AppWindowTitleBar bar = AppWindow.TitleBar;
        Color fg = dark ? Colors.White : Colors.Black;
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = fg;
        bar.ButtonHoverForegroundColor = fg;
        bar.ButtonPressedForegroundColor = fg;
        bar.ButtonInactiveForegroundColor = dark ? Color.FromArgb(0xFF, 0x9A, 0x9A, 0x9A) : Color.FromArgb(0xFF, 0x8A, 0x8A, 0x8A);
        bar.ButtonHoverBackgroundColor = dark ? Color.FromArgb(0x15, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0F, 0x00, 0x00, 0x00);
        bar.ButtonPressedBackgroundColor = dark ? Color.FromArgb(0x0B, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0A, 0x00, 0x00, 0x00);
    }

    private void OnThemeClick(object sender, RoutedEventArgs e)
    {
        _settings.AppTheme = ReferenceEquals(sender, ThemeLightItem) ? AppTheme.Light
            : ReferenceEquals(sender, ThemeDarkItem) ? AppTheme.Dark
            : AppTheme.System;
        _settings.Save();
        ApplyTheme(_settings.AppTheme);
    }

    private async void OnAboutClick(object sender, RoutedEventArgs e)
    {
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        header.Children.Add(new Image { Source = HeaderIcon.Source, Width = 56, Height = 56 });
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2 };
        names.Children.Add(new TextBlock { Text = "CoverPrint", Style = (Style)Application.Current.Resources["SubtitleTextBlockStyle"] });
        names.Children.Add(new TextBlock { Text = $"{Loc.Get("Version")} {AppInfo.Version}" });
        names.Children.Add(new TextBlock { Text = $"{Loc.Get("Developer")}: {AppInfo.Developer}" });
        header.Children.Add(names);

        var body = new StackPanel { Spacing = 12, MaxWidth = 420 };
        body.Children.Add(header);
        body.Children.Add(new TextBlock { Text = Loc.Get("AboutDescription"), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(new TextBlock
        {
            Text = Loc.Get("AboutLicense"),
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
        });
        body.Children.Add(new HyperlinkButton { Content = AppInfo.Website, NavigateUri = new Uri(AppInfo.Website), Padding = new Thickness(0) });

        var dialog = new ContentDialog
        {
            Title = Loc.Get("About"),
            Content = body,
            CloseButtonText = Loc.Get("Close"),
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme,
        };
        await dialog.ShowAsync();
    }

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint hwnd);
}
