namespace CoverPrint.Core;

public enum UpdateAction
{
    None,
    /// <summary>Download, install and restart.</summary>
    Install,
    /// <summary>Open the release page (portable and Flatpak copies).</summary>
    OpenPage,
}

public enum UpdateSeverity
{
    Info,
    Success,
    Error,
}

/// <summary>What the window should show about updates.</summary>
public sealed record UpdateStatus(string Message, UpdateSeverity Severity, bool Busy, UpdateAction Action)
{
    public string? ActionLabel => Action switch
    {
        UpdateAction.Install => Loc.Get("UpdInstall"),
        UpdateAction.OpenPage => Loc.Get("UpdDownload"),
        _ => null,
    };
}

/// <summary>
/// Update workflow shared by both editions: daily automatic checks, silent automatic installation
/// and manual "check / update now". Call it from the UI thread; events are raised on that thread.
/// </summary>
/// <param name="apply">Installs a verified package; <c>relaunch</c> asks for the new version to start afterwards.</param>
/// <param name="exit">Closes the application right after an install that relaunches it.</param>
/// <param name="canInstallNow">False while the user is working, so automatic installs wait for the window to close.</param>
public sealed class UpdateController(AppSettings settings, Action<string, bool> apply, Action exit, Func<bool> canInstallNow)
{
    private string? _pendingPackage;

    public event Action<UpdateStatus>? StatusChanged;

    public bool Busy { get; private set; }
    public ReleaseInfo? Available { get; private set; }

    /// <summary>Runs the automatic check when it is due (at most once a day).</summary>
    public Task CheckIfDueAsync() =>
        Updater.IsCheckDue(settings, DateTimeOffset.Now) ? CheckAsync(manual: false) : Task.CompletedTask;

    public async Task CheckAsync(bool manual)
    {
        if (Busy)
        {
            return;
        }
        Busy = true;
        if (manual)
        {
            Raise(Loc.Get("UpdChecking"), UpdateSeverity.Info, busy: true, UpdateAction.None);
        }
        try
        {
            ReleaseInfo release = await Updater.GetLatestAsync();
            settings.LastUpdateCheck = DateTimeOffset.Now;
            settings.Save();

            if (!Updater.IsNewer(release.Version))
            {
                Available = null;
                if (manual)
                {
                    Raise(Loc.Get("UpdUpToDate"), UpdateSeverity.Success, busy: false, UpdateAction.None);
                }
                return;
            }

            Available = release;
            if (!manual && settings.AutoInstallUpdates && release.CanInstall)
            {
                string package = await Updater.DownloadAsync(release, null);
                Busy = false;
                await InstallDownloadedAsync(package, automatic: true);
                return;
            }
            Raise(Loc.Format("UpdAvailable", release.Version), UpdateSeverity.Info, busy: false,
                release.CanInstall ? UpdateAction.Install : UpdateAction.OpenPage);
        }
        catch (Exception e) when (IsExpected(e))
        {
            if (manual)
            {
                Raise(Loc.Get("UpdError"), UpdateSeverity.Error, busy: false, UpdateAction.None);
            }
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>"Update now": download with progress, install and restart.</summary>
    public async Task InstallAsync()
    {
        if (Busy || Available is not { CanInstall: true } release)
        {
            return;
        }
        Busy = true;
        try
        {
            var progress = new Progress<int>(p =>
                Raise(Loc.Format("UpdDownloading", p), UpdateSeverity.Info, busy: true, UpdateAction.None));
            Raise(Loc.Format("UpdDownloading", 0), UpdateSeverity.Info, busy: true, UpdateAction.None);
            string package = _pendingPackage ?? await Updater.DownloadAsync(release, progress);
            Busy = false;
            await InstallDownloadedAsync(package, automatic: false);
        }
        catch (Exception e) when (IsExpected(e))
        {
            Raise(Loc.Get("UpdFailed"), UpdateSeverity.Error, busy: false, UpdateAction.Install);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task InstallDownloadedAsync(string package, bool automatic)
    {
        if (automatic && !canInstallNow())
        {
            _pendingPackage = package;
            Raise(Loc.Format("UpdOnClose", Available!.Version), UpdateSeverity.Info, busy: false, UpdateAction.Install);
            return;
        }
        Busy = true;
        Raise(Loc.Get("UpdInstalling"), UpdateSeverity.Info, busy: true, UpdateAction.None);
        try
        {
            await Task.Run(() => apply(package, true));
            exit();
        }
        catch (Exception e) when (IsExpected(e))
        {
            Busy = false;
            Raise(Loc.Get("UpdFailed"), UpdateSeverity.Error, busy: false, UpdateAction.Install);
        }
    }

    /// <summary>Call when the window closes: installs an update downloaded in the background, without relaunching.</summary>
    public void InstallPendingOnExit()
    {
        if (_pendingPackage is { } package && !Busy)
        {
            _pendingPackage = null;
            try
            {
                apply(package, false);
            }
            catch (Exception e) when (IsExpected(e))
            {
                // Best effort: the next automatic check tries again.
            }
        }
    }

    private void Raise(string message, UpdateSeverity severity, bool busy, UpdateAction action) =>
        StatusChanged?.Invoke(new UpdateStatus(message, severity, busy, action));

    private static bool IsExpected(Exception e) => e is HttpRequestException or IOException or InvalidDataException
        or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException
        or UnauthorizedAccessException or System.ComponentModel.Win32Exception;
}
