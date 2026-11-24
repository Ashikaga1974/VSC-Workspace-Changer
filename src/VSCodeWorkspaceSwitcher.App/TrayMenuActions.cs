namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Bundles the callbacks of the lean tray context menu. The actual settings (theme, autostart, foreground,
/// hide, opacity, scan folders, reset) have lived in the settings dialog since it was introduced and no
/// longer in the tray.
/// </summary>
/// <param name="OnShow">Shows the window.</param>
/// <param name="OnRefresh">Searches the root directory again.</param>
/// <param name="OnShowSettings">Opens the settings dialog.</param>
/// <param name="OnExit">Exits the application.</param>
/// <param name="GetWorkspaces">
/// Returns the currently visible workspaces for the directly clickable list in the tray menu. Called every
/// time the menu is opened so the list is always up to date.
/// </param>
public sealed record TrayMenuActions(
    Action OnShow,
    Action OnRefresh,
    Action OnShowSettings,
    Action OnExit,
    Func<IReadOnlyList<TrayWorkspaceItem>> GetWorkspaces);
