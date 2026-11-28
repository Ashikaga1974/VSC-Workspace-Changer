using System.Globalization;

namespace VSCodeWorkspaceSwitcher.Core.Localization;

/// <summary>
/// The merged result of loading all built-in and external catalogs: the effective catalog per culture, the
/// picker list, the fallback culture and any load warnings. Also implements the translation fallback chain so
/// the resolution logic stays testable without WPF.
/// </summary>
public sealed class LocalizationData
{
    private readonly IReadOnlyDictionary<string, LanguageCatalog> _catalogs;

    public LocalizationData(
        IReadOnlyDictionary<string, LanguageCatalog> catalogs,
        IReadOnlyList<LanguageInfo> languages,
        string fallbackCulture,
        IReadOnlyList<string> warnings)
    {
        _catalogs = catalogs;
        Languages = languages;
        FallbackCulture = fallbackCulture;
        Warnings = warnings;
    }

    /// <summary>Available languages for the picker, sorted by display name.</summary>
    public IReadOnlyList<LanguageInfo> Languages { get; }

    /// <summary>Culture used as the last-resort fallback (the invariant base, "en").</summary>
    public string FallbackCulture { get; }

    /// <summary>Non-fatal problems encountered while loading external files.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>Returns the merged catalog for a culture, or null when the culture is unknown.</summary>
    public LanguageCatalog? Find(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return null;
        }

        return _catalogs.TryGetValue(Normalize(culture), out LanguageCatalog? catalog) ? catalog : null;
    }

    /// <summary>True when a catalog exists for the culture.</summary>
    public bool HasCulture(string? culture) => Find(culture) is not null;

    /// <summary>
    /// Resolves a key for the given culture following the fallback chain: active culture -> fallback culture
    /// -> the key itself. A present-but-empty value counts as missing so it falls through to the fallback.
    /// </summary>
    public string Resolve(string? culture, string key)
    {
        if (TryValue(Find(culture), key, out string value))
        {
            return value;
        }

        if (!string.Equals(culture, FallbackCulture, StringComparison.OrdinalIgnoreCase)
            && TryValue(Find(FallbackCulture), key, out value))
        {
            return value;
        }

        return key;
    }

    private static bool TryValue(LanguageCatalog? catalog, string key, out string value)
    {
        if (catalog is not null
            && catalog.Strings.TryGetValue(key, out string? raw)
            && !string.IsNullOrEmpty(raw))
        {
            value = raw;
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>Normalizes a culture code for case-insensitive lookup (trim + lower-case).</summary>
    public static string Normalize(string culture) => culture.Trim().ToLowerInvariant();
}
