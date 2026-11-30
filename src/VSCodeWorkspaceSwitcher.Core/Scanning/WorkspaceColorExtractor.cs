using System.Text.Json;

namespace VSCodeWorkspaceSwitcher.Core.Scanning;

/// <summary>
/// Reads the workspace color from a .code-workspace file. Prefers "peacock.color" set by the Peacock
/// extension; otherwise falls back to the most visible colorCustomizations. When the .code-workspace file
/// itself carries no color, the referenced folders' .vscode/settings.json are consulted – that is where
/// Peacock stores the color for a plain folder workspace.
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

            // Primary: the "settings" block inside the .code-workspace file.
            if (doc.RootElement.TryGetProperty("settings", out JsonElement settings)
                && settings.ValueKind == JsonValueKind.Object
                && ColorFromSettings(settings) is { } workspaceColor)
            {
                return workspaceColor;
            }

            // Fallback: Peacock stores the color of a folder workspace in the folder's
            // .vscode/settings.json, not in the .code-workspace file.
            return ColorFromReferencedFolders(doc.RootElement, workspaceFilePath);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the color from a VSCode settings object (peacock.color first, then the most visible
    /// colorCustomizations), or null when none is present.
    /// </summary>
    private static string? ColorFromSettings(JsonElement settings)
    {
        // Peacock is the primary source – covers the normal case.
        if (settings.TryGetProperty("peacock.color", out JsonElement peacock)
            && peacock.ValueKind == JsonValueKind.String
            && Normalize(peacock.GetString()) is { } peacockColor)
        {
            return peacockColor;
        }

        if (settings.TryGetProperty("workbench.colorCustomizations", out JsonElement custom)
            && custom.ValueKind == JsonValueKind.Object)
        {
            foreach (string key in ColorCustomizationKeys)
            {
                if (custom.TryGetProperty(key, out JsonElement value)
                    && value.ValueKind == JsonValueKind.String
                    && Normalize(value.GetString()) is { } customColor)
                {
                    return customColor;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Iterates the folders referenced by the .code-workspace file and returns the first color found in a
    /// folder's .vscode/settings.json. Folder paths are resolved relative to the .code-workspace file.
    /// </summary>
    private static string? ColorFromReferencedFolders(JsonElement root, string workspaceFilePath)
    {
        if (!root.TryGetProperty("folders", out JsonElement folders)
            || folders.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? baseDir = Path.GetDirectoryName(workspaceFilePath);
        if (baseDir is null)
        {
            return null;
        }

        foreach (JsonElement folder in folders.EnumerateArray())
        {
            if (folder.ValueKind != JsonValueKind.Object
                || !folder.TryGetProperty("path", out JsonElement pathElement)
                || pathElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            string? relativePath = pathElement.GetString();
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                continue;
            }

            string settingsPath = Path.Combine(baseDir, relativePath, ".vscode", "settings.json");
            if (ColorFromSettingsFile(settingsPath) is { } color)
            {
                return color;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads a .vscode/settings.json (JSONC) and extracts the color. Peacock writes its keys at the top level
    /// of that file (not under a "settings" node). Returns null when the file is missing or unreadable.
    /// </summary>
    private static string? ColorFromSettingsFile(string settingsPath)
    {
        if (!File.Exists(settingsPath))
        {
            return null;
        }

        try
        {
            using FileStream stream = File.OpenRead(settingsPath);
            using JsonDocument doc = JsonDocument.Parse(stream, DocOptions);

            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? ColorFromSettings(doc.RootElement)
                : null;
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
