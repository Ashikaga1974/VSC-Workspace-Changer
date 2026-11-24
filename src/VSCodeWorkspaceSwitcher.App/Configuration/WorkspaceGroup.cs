namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// User-defined group that workspaces are sorted into. The assignment goes through the <see cref="Id"/>
/// (stable across renaming), the display through <see cref="Name"/>.
/// </summary>
public sealed class WorkspaceGroup
{
    /// <summary>Stable id of the group (assignment in <see cref="WorkspaceOverride.GroupId"/>).</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Display name of the group (section heading).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Order of the groups relative to each other (smaller = higher up).</summary>
    public int SortOrder { get; set; }

    /// <summary>Whether the group section is shown collapsed (default: expanded).</summary>
    public bool Collapsed { get; set; }
}
