namespace VSCodeWorkspaceSwitcher.Core.Detection;

/// <summary>
/// Extracts the workspace/folder name (rootName) from a VSCode window title.
/// VSCode's default title scheme: "${activeEditor} - ${rootName} - Visual Studio Code",
/// where rootName ends with " (Workspace)" when a workspace is open. When no editor is open,
/// the leading part is omitted: "${rootName} - Visual Studio Code".
/// </summary>
public static class WindowTitleParser
{
    private const string AppSuffix = "Visual Studio Code";
    private const string WorkspaceMarker = " (Workspace)";
    private const string Separator = " - ";

    /// <summary>Display name for an empty VSCode window without an open folder/workspace.</summary>
    public const string EmptyWindowName = "Leeres Fenster";

    /// <summary>
    /// Returns the rootName, or null when the title does not match VSCode or no name can be derived.
    /// </summary>
    public static string? ExtractRootName(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        // "●" marks unsaved changes, "[Administrator]" the elevated mode – both disturb the matching.
        string text = title
            .Replace("[Administrator]", string.Empty)
            .Replace("●", string.Empty)
            .Trim();

        int appIndex = text.LastIndexOf(AppSuffix, StringComparison.Ordinal);
        if (appIndex < 0)
        {
            return null;
        }

        // Everything before the app name; the last " - " section before it is the rootName.
        string beforeApp = text[..appIndex].TrimEnd().TrimEnd('-').TrimEnd();
        if (beforeApp.Length == 0)
        {
            // Only the app name -> empty window without folder/workspace. Report it as a generic window so it
            // shows up under „other windows" (e.g. via „New empty window").
            return EmptyWindowName;
        }

        int lastSep = beforeApp.LastIndexOf(Separator, StringComparison.Ordinal);
        string rootName = lastSep >= 0 ? beforeApp[(lastSep + Separator.Length)..] : beforeApp;

        rootName = rootName.Trim();
        if (rootName.EndsWith(WorkspaceMarker, StringComparison.Ordinal))
        {
            rootName = rootName[..^WorkspaceMarker.Length].Trim();
        }

        return rootName.Length > 0 ? rootName : null;
    }
}
