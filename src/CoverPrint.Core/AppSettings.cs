using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoverPrint.Core;

public enum AppTheme
{
    System,
    Light,
    Dark,
}

/// <summary>Preferences remembered between launches.</summary>
public sealed class AppSettings
{
    public string CaseFormat { get; set; } = CasePreset.Default.Id;
    public string ImageFitting { get; set; } = FitMode.Exact.ToId();
    public bool CropMarks { get; set; } = true;
    public string Theme { get; set; } = "system";
    public bool CheckUpdates { get; set; } = true;
    public bool AutoInstallUpdates { get; set; } = true;
    public DateTimeOffset? LastUpdateCheck { get; set; }

    [JsonIgnore]
    public CasePreset Preset
    {
        get => CasePreset.FromId(CaseFormat);
        set => CaseFormat = value.Id;
    }

    [JsonIgnore]
    public FitMode Fit
    {
        get => FitModes.FromId(ImageFitting);
        set => ImageFitting = value.ToId();
    }

    [JsonIgnore]
    public AppTheme AppTheme
    {
        get => Theme switch { "light" => AppTheme.Light, "dark" => AppTheme.Dark, _ => AppTheme.System };
        set => Theme = value switch { AppTheme.Light => "light", AppTheme.Dark => "dark", _ => "system" };
    }

    /// <summary>
    /// %LOCALAPPDATA%\CoverPrint\settings.json on Windows,
    /// $XDG_CONFIG_HOME/coverprint/settings.json (or ~/.config) on Linux.
    /// </summary>
    public static string DefaultPath
    {
        get
        {
            string root = OperatingSystem.IsWindows()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CoverPrint")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "coverprint");
            return Path.Combine(root, "settings.json");
        }
    }

    public static AppSettings Load(string? path = null)
    {
        try
        {
            string file = path ?? DefaultPath;
            if (File.Exists(file))
            {
                return JsonSerializer.Deserialize(File.ReadAllText(file), SettingsJson.Default.AppSettings) ?? new AppSettings();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable or corrupt settings: start from defaults.
        }
        return new AppSettings();
    }

    /// <summary>Saves atomically; failures are ignored because preferences are not critical.</summary>
    public void Save(string? path = null)
    {
        string file = path ?? DefaultPath;
        string temporary = file + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, SettingsJson.Default.AppSettings));
            File.Move(temporary, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.KebabCaseLower)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
