namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// A workspace entry for the list directly clickable in the tray context menu.
/// </summary>
/// <param name="Label">Display name of the workspace.</param>
/// <param name="IsRunning">Whether the workspace is currently open (for highlighting in the menu).</param>
/// <param name="Open">Opens or activates the workspace.</param>
public sealed record TrayWorkspaceItem(string Label, bool IsRunning, Action Open);
