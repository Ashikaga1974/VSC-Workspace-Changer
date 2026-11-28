using System.Text.Json;
using System.Text.Json.Serialization;

namespace VSCodeWorkspaceSwitcher.Core.Localization;

/// <summary>
/// Parses language catalogs from JSON and produces template files. Parsing never throws on malformed input –
/// callers get a success flag plus an error message so a broken user file degrades gracefully instead of
/// crashing the app.
/// </summary>
public static class LocalizationCatalogSerializer
{
    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        // Keep the human-editable template readable; do not escape non-ASCII (umlauts, accents).
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Attempts to parse a catalog from JSON text. Returns false with an <paramref name="error"/> message when
    /// the JSON is invalid; the strings dictionary is case-sensitive (keys are exact).
    /// </summary>
    public static bool TryParse(
        string json,
        bool isBuiltIn,
        string? sourcePath,
        out LanguageCatalog? catalog,
        out string? error)
    {
        catalog = null;
        error = null;

        try
        {
            CatalogDto? dto = JsonSerializer.Deserialize<CatalogDto>(json, ReadOptions);
            if (dto is null)
            {
                error = "Empty or null catalog.";
                return false;
            }

            var meta = dto.Meta ?? new LanguageMeta();
            var strings = dto.Strings is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(dto.Strings, StringComparer.Ordinal);

            catalog = new LanguageCatalog(meta, strings, isBuiltIn, sourcePath);
            return true;
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Builds a template JSON from a base catalog: every key of the base is present, the values are the base
    /// (English) defaults so a translator sees the original text as context. The meta culture is set to the
    /// requested target.
    /// </summary>
    public static string CreateTemplateJson(LanguageCatalog baseCatalog, string targetCulture, string appVersion)
    {
        var dto = new CatalogDto
        {
            Meta = new LanguageMeta
            {
                Culture = targetCulture,
                Name = targetCulture,
                Author = string.Empty,
                AppVersion = appVersion,
            },
            // Keep the base order so related keys stay grouped in the file.
            Strings = baseCatalog.Strings.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal),
        };

        return JsonSerializer.Serialize(dto, WriteOptions);
    }

    // Serialization shape of a catalog file. Mapped to the immutable LanguageCatalog after parsing.
    private sealed class CatalogDto
    {
        public LanguageMeta? Meta { get; set; }
        public Dictionary<string, string>? Strings { get; set; }
    }
}
