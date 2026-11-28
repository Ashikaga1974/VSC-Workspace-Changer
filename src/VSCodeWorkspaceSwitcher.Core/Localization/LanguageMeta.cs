namespace VSCodeWorkspaceSwitcher.Core.Localization;

/// <summary>
/// Metadata block of a language catalog (the "meta" object in the JSON file).
/// </summary>
public sealed class LanguageMeta
{
    /// <summary>BCP-47 culture code, e.g. "de", "en", "fr".</summary>
    public string Culture { get; set; } = string.Empty;

    /// <summary>Human-readable language name shown in the picker, e.g. "Deutsch", "Français".</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Optional author/credit of a user-supplied translation.</summary>
    public string Author { get; set; } = string.Empty;

    /// <summary>App version the catalog was written against (for completeness/aging hints).</summary>
    public string AppVersion { get; set; } = string.Empty;
}
