namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// „Offene Baustellen" filter of the workspace list: shows only workspaces that still need attention. At
/// most one filter is active at a time.
/// </summary>
public enum AttentionFilter
{
    /// <summary>No filter – the normal list.</summary>
    None,

    /// <summary>Only workspaces with uncommitted changes.</summary>
    Uncommitted,

    /// <summary>Only workspaces with commits that are not pushed to the upstream yet.</summary>
    Unpushed,
}
