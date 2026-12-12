namespace CoverPrint.Core;

/// <summary>A disc case cover size, in millimetres.</summary>
public sealed record CasePreset(string Id, string NameKey, double WidthMm, double HeightMm)
{
    public static IReadOnlyList<CasePreset> All { get; } =
    [
        new("dvd-standard", "PresetDvdStandard", 273, 183),
        new("dvd-slim", "PresetDvdSlim", 266, 183),
        new("bluray-12", "PresetBluray12", 264, 148),
        new("bluray-14", "PresetBluray14", 266, 148),
        new("bluray-5", "PresetBluray5", 257, 148),
    ];

    public static CasePreset Default => All[0];

    public static CasePreset FromId(string? id)
    {
        foreach (CasePreset preset in All)
        {
            if (preset.Id == id)
            {
                return preset;
            }
        }
        return Default;
    }

    /// <summary>Localized label, for example "DVD standard · 273 × 183 mm".</summary>
    public string DisplayName => $"{Loc.Get(NameKey)} · {WidthMm:0} × {HeightMm:0} mm";
}

/// <summary>How the artwork is placed inside the cover area.</summary>
public enum FitMode
{
    /// <summary>Stretch to the exact cover size.</summary>
    Exact,
    /// <summary>Scale uniformly so the whole image is visible (may leave margins).</summary>
    Contain,
    /// <summary>Scale uniformly to fill the cover (edges may be cut off).</summary>
    Cover,
}

public static class FitModes
{
    public static IReadOnlyList<FitMode> All { get; } = [FitMode.Exact, FitMode.Contain, FitMode.Cover];

    public static string ToId(this FitMode mode) => mode switch
    {
        FitMode.Contain => "contain",
        FitMode.Cover => "cover",
        _ => "exact",
    };

    public static FitMode FromId(string? id) => id switch
    {
        "contain" => FitMode.Contain,
        "cover" => FitMode.Cover,
        _ => FitMode.Exact,
    };

    public static string DisplayName(this FitMode mode) => Loc.Get(mode switch
    {
        FitMode.Contain => "FitContain",
        FitMode.Cover => "FitCover",
        _ => "FitExact",
    });
}
