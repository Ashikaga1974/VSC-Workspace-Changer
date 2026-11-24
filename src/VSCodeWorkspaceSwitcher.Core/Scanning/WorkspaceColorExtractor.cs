using System.Text.Json;

namespace VSCodeWorkspaceSwitcher.Core.Scanning;

/// <summary>
/// Reads the workspace color from a .code-workspace file. Prefers "peacock.color" set by the Peacock
/// extension; otherwise falls back to the most visible colorCustomizations.
/// </summary>
public static class WorkspaceColorExtractor
{
    // .code-workspace is JSONC: allow comments and trailing commas, otherwise parsing fails.
    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    // Order = priority: the most prominently visible surfaces first.
    private static readonly string[] ColorCustomizationKeys =
    [
        "statusBar.background",
        "titleBar.activeBackground",
        "activityBar.background",
    ];

    /// <summary>
    /// Determines the workspace color as #RRGGBB, or null when none is readable.
    /// </summary>
    public static string? Extract(string workspaceFilePath)
    {
        try
        {
            using FileStream stream = File.OpenRead(workspaceFilePath);
            using JsonDocument doc = JsonDocument.Parse(stream, DocOptions);

            if (!doc.RootElement.TryGetProperty("settings", out JsonElement settings)
                || settings.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            // Peacock is the primary source – covers the normal case.
            if (settings.TryGetProperty("peacock.color", out JsonElement peacock)
                && peacock.ValueKind == JsonValueKind.String)
            {
                return Normalize(peacock.GetString());
            }

            if (settings.TryGetProperty("workbench.colorCustomizations", out JsonElement custom)
                && custom.ValueKind == JsonValueKind.Object)
            {
                foreach (string key in ColorCustomizationKeys)
                {
                    if (custom.TryGetProperty(key, out JsonElement value)
                        && value.ValueKind == JsonValueKind.String)
                    {
                        return Normalize(value.GetString());
                    }
                }
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Normalizes a color value to #RRGGBB or #RGB. A possibly present alpha channel (#RRGGBBAA) is cut off,
    /// since the tiles are drawn without transparency.
    /// </summary>
    private static string? Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        string hex = raw.Trim();
        if (!hex.StartsWith('#'))
        {
            return null;
        }

        // #RRGGBBAA -> #RRGGBB
        if (hex.Length == 9)
        {
            hex = hex[..7];
        }

        return hex.Length is 4 or 7 ? hex : null;
    }
}
