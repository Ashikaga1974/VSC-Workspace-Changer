using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using Microsoft.Win32;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.App.Mvvm;
using VSCodeWorkspaceSwitcher.App.Theming;
using VSCodeWorkspaceSwitcher.Core.Launch;
using VSCodeWorkspaceSwitcher.Core.Localization;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>A selectable theme option for the selection list in the settings dialog.</summary>
public sealed record ThemeOption(string Label, ThemePreference Value);

/// <summary>A selectable side option (hide/start) for the selection list in the settings dialog.</summary>
public sealed record HideSideOption(string Label, HideSide Value);

/// <summary>A terminal for the quick action; not installed ones stay visible but cannot be selected.</summary>
public sealed record TerminalOption(string Label, TerminalKind Value, bool IsAvailable);

/// <summary>
/// Logic of the settings dialog. Applies every change immediately (consistent with the former tray behavior):
/// simple values are written straight to the settings and saved, stateful options go through
/// <see cref="SettingsActions"/> so the app's normalization logic (mutual exclusion, autostart, theme) is
/// reused.
/// Exception: layout-affecting values (window height, max entry counts) are saved immediately, but the window
/// is rescaled only when the dialog closes (<see cref="ApplyPendingLayout"/>), so the window does not jump
/// live on every keystroke while editing.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly AppSettingsStore _settingsStore;
    private readonly SettingsActions _actions;

    // Suppresses write-back/apply while the properties are loaded from the settings.
    private bool _loading;

    // Notes that a layout change (window height/max entry counts) is pending. The window is rescaled only
    // when the dialog closes, so it does not jump live on every keystroke.
    private bool _layoutApplyPending;

    /// <summary>Creates the ViewModel and loads the current values from the settings.</summary>
    public SettingsViewModel(AppSettings settings, AppSettingsStore settingsStore, SettingsActions actions)
    {
        _settings = settings;
        _settingsStore = settingsStore;
        _actions = actions;

        AddRootCommand = new RelayCommand(AddRoot);
        ResetCommand = new RelayCommand(Reset);
        StartCaptureGestureCommand = new RelayCommand(StartCaptureGesture);
        StartCaptureClickThroughCommand = new RelayCommand(StartCaptureClickThrough);
        StartCaptureQuickSwitcherCommand = new RelayCommand(StartCaptureQuickSwitcher);

        LoadFromSettings();
    }

    /// <summary>The configured scan root directories.</summary>
    public ObservableCollection<RootFolderViewModel> RepositoryRoots { get; } = [];

    /// <summary>The selectable color scheme options (System follows Windows).</summary>
    public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
    [
        new(Loc.T("Theme.System"), ThemePreference.System),
        new(Loc.T("Theme.Light"), ThemePreference.Light),
        new(Loc.T("Theme.Dark"), ThemePreference.Dark),
    ];

    /// <summary>The selectable sides for hiding and the start position.</summary>
    public IReadOnlyList<HideSideOption> HideSideOptions { get; } =
    [
        new(Loc.T("Side.Right"), HideSide.Right),
        new(Loc.T("Side.Left"), HideSide.Left),
    ];

    private HideSide _selectedHideSide;

    /// <summary>Chosen side for hiding and the start position.</summary>
    public HideSide SelectedHideSide
    {
        get => _selectedHideSide;
        set
        {
            if (SetProperty(ref _selectedHideSide, value) && !_loading)
            {
                _actions.SetHideSide(value);
            }
        }
    }

    /// <summary>
    /// The selectable monitors: „primary monitor" plus every connected monitor. Determined when the dialog
    /// opens, so a newly connected monitor shows up on the next open.
    /// </summary>
    public IReadOnlyList<HomeMonitor.Option> DisplayMonitorOptions { get; } =
        HomeMonitor.GetOptions(Loc.T("Monitor.Primary"), Loc.T("Monitor.Format"));

    private string _selectedDisplayMonitor = string.Empty;

    /// <summary>Device name of the chosen monitor; empty = primary monitor (stored as null).</summary>
    public string SelectedDisplayMonitor
    {
        get => _selectedDisplayMonitor;
        set
        {
            if (SetProperty(ref _selectedDisplayMonitor, value ?? string.Empty) && !_loading)
            {
                _actions.SetDisplayMonitor(string.IsNullOrEmpty(value) ? null : value);
            }
        }
    }

    private ThemePreference _selectedTheme;

    /// <summary>Chosen color scheme.</summary>
    public ThemePreference SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (SetProperty(ref _selectedTheme, value) && !_loading)
            {
                _actions.SetTheme(value);
            }
        }
    }

    /// <summary>The available UI languages (built-in and user-supplied) for the picker.</summary>
    public ObservableCollection<LanguageInfo> LanguageOptions { get; } = [];

    private string _selectedLanguage = string.Empty;

    /// <summary>
    /// Chosen UI language (BCP-47 culture code). Switching applies immediately via the
    /// <see cref="LocalizationManager"/> and persists the choice.
    /// </summary>
    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetProperty(ref _selectedLanguage, value) && !_loading)
            {
                LocalizationManager.Instance.SetCulture(value);
                _settings.Language = value;
                _settingsStore.Save(_settings);
                UpdateLanguageCompleteness();
            }
        }
    }

    private string _languageCompleteness = string.Empty;

    /// <summary>Human-readable completeness of the selected language (e.g. „87% translated").</summary>
    public string LanguageCompleteness
    {
        get => _languageCompleteness;
        private set => SetProperty(ref _languageCompleteness, value);
    }

    /// <summary>
    /// The selectable terminals. Availability is determined when the dialog opens, so a terminal installed in
    /// the meantime becomes selectable on the next open.
    /// </summary>
    public IReadOnlyList<TerminalOption> TerminalOptions { get; } = BuildTerminalOptions(new TerminalLauncher());

    /// <summary>Builds the terminal list; not installed entries get a „(not installed)" suffix.</summary>
    internal static IReadOnlyList<TerminalOption> BuildTerminalOptions(TerminalLauncher launcher) =>
        Enum.GetValues<TerminalKind>()
            .Select(kind =>
            {
                bool available = launcher.IsAvailable(kind);
                string label = Loc.T($"Terminal.{kind}");
                return new TerminalOption(available ? label : Loc.T("Settings.Terminal.NotInstalled", label), kind, available);
            })
            .ToList();

    private TerminalKind _selectedTerminal;

    /// <summary>Terminal started by „Öffnen in → Terminal".</summary>
    public TerminalKind SelectedTerminal
    {
        get => _selectedTerminal;
        set
        {
            if (SetProperty(ref _selectedTerminal, value) && !_loading)
            {
                _settings.Terminal = value;
                _settingsStore.Save(_settings);
            }
        }
    }

    private bool _autostart;

    /// <summary>Whether the application starts with Windows.</summary>
    public bool Autostart
    {
        get => _autostart;
        set
        {
            if (SetProperty(ref _autostart, value) && !_loading)
            {
                _actions.SetAutostart(value);
                // Read back the actual state (SetAutostart can fail on an error).
                _loading = true;
                Autostart = _actions.GetAutostart();
                _loading = false;
            }
        }
    }

    private bool _topmost;

    /// <summary>Whether the window always stays on top. Mutually exclusive with <see cref="AutoHide"/>.</summary>
    public bool Topmost
    {
        get => _topmost;
        set
        {
            if (SetProperty(ref _topmost, value) && !_loading)
            {
                _actions.SetTopmost(value);
                ReloadMutualExclusive();
            }
        }
    }

    private bool _autoHide;

    /// <summary>Whether the window is hidden to the right edge. Mutually exclusive with <see cref="Topmost"/>.</summary>
    public bool AutoHide
    {
        get => _autoHide;
        set
        {
            if (SetProperty(ref _autoHide, value) && !_loading)
            {
                _actions.SetAutoHide(value);
                ReloadMutualExclusive();
            }
        }
    }

    private bool _taskbarMode;

    /// <summary>
    /// Whether the elongated window at the bottom edge (instead of the vertical widget) is shown. Triggers
    /// the window swap when toggled.
    /// </summary>
    public bool TaskbarMode
    {
        get => _taskbarMode;
        set
        {
            if (SetProperty(ref _taskbarMode, value))
            {
                OnPropertyChanged(nameof(IsVerticalMode));
                if (!_loading)
                {
                    _actions.SetTaskbarMode(value);
                }
            }
        }
    }

    /// <summary>Inverse of <see cref="TaskbarMode"/>: true in vertical mode. For graying out the options in
    /// the dialog that only work there.</summary>
    public bool IsVerticalMode => !_taskbarMode;

    private double _taskbarBottomGap;

    /// <summary>Gap of the elongated window to the bottom edge (above the taskbar).</summary>
    public double TaskbarBottomGap
    {
        get => _taskbarBottomGap;
        set
        {
            if (SetProperty(ref _taskbarBottomGap, value) && !_loading)
            {
                _settings.TaskbarBottomGap = value;
                _settingsStore.Save(_settings);
                _layoutApplyPending = true;
            }
        }
    }

    private double _taskbarSideGap;

    /// <summary>Side gap of the elongated window to the left and right edges.</summary>
    public double TaskbarSideGap
    {
        get => _taskbarSideGap;
        set
        {
            if (SetProperty(ref _taskbarSideGap, value) && !_loading)
            {
                _settings.TaskbarSideGap = value;
                _settingsStore.Save(_settings);
                _layoutApplyPending = true;
            }
        }
    }

    private int _scanDepth;

    /// <summary>Search depth below the root directory (0 = top level only).</summary>
    public int ScanDepth
    {
        get => _scanDepth;
        set
        {
            if (SetProperty(ref _scanDepth, value) && !_loading)
            {
                _settings.ScanDepth = value;
                _settingsStore.Save(_settings);
                _actions.ApplyScanSettings();
            }
        }
    }

    private int _refreshIntervalSeconds;

    /// <summary>Interval (seconds) at which the active/running workspace is re-checked.</summary>
    public int RefreshIntervalSeconds
    {
        get => _refreshIntervalSeconds;
        set
        {
            if (SetProperty(ref _refreshIntervalSeconds, value) && !_loading)
            {
                _settings.RefreshIntervalSeconds = value;
                _settingsStore.Save(_settings);
                _actions.ApplyRefreshInterval();
            }
        }
    }

    private int _directoryScanIntervalSeconds;

    /// <summary>Interval (seconds) at which the directory is rescanned for new/removed workspaces.</summary>
    public int DirectoryScanIntervalSeconds
    {
        get => _directoryScanIntervalSeconds;
        set
        {
            if (SetProperty(ref _directoryScanIntervalSeconds, value) && !_loading)
            {
                _settings.DirectoryScanIntervalSeconds = value;
                _settingsStore.Save(_settings);
                _actions.ApplyScanInterval();
            }
        }
    }

    // Git sync: the values are read at the start of each fetch/pull, so no apply callback is needed.

    private int _fetchAllTimeoutSeconds;

    /// <summary>Timeout per repository of „Alle fetchen" (seconds).</summary>
    public int FetchAllTimeoutSeconds
    {
        get => _fetchAllTimeoutSeconds;
        set
        {
            if (SetProperty(ref _fetchAllTimeoutSeconds, value) && !_loading)
            {
                _settings.FetchAllTimeoutSeconds = value;
                _settingsStore.Save(_settings);
            }
        }
    }

    private int _syncTimeoutMinutes;

    /// <summary>Timeout of a single fetch/pull including a possible login (minutes).</summary>
    public int SyncTimeoutMinutes
    {
        get => _syncTimeoutMinutes;
        set
        {
            if (SetProperty(ref _syncTimeoutMinutes, value) && !_loading)
            {
                _settings.SyncTimeoutMinutes = value;
                _settingsStore.Save(_settings);
            }
        }
    }

    private int _fetchAllParallelism;

    /// <summary>Number of repositories „Alle fetchen" fetches at once.</summary>
    public int FetchAllParallelism
    {
        get => _fetchAllParallelism;
        set
        {
            if (SetProperty(ref _fetchAllParallelism, value) && !_loading)
            {
                _settings.FetchAllParallelism = value;
                _settingsStore.Save(_settings);
            }
        }
    }

    private int _startFetchDelaySeconds;

    /// <summary>Delay after the app start before the „Beim Start fetchen" workspaces are fetched (seconds; next start).</summary>
    public int StartFetchDelaySeconds
    {
        get => _startFetchDelaySeconds;
        set
        {
            if (SetProperty(ref _startFetchDelaySeconds, value) && !_loading)
            {
                _settings.StartFetchDelaySeconds = value;
                _settingsStore.Save(_settings);
            }
        }
    }

    private bool _revealOnCtrlClick;

    /// <summary>Whether a system-wide modifier+click reveals the hidden widget at the mouse position.</summary>
    public bool RevealOnCtrlClick
    {
        get => _revealOnCtrlClick;
        set
        {
            if (SetProperty(ref _revealOnCtrlClick, value) && !_loading)
            {
                _actions.SetRevealOnCtrlClick(value);
            }
        }
    }

    private RevealModifierKeys _revealModifiers;
    private RevealMouseButton _revealMouseButton;

    private string _revealGestureText = string.Empty;

    /// <summary>Readable display of the currently set reveal combination (e.g. „Strg + Linksklick").</summary>
    public string RevealGestureText
    {
        get => _revealGestureText;
        private set => SetProperty(ref _revealGestureText, value);
    }

    private bool _isCapturingGesture;

    /// <summary>Whether a new combination is currently being captured (affects text and activation in the UI).</summary>
    public bool IsCapturingGesture
    {
        get => _isCapturingGesture;
        private set => SetProperty(ref _isCapturingGesture, value);
    }

    /// <summary>Starts the capture mode for the reveal combination.</summary>
    public ICommand StartCaptureGestureCommand { get; }

    /// <summary>Activates the capture mode; the settings window then intercepts the next combination.</summary>
    private void StartCaptureGesture() => IsCapturingGesture = true;

    /// <summary>
    /// Adopts a captured combination (at least one modifier required) and saves it immediately. Called by the
    /// settings window once the user has performed modifier+click.
    /// </summary>
    public void CommitGesture(RevealModifierKeys modifiers, RevealMouseButton button)
    {
        if (modifiers == RevealModifierKeys.None)
        {
            return;
        }

        _revealModifiers = modifiers;
        _revealMouseButton = button;
        IsCapturingGesture = false;
        RevealGestureText = RevealGesture.Describe(modifiers, button);
        _actions.SetRevealGesture(modifiers, button);
    }

    /// <summary>Cancels the capture without changing the existing combination (e.g. on Esc).</summary>
    public void CancelCaptureGesture() => IsCapturingGesture = false;

    private bool _compactMode;

    /// <summary>Whether workspace tiles use the reduced-height compact layout.</summary>
    public bool CompactMode
    {
        get => _compactMode;
        set
        {
            if (SetProperty(ref _compactMode, value) && !_loading)
            {
                _actions.SetCompactMode(value);
            }
        }
    }

    // ===================== Click-through hold combination =====================

    private bool _clickThroughEnabled;

    /// <summary>Whether holding a key combination makes the window click-through.</summary>
    public bool ClickThroughEnabled
    {
        get => _clickThroughEnabled;
        set
        {
            if (SetProperty(ref _clickThroughEnabled, value) && !_loading)
            {
                _actions.SetClickThroughEnabled(value);
            }
        }
    }

    private string _clickThroughText = string.Empty;

    /// <summary>Readable display of the current click-through hold combination (e.g. „Strg + Alt + C").</summary>
    public string ClickThroughText
    {
        get => _clickThroughText;
        private set => SetProperty(ref _clickThroughText, value);
    }

    private bool _isCapturingClickThrough;

    /// <summary>Whether a new click-through combination is currently being captured.</summary>
    public bool IsCapturingClickThrough
    {
        get => _isCapturingClickThrough;
        private set => SetProperty(ref _isCapturingClickThrough, value);
    }

    /// <summary>Starts the capture mode for the click-through combination.</summary>
    public ICommand StartCaptureClickThroughCommand { get; }

    /// <summary>Activates capture; the settings window then intercepts the next modifier+key combination.</summary>
    private void StartCaptureClickThrough() => IsCapturingClickThrough = true;

    /// <summary>
    /// Adopts a captured combination (at least one modifier plus a non-modifier key) and saves it. Called by
    /// the settings window once the user pressed the combination.
    /// </summary>
    public void CommitClickThrough(RevealModifierKeys modifiers, Key key)
    {
        if (modifiers == RevealModifierKeys.None || key == Key.None)
        {
            return;
        }

        IsCapturingClickThrough = false;
        ClickThroughText = RevealGesture.DescribeKeyCombo(modifiers, key);
        _actions.SetClickThroughGesture(modifiers, key);
    }

    /// <summary>Cancels the running click-through capture without changing the existing combination.</summary>
    public void CancelCaptureClickThrough() => IsCapturingClickThrough = false;

    // ===================== Quick switcher hotkey =====================

    private bool _quickSwitcherEnabled;

    /// <summary>Whether the global hotkey opens the quick switcher.</summary>
    public bool QuickSwitcherEnabled
    {
        get => _quickSwitcherEnabled;
        set
        {
            if (SetProperty(ref _quickSwitcherEnabled, value) && !_loading)
            {
                bool active = _actions.SetQuickSwitcherEnabled(value);
                QuickSwitcherHint = value && !active ? Loc.T("Settings.QuickSwitcher.InUse") : string.Empty;
            }
        }
    }

    private string _quickSwitcherText = string.Empty;

    /// <summary>Readable display of the hotkey (e.g. „Strg + Alt + W").</summary>
    public string QuickSwitcherText
    {
        get => _quickSwitcherText;
        private set => SetProperty(ref _quickSwitcherText, value);
    }

    private string _quickSwitcherHint = string.Empty;

    /// <summary>Warning below the hotkey (taken by another app, conflict); empty = nothing to report.</summary>
    public string QuickSwitcherHint
    {
        get => _quickSwitcherHint;
        private set
        {
            if (SetProperty(ref _quickSwitcherHint, value))
            {
                OnPropertyChanged(nameof(HasQuickSwitcherHint));
            }
        }
    }

    /// <summary>Whether <see cref="QuickSwitcherHint"/> is shown.</summary>
    public bool HasQuickSwitcherHint => _quickSwitcherHint.Length > 0;

    private bool _isCapturingQuickSwitcher;

    /// <summary>Whether a new hotkey is currently being captured.</summary>
    public bool IsCapturingQuickSwitcher
    {
        get => _isCapturingQuickSwitcher;
        private set => SetProperty(ref _isCapturingQuickSwitcher, value);
    }

    /// <summary>Starts the capture mode for the hotkey.</summary>
    public ICommand StartCaptureQuickSwitcherCommand { get; }

    /// <summary>
    /// Activates capture. The hotkey is released meanwhile – otherwise Windows would swallow the current
    /// combination and the dialog could never capture it again.
    /// </summary>
    private void StartCaptureQuickSwitcher()
    {
        _actions.SuspendQuickSwitcherHotkey(true);
        IsCapturingQuickSwitcher = true;
    }

    /// <summary>
    /// Adopts a captured hotkey and registers it. A combination equal to the click-through hold combination is
    /// rejected, since both would react to the same keys.
    /// </summary>
    public void CommitQuickSwitcher(RevealModifierKeys modifiers, Key key)
    {
        if (modifiers == RevealModifierKeys.None || key == Key.None)
        {
            return;
        }

        IsCapturingQuickSwitcher = false;

        if (_settings.ClickThroughEnabled && modifiers == _settings.ClickThroughModifiers && key == _settings.ClickThroughKey)
        {
            _actions.SuspendQuickSwitcherHotkey(false);
            QuickSwitcherHint = Loc.T("Settings.QuickSwitcher.ConflictClickThrough");
            return;
        }

        QuickSwitcherText = RevealGesture.DescribeKeyCombo(modifiers, key);
        bool active = _actions.SetQuickSwitcherGesture(modifiers, key);
        QuickSwitcherHint = _quickSwitcherEnabled && !active ? Loc.T("Settings.QuickSwitcher.InUse") : string.Empty;
    }

    /// <summary>Cancels the capture and registers the previous hotkey again.</summary>
    public void CancelCaptureQuickSwitcher()
    {
        IsCapturingQuickSwitcher = false;
        _actions.SuspendQuickSwitcherHotkey(false);
    }

    private double _windowHeight;

    /// <summary>Fixed total height of the window (pixels).</summary>
    public double WindowHeight
    {
        get => _windowHeight;
        set
        {
            if (SetProperty(ref _windowHeight, value) && !_loading)
            {
                _settings.WindowHeight = value;
                _settingsStore.Save(_settings);
                // Defer rescaling until the dialog closes (see ApplyPendingLayout).
                _layoutApplyPending = true;
            }
        }
    }

    private int _maxOtherWindowEntries;

    /// <summary>Max entries of the list of other VSCode windows before it scrolls.</summary>
    public int MaxOtherWindowEntries
    {
        get => _maxOtherWindowEntries;
        set
        {
            if (SetProperty(ref _maxOtherWindowEntries, value) && !_loading)
            {
                _settings.MaxOtherWindowEntries = value;
                _settingsStore.Save(_settings);
                // Defer rescaling until the dialog closes (see ApplyPendingLayout).
                _layoutApplyPending = true;
            }
        }
    }

    private double _opacity;

    /// <summary>Opacity of the window (0.3 to 1.0).</summary>
    public double Opacity
    {
        get => _opacity;
        set
        {
            double clamped = Math.Clamp(value, 0.3, 1.0);
            if (SetProperty(ref _opacity, clamped) && !_loading)
            {
                _settings.Opacity = clamped;
                _settingsStore.Save(_settings);
                _actions.ApplyOpacity(clamped);
            }
        }
    }

    private bool _isTokenMonitorRunning;

    /// <summary>
    /// Whether the configured monitor process is currently running. Only then is the stacking option useful
    /// at all and shown in the dialog. Without a running process it would have no effect.
    /// </summary>
    public bool IsTokenMonitorRunning
    {
        get => _isTokenMonitorRunning;
        private set => SetProperty(ref _isTokenMonitorRunning, value);
    }

    /// <summary>Checks whether at least one process with the configured name (without .exe) is running.</summary>
    private bool CheckTokenMonitorRunning()
    {
        string name = _settings.TokenMonitorProcessName;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        System.Diagnostics.Process[] processes = System.Diagnostics.Process.GetProcessesByName(name);
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (System.Diagnostics.Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    private bool _tokenMonitorStackingEnabled;

    /// <summary>Whether the window automatically stacks on top of the external monitor widget (Side=Right only).</summary>
    public bool TokenMonitorStackingEnabled
    {
        get => _tokenMonitorStackingEnabled;
        set
        {
            if (SetProperty(ref _tokenMonitorStackingEnabled, value) && !_loading)
            {
                _settings.TokenMonitorStackingEnabled = value;
                _settingsStore.Save(_settings);
            }
        }
    }

    private string _tokenMonitorProcessName = string.Empty;

    /// <summary>Process name (without .exe) of the monitor widget to stack over.</summary>
    public string TokenMonitorProcessName
    {
        get => _tokenMonitorProcessName;
        set
        {
            if (SetProperty(ref _tokenMonitorProcessName, value) && !_loading)
            {
                _settings.TokenMonitorProcessName = value.Trim();
                _settingsStore.Save(_settings);
            }
        }
    }

    private string _tokenMonitorWindowTitle = string.Empty;

    /// <summary>Window title of the monitor widget (checked in addition to the process).</summary>
    public string TokenMonitorWindowTitle
    {
        get => _tokenMonitorWindowTitle;
        set
        {
            if (SetProperty(ref _tokenMonitorWindowTitle, value) && !_loading)
            {
                _settings.TokenMonitorWindowTitle = value.Trim();
                _settingsStore.Save(_settings);
            }
        }
    }

    /// <summary>Opens a folder picker dialog and adds the chosen path as a root directory.</summary>
    public ICommand AddRootCommand { get; }

    /// <summary>Resets all settings to default (with confirmation via the app).</summary>
    public ICommand ResetCommand { get; }

    /// <summary>
    /// Loads all values from the settings into the properties without triggering apply callbacks. Used
    /// initially and after a reset so the dialog shows the real state.
    /// </summary>
    public void LoadFromSettings()
    {
        _loading = true;

        SelectedTheme = _settings.Theme;
        Autostart = _actions.GetAutostart();
        SelectedTerminal = _settings.Terminal;
        Topmost = _settings.Topmost;
        AutoHide = _settings.AutoHide;
        SelectedHideSide = _settings.HideSide;
        SelectedDisplayMonitor = _settings.DisplayMonitor ?? string.Empty;
        TaskbarMode = _settings.TaskbarMode;
        TaskbarBottomGap = _settings.TaskbarBottomGap;
        TaskbarSideGap = _settings.TaskbarSideGap;
        RevealOnCtrlClick = _settings.RevealOnCtrlClick;
        _revealModifiers = _settings.RevealModifiers;
        _revealMouseButton = _settings.RevealMouseButton;
        RevealGestureText = RevealGesture.Describe(_revealModifiers, _revealMouseButton);
        IsCapturingGesture = false;
        WindowHeight = _settings.WindowHeight;
        MaxOtherWindowEntries = _settings.MaxOtherWindowEntries;
        ScanDepth = _settings.ScanDepth;
        RefreshIntervalSeconds = _settings.RefreshIntervalSeconds;
        DirectoryScanIntervalSeconds = _settings.DirectoryScanIntervalSeconds;
        // Clamped, so a hand-edited value outside the slider range shows what is actually used.
        FetchAllTimeoutSeconds = (int)GitSyncLimits.FetchAllTimeout(_settings).TotalSeconds;
        SyncTimeoutMinutes = (int)GitSyncLimits.SyncTimeout(_settings).TotalMinutes;
        FetchAllParallelism = GitSyncLimits.FetchAllParallelism(_settings);
        StartFetchDelaySeconds = (int)GitSyncLimits.StartFetchDelay(_settings).TotalSeconds;
        CompactMode = _settings.CompactMode;
        ClickThroughEnabled = _settings.ClickThroughEnabled;
        ClickThroughText = RevealGesture.DescribeKeyCombo(_settings.ClickThroughModifiers, _settings.ClickThroughKey);
        IsCapturingClickThrough = false;
        QuickSwitcherEnabled = _settings.QuickSwitcherEnabled;
        QuickSwitcherText = RevealGesture.DescribeKeyCombo(_settings.QuickSwitcherModifiers, _settings.QuickSwitcherKey);
        IsCapturingQuickSwitcher = false;
        QuickSwitcherHint = _settings.QuickSwitcherEnabled && !_actions.IsQuickSwitcherHotkeyActive()
            ? Loc.T("Settings.QuickSwitcher.InUse")
            : string.Empty;
        Opacity = _settings.Opacity;
        TokenMonitorStackingEnabled = _settings.TokenMonitorStackingEnabled;
        TokenMonitorProcessName = _settings.TokenMonitorProcessName;
        TokenMonitorWindowTitle = _settings.TokenMonitorWindowTitle;
        IsTokenMonitorRunning = CheckTokenMonitorRunning();

        RepositoryRoots.Clear();
        foreach (string root in _settings.RepositoryRoots)
        {
            RepositoryRoots.Add(new RootFolderViewModel(root, RemoveRoot));
        }

        LoadLanguages();

        _loading = false;
    }

    /// <summary>
    /// Fills the language picker from the <see cref="LocalizationManager"/> and selects the active language.
    /// The selection is set via the base setter (not the property) so no apply callback runs during loading.
    /// </summary>
    private void LoadLanguages()
    {
        LanguageOptions.Clear();
        foreach (LanguageInfo language in LocalizationManager.Instance.Languages)
        {
            LanguageOptions.Add(language);
        }

        SetProperty(ref _selectedLanguage, LocalizationManager.Instance.ActiveCulture, nameof(SelectedLanguage));
        UpdateLanguageCompleteness();
    }

    /// <summary>Re-reads the external language folder and refreshes the picker (keeps the active language).</summary>
    public void ReloadLanguages()
    {
        LocalizationManager.Instance.Reload();
        LoadLanguages();
    }

    /// <summary>Updates the completeness label for the currently active language.</summary>
    private void UpdateLanguageCompleteness()
    {
        LanguageInfo? info = LocalizationManager.Instance.Languages
            .FirstOrDefault(l => l.Culture == LocalizationManager.Instance.ActiveCulture);

        LanguageCompleteness = info is null
            ? string.Empty
            : Loc.T("Settings.Language.Completeness", (int)Math.Round(info.Completeness * 100));
    }

    /// <summary>
    /// Applies a deferred layout change (window height, max entry counts) to the running window. Called when
    /// the dialog closes – so the window does not scale with every keystroke but only when leaving the
    /// settings. The value itself was already saved on change.
    /// </summary>
    public void ApplyPendingLayout()
    {
        if (!_layoutApplyPending)
        {
            return;
        }

        _layoutApplyPending = false;
        _actions.ApplyLayout();
    }

    /// <summary>Opens the folder picker and adds the chosen folder as a root (without duplicates).</summary>
    private void AddRoot()
    {
        string initial = RepositoryRoots.Select(r => r.Path).FirstOrDefault(Directory.Exists) ?? string.Empty;
        var dialog = new OpenFolderDialog
        {
            Title = Loc.T("Dialog.AddRoot.Title"),
            InitialDirectory = initial,
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        string chosen = dialog.FolderName;
        bool alreadyPresent = RepositoryRoots.Any(r => string.Equals(r.Path, chosen, StringComparison.OrdinalIgnoreCase));
        if (alreadyPresent)
        {
            return;
        }

        RepositoryRoots.Add(new RootFolderViewModel(chosen, RemoveRoot));
        ApplyRoots();
    }

    /// <summary>Removes a root folder and applies the changed list.</summary>
    private void RemoveRoot(RootFolderViewModel root)
    {
        if (RepositoryRoots.Remove(root))
        {
            ApplyRoots();
        }
    }

    /// <summary>Writes the current folder list into the settings, saves and reloads the workspaces.</summary>
    private void ApplyRoots()
    {
        _settings.RepositoryRoots = RepositoryRoots.Select(r => r.Path).ToList();
        _settingsStore.Save(_settings);
        _actions.Rescan();
    }

    /// <summary>Mirrors Topmost/AutoHide back after a change, since they are mutually exclusive.</summary>
    private void ReloadMutualExclusive()
    {
        _loading = true;
        Topmost = _settings.Topmost;
        AutoHide = _settings.AutoHide;
        _loading = false;
    }

    private void Reset()
    {
        _actions.ResetAll();
        LoadFromSettings();
    }
}
