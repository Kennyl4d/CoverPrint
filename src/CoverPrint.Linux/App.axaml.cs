using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using CoverPrint.Core;

namespace CoverPrint.Linux;

public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            AppSettings settings = AppSettings.Load();
            ApplyTheme(settings.AppTheme);
            var window = new MainWindow(settings);
            desktop.MainWindow = window;
            // "Open with CoverPrint" from a file manager passes the image path.
            if (desktop.Args is [string first, ..] && File.Exists(first))
            {
                window.Opened += async (_, _) => await window.LoadImageAsync(Path.GetFullPath(first));
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    public static void ApplyTheme(AppTheme theme)
    {
        if (Current is { } app)
        {
            app.RequestedThemeVariant = theme switch
            {
                AppTheme.Light => ThemeVariant.Light,
                AppTheme.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }
}
