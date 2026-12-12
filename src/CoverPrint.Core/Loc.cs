using System.Globalization;
using System.Text.Json;

namespace CoverPrint.Core;

/// <summary>
/// Minimal localization: one embedded JSON file per language, English fallback for any missing key.
/// </summary>
public static class Loc
{
    public static IReadOnlyList<string> Supported { get; } =
        ["en", "it", "cs", "de", "es", "fr", "ja", "ko", "pl", "pt-BR", "ru", "tr", "zh-CN", "zh-TW"];

    private static Dictionary<string, string> _english = [];
    private static Dictionary<string, string> _current = [];

    public static string Language { get; private set; } = "en";

    static Loc() => Initialize();

    /// <summary>Loads <paramref name="language"/>, or the detected system language when null.</summary>
    public static void Initialize(string? language = null)
    {
        _english = LoadTable("en");
        Language = language is null ? DetectLanguage() : Normalize(language);
        _current = Language == "en" ? _english : LoadTable(Language);
    }

    public static string Get(string key) =>
        _current.TryGetValue(key, out string? value) || _english.TryGetValue(key, out value) ? value : key;

    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>Finds the user's UI language and maps it to a supported one.</summary>
    public static string DetectLanguage()
    {
        string? forced = Environment.GetEnvironmentVariable("COVERPRINT_LANG");
        if (!string.IsNullOrWhiteSpace(forced))
        {
            return Normalize(forced);
        }

        if (!OperatingSystem.IsWindows())
        {
            // POSIX precedence: LANGUAGE (a priority list) > LC_ALL > LC_MESSAGES > LANG.
            string? list = Environment.GetEnvironmentVariable("LANGUAGE");
            if (!string.IsNullOrWhiteSpace(list))
            {
                foreach (string entry in list.Split(':', StringSplitOptions.RemoveEmptyEntries))
                {
                    string candidate = Normalize(entry);
                    if (candidate != "en" || IsEnglish(entry))
                    {
                        return candidate;
                    }
                }
            }
            foreach (string name in new[] { "LC_ALL", "LC_MESSAGES", "LANG" })
            {
                string? value = Environment.GetEnvironmentVariable(name);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return Normalize(value);
                }
            }
            return "en";
        }

        // On Windows this reflects the user's display language.
        return Normalize(CultureInfo.CurrentUICulture.Name);
    }

    private static bool IsEnglish(string tag) => tag.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    /// <summary>Maps locale names such as "it_IT.UTF-8", "zh-Hant-HK" or "pt_PT" to a supported language.</summary>
    public static string Normalize(string raw)
    {
        string tag = raw.Trim();
        int cut = tag.IndexOfAny(['.', '@']);
        if (cut >= 0)
        {
            tag = tag[..cut];
        }
        tag = tag.Replace('_', '-').ToLowerInvariant();
        if (tag.Length == 0 || tag is "c" or "posix")
        {
            return "en";
        }

        string primary = tag.Split('-')[0];
        if (primary == "zh")
        {
            string[] parts = tag.Split('-');
            bool traditional = parts.Any(p => p is "tw" or "hk" or "mo" or "hant");
            return traditional ? "zh-TW" : "zh-CN";
        }
        if (primary == "pt")
        {
            return "pt-BR";
        }
        return Supported.Contains(primary) ? primary : "en";
    }

    private static Dictionary<string, string> LoadTable(string language)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        using Stream? stream = typeof(Loc).Assembly.GetManifestResourceStream($"CoverPrint.Strings.{language}.json");
        if (stream is null)
        {
            return table;
        }
        using JsonDocument doc = JsonDocument.Parse(stream);
        foreach (JsonProperty property in doc.RootElement.EnumerateObject())
        {
            string? value = property.Value.GetString();
            if (!string.IsNullOrEmpty(value))
            {
                table[property.Name] = value;
            }
        }
        return table;
    }

    internal static IReadOnlyDictionary<string, string> TableFor(string language) => LoadTable(language);
}
