using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace CoverPrint.Core;

/// <summary>How this copy of CoverPrint can be updated.</summary>
public enum UpdateChannel
{
    /// <summary>Installed with the Windows setup: download the new setup and run it silently.</summary>
    WindowsInstaller,
    /// <summary>Linux archive in a writable folder: replace the files in place.</summary>
    LinuxArchive,
    /// <summary>Portable ZIP, Flatpak or read-only install: point the user to the download page.</summary>
    Manual,
}

public sealed record ReleaseInfo(string Version, string PageUrl, string? PackageName, string? PackageUrl, string? SumsUrl)
{
    public bool CanInstall => PackageName is not null && PackageUrl is not null && SumsUrl is not null;
}

/// <summary>
/// Checks GitHub for the latest release, downloads the package for this platform and verifies it
/// against the SHA256SUMS file published with the release.
/// </summary>
public static class Updater
{
    public const string Repository = "Kennyl4d/CoverPrint";
    public const string ReleasesPage = "https://github.com/" + Repository + "/releases/latest";
    private const string LatestApi = "https://api.github.com/repos/" + Repository + "/releases/latest";
    public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    private static readonly Lazy<HttpClient> Http = new(() =>
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CoverPrint", AppInfo.Version));
        return client;
    });

    public static UpdateChannel Channel { get; } = DetectChannel(AppContext.BaseDirectory);

    internal static UpdateChannel DetectChannel(string baseDirectory)
    {
        if (OperatingSystem.IsWindows())
        {
            // Inno Setup leaves its uninstaller next to the program; the portable ZIP has none.
            return File.Exists(Path.Combine(baseDirectory, "unins000.exe")) ? UpdateChannel.WindowsInstaller : UpdateChannel.Manual;
        }
        if (OperatingSystem.IsLinux() && !File.Exists("/.flatpak-info") && IsWritable(baseDirectory))
        {
            return UpdateChannel.LinuxArchive;
        }
        return UpdateChannel.Manual;
    }

    private static bool IsWritable(string directory)
    {
        try
        {
            string probe = Path.Combine(directory, $".write-test-{Environment.ProcessId}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>File name of the release asset this copy installs, or null for manual updates.</summary>
    public static string? PackageNameFor(string version, UpdateChannel channel) => channel switch
    {
        UpdateChannel.WindowsInstaller => $"CoverPrint-{version}-Windows-Setup.exe",
        UpdateChannel.LinuxArchive => $"CoverPrint-{version}-Linux-x64.tar.gz",
        _ => null,
    };

    public static bool IsNewer(string remote, string? local = null) =>
        Version.TryParse(remote, out Version? r) && Version.TryParse(local ?? AppInfo.Version, out Version? l) && r > l;

    /// <summary>True when automatic checks are on and the last check is at least a day old.</summary>
    public static bool IsCheckDue(AppSettings settings, DateTimeOffset now) =>
        settings.CheckUpdates && (settings.LastUpdateCheck is not { } last || now - last >= CheckInterval || last > now);

    public static async Task<ReleaseInfo> GetLatestAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestApi);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using HttpResponseMessage response = await Http.Value.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using JsonDocument doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        return ParseRelease(doc.RootElement, Channel);
    }

    internal static ReleaseInfo ParseRelease(JsonElement root, UpdateChannel channel)
    {
        string version = (root.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V');
        string page = root.TryGetProperty("html_url", out JsonElement html) ? html.GetString() ?? ReleasesPage : ReleasesPage;
        string? wanted = PackageNameFor(version, channel);
        string? packageUrl = null, sumsUrl = null;
        foreach (JsonElement asset in root.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            string url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (wanted is not null && name.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            {
                packageUrl = url;
            }
            else if (name.Equals("SHA256SUMS", StringComparison.OrdinalIgnoreCase))
            {
                sumsUrl = url;
            }
        }
        return new ReleaseInfo(version, page, packageUrl is null ? null : wanted, packageUrl, sumsUrl);
    }

    /// <summary>Downloads the package into a temporary folder and verifies its checksum. Returns its path.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo release, IProgress<int>? progress, CancellationToken ct = default)
    {
        if (!release.CanInstall)
        {
            throw new InvalidOperationException("This release has no package for this system.");
        }
        string sums = await Http.Value.GetStringAsync(release.SumsUrl, ct).ConfigureAwait(false);
        string expected = ExpectedHash(sums, release.PackageName!) ?? throw new InvalidDataException("The package checksum is not published.");

        string directory = Path.Combine(Path.GetTempPath(), "CoverPrint-update");
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, release.PackageName!);

        using (HttpResponseMessage response = await Http.Value.GetAsync(release.PackageUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            long? total = response.Content.Headers.ContentLength;
            await using Stream input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            byte[] buffer = new byte[1 << 16];
            long done = 0;
            int read, lastPercent = -1;
            while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                int percent = total > 0 ? (int)(done * 100 / total.Value) : 0;
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress?.Report(percent);
                }
            }
        }

        if (!await VerifyAsync(target, expected, ct).ConfigureAwait(false))
        {
            File.Delete(target);
            throw new InvalidDataException("The downloaded package is damaged (checksum mismatch).");
        }
        return target;
    }

    /// <summary>Finds the hash for <paramref name="fileName"/> in "sha256sum" output.</summary>
    internal static string? ExpectedHash(string sums, string fileName)
    {
        foreach (string line in sums.Split('\n'))
        {
            string[] parts = line.Trim().Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0].Length == 64 && parts[1].TrimStart('*').Equals(fileName, StringComparison.OrdinalIgnoreCase))
            {
                return parts[0].ToLowerInvariant();
            }
        }
        return null;
    }

    internal static async Task<bool> VerifyAsync(string path, string expectedHash, CancellationToken ct = default)
    {
        await using FileStream file = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(file, ct).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash) == expectedHash.ToLowerInvariant();
    }

    /// <summary>
    /// Replaces the program files in <paramref name="installDirectory"/> with those from a Linux release archive.
    /// Each file is swapped with an atomic rename, so the running program is unaffected until it restarts.
    /// </summary>
    public static void ApplyLinuxArchive(string archivePath, string installDirectory)
    {
        string staging = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(archivePath))!, "staging");
        if (Directory.Exists(staging))
        {
            Directory.Delete(staging, recursive: true);
        }
        Directory.CreateDirectory(staging);
        try
        {
            using (FileStream file = File.OpenRead(archivePath))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            {
                TarFile.ExtractToDirectory(gzip, staging, overwriteFiles: true);
            }
            string root = Path.Combine(staging, "CoverPrint");
            if (!File.Exists(Path.Combine(root, "coverprint")))
            {
                throw new InvalidDataException("The archive does not contain CoverPrint.");
            }

            foreach (string source in Directory.EnumerateFiles(root))
            {
                string name = Path.GetFileName(source);
                // Program and native libraries only: the user's own copies of the metadata stay as they are.
                if (name != "coverprint" && !name.EndsWith(".so", StringComparison.Ordinal))
                {
                    continue;
                }
                string temporary = Path.Combine(installDirectory, $".{name}.new");
                File.Copy(source, temporary, overwrite: true);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(temporary, File.GetUnixFileMode(source));
                }
                File.Move(temporary, Path.Combine(installDirectory, name), overwrite: true);
            }
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }
}
