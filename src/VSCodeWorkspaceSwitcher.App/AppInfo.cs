using System.Reflection;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Central, static application metadata for the header and the about dialog. The version comes from the
/// assembly (maintained via &lt;Version&gt; in the .csproj); the remaining values are bundled here so there
/// is a single source.
/// </summary>
public static class AppInfo
{
    /// <summary>Manufacturer name.</summary>
    public const string Manufacturer = "Buells-United";

    /// <summary>Project website (shown as a link in the about dialog).</summary>
    public const string Website = "https://buells-united.com";

    /// <summary>Copyright year; deliberately fixed so it matches the LICENSE.</summary>
    public const string CopyrightYear = "2026";

    /// <summary>License name.</summary>
    public const string License = "MIT License";

    /// <summary>Display version in the format „v1.0.0" from the assembly, or empty when not available.</summary>
    public static string Version
    {
        get
        {
            Version? version = typeof(AppInfo).Assembly.GetName().Version;
            return version is null ? string.Empty : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    /// <summary>Copyright line including the license, e.g. „© 2026 Buells-United — MIT License".</summary>
    public static string Copyright => $"© {CopyrightYear} {Manufacturer} — {License}";
}
