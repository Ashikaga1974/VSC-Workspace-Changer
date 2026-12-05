using System.Windows;
using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.App.Theming;
using VSCodeWorkspaceSwitcher.App.ViewModels;
using VSCodeWorkspaceSwitcher.Core.Configuration;
using VSCodeWorkspaceSwitcher.Core.Detection;
using VSCodeWorkspaceSwitcher.Core.Git;
using VSCodeWorkspaceSwitcher.Core.Launch;
using VSCodeWorkspaceSwitcher.Core.Scanning;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Entry point of the application. Wires up the dependencies manually (composition root) and shows the
/// window including the tray icon.
/// </summary>
public partial class App : Application
{
    private TrayIcon? _trayIcon;
    private MainViewModel? _viewModel;

    // Currently shown window – depending on the mode a vertical MainWindow or an elongated TaskbarWindow.
    // Both implement ISwitcherWindow; window-type-specific calls go through type checks (e.g. auto-hide only
    // for the MainWindow).
    private Window? _window;
    private AppSettings? _settings;
    private AppSettingsStore? _settingsStore;
    private AutostartManager? _autostartManager;
    private SettingsWindow? _settingsWindow;
    private AboutWindow? _aboutWindow;
    private GlobalHotkey? _hotkey;
    private QuickSwitcherWindow? _quickSwitcher;

    /// <summary>Builds the object graph and opens the window.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The app keeps running in the tray even when the window is hidden.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        _settingsStore = new AppSettingsStore();
        _settings = _settingsStore.Load();

        // Normalize mutually exclusive options (e.g. from an old stored state).
        if (_settings.Topmost && _settings.AutoHide)
        {
            _settings.AutoHide = false;
        }

        // Load the UI language before windows are created so {loc:T} bindings resolve immediately.
        Localization.LocalizationManager.Instance.Initialize(_settings.Language);

        // Load the color scheme before windows are created (DynamicResource bindings).
        ThemeManager.Initialize(_settings.Theme);

        var scanner = new WorkspaceScanner(_settings.ScanDepth);
        var detector = new VSCodeWindowDetector();
        var activator = new WindowActivator();
        var launcher = new VSCodeLauncher();
        var gitReader = new GitStatusReader();

        _viewModel = new MainViewModel(
            scanner, detector, activator, launcher, gitReader, new TerminalLauncher(), new GitRemoteReader(), new GitSyncRunner(),
            _settings, _settingsStore);
        _window = CreateWindow();
        _window.Show();

        _hotkey = new GlobalHotkey();
        _hotkey.Pressed += (_, _) => ToggleQuickSwitcher();
        ApplyQuickSwitcherHotkey();

        _autostartManager = new AutostartManager(new RunKeyAutostartRegistry());
        // Correct a stale autostart entry (after moving/renaming the program folder) to the current .exe path.
        // Registry errors must not prevent startup.
        try
        {
            _autostartManager.SyncEntryPath();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Autostart repair is optional – keep running silently when the Run key is locked.
            System.Diagnostics.Debug.WriteLine($"Autostart-Pfad konnte nicht synchronisiert werden: {ex.Message}");
        }
        var trayActions = new TrayMenuActions(
            OnShow: ShowWindow,
            OnRefresh: () => _viewModel.RescanWorkspaces(),
            OnShowSettings: ShowSettings,
            OnExit: Shutdown,
            GetWorkspaces: GetTrayWorkspaces);

        _trayIcon = new TrayIcon(trayActions);
        _trayIcon.Update(_viewModel.RunningCount);
        _viewModel.RunningCountChanged += OnRunningCountChanged;
    }

    /// <summary>
    /// Sets the autostart and, on an error (e.g. a locked Run key), shows a message instead of letting the
    /// application crash on the tray click.
    /// </summary>
    private static void TrySetAutostart(AutostartManager manager, bool enabled)
    {
        try
        {
            manager.SetEnabled(enabled);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or InvalidOperationException)
        {
            MessageBox.Show(
                Loc.T("Dialog.Autostart.Failed", ex.Message),
                Loc.T("App.Title"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// Creates the window matching the current mode: the elongated <see cref="TaskbarWindow"/> when taskbar
    /// mode is active, otherwise the vertical <see cref="MainWindow"/>.
    /// </summary>
    private Window CreateWindow()
    {
        return _settings!.TaskbarMode
            ? new TaskbarWindow(_viewModel!, _settings, _settingsStore!)
            : new MainWindow(_viewModel!, _settings, _settingsStore!, ShowSettings, SetAutoHide, ShowAbout);
    }

    /// <summary>
    /// Switches between vertical and elongated display mode: saves the setting, replaces the running window
    /// with the matching variant and – if it was open – reopens the settings dialog at the new window (it is
    /// coupled to the respective main window).
    /// </summary>
    private void SetTaskbarMode(bool enabled)
    {
        if (_settings is null || _settingsStore is null || _viewModel is null || _settings.TaskbarMode == enabled)
        {
            return;
        }

        _settings.TaskbarMode = enabled;
        _settingsStore.Save(_settings);
        EnsureWindowMatchesMode();
    }

    /// <summary>
    /// Ensures the shown window type matches the stored <see cref="AppSettings.TaskbarMode"/>. If it differs,
    /// the window is swapped and – if it was open – the settings dialog coupled to the window is reopened at
    /// the new window.
    /// </summary>
    private void EnsureWindowMatchesMode()
    {
        if (_settings is null)
        {
            return;
        }

        bool matches = _settings.TaskbarMode ? _window is TaskbarWindow : _window is MainWindow;
        if (matches)
        {
            return;
        }

        // The dialog is coupled to the old window -> close it and reopen it after switching.
        bool reopenSettings = _settingsWindow is not null;
        _settingsWindow?.Close();

        // The about dialog is also coupled to the old window -> close it (in taskbar mode there is no trigger
        // to reopen it, hence no restoration).
        _aboutWindow?.Close();

        // Order matters: close the old window first (ViewModel.Stop), then show the new one (ViewModel.Start)
        // – otherwise Stop would halt the timers that were just started.
        Window? old = _window;
        // The taskbar bar has no chips – a filter left active would hide workspaces with no way to undo it.
        _viewModel?.ClearAttentionFilter();
        _window = CreateWindow();
        old?.Close();
        _window.Show();
        _window.Activate();

        if (reopenSettings)
        {
            ShowSettings();
        }
    }

    /// <summary>
    /// Toggles whether the window always stays on top, saves the setting and applies it immediately to the
    /// running window.
    /// </summary>
    private void SetWindowTopmost(bool enabled)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.Topmost = enabled;

        // „Always on top" and „hide at edge" are mutually exclusive.
        if (enabled && _settings.AutoHide)
        {
            _settings.AutoHide = false;
            (_window as MainWindow)?.ApplyAutoHide(false);
        }

        _settingsStore.Save(_settings);

        if (_window is not null)
        {
            _window.Topmost = enabled;
        }
    }

    /// <summary>
    /// Toggles whether the window is hidden to the screen edge, saves the setting and applies it immediately
    /// to the running window.
    /// </summary>
    private void SetAutoHide(bool enabled)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.AutoHide = enabled;

        // „Hide at edge" and „always on top" are mutually exclusive.
        if (enabled && _settings.Topmost)
        {
            _settings.Topmost = false;
            if (_window is not null)
            {
                _window.Topmost = false;
            }
        }

        _settingsStore.Save(_settings);

        if (_window is MainWindow mainWindow)
        {
            mainWindow.ApplyAutoHide(enabled);
            // Keep the pin button in sync – no matter whether the change came from the pin itself or the dialog.
            mainWindow.SyncPinState();
        }
    }

    /// <summary>
    /// Sets the hide/start side, saves it and applies it immediately to the running window (reposition to the
    /// chosen side, re-establish auto-hide if needed).
    /// </summary>
    private void SetHideSide(HideSide side)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.HideSide = side;
        _settingsStore.Save(_settings);

        (_window as MainWindow)?.ApplyHideSide();
    }

    /// <summary>
    /// Sets the monitor the widget is placed on (null = primary), saves it and moves the running window there.
    /// </summary>
    private void SetDisplayMonitor(string? deviceName)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.DisplayMonitor = deviceName;
        _settingsStore.Save(_settings);

        switch (_window)
        {
            case MainWindow mainWindow:
                mainWindow.ApplyDisplayMonitor();
                break;
            case TaskbarWindow taskbarWindow:
                taskbarWindow.ApplyLayout();
                break;
        }
    }

    /// <summary>
    /// Toggles revealing via system-wide Ctrl+left click, saves and applies it immediately (installs or
    /// removes the global mouse hook in the window).
    /// </summary>
    private void SetRevealOnCtrlClick(bool enabled)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.RevealOnCtrlClick = enabled;
        _settingsStore.Save(_settings);

        (_window as MainWindow)?.ApplyRevealOnCtrlClick();
    }

    /// <summary>
    /// Saves the keyboard/mouse combination for revealing. The mouse hook reads the values straight from the
    /// settings on every click, so saving is enough – no reinstallation of the hook is needed.
    /// </summary>
    private void SetRevealGesture(RevealModifierKeys modifiers, RevealMouseButton button)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.RevealModifiers = modifiers;
        _settings.RevealMouseButton = button;
        _settingsStore.Save(_settings);
    }

    /// <summary>Stores the compact-layout flag, saves it and re-renders the running tile list.</summary>
    private void SetCompactMode(bool enabled)
    {
        if (_settings is null || _settingsStore is null || _viewModel is null)
        {
            return;
        }

        _settings.CompactMode = enabled;
        _settingsStore.Save(_settings);
        _viewModel.ApplyCompactMode();
    }

    /// <summary>Stores the click-through enable flag, saves it and (un)installs the keyboard hook.</summary>
    private void SetClickThroughEnabled(bool enabled)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.ClickThroughEnabled = enabled;
        _settingsStore.Save(_settings);
        (_window as MainWindow)?.ApplyClickThrough();
    }

    /// <summary>Stores the click-through hold combination and saves it (the hook reads it live).</summary>
    private void SetClickThroughGesture(RevealModifierKeys modifiers, Key key)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.ClickThroughModifiers = modifiers;
        _settings.ClickThroughKey = key;
        _settingsStore.Save(_settings);
    }

    // ===================== Quick switcher (global hotkey) =====================

    /// <summary>
    /// Registers the hotkey from the settings, or releases it when the feature is off. Returns whether it is
    /// active – false also when another application already holds the combination.
    /// </summary>
    private bool ApplyQuickSwitcherHotkey()
    {
        if (_hotkey is null || _settings is null)
        {
            return false;
        }

        if (!_settings.QuickSwitcherEnabled)
        {
            _hotkey.Unregister();
            return false;
        }

        return _hotkey.Register(_settings.QuickSwitcherModifiers, _settings.QuickSwitcherKey);
    }

    private bool SetQuickSwitcherEnabled(bool enabled)
    {
        if (_settings is null || _settingsStore is null)
        {
            return false;
        }

        _settings.QuickSwitcherEnabled = enabled;
        _settingsStore.Save(_settings);
        return ApplyQuickSwitcherHotkey();
    }

    private bool SetQuickSwitcherGesture(RevealModifierKeys modifiers, Key key)
    {
        if (_settings is null || _settingsStore is null)
        {
            return false;
        }

        // Stored even when another app holds it: the settings show the hint, and the user picks another one.
        _settings.QuickSwitcherModifiers = modifiers;
        _settings.QuickSwitcherKey = key;
        _settingsStore.Save(_settings);
        return ApplyQuickSwitcherHotkey();
    }

    private void SuspendQuickSwitcherHotkey(bool suspend)
    {
        if (suspend)
        {
            _hotkey?.Unregister();
        }
        else
        {
            ApplyQuickSwitcherHotkey();
        }
    }

    /// <summary>Opens the overlay, or closes it when the hotkey is pressed again while it is open.</summary>
    private void ToggleQuickSwitcher()
    {
        if (_viewModel is null)
        {
            return;
        }

        if (_quickSwitcher is not null)
        {
            _quickSwitcher.Close();
            return;
        }

        var viewModel = new QuickSwitcherViewModel(
            _viewModel.RankForQuickSwitcher,
            item => _viewModel.OpenWorkspaceCommand.Execute(item));
        _quickSwitcher = new QuickSwitcherWindow(viewModel);
        _quickSwitcher.Closed += (_, _) => _quickSwitcher = null;
        _quickSwitcher.Show();
    }

    /// <summary>
    /// Opens the settings dialog next to the main window. If it is already open, it is only brought to the
    /// foreground (no second instance).
    /// </summary>
    private void ShowSettings()
    {
        if (_settings is null || _settingsStore is null || _window is null
            || _viewModel is null || _autostartManager is null)
        {
            return;
        }

        // If the window is hidden at the edge, reveal it first – otherwise the dialog would appear next to the
        // narrow tab at the screen edge (i.e. in the wrong place). Auto-hide is suppressed so the window stays
        // visible while the dialog is open.
        _window.Show();
        (_window as MainWindow)?.SetAutoHideSuspended(true);

        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var actions = new SettingsActions(
            GetAutostart: _autostartManager.IsEnabled,
            SetAutostart: enabled => TrySetAutostart(_autostartManager, enabled),
            SetTheme: SetThemePreference,
            SetTopmost: SetWindowTopmost,
            SetAutoHide: SetAutoHide,
            SetHideSide: SetHideSide,
            SetDisplayMonitor: SetDisplayMonitor,
            SetTaskbarMode: SetTaskbarMode,
            SetRevealOnCtrlClick: SetRevealOnCtrlClick,
            SetRevealGesture: SetRevealGesture,
            SetCompactMode: SetCompactMode,
            SetClickThroughEnabled: SetClickThroughEnabled,
            SetClickThroughGesture: SetClickThroughGesture,
            SetQuickSwitcherEnabled: SetQuickSwitcherEnabled,
            SetQuickSwitcherGesture: SetQuickSwitcherGesture,
            SuspendQuickSwitcherHotkey: SuspendQuickSwitcherHotkey,
            IsQuickSwitcherHotkeyActive: () => _hotkey?.IsRegistered ?? false,
            ApplyOpacity: ApplyOpacity,
            // Folder added/removed -> reload the workspaces. The list height stays deliberately constant
            // (frozen), the list scrolls when there are more entries.
            Rescan: () => _viewModel.RescanWorkspaces(),
            ApplyScanSettings: () => _viewModel.ApplyScanSettings(),
            ApplyRefreshInterval: () => _viewModel.ApplyRefreshInterval(),
            ApplyScanInterval: () => _viewModel.ApplyScanInterval(),
            ApplyLayout: () => (_window as ISwitcherWindow)?.ApplyLayout(),
            ResetAll: ResetSettings);

        var viewModel = new SettingsViewModel(_settings, _settingsStore, actions);
        _settingsWindow = new SettingsWindow(viewModel, _window);
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            // A capture interrupted by closing the dialog must not leave the hotkey released.
            ApplyQuickSwitcherHotkey();
            // Dialog closed -> allow auto-hide again (hides if the mouse is not on the window).
            (_window as MainWindow)?.SetAutoHideSuspended(false);
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// <summary>
    /// Opens the about dialog (version, manufacturer, website, copyright). Behaves like the settings dialog:
    /// reveal the window, suppress auto-hide, couple the dialog to the main window.
    /// </summary>
    private void ShowAbout()
    {
        if (_window is null)
        {
            return;
        }

        // The about dialog stays hidden on managed hosts; only unmanaged installs open it.
        if (RuntimeEnvironment.IsManagedHost())
        {
            return;
        }

        // As with the settings: reveal a hidden window first, pause auto-hide.
        _window.Show();
        (_window as MainWindow)?.SetAutoHideSuspended(true);

        if (_aboutWindow is not null)
        {
            _aboutWindow.Activate();
            return;
        }

        _aboutWindow = new AboutWindow(new AboutViewModel(), _window);
        _aboutWindow.Closed += (_, _) =>
        {
            _aboutWindow = null;
            (_window as MainWindow)?.SetAutoHideSuspended(false);
        };
        _aboutWindow.Show();
        _aboutWindow.Activate();
    }

    /// <summary>Applies the opacity to the running window (clamped to the valid range).</summary>
    private void ApplyOpacity(double opacity)
    {
        if (_window is not null)
        {
            _window.Opacity = Math.Clamp(opacity, 0.3, 1.0);
        }
    }

    /// <summary>Applies the chosen theme preference, saves it and applies the scheme immediately.</summary>
    private void SetThemePreference(ThemePreference preference)
    {
        if (_settings is null || _settingsStore is null)
        {
            return;
        }

        _settings.Theme = preference;
        _settingsStore.Save(_settings);
        ThemeManager.SetPreference(preference);
    }

    /// <summary>
    /// After confirmation, resets all settings and the window position to the shipping state and applies them
    /// immediately to the running window.
    /// </summary>
    private void ResetSettings()
    {
        if (_settings is null || _settingsStore is null || _window is null || _viewModel is null)
        {
            return;
        }

        MessageBoxResult answer = MessageBox.Show(
            Loc.T("Dialog.Reset.Message"),
            Loc.T("App.Title"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
        {
            return;
        }

        _settings.ResetToDefaults();
        _settingsStore.Save(_settings);

        ThemeManager.SetPreference(_settings.Theme);
        ApplyQuickSwitcherHotkey();

        // Reset can change the display mode -> establish the matching window type before applying.
        EnsureWindowMatchesMode();

        (_window as ISwitcherWindow)?.ResetToDefaults();
        _viewModel.RescanWorkspaces();
        _window?.Show();
        _window?.Activate();
    }

    /// <summary>
    /// Returns the currently visible workspaces as tray menu entries in display order (favorites and open
    /// ones first). A click opens or activates the respective workspace.
    /// </summary>
    private IReadOnlyList<TrayWorkspaceItem> GetTrayWorkspaces()
    {
        if (_viewModel is null)
        {
            return [];
        }

        return _viewModel.Workspaces
            .Select(item => new TrayWorkspaceItem(
                item.DisplayName,
                item.IsRunning,
                () => _viewModel.OpenWorkspaceCommand.Execute(item)))
            .ToList();
    }

    /// <summary>Keeps the tray icon in sync with the number of open workspaces.</summary>
    private void OnRunningCountChanged(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _trayIcon?.Update(_viewModel.RunningCount);
        }
    }

    /// <summary>Brings the window to the foreground (from the tray).</summary>
    private void ShowWindow()
    {
        if (_window is null)
        {
            return;
        }

        _window.Show();
        (_window as MainWindow)?.RevealFromAutoHide();
        _window.Activate();

        // When deliberately showing from the tray, jump straight into the search box (launcher flow).
        (_window as MainWindow)?.FocusSearch();
    }

    /// <summary>Releases the tray icon and theme listener on exit.</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.RunningCountChanged -= OnRunningCountChanged;
        }

        ThemeManager.Shutdown();
        _hotkey?.Dispose();
        _trayIcon?.Dispose();
        base.OnExit(e);
    }
}
