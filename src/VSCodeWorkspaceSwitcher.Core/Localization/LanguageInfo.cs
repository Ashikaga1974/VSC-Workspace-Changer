namespace VSCodeWorkspaceSwitcher.Core.Localization;

/// <summary>
/// Display information about one available language, for the settings picker. Completeness is measured
/// against the fallback catalog ("en") so a partial user translation is visible as such.
/// </summary>
public sealed class LanguageInfo
{
    public LanguageInfo(
        string culture,
        string displayName,
        bool isBuiltIn,
        bool hasUserOverride,
        int totalKeys,
        int translatedKeys)
    {
        Culture = culture;
        DisplayName = displayName;
        IsBuiltIn = isBuiltIn;
        HasUserOverride = hasUserOverride;
        TotalKeys = totalKeys;
        TranslatedKeys = translatedKeys;
    }

    /// <summary>BCP-47 culture code (lower-cased), e.g. "de".</summary>
    public string Culture { get; }

    /// <summary>Name shown in the picker, e.g. "Deutsch".</summary>
    public string DisplayName { get; }

    /// <summary>Whether a built-in catalog backs this culture.</summary>
    public bool IsBuiltIn { get; }

    /// <summary>Whether an external user file contributes to this culture.</summary>
    public bool HasUserOverride { get; }

    /// <summary>Number of keys in the fallback catalog (the full key set).</summary>
    public int TotalKeys { get; }

    /// <summary>Number of fallback keys that have a non-empty value in this language.</summary>
    public int TranslatedKeys { get; }

    /// <summary>Share of translated keys in the range 0..1 (1 when there is no base key set).</summary>
    public double Completeness => TotalKeys == 0 ? 1.0 : (double)TranslatedKeys / TotalKeys;
}
