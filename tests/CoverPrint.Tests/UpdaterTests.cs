using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CoverPrint.Core;
using Xunit;

namespace CoverPrint.Tests;

public class UpdaterTests
{
    private const string ReleaseJson = """
        {
          "tag_name": "v2.1.0",
          "html_url": "https://github.com/Kennyl4d/CoverPrint/releases/tag/v2.1.0",
          "assets": [
            { "name": "CoverPrint.flatpak", "browser_download_url": "https://example.invalid/CoverPrint.flatpak" },
            { "name": "CoverPrint-2.1.0-Linux-x64.tar.gz", "browser_download_url": "https://example.invalid/linux.tar.gz" },
            { "name": "CoverPrint-2.1.0-Windows-Setup.exe", "browser_download_url": "https://example.invalid/setup.exe" },
            { "name": "SHA256SUMS", "browser_download_url": "https://example.invalid/SHA256SUMS" }
          ]
        }
        """;

    [Theory]
    [InlineData(UpdateChannel.WindowsInstaller, "CoverPrint-2.1.0-Windows-Setup.exe", "https://example.invalid/setup.exe")]
    [InlineData(UpdateChannel.LinuxArchive, "CoverPrint-2.1.0-Linux-x64.tar.gz", "https://example.invalid/linux.tar.gz")]
    public void Release_picks_the_package_for_this_channel(UpdateChannel channel, string name, string url)
    {
        using JsonDocument doc = JsonDocument.Parse(ReleaseJson);
        ReleaseInfo release = Updater.ParseRelease(doc.RootElement, channel);
        Assert.Equal("2.1.0", release.Version);
        Assert.Equal(name, release.PackageName);
        Assert.Equal(url, release.PackageUrl);
        Assert.Equal("https://example.invalid/SHA256SUMS", release.SumsUrl);
        Assert.True(release.CanInstall);
    }

    [Fact]
    public void Manual_channel_only_links_to_the_release_page()
    {
        using JsonDocument doc = JsonDocument.Parse(ReleaseJson);
        ReleaseInfo release = Updater.ParseRelease(doc.RootElement, UpdateChannel.Manual);
        Assert.False(release.CanInstall);
        Assert.EndsWith("/releases/tag/v2.1.0", release.PageUrl);
    }

    [Theory]
    [InlineData("2.0.1", "2.0.0", true)]
    [InlineData("2.1.0", "2.0.9", true)]
    [InlineData("10.0.0", "9.9.9", true)]
    [InlineData("2.0.0", "2.0.0", false)]
    [InlineData("1.2.0", "2.0.0", false)]
    [InlineData("garbage", "2.0.0", false)]
    public void Versions_compare_numerically(string remote, string local, bool newer) =>
        Assert.Equal(newer, Updater.IsNewer(remote, local));

    [Fact]
    public void Automatic_check_runs_at_most_once_a_day()
    {
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
        var s = new AppSettings();
        Assert.True(Updater.IsCheckDue(s, now));
        s.LastUpdateCheck = now.AddHours(-3);
        Assert.False(Updater.IsCheckDue(s, now));
        s.LastUpdateCheck = now.AddDays(-1);
        Assert.True(Updater.IsCheckDue(s, now));
        s.LastUpdateCheck = now.AddDays(2); // clock moved backwards
        Assert.True(Updater.IsCheckDue(s, now));
        s.CheckUpdates = false;
        Assert.False(Updater.IsCheckDue(s, now));
    }

    [Fact]
    public void Checksums_are_read_from_sha256sum_output()
    {
        string h1 = new('a', 64), h2 = new('B', 64);
        string sums = $"{h1}  CoverPrint.flatpak\n{h2} *CoverPrint-2.1.0-Windows-Setup.exe\n";
        Assert.Equal(h1, Updater.ExpectedHash(sums, "CoverPrint.flatpak"));
        Assert.Equal(new string('b', 64), Updater.ExpectedHash(sums, "CoverPrint-2.1.0-Windows-Setup.exe"));
        Assert.Null(Updater.ExpectedHash(sums, "missing.zip"));
    }

    [Fact]
    public async Task Downloaded_file_is_verified()
    {
        string file = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(file, "package");
            string hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("package")));
            Assert.True(await Updater.VerifyAsync(file, hash));
            Assert.True(await Updater.VerifyAsync(file, hash.ToUpperInvariant()));
            Assert.False(await Updater.VerifyAsync(file, new string('0', 64)));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void Linux_archive_replaces_program_files_only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        string root = Directory.CreateTempSubdirectory("cp-update").FullName;
        try
        {
            string install = Directory.CreateDirectory(Path.Combine(root, "install")).FullName;
            File.WriteAllText(Path.Combine(install, "coverprint"), "old");
            File.WriteAllText(Path.Combine(install, "libSkiaSharp.so"), "old-lib");
            File.WriteAllText(Path.Combine(install, "notes.txt"), "mine");

            string source = Directory.CreateDirectory(Path.Combine(root, "src", "CoverPrint")).FullName;
            File.WriteAllText(Path.Combine(source, "coverprint"), "new");
            File.SetUnixFileMode(Path.Combine(source, "coverprint"), (UnixFileMode)Convert.ToInt32("755", 8));
            File.WriteAllText(Path.Combine(source, "libSkiaSharp.so"), "new-lib");
            File.WriteAllText(Path.Combine(source, "install.sh"), "script");
            File.WriteAllText(Path.Combine(source, "notes.txt"), "theirs");

            string archive = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "download")).FullName, "CoverPrint-2.1.0-Linux-x64.tar.gz");
            using (FileStream file = File.Create(archive))
            using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
            {
                TarFile.CreateFromDirectory(Path.Combine(root, "src"), gzip, includeBaseDirectory: false);
            }

            Updater.ApplyLinuxArchive(archive, install);

            Assert.Equal("new", File.ReadAllText(Path.Combine(install, "coverprint")));
            Assert.True(File.GetUnixFileMode(Path.Combine(install, "coverprint")).HasFlag(UnixFileMode.UserExecute));
            Assert.Equal("new-lib", File.ReadAllText(Path.Combine(install, "libSkiaSharp.so")));
            Assert.Equal("mine", File.ReadAllText(Path.Combine(install, "notes.txt")));
            Assert.False(File.Exists(Path.Combine(install, "install.sh")));
            Assert.Empty(Directory.GetFiles(install, ".*"));
            Assert.False(Directory.Exists(Path.Combine(root, "download", "staging")));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Archive_without_coverprint_is_rejected()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }
        string root = Directory.CreateTempSubdirectory("cp-update").FullName;
        try
        {
            string src = Directory.CreateDirectory(Path.Combine(root, "src", "Other")).FullName;
            File.WriteAllText(Path.Combine(src, "x"), "x");
            string archive = Path.Combine(root, "bad.tar.gz");
            using (FileStream file = File.Create(archive))
            using (var gzip = new GZipStream(file, CompressionLevel.Fastest))
            {
                TarFile.CreateFromDirectory(Path.Combine(root, "src"), gzip, includeBaseDirectory: false);
            }
            Assert.Throws<InvalidDataException>(() => Updater.ApplyLinuxArchive(archive, root));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}
