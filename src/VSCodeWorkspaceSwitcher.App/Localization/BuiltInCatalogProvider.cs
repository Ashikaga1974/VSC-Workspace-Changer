using System.IO;
using System.Reflection;
using VSCodeWorkspaceSwitcher.Core.Localization;

namespace VSCodeWorkspaceSwitcher.App.Localization;

/// <summary>
/// Reads the catalogs shipped inside the app as embedded resources (Resources\Lang\*.json). These form the
/// guaranteed fallback base so the UI is never left untranslated.
/// </summary>
public static class BuiltInCatalogProvider
{
    // Logical resource names look like "VSCodeWorkspaceSwitcher.App.Resources.Lang.en.json".
    private const string ResourceMarker = ".Resources.Lang.";

    /// <summary>Loads and parses every embedded language catalog. Malformed built-ins are skipped.</summary>
    public static IReadOnlyList<LanguageCatalog> Load()
    {
        Assembly assembly = typeof(BuiltInCatalogProvider).Assembly;
        var catalogs = new List<LanguageCatalog>();

        foreach (string resourceName in assembly.GetManifestResourceNames())
        {
            if (!resourceName.Contains(ResourceMarker, StringComparison.Ordinal)
                || !resourceName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using Stream? stream = assembly.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                continue;
            }

            using var reader = new StreamReader(stream);
            string json = reader.ReadToEnd();

            if (LocalizationCatalogSerializer.TryParse(json, isBuiltIn: true, sourcePath: null,
                    out LanguageCatalog? catalog, out _) && catalog is not null)
            {
                catalogs.Add(catalog);
            }
        }

        return catalogs;
    }
}
