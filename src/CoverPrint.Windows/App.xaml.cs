using CoverPrint.Core;
using Microsoft.UI.Xaml;

namespace CoverPrint.WinUI;

public partial class App : Application
{
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => CrashLog.Write(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => CrashLog.Write(e.ExceptionObject as Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception ex)
        {
            CrashLog.Write(ex);
            throw;
        }
    }
}

/// <summary>Writes unexpected errors to %LOCALAPPDATA%\CoverPrint\crash.log to help with bug reports.</summary>
internal static class CrashLog
{
    public static void Write(Exception? ex)
    {
        try
        {
            string dir = Path.GetDirectoryName(AppSettings.DefaultPath)!;
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"),
                $"[{DateTimeOffset.Now:u}] CoverPrint {AppInfo.Version}{Environment.NewLine}{ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
