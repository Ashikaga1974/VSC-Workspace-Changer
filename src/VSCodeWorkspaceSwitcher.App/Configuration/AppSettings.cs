using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.Theming;
using VSCodeWorkspaceSwitcher.Core.Launch;

namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// Persistable settings of the application.
/// </summary>
public sealed class AppSettings
{
    /// <summary>Color scheme chosen by the user. Default follows the Windows mode.</summary>
    public ThemePreference Theme { get; set; } = ThemePreference.System;

    /// <summary>
    /// BCP-47 culture code of the UI language, e.g. "de", "en", "fr". Empty means: follow the OS UI culture and
    /// fall back to English. Stored as plain text so user-supplied languages work without an enum.
    /// </summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>
    /// Default root directory for a fresh installation (without stored settings).
    /// </summary>
    public const string DefaultRepositoryRoot = @"D:\Repos";

    /// <summary>
    /// Root directories searched for .code-workspace files. Deliberately kept as a setting (not hard-coded in
    /// code) so the folders can be changed without a rebuild. The default (one entry) is established in
    /// NormalizeRoots – the empty initial value lets the migration of the old single folder RepositoryRoot
    /// kick in.
    /// </summary>
    public List<string> RepositoryRoots { get; set; } = [];

    /// <summary>
    /// Old single root directory from earlier versions. Kept only for reading, so a stored file can be
    /// migrated after an update. Set to null after migration and no longer serialized (see NormalizeRoots and
    /// AppSettingsStore).
    /// </summary>
    public string? RepositoryRoot { get; set; }

    /// <summary>
    /// Migrates a stored single root folder into the new list and ensures there is always at least one root
    /// folder. Idempotent – after the first run RepositoryRoot is null.
    /// </summary>
    public void NormalizeRoots()
    {
        // Adopt the old single value if the list is (still) empty – only relevant on the first load.
        if (RepositoryRoots.Count == 0 && !string.IsNullOrWhiteSpace(RepositoryRoot))
        {
            RepositoryRoots.Add(RepositoryRoot);
        }

        // Clear the old value so it is not serialized again.
        RepositoryRoot = null;

        // Remove empty entries/duplicates; if nothing remains, fall back to the default.
        List<string> cleaned = RepositoryRoots
            .Where(root => !string.IsNullOrWhiteSpace(root))
            .Select(root => root.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        RepositoryRoots = cleaned.Count > 0 ? cleaned : [DefaultRepositoryRoot];
    }

    /// <summary>
    /// How deep below <see cref="RepositoryRoot"/> the search for .code-workspace goes. 0 = only the top
    /// level (directly in the root folder), higher values include correspondingly deeper subfolders.
    /// </summary>
    public int ScanDepth { get; set; }

    /// <summary>Interval (seconds) at which the running/active workspace is re-checked.</summary>
    public int RefreshIntervalSeconds { get; set; } = 3;

    /// <summary>Interval (seconds) at which the directory is rescanned for new/removed workspaces.</summary>
    public int DirectoryScanIntervalSeconds { get; set; } = 20;

    /// <summary>Whether workspace tiles are rendered in a reduced-height, single-line compact layout.</summary>
    public bool CompactMode { get; set; }

    /// <summary>
    /// Terminal started by the quick action „open terminal here". When it is not installed, the launcher falls
    /// back to Windows PowerShell.
    /// </summary>
    public TerminalKind Terminal { get; set; } = TerminalKind.WindowsTerminal;

    /// <summary>
    /// Timeout per repository of „fetch all" (seconds; never shows a login window). Read via
    /// <see cref="GitSyncLimits.FetchAllTimeout"/>, which clamps it to the allowed range.
    /// </summary>
    public int FetchAllTimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// Timeout of a single fetch/pull (minutes; includes the time for a possible login). Read via
    /// <see cref="GitSyncLimits.SyncTimeout"/>.
    /// </summary>
    public int SyncTimeoutMinutes { get; set; } = 5;

    /// <summary>
    /// How many git processes „fetch all" runs at once. Read via <see cref="GitSyncLimits.FetchAllParallelism"/>.
    /// </summary>
    public int FetchAllParallelism { get; set; } = 4;

    /// <summary>
    /// Delay after the app start before the workspaces marked „fetch on start" are fetched (seconds) – gives VPN
    /// and ssh-agent time to come up. Read via <see cref="GitSyncLimits.StartFetchDelay"/>.
    /// </summary>
    public int StartFetchDelaySeconds { get; set; } = 60;

    /// <summary>
    /// Whether holding a key combination makes the window click-through (mouse events pass to the window
    /// behind it).
    /// </summary>
    public bool ClickThroughEnabled { get; set; } = true;

    /// <summary>Modifier keys of the click-through hold combination (reuses the reveal modifier flags).</summary>
    public RevealModifierKeys ClickThroughModifiers { get; set; } = RevealModifierKeys.Control | RevealModifierKeys.Alt;

    /// <summary>Main key of the click-through hold combination (combined with <see cref="ClickThroughModifiers"/>).</summary>
    public Key ClickThroughKey { get; set; } = Key.C;

    /// <summary>Whether the global hotkey opens the quick switcher overlay.</summary>
    public bool QuickSwitcherEnabled { get; set; } = true;

    /// <summary>Modifier keys of the quick switcher hotkey.</summary>
    public RevealModifierKeys QuickSwitcherModifiers { get; set; } = RevealModifierKeys.Control | RevealModifierKeys.Alt;

    /// <summary>Main key of the quick switcher hotkey (combined with <see cref="QuickSwitcherModifiers"/>).</summary>
    public Key QuickSwitcherKey { get; set; } = Key.W;

    /// <summary>
    /// Per-workspace user customizations (custom name, sort order, hidden). The key is the lower-cased file
    /// path of the .code-workspace so the mapping stays stable.
    /// </summary>
    public Dictionary<string, WorkspaceOverride> WorkspaceOverrides { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// User-defined groups the workspaces are sorted into. The order of the sections follows
    /// <see cref="WorkspaceGroup.SortOrder"/>.
    /// </summary>
    public List<WorkspaceGroup> Groups { get; set; } = [];

    /// <summary>Whether the window always stays on top.</summary>
    public bool Topmost { get; set; } = true;

    /// <summary>
    /// Whether the window is hidden to the right screen edge (only a narrow tab stays visible) and slides in
    /// only when the mouse touches the edge. Mutually exclusive with stacking on top of the token monitor,
    /// since both control the window position.
    /// </summary>
    public bool AutoHide { get; set; }

    /// <summary>
    /// Screen side for hiding and the default start position. Right is the default (side of the token
    /// monitor); with Left the stacking on top of the token monitor is not available.
    /// </summary>
    public HideSide HideSide { get; set; } = HideSide.Right;

    /// <summary>
    /// Device name of the monitor the widget is placed on (e.g. <c>\\.\DISPLAY2</c>). Null means the primary
    /// monitor; a monitor that is no longer connected also falls back to the primary one.
    /// </summary>
    public string? DisplayMonitor { get; set; }

    /// <summary>
    /// Whether, while hidden, a system-wide mouse click with the configured modifiers
    /// (<see cref="RevealModifiers"/>, <see cref="RevealMouseButton"/>) reveals the widget at the mouse
    /// position. The intercepted click is not passed through to the application underneath.
    /// </summary>
    public bool RevealOnCtrlClick { get; set; }

    /// <summary>
    /// Modifier keys that must be pressed for the reveal click. Default is Ctrl, so the former hard-wired
    /// behavior (Ctrl+left click) does not change.
    /// </summary>
    public RevealModifierKeys RevealModifiers { get; set; } = RevealModifierKeys.Control;

    /// <summary>Mouse button that triggers the reveal. Default is the left button (old behavior).</summary>
    public RevealMouseButton RevealMouseButton { get; set; } = RevealMouseButton.Left;

    /// <summary>Fixed total height of the window in device-independent pixels.</summary>
    public double WindowHeight { get; set; } = 590;

    /// <summary>How many entries the list of other VSCode windows shows before it scrolls.</summary>
    public int MaxOtherWindowEntries { get; set; } = 1;

    /// <summary>Opacity of the window (0.3 to 1.0).</summary>
    public double Opacity { get; set; } = 0.97;

    /// <summary>
    /// Whether the window automatically stacks on top of an external monitor widget (default: „Token Monitor
    /// for CC in Win") and adopts its position/edge. Only active when Side=Right. Can be turned off for users
    /// without this widget.
    /// </summary>
    public bool TokenMonitorStackingEnabled { get; set; } = true;

    /// <summary>Process name (without .exe) of the monitor widget to stack over.</summary>
    public string TokenMonitorProcessName { get; set; } = "TokenMonitorForCcInWin.App";

    /// <summary>
    /// Window title of the monitor widget. Checked in addition to the process so a tray menu/tooltip of the
    /// same process is not mistakenly recognized as a stacking target.
    /// </summary>
    public string TokenMonitorWindowTitle { get; set; } = "Token Monitor for CC in Win";

    /// <summary>
    /// Whether the elongated window at the bottom screen edge (right-aligned above the taskbar) is shown
    /// instead of the vertical widget. A pure display-mode toggle – the vertical window is kept unchanged and
    /// shown again when disabled.
    /// </summary>
    public bool TaskbarMode { get; set; }

    /// <summary>
    /// Gap of the elongated window to the bottom edge of the work area (above the taskbar). The width follows
    /// dynamically from the monitor width (minus the side gaps or the token monitor).
    /// </summary>
    public double TaskbarBottomGap { get; set; } = 16;

    /// <summary>Side gap of the elongated window to the left and right edges of the work area.</summary>
    public double TaskbarSideGap { get; set; } = 16;

    /// <summary>Last remembered X position of the window, or null for the default placement.</summary>
    public double? Left { get; set; }

    /// <summary>
    /// Last remembered Y position of the bottom edge of the window, or null for the default placement. The
    /// window is anchored at the bottom and grows upward.
    /// </summary>
    public double? Bottom { get; set; }

    /// <summary>
    /// Resets all values to their defaults (including the window position). The defaults come from a fresh
    /// instance, so there is only one source for the defaults.
    /// </summary>
    public void ResetToDefaults()
    {
        var defaults = new AppSettings();
        Theme = defaults.Theme;
        Language = defaults.Language;
        RepositoryRoots = [];
        RepositoryRoot = null;
        NormalizeRoots();
        ScanDepth = defaults.ScanDepth;
        RefreshIntervalSeconds = defaults.RefreshIntervalSeconds;
        DirectoryScanIntervalSeconds = defaults.DirectoryScanIntervalSeconds;
        CompactMode = defaults.CompactMode;
        Terminal = defaults.Terminal;
        FetchAllTimeoutSeconds = defaults.FetchAllTimeoutSeconds;
        SyncTimeoutMinutes = defaults.SyncTimeoutMinutes;
        FetchAllParallelism = defaults.FetchAllParallelism;
        StartFetchDelaySeconds = defaults.StartFetchDelaySeconds;
        ClickThroughEnabled = defaults.ClickThroughEnabled;
        ClickThroughModifiers = defaults.ClickThroughModifiers;
        ClickThroughKey = defaults.ClickThroughKey;
        QuickSwitcherEnabled = defaults.QuickSwitcherEnabled;
        QuickSwitcherModifiers = defaults.QuickSwitcherModifiers;
        QuickSwitcherKey = defaults.QuickSwitcherKey;
        WorkspaceOverrides = defaults.WorkspaceOverrides;
        Groups = defaults.Groups;
        Topmost = defaults.Topmost;
        AutoHide = defaults.AutoHide;
        HideSide = defaults.HideSide;
        DisplayMonitor = defaults.DisplayMonitor;
        RevealOnCtrlClick = defaults.RevealOnCtrlClick;
        RevealModifiers = defaults.RevealModifiers;
        RevealMouseButton = defaults.RevealMouseButton;
        WindowHeight = defaults.WindowHeight;
        MaxOtherWindowEntries = defaults.MaxOtherWindowEntries;
        Opacity = defaults.Opacity;
        TokenMonitorStackingEnabled = defaults.TokenMonitorStackingEnabled;
        TokenMonitorProcessName = defaults.TokenMonitorProcessName;
        TokenMonitorWindowTitle = defaults.TokenMonitorWindowTitle;
        TaskbarMode = defaults.TaskbarMode;
        TaskbarBottomGap = defaults.TaskbarBottomGap;
        TaskbarSideGap = defaults.TaskbarSideGap;
        Left = defaults.Left;
        Bottom = defaults.Bottom;
    }
}
