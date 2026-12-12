using CoverPrint.Core;
using Xunit;

namespace CoverPrint.Tests;

public class SettingsTests
{
    [Fact]
    public void Defaults_match_first_launch_behaviour()
    {
        var s = new AppSettings();
        Assert.Equal("dvd-standard", s.Preset.Id);
        Assert.Equal(FitMode.Exact, s.Fit);
        Assert.True(s.CropMarks);
        Assert.Equal(AppTheme.System, s.AppTheme);
        Assert.True(s.CheckUpdates);
        Assert.True(s.AutoInstallUpdates);
        Assert.Null(s.LastUpdateCheck);
    }

    [Fact]
    public void Settings_round_trip_and_survive_corruption()
    {
        string dir = Directory.CreateTempSubdirectory("cp-settings").FullName;
        try
        {
            string file = Path.Combine(dir, "nested", "settings.json");
            var s = new AppSettings { Preset = CasePreset.FromId("bluray-5"), Fit = FitMode.Cover, CropMarks = false, AppTheme = AppTheme.Dark,
                CheckUpdates = false, AutoInstallUpdates = false, LastUpdateCheck = new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.FromHours(1)) };
            s.Save(file);
            AppSettings loaded = AppSettings.Load(file);
            Assert.Equal("bluray-5", loaded.Preset.Id);
            Assert.Equal(FitMode.Cover, loaded.Fit);
            Assert.False(loaded.CropMarks);
            Assert.Equal(AppTheme.Dark, loaded.AppTheme);
            Assert.False(loaded.CheckUpdates);
            Assert.False(loaded.AutoInstallUpdates);
            Assert.Equal(s.LastUpdateCheck, loaded.LastUpdateCheck);
            Assert.False(File.Exists(file + ".tmp"));

            File.WriteAllText(file, "{ not json");
            Assert.Equal("dvd-standard", AppSettings.Load(file).Preset.Id);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
