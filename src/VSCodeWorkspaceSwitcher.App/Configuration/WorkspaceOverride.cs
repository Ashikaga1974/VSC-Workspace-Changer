namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// User-specific customizations for a workspace, stored per workspace file path.
/// </summary>
public sealed class WorkspaceOverride
{
    /// <summary>Custom display name, or null when the file name is used.</summary>
    public string? CustomName { get; set; }

    /// <summary>
    /// Sort position in the list. Workspaces without a value (newly discovered) appear at the end.
    /// </summary>
    public int SortOrder { get; set; } = int.MaxValue;

    /// <summary>Whether the workspace is hidden in the normal view.</summary>
    public bool Hidden { get; set; }

    /// <summary>Whether the workspace is pinned as a favorite and appears at the top of the list.</summary>
    public bool Pinned { get; set; }

    /// <summary>
    /// Tile color set manually by the user as #RRGGBB, or null when the color from the workspace file (or
    /// the default) is used.
    /// </summary>
    public string? ColorOverride { get; set; }

    /// <summary>
    /// Id of the group (<see cref="WorkspaceGroup.Id"/>) this workspace is assigned to, or null when it
    /// belongs to no group (the „Ohne Gruppe" section).
    /// </summary>
    public string? GroupId { get; set; }

    /// <summary>
    /// Whether the workspace's repository is fetched once after the app starts (non-interactive, after the start
    /// delay). Several workspaces of the same repository lead to a single fetch.
    /// </summary>
    public bool FetchOnStart { get; set; }
}
