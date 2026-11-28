namespace VSCodeWorkspaceSwitcher.Core.Localization;

/// <summary>
/// A parsed language catalog: metadata plus the key/value translation strings. Immutable once built so a
/// loaded catalog cannot be mutated by accident while it is the active UI language.
/// </summary>
public sealed class LanguageCatalog
{
    public LanguageCatalog(
        LanguageMeta meta,
        IReadOnlyDictionary<string, string> strings,
        bool isBuiltIn,
        string? sourcePath)
    {
        Meta = meta;
        Strings = strings;
        IsBuiltIn = isBuiltIn;
        SourcePath = sourcePath;
    }

    /// <summary>Metadata (culture, name, author, app version).</summary>
    public LanguageMeta Meta { get; }

    /// <summary>Translation keys to localized values.</summary>
    public IReadOnlyDictionary<string, string> Strings { get; }

    /// <summary>True for a catalog shipped inside the app (embedded resource).</summary>
    public bool IsBuiltIn { get; }

    /// <summary>File path for an external catalog, or null for a built-in one.</summary>
    public string? SourcePath { get; }
}
