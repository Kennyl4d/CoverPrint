using System.Reflection;

namespace CoverPrint.Core;

/// <summary>Static facts about the application shown in the UI and written into PDFs.</summary>
public static class AppInfo
{
    public const string Name = "CoverPrint";
    public const string Id = "io.github.kennyl4d.CoverPrint";
    public const string Developer = "Kennyl4d";
    public const string Website = "https://github.com/Kennyl4d/CoverPrint";

    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        Version? v = typeof(AppInfo).Assembly.GetName().Version;
        return v is null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
    }
}
