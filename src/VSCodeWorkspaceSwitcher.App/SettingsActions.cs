using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.Theming;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Bundles the callbacks the settings dialog uses to apply changes to the running application. Mutually
/// exclusive states (Topmost/AutoHide) as well as autostart and theme deliberately go through the app
/// callbacks so the existing normalization logic is reused; the remaining (simple) values are written to the
/// settings by the ViewModel itself.
/// </summary>
/// <param name="GetAutostart">Returns whether the Windows autostart is active.</param>
/// <param name="SetAutostart">Enables/disables the Windows autostart.</param>
/// <param name="SetTheme">Sets the theme preference and applies the scheme.</param>
/// <param name="SetTopmost">Sets „always on top" (may dissolve AutoHide).</param>
/// <param name="SetAutoHide">Sets „hide at edge" (may dissolve Topmost).</param>
/// <param name="SetHideSide">Sets the hide/start side (right or left).</param>
/// <param name="SetDisplayMonitor">Sets the monitor the widget is placed on (device name, null = primary).</param>
/// <param name="SetTaskbarMode">Switches between vertical and elongated display mode (swaps the window).</param>
/// <param name="SetRevealOnCtrlClick">Sets reveal by modifier+click (installs/removes the mouse hook).</param>
/// <param name="SetRevealGesture">Stores the keyboard/mouse combination for revealing.</param>
/// <param name="SetCompactMode">Applies the compact tile layout to the running window.</param>
/// <param name="SetClickThroughEnabled">Installs/removes the click-through hold hook on the running window.</param>
/// <param name="SetClickThroughGesture">Stores the click-through hold combination.</param>
/// <param name="SetQuickSwitcherEnabled">Enables/disables the quick switcher hotkey; returns whether it is active.</param>
/// <param name="SetQuickSwitcherGesture">Stores and registers the hotkey; returns false when another app holds it.</param>
/// <param name="SuspendQuickSwitcherHotkey">
/// true releases the hotkey while a new combination is captured (otherwise Windows would swallow it), false
/// registers it again.
/// </param>
/// <param name="IsQuickSwitcherHotkeyActive">Whether the hotkey is currently registered.</param>
/// <param name="ApplyOpacity">Applies the opacity to the running window.</param>
/// <param name="Rescan">Reads the workspaces again (after a folder change).</param>
/// <param name="ApplyScanSettings">Applies the scan depth and reads again.</param>
/// <param name="ApplyRefreshInterval">Applies the refresh interval to the timer.</param>
/// <param name="ApplyScanInterval">Applies the directory-scan interval to the timer.</param>
/// <param name="ApplyLayout">Applies the window height and the lists' max entry counts to the window.</param>
/// <param name="ResetAll">Resets all settings to default after confirmation.</param>
public sealed record SettingsActions(
    Func<bool> GetAutostart,
    Action<bool> SetAutostart,
    Action<ThemePreference> SetTheme,
    Action<bool> SetTopmost,
    Action<bool> SetAutoHide,
    Action<HideSide> SetHideSide,
    Action<string?> SetDisplayMonitor,
    Action<bool> SetTaskbarMode,
    Action<bool> SetRevealOnCtrlClick,
    Action<RevealModifierKeys, RevealMouseButton> SetRevealGesture,
    Action<bool> SetCompactMode,
    Action<bool> SetClickThroughEnabled,
    Action<RevealModifierKeys, Key> SetClickThroughGesture,
    Func<bool, bool> SetQuickSwitcherEnabled,
    Func<RevealModifierKeys, Key, bool> SetQuickSwitcherGesture,
    Action<bool> SuspendQuickSwitcherHotkey,
    Func<bool> IsQuickSwitcherHotkeyActive,
    Action<double> ApplyOpacity,
    Action Rescan,
    Action ApplyScanSettings,
    Action ApplyRefreshInterval,
    Action ApplyScanInterval,
    Action ApplyLayout,
    Action ResetAll);
