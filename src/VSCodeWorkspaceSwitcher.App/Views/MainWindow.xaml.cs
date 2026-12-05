using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.App.ViewModels;
using VSCodeWorkspaceSwitcher.Core.Display;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// The freely placeable desktop window (borderless, movable), anchored at the bottom above the taskbar.
/// Position/anchoring logic is modeled on the token monitor widget.
/// </summary>
public partial class MainWindow : Window, ISwitcherWindow
{
    private readonly MainViewModel _viewModel;
    private readonly AppSettings _settings;
    private readonly AppSettingsStore _settingsStore;
    private readonly Action? _showSettings;
    private readonly Action? _showAbout;
    private readonly Action<bool>? _setAutoHide;
    private bool _positionRestored;

    /// <summary>Minimum gap of the window's bottom edge to the taskbar (or the work area edge).</summary>
    private const double BottomMargin = 20;

    /// <summary>
    /// Desired bottom edge of the window (device-independent pixels), unclamped. The window is anchored at the
    /// bottom and grows upward. For display it is clamped to the work area; the unclamped desired value is
    /// always what gets saved.
    /// </summary>
    private double? _anchorBottom;

    // State for drag-to-sort (starts on the grip symbol).
    private Point _dragStartPoint;
    private WorkspaceItemViewModel? _dragItem;
    private WorkspaceGroupViewModel? _dragGroup;
    private bool _isDragging;

    /// <summary>Gap between this window and the token monitor window when stacking.</summary>
    private const double StackGap = 10;

    /// <summary>Whether the window is currently stacked over the visible token monitor window.</summary>
    private bool _stackedToToken;

    /// <summary>Last known bottom edge of the token monitor window (DIP). If the monitor disappears, the app
    /// slides exactly to this spot – i.e. it adopts its position instead of the default anchor.</summary>
    private double? _lastTokenBottom;

    /// <summary>Last known right edge of the token monitor window (DIP). If the monitor disappears, the app
    /// aligns right to it – i.e. it adopts its gap to the right edge.</summary>
    private double? _lastTokenRight;

    /// <summary>Own window width (from XAML), reset to when unstacking.</summary>
    private double _ownWidth;

    // Periodically checks whether the token monitor window is visible, then stacks over it.
    private readonly DispatcherTimer _stackTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };

    // --- Auto-hide to the right screen edge ---

    /// <summary>Width of the visible tab that stays at the edge in the hidden state.</summary>
    private const double PeekWidth = 6;

    /// <summary>How close (in DIP) the cursor must come to the right edge to reveal the window.</summary>
    private const double EdgeTriggerWidth = 6;

    /// <summary>Buffer around the revealed window within which it stays open.</summary>
    private const double HideBuffer = 8;

    /// <summary>Delay before hiding after the cursor leaves the window (against flicker).</summary>
    private static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(400);

    /// <summary>Duration of the reveal/hide animation (sliding the left edge).</summary>
    private const int SlideMs = 340;

    /// <summary>Is a slide animation running? Then the stack timer must not set the left edge.</summary>
    private bool _isSliding;

    /// <summary>Generation of the current animation, so an outdated Completed handler has no lingering effect.</summary>
    private int _slideToken;

    // Polls the system-wide cursor position; separate from the stack timer, as it is needed far more often.
    private readonly DispatcherTimer _autoHideTimer = new() { Interval = TimeSpan.FromMilliseconds(75) };

    /// <summary>Whether the window is currently hidden at the edge.</summary>
    private bool _autoHidden;

    /// <summary>While true, the window stays revealed (e.g. while the settings dialog is open).</summary>
    private bool _autoHideSuspended;

    /// <summary>Left position where the window sits in the revealed state.</summary>
    private double _shownLeft;

    /// <summary>
    /// Device name of the monitor the window belongs to (null = primary). Starts with the setting, follows a
    /// manual drag for the running session.
    /// </summary>
    private string? _homeDeviceName;


    /// <summary>Time since the cursor left the revealed window (for the delay).</summary>
    private DateTime? _leftWindowAt;

    /// <summary>
    /// Creates the window with ViewModel and settings. <paramref name="showSettings"/> opens the settings
    /// dialog (called from the gear button in the header); null makes the button effectively non-functional
    /// (only for scenarios without a dialog, e.g. tests). <paramref name="setAutoHide"/> toggles hiding at the
    /// edge (called from the pin button); pinned = auto-hide off.
    /// <paramref name="showAbout"/> opens the about dialog (click on the version display).
    /// </summary>
    public MainWindow(MainViewModel viewModel, AppSettings settings, AppSettingsStore settingsStore, Action? showSettings = null, Action<bool>? setAutoHide = null, Action? showAbout = null)
    {
        _viewModel = viewModel;
        _settings = settings;
        _settingsStore = settingsStore;
        _showSettings = showSettings;
        _showAbout = showAbout;
        _setAutoHide = setAutoHide;

        InitializeComponent();
        DataContext = viewModel;

        _ownWidth = Width;
        _homeDeviceName = settings.DisplayMonitor;
        Topmost = settings.Topmost;
        Opacity = Math.Clamp(settings.Opacity, 0.3, 1.0);

        Loaded += OnLoaded;
        Closing += OnClosing;
        SizeChanged += OnSizeChanged;
        // A width change (e.g. while hidden) changes the clamping of the window inside the monitor.
        SizeChanged += (_, e) =>
        {
            if (e.WidthChanged && !_isSliding)
            {
                ApplySlideLeft(SlideLeft);
            }
        };
        ContentRendered += OnContentRendered;

        // React to work area changes (taskbar show/hide, resolution).
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyLayout();
        RestorePosition();
        _viewModel.Start();

        _stackTimer.Tick += (_, _) => UpdateStacking();
        UpdateStacking();
        _stackTimer.Start();

        _autoHideTimer.Tick += (_, _) => OnAutoHideTick();
        ApplyAutoHide(_settings.AutoHide);

        ApplyRevealOnCtrlClick();
        ApplyClickThrough();
        SyncPinState();
    }

    /// <summary>
    /// Keeps the state of the pin button in sync with the setting: pinned (pressed) = auto-hide off. Called
    /// after changes via the settings so the button does not go stale. Only sets
    /// <see cref="ToggleButton.IsChecked"/> programmatically – this deliberately raises no Click event.
    /// </summary>
    public void SyncPinState()
    {
        if (PinButton is not null)
        {
            PinButton.IsChecked = !_settings.AutoHide;
        }
    }

    /// <summary>Pin button: pinned disables hiding at the edge, released enables it again.</summary>
    private void OnTogglePin(object sender, RoutedEventArgs e) => _setAutoHide?.Invoke(PinButton.IsChecked != true);

    /// <summary>
    /// Applies reset settings to the running window (topmost, opacity, position) and resets the position
    /// anchor.
    /// </summary>
    public void ResetToDefaults()
    {
        // Dissolve the auto-hide state first so RestorePosition has a clean starting point.
        _autoHideTimer.Stop();
        _autoHidden = false;
        _leftWindowAt = null;

        Topmost = _settings.Topmost;
        Opacity = Math.Clamp(_settings.Opacity, 0.3, 1.0);

        _stackedToToken = false;
        _revealedAtCursor = false;
        _revealGraceUntil = null;
        Width = _ownWidth;
        _anchorBottom = null;
        _positionRestored = false;
        ApplyLayout();
        RestorePosition();
        UpdateStacking();
        ApplyAutoHide(_settings.AutoHide);
        ApplyRevealOnCtrlClick();
        ApplyClickThrough();
    }

    /// <summary>Whether the window hides/starts at the left edge (otherwise right). From the setting.</summary>
    private bool HideLeft => _settings.HideSide == HideSide.Left;

    /// <summary>
    /// Revealed target position of the left edge on the chosen side for a given window width.
    /// </summary>
    private double HomeLeft(Rect workArea, double width) =>
        HideLeft ? workArea.Left + BottomMargin : workArea.Right - width - BottomMargin;

    /// <summary>Left edge of the narrow tab in the hidden state on the chosen side.</summary>
    private double HiddenEdgeLeft(Rect workArea) =>
        HideLeft ? workArea.Left + PeekWidth - ActualWidth : workArea.Right - PeekWidth;

    /// <summary>
    /// Restores the remembered window position or places it at the bottom on the chosen side. The bottom edge
    /// is anchored.
    /// </summary>
    private void RestorePosition()
    {
        Rect workArea = GetWorkArea();

        // Deliberately always the default placement on the chosen side – a position moved by the user is
        // intentionally NOT restored across a restart.
        SlideLeft = HomeLeft(workArea, ActualWidth);

        _anchorBottom = workArea.Bottom - BottomMargin;

        EnsureOnScreen();
        ApplyAnchor();
        _positionRestored = true;
    }

    /// <summary>
    /// Checks whether the remembered position is still on a reachable monitor and otherwise resets it to the
    /// default placement, so the window does not end up invisibly off-screen.
    /// </summary>
    private void EnsureOnScreen()
    {
        double top = (_anchorBottom ?? SystemParameters.VirtualScreenHeight) - ActualHeight;
        var widget = new Rect(SlideLeft, top, ActualWidth, ActualHeight);
        var virtualScreen = new Rect(
            SystemParameters.VirtualScreenLeft,
            SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth,
            SystemParameters.VirtualScreenHeight);

        Rect visible = Rect.Intersect(widget, virtualScreen);

        bool enoughVisible = visible != Rect.Empty
            && visible.Width >= Math.Min(ActualWidth, 2 * BottomMargin)
            && visible.Height >= Math.Min(ActualHeight, 2 * BottomMargin);

        if (!enoughVisible)
        {
            Rect workArea = GetWorkArea();
            SlideLeft = HomeLeft(workArea, ActualWidth);
            _anchorBottom = workArea.Bottom - BottomMargin;
        }
    }

    /// <summary>Keeps the bottom edge constant in case the height becomes final on first render.</summary>
    private void OnContentRendered(object? sender, EventArgs e)
    {
        if (_positionRestored)
        {
            ApplyAnchor();
        }
    }

    /// <summary>Estimated height of a list entry (DIP) to convert „max entries" -> MaxHeight.</summary>
    private const double EntryHeight = 38;

    /// <summary>
    /// Applies the configurable layout values: fixed window height and the maximum height of the list of other
    /// windows. The workspace list deliberately fills all remaining space (grid row *) and only scrolls once
    /// the window is full – so no empty space remains below.
    /// </summary>
    public void ApplyLayout()
    {
        Height = _settings.WindowHeight;
        OtherWindowsScroll.MaxHeight = Math.Max(1, _settings.MaxOtherWindowEntries) * EntryHeight;

        if (_positionRestored)
        {
            ApplyAnchor();
        }
    }

    /// <summary>
    /// Sets <see cref="Window.Top"/> from the desired bottom edge and the current height. The bottom edge is
    /// clamped to the work area so the window does not slide behind the taskbar.
    /// </summary>
    private void ApplyAnchor()
    {
        if (_anchorBottom is double bottom)
        {
            double limit = GetWorkArea().Bottom - BottomMargin;
            Top = Math.Min(bottom, limit) - ActualHeight;
        }
    }

    /// <summary>
    /// Returns the work area (without the taskbar) of the home monitor, in device-independent pixels.
    /// Deliberately not the monitor the window currently lies on: hidden at an inner monitor edge, most of the
    /// window sits on the neighboring monitor, which would otherwise pull it over there.
    /// </summary>
    private Rect GetWorkArea() => HomeMonitor.GetWorkArea(this, _homeDeviceName);

    /// <summary>
    /// Logical left edge of the widget, including any part pushed beyond the monitor edge while hiding. All
    /// positioning and the slide animation go through this property instead of <see cref="Window.Left"/>.
    /// </summary>
    private static readonly DependencyProperty SlideLeftProperty = DependencyProperty.Register(
        nameof(SlideLeft), typeof(double), typeof(MainWindow),
        new PropertyMetadata(double.NaN, (d, e) => ((MainWindow)d).ApplySlideLeft((double)e.NewValue)));

    /// <inheritdoc cref="SlideLeftProperty"/>
    private double SlideLeft
    {
        get => (double)GetValue(SlideLeftProperty);
        set => SetValue(SlideLeftProperty, value);
    }

    /// <summary>
    /// Maps the logical left edge onto the real window: the window itself stays clamped inside the home
    /// monitor, only the content is shifted by the remainder. The window never reaches onto a neighboring
    /// monitor – otherwise Windows would move it into that monitor's DPI context (e.g. 150 % laptop next to a
    /// 125 % main monitor) and the tab would end up in the wrong place. Content shifted beyond the window bounds
    /// is cut off; the transparent rest of the layered window is click-through.
    /// </summary>
    private void ApplySlideLeft(double logicalLeft)
    {
        if (double.IsNaN(logicalLeft) || Content is not UIElement root)
        {
            return;
        }

        Rect workArea = GetWorkArea();
        double windowLeft = Math.Clamp(
            logicalLeft, workArea.Left, Math.Max(workArea.Left, workArea.Right - ActualWidth));

        if (Math.Abs(windowLeft - Left) > 0.01)
        {
            Left = windowLeft;
        }

        if (root.RenderTransform is not TranslateTransform shift)
        {
            shift = new TranslateTransform();
            root.RenderTransform = shift;
        }

        shift.X = logicalLeft - windowLeft;
    }

    /// <summary>
    /// Applies a changed monitor setting: adopts it as the new home monitor and places the window there
    /// (same path as a side change).
    /// </summary>
    public void ApplyDisplayMonitor()
    {
        _homeDeviceName = _settings.DisplayMonitor;
        ApplyHideSide();

        // The property callback does not fire for an unchanged value -> map onto the new monitor explicitly.
        ApplySlideLeft(SlideLeft);
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_positionRestored && e.PropertyName == nameof(SystemParameters.WorkArea))
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_stackedToToken)
                {
                    UpdateStacking();
                }
                else
                {
                    ApplyAnchor();
                }
            });
        }
    }

    /// <summary>
    /// Keeps the bottom edge constant when SizeToContent changes the height (dynamically shown/hidden list).
    /// Without this the window would grow downward from the fixed top and visually slide away.
    /// </summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (!_positionRestored || !e.HeightChanged)
        {
            return;
        }

        // When stacking, the token monitor is the reference edge; otherwise the own bottom anchor.
        if (_stackedToToken)
        {
            UpdateStacking();
        }
        else
        {
            ApplyAnchor();
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _stackTimer.Stop();
        _autoHideTimer.Stop();
        _viewModel.Stop();
        RemoveMouseHook();
        RemoveKeyboardHook();
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;

        // In the stacked or hidden state the current Left position is not the desired position -> keep the own
        // saved position.
        if (!_stackedToToken && !_autoHidden)
        {
            SavePosition();
        }
    }

    /// <summary>
    /// Allows moving the borderless window by dragging the header. After releasing, the new position is saved
    /// immediately.
    /// </summary>
    private void OnDragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed)
        {
            return;
        }

        DragMove();

        // The monitor the window was dropped on becomes its home for this session (the setting stays as is).
        // DragMove moved the real window directly -> take it over as the logical position.
        _homeDeviceName = HomeMonitor.CurrentDeviceName(this) ?? _homeDeviceName;
        BeginAnimation(SlideLeftProperty, null);
        _isSliding = false;
        double droppedLeft = Left;
        SlideLeft = droppedLeft;
        ApplySlideLeft(droppedLeft);

        // When stacking, the token monitor determines position and width – moving does nothing then (it snaps
        // back) and the own saved position stays untouched.
        if (_stackedToToken)
        {
            UpdateStacking();
            return;
        }

        _anchorBottom = Top + ActualHeight;
        ApplyAnchor();

        // The new left edge is also the revealed target position for auto-hide.
        if (!_autoHidden)
        {
            _shownLeft = SlideLeft;
        }

        SavePosition();
    }

    /// <summary>
    /// Saves the current window position. The unclamped desired bottom edge is saved, not the display position
    /// that may be clamped to the taskbar.
    /// </summary>
    private void SavePosition()
    {
        _settings.Left = SlideLeft;
        _settings.Bottom = _anchorBottom;
        _settingsStore.Save(_settings);
    }

    // The X only hides the window to the tray; real exit goes through the tray menu.
    private void OnClose(object sender, RoutedEventArgs e) => Hide();

    // Gear in the header: open the settings dialog directly from the widget.
    private void OnSettings(object sender, RoutedEventArgs e) => _showSettings?.Invoke();

    // Click on the version display in the header: open the about dialog.
    private void OnVersionClick(object sender, MouseButtonEventArgs e) => _showAbout?.Invoke();

    // --- Quick search (free-text filter with keyboard control) ---

    /// <summary>Puts the keyboard focus in the search box and selects its content (for the launcher flow).</summary>
    public void FocusSearch()
    {
        if (SearchBox is null)
        {
            return;
        }

        // Set after positioning/revealing, so the layout is done and the focus takes effect.
        Dispatcher.BeginInvoke(() =>
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
        }, DispatcherPriority.Input);
    }

    /// <summary>
    /// Keeps the keyboard selection in sync with the filtered list: with an active search preselect the top
    /// (best) match, otherwise clear the selection. Executed deferred so the filter (via the text binding) is
    /// already rebuilt.
    /// </summary>
    private void OnSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        bool hasQuery = !string.IsNullOrEmpty(SearchBox.Text);

        // With an active search, remove the grouping (and thus the section headers) so the matches appear flat
        // by match quality; restore it afterwards.
        SetGrouping(!hasQuery);

        Dispatcher.BeginInvoke(() =>
        {
            WorkspaceList.SelectedIndex = hasQuery && WorkspaceList.Items.Count > 0 ? 0 : -1;
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Toggles the grouping of the workspace list. With grouping disabled the section headers fall away and
    /// the list is flat (for the search).
    /// </summary>
    private void SetGrouping(bool grouped)
    {
        if (FindResource("WorkspacesView") is not CollectionViewSource view)
        {
            return;
        }

        if (grouped)
        {
            if (view.GroupDescriptions.Count == 0)
            {
                view.GroupDescriptions.Add(new PropertyGroupDescription("Group"));
            }
        }
        else
        {
            view.GroupDescriptions.Clear();
        }
    }

    /// <summary>Keyboard control in the search box: Enter opens, arrows select, Esc clears/releases focus.</summary>
    private void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                OpenSelectedOrTopMatch();
                e.Handled = true;
                break;
            case Key.Down:
                MoveSearchSelection(+1);
                e.Handled = true;
                break;
            case Key.Up:
                MoveSearchSelection(-1);
                e.Handled = true;
                break;
            case Key.Escape:
                if (!string.IsNullOrEmpty(SearchBox.Text))
                {
                    // First clear the search (the list shows everything again) …
                    SearchBox.Clear();
                }
                else
                {
                    // … with an already empty field release the focus; auto-hide/hover takes over as before.
                    Keyboard.ClearFocus();
                }

                e.Handled = true;
                break;
        }
    }

    /// <summary>Moves the keyboard selection in the list and scrolls the entry into the visible area.</summary>
    private void MoveSearchSelection(int delta)
    {
        int count = WorkspaceList.Items.Count;
        if (count == 0)
        {
            return;
        }

        int index = WorkspaceList.SelectedIndex;
        index = index < 0 ? 0 : Math.Clamp(index + delta, 0, count - 1);
        WorkspaceList.SelectedIndex = index;
        WorkspaceList.ScrollIntoView(WorkspaceList.SelectedItem);
    }

    /// <summary>
    /// Opens the workspace marked via the arrow keys, otherwise the top (best) match, and clears the search
    /// afterwards.
    /// </summary>
    private void OpenSelectedOrTopMatch()
    {
        var item = (WorkspaceList.SelectedItem
            ?? (WorkspaceList.Items.Count > 0 ? WorkspaceList.Items[0] : null)) as WorkspaceItemViewModel;
        if (item is null)
        {
            return;
        }

        _viewModel.OpenWorkspaceCommand.Execute(item);
        SearchBox.Clear();
    }

    // --- Workspace interaction (open, sort, rename, hide/show) ---

    /// <summary>Clicking the tile opens the workspace – except while editing or dragging.</summary>
    private void OnTileClick(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging || ItemFrom(sender) is not WorkspaceItemViewModel item || item.IsEditing)
        {
            return;
        }

        _viewModel.OpenWorkspaceCommand.Execute(item);
    }

    /// <summary>Remembers the item to drag; prevents the grip from opening the tile.</summary>
    private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
    {
        // Sorting only in normal mode – with hidden ones shown the order would be ambiguous.
        if (_viewModel.ShowHidden)
        {
            return;
        }

        _dragItem = ItemFrom(sender);
        _dragStartPoint = e.GetPosition(null);
        e.Handled = true;
    }

    /// <summary>Remembers the group to drag; prevents the grip click from toggling the section.</summary>
    private void OnGroupGripMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (GroupFrom(sender) is not { IsUngrouped: false } group)
        {
            return;
        }

        _dragGroup = group;
        _dragStartPoint = e.GetPosition(null);
    }

    /// <summary>Starts dragging (tile or group) once the mouse has moved far enough.</summary>
    private void OnListPreviewMouseMove(object sender, MouseEventArgs e)
    {
        object? payload = (object?)_dragItem ?? _dragGroup;
        if (payload is null || _isDragging || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Vector diff = e.GetPosition(null) - _dragStartPoint;
        if (Math.Abs(diff.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(diff.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _isDragging = true;
        DragDrop.DoDragDrop(WorkspaceList, payload, DragDropEffects.Move);
        _isDragging = false;
        _dragItem = null;
        _dragGroup = null;
    }

    /// <summary>Discards a started but not dragged grip click.</summary>
    private void OnListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _dragItem = null;
        _dragGroup = null;
    }

    /// <summary>
    /// Sorts the dragged item in at the position of the target item, or – when a group is dragged – moves the
    /// group onto the section it was dropped on (header or any of its tiles).
    /// </summary>
    private void OnListDrop(object sender, DragEventArgs e)
    {
        if (_dragGroup is not null)
        {
            if (GroupFrom(e.OriginalSource) is { IsUngrouped: false } targetGroup && targetGroup != _dragGroup)
            {
                _viewModel.MoveGroup(_dragGroup, targetGroup);
            }

            return;
        }

        if (_dragItem is null || ItemFrom(e.OriginalSource) is not WorkspaceItemViewModel target || target == _dragItem)
        {
            return;
        }

        _viewModel.MoveWorkspace(_dragItem, target);
    }

    /// <summary>Runs the action with the workspace item from the clicked menu entry, if present.</summary>
    private void WithWorkspaceItem(object sender, Action<WorkspaceItemViewModel> action)
    {
        if (ItemFrom(sender) is WorkspaceItemViewModel item)
        {
            action(item);
        }
    }

    private void OnMenuOpen(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.OpenWorkspaceCommand.Execute);

    private void OnOpenInSubmenuOpened(object sender, RoutedEventArgs e) =>
        QuickActionsMenu.OnSubmenuOpened(sender, e, _viewModel, ItemFrom);

    private void OnMenuPin(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.PinWorkspace);

    private void OnMenuFetch(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, item => _ = _viewModel.FetchAsync(item));

    private void OnMenuPull(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, item => _ = _viewModel.PullAsync(item));

    /// <summary>Click on the ↓ badge pulls; handled so the tile's own click (open workspace) does not fire.</summary>
    private void OnBehindBadgeClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_isDragging)
        {
            WithWorkspaceItem(sender, item => _ = _viewModel.PullAsync(item));
        }
    }

    private void OnMenuToggleFetchOnStart(object sender, RoutedEventArgs e) =>
        WithWorkspaceItem(sender, item => _viewModel.SetFetchOnStart(item, !item.FetchOnStart));

    /// <summary>
    /// Click on the ⤓ fetch symbol fetches now (a login window is allowed, so a failed start fetch can be fixed with
    /// one click); handled so the tile's own click (open workspace) does not fire.
    /// </summary>
    private void OnFetchSymbolClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!_isDragging)
        {
            WithWorkspaceItem(sender, item => _ = _viewModel.FetchAsync(item));
        }
    }

    private void OnMenuUnpin(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.UnpinWorkspace);

    private void OnMenuRename(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.BeginRename);

    private void OnMenuResetName(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.ResetName);

    private void OnMenuHide(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.HideWorkspace);

    private void OnMenuShow(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.ShowWorkspace);

    /// <summary>
    /// Opens a color picker dialog (WinForms, as the only system dialog available) and applies the chosen
    /// color as the manual tile color. The current color is pre-filled as the initial value.
    /// </summary>
    private void OnMenuSetColor(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, item =>
    {
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            AnyColor = true,
        };

        if (item.ColorBrush is System.Windows.Media.SolidColorBrush current)
        {
            dialog.Color = System.Drawing.Color.FromArgb(current.Color.R, current.Color.G, current.Color.B);
        }

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            string hex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
            _viewModel.SetWorkspaceColor(item, hex);
        }
    });

    private void OnMenuResetColor(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.ResetWorkspaceColor);

    // --- Group assignment via the context menu ---

    /// <summary>
    /// Rebuilds the group submenu fresh on open: one entry per existing group (checked for the current
    /// assignment), below it „Neue Gruppe…", – if assigned – „Aus Gruppe entfernen" and a „Gruppe auflösen"
    /// submenu listing all groups (reachable even for groups without visible header, e.g. empty ones).
    /// </summary>
    private void OnGroupSubmenuOpened(object sender, RoutedEventArgs e)
    {
        // SubmenuOpened bubbles: opening the nested „Gruppe auflösen" submenu must not rebuild (and thereby
        // close) this menu.
        if (!ReferenceEquals(e.OriginalSource, sender))
        {
            return;
        }

        if (sender is not MenuItem menu || ItemFrom(menu) is not WorkspaceItemViewModel item)
        {
            return;
        }

        menu.Items.Clear();

        foreach (WorkspaceGroupViewModel group in _viewModel.Groups)
        {
            WorkspaceGroupViewModel captured = group;
            var entry = new MenuItem
            {
                Header = group.DisplayName,
                IsChecked = string.Equals(item.GroupId, group.Id, StringComparison.Ordinal),
            };
            entry.Click += (_, _) => _viewModel.AssignToGroup(item, captured);
            menu.Items.Add(entry);
        }

        if (_viewModel.Groups.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        var create = new MenuItem { Header = Loc.T("Ctx.Group.New") };
        create.Click += (_, _) =>
        {
            string? name = GroupNameDialog.Ask(this, Loc.T("Dialog.Group.NewPrompt"));
            if (name is not null)
            {
                _viewModel.CreateGroupAndAssign(item, name);
            }
        };
        menu.Items.Add(create);

        if (item.GroupId is not null)
        {
            var remove = new MenuItem { Header = Loc.T("Ctx.Group.RemoveFrom") };
            remove.Click += (_, _) => _viewModel.RemoveFromGroup(item);
            menu.Items.Add(remove);
        }

        if (_viewModel.Groups.Count > 0)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(BuildDissolveSubmenu());
        }
    }

    /// <summary>Builds the „Gruppe auflösen" submenu with one entry per existing group.</summary>
    private MenuItem BuildDissolveSubmenu()
    {
        var dissolve = new MenuItem { Header = Loc.T("Ctx.Group.Dissolve") };
        foreach (WorkspaceGroupViewModel group in _viewModel.Groups)
        {
            WorkspaceGroupViewModel captured = group;
            var entry = new MenuItem { Header = group.DisplayName };
            entry.Click += (_, _) => _viewModel.DeleteGroup(captured);
            dissolve.Items.Add(entry);
        }

        return dissolve;
    }

    /// <summary>
    /// Updates the group actions when the group header menu opens: „Alle öffnen" names how many are still
    /// closed, and both entries are disabled when there is nothing to do.
    /// </summary>
    private void OnGroupMenuOpened(object sender, RoutedEventArgs e)
    {
        if (sender is not ContextMenu menu || GroupFrom(menu.PlacementTarget) is not WorkspaceGroupViewModel group
            || group.IsUngrouped)
        {
            return;
        }

        int closed = _viewModel.CountClosedInGroup(group);
        int running = _viewModel.CountRunningInGroup(group);

        foreach (MenuItem entry in menu.Items.OfType<MenuItem>())
        {
            switch (entry.Tag as string)
            {
                case "OpenAll":
                    entry.Header = closed > 0 ? Loc.T("Group.OpenAll.Closed", closed) : Loc.T("Group.OpenAll");
                    entry.IsEnabled = closed > 0;
                    break;
                case "BringToFront":
                    entry.IsEnabled = running > 0;
                    break;
            }
        }
    }

    /// <summary>Opens all not yet open workspaces of the group.</summary>
    private void OnGroupOpenAll(object sender, RoutedEventArgs e)
    {
        if (GroupFrom(sender) is WorkspaceGroupViewModel group)
        {
            _viewModel.OpenAllInGroup(group);
        }
    }

    /// <summary>Brings all open workspaces of the group to the front.</summary>
    private void OnGroupBringToFront(object sender, RoutedEventArgs e)
    {
        if (GroupFrom(sender) is WorkspaceGroupViewModel group)
        {
            _viewModel.BringGroupToFront(group);
        }
    }

    /// <summary>Renames the group from the context menu of the group header.</summary>
    private void OnGroupRename(object sender, RoutedEventArgs e)
    {
        if (GroupFrom(sender) is not WorkspaceGroupViewModel group)
        {
            return;
        }

        string? name = GroupNameDialog.Ask(this, Loc.T("Dialog.Group.RenamePrompt"), group.DisplayName);
        if (name is not null)
        {
            _viewModel.RenameGroup(group, name);
        }
    }

    /// <summary>Dissolves the group from the context menu of the group header (workspaces are kept).</summary>
    private void OnGroupDelete(object sender, RoutedEventArgs e)
    {
        if (GroupFrom(sender) is WorkspaceGroupViewModel group)
        {
            _viewModel.DeleteGroup(group);
        }
    }

    /// <summary>
    /// Returns the group VM from the DataContext of an element. In the group header the DataContext is a
    /// <see cref="CollectionViewGroup"/> whose <see cref="CollectionViewGroup.Name"/> is the group VM.
    /// </summary>
    private static WorkspaceGroupViewModel? GroupFrom(object source)
    {
        DependencyObject? current = source as DependencyObject;
        while (current is not null)
        {
            if (current is FrameworkElement { DataContext: { } context })
            {
                if (context is WorkspaceGroupViewModel group)
                {
                    return group;
                }

                if (context is CollectionViewGroup { Name: WorkspaceGroupViewModel named })
                {
                    return named;
                }
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>Focuses the inline TextBox as soon as it becomes visible, and selects the text.</summary>
    private void OnRenameBoxVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBox box)
        {
            box.Focus();
            box.SelectAll();
        }
    }

    private void OnRenameBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (ItemFrom(sender) is not WorkspaceItemViewModel item)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            item.CommitRename();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            item.CancelRename();
            e.Handled = true;
        }
    }

    private void OnRenameBoxLostFocus(object sender, RoutedEventArgs e)
    {
        if (ItemFrom(sender) is WorkspaceItemViewModel item)
        {
            item.CommitRename();
        }
    }

    /// <summary>Returns the workspace item from the DataContext of an element (searched upward if needed).</summary>
    private static WorkspaceItemViewModel? ItemFrom(object source)
    {
        DependencyObject? current = source as DependencyObject;
        while (current is not null)
        {
            if (current is FrameworkElement { DataContext: WorkspaceItemViewModel item })
            {
                return item;
            }

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    /// <summary>
    /// Scrolls the overlay ScrollViewer with the mouse wheel. Needed because the overlay scrollbar lies over
    /// the content and the wheel event would otherwise be swallowed over it (or the ListBox-internal
    /// ScrollViewer). PreviewMouseWheel tunnels here first.
    /// </summary>
    private void OnOverlayScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer viewer && viewer.ScrollableHeight > 0)
        {
            // e.Delta is a multiple of 120 per notch; use it directly as a pixel offset.
            viewer.ScrollToVerticalOffset(viewer.VerticalOffset - e.Delta);
            e.Handled = true;
        }
    }

    // --- Auto-hide to the right screen edge ---

    /// <summary>
    /// Enables or disables hiding at the edge. Stacking over the token monitor stays active: in the revealed
    /// state the window still sits over the token monitor, only when hidden it moves to the side. When
    /// disabling, it is pulled back in (if hidden).
    /// </summary>
    public void ApplyAutoHide(bool enabled)
    {
        if (!_positionRestored)
        {
            return;
        }

        if (enabled)
        {
            _shownLeft = SlideLeft;
            _leftWindowAt = null;
            _autoHideTimer.Start();
            OnAutoHideTick();
        }
        else
        {
            _autoHideTimer.Stop();
            _revealedAtCursor = false;
            _revealGraceUntil = null;
            RevealFromAutoHide();
            _leftWindowAt = null;
        }
    }

    /// <summary>
    /// Applies a changed hide/start side immediately: dissolves stacking/hiding, places the window on the new
    /// side and sets up token coupling and auto-hide afresh.
    /// </summary>
    public void ApplyHideSide()
    {
        if (!_positionRestored)
        {
            return;
        }

        // Dissolve a running animation and special states so the replacement placement takes effect cleanly.
        BeginAnimation(SlideLeftProperty, null);
        _isSliding = false;
        _autoHidden = false;
        _leftWindowAt = null;
        _stackedToToken = false;
        _revealedAtCursor = false;
        _revealGraceUntil = null;
        _lastTokenBottom = null;
        _lastTokenRight = null;

        Rect workArea = GetWorkArea();
        Width = _ownWidth;
        SlideLeft = HomeLeft(workArea, ActualWidth);
        _shownLeft = SlideLeft;
        _anchorBottom = workArea.Bottom - BottomMargin;
        ApplyAnchor();

        // Set up token coupling (only for Right) and auto-hide afresh.
        UpdateStacking();
        ApplyAutoHide(_settings.AutoHide);
    }

    /// <summary>
    /// Pulls the window back in (if hidden) and restores the regular foreground state. Also used by the tray
    /// command „Anzeigen" so the window does not stay hidden at the edge.
    /// </summary>
    public void RevealFromAutoHide()
    {
        if (!_autoHidden)
        {
            return;
        }

        _autoHidden = false;
        Topmost = true;

        // Set width/height/target position (possibly over the token monitor), but slide the left edge in
        // animated instead of jumping hard.
        UpdateStacking(applyLeft: false);
        AnimateLeftTo(_shownLeft);
    }

    /// <summary>
    /// Suppresses or reactivates automatic hiding. When suppressing, it is revealed immediately (if hidden) –
    /// used so the window stays visible while the settings dialog is open. When reactivating, the auto-hide
    /// tick takes over again (hides if the mouse is away).
    /// </summary>
    public void SetAutoHideSuspended(bool suspended)
    {
        _autoHideSuspended = suspended;

        if (suspended)
        {
            RevealFromAutoHide();
        }
    }

    /// <summary>
    /// On every tick, checks the system-wide cursor position: when hidden it is pulled in at the edge, when
    /// revealed it is pushed out again after a short delay once the cursor leaves the window.
    /// </summary>
    private void OnAutoHideTick()
    {
        if (!_positionRestored || !GetCursorPos(out POINT raw))
        {
            return;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        var cursor = new Point(raw.X / dpi.DpiScaleX, raw.Y / dpi.DpiScaleY);
        Rect workArea = GetWorkArea();

        if (_autoHidden)
        {
            // Reveal as soon as the cursor touches the edge of the chosen side at window height.
            if (IsInEdgeTrigger(cursor, workArea))
            {
                RevealFromAutoHide();
            }

            return;
        }

        // Hiding is suppressed (e.g. open settings dialog) -> keep revealed.
        if (_autoHideSuspended)
        {
            _leftWindowAt = null;
            return;
        }

        // After a Ctrl+click reveal the mouse sits right at the window edge; keep it open briefly so the
        // cursor can be moved into the window without it hiding again immediately.
        if (_revealGraceUntil is DateTime grace && DateTime.UtcNow < grace)
        {
            _leftWindowAt = null;
            return;
        }

        // Stay open while the cursor is over the window (with buffer) or still in the edge trigger zone, or
        // while the window is active (typing in the rename field, open menu). The edge zone must count, since
        // the window jumps away from the edge when revealed – otherwise a flicker loop when the mouse stays on
        // the tab.
        var windowRect = new Rect(SlideLeft, Top, ActualWidth, ActualHeight);
        windowRect.Inflate(HideBuffer, HideBuffer);

        if (windowRect.Contains(cursor) || IsInEdgeTrigger(cursor, workArea) || IsActive)
        {
            _leftWindowAt = null;
            return;
        }

        // Hide with a delay so a brief leave does not pull in immediately.
        _leftWindowAt ??= DateTime.UtcNow;
        if (DateTime.UtcNow - _leftWindowAt >= HideDelay)
        {
            HideToAutoHide(workArea);
        }
    }

    /// <summary>
    /// Whether the cursor touches the reveal zone on the chosen side (at window height). The same zone
    /// triggers the reveal and keeps the window open while the mouse lingers there.
    /// </summary>
    private bool IsInEdgeTrigger(Point cursor, Rect workArea)
    {
        // Bounded on both sides: at an inner monitor edge the cursor can move on to the neighboring monitor,
        // which must not count as touching the edge.
        bool atEdge = HideLeft
            ? cursor.X >= workArea.Left && cursor.X <= workArea.Left + EdgeTriggerWidth
            : cursor.X <= workArea.Right && cursor.X >= workArea.Right - EdgeTriggerWidth;

        return atEdge && cursor.Y >= Top && cursor.Y <= Top + ActualHeight;
    }

    /// <summary>
    /// Pushes the window to the chosen side down to a narrow tab and takes back the temporary foreground
    /// status (topmost per setting).
    /// </summary>
    private void HideToAutoHide(Rect workArea)
    {
        Topmost = _settings.Topmost;
        _autoHidden = true;
        _leftWindowAt = null;
        _revealGraceUntil = null;

        // If the window came from the free Ctrl+click state (in the middle of the screen), jump directly to
        // the edge tab instead of gliding across the screen. Afterwards the stack timer takes over again.
        bool fromCursorReveal = _revealedAtCursor;
        _revealedAtCursor = false;

        // Reveal target position: normally the current position, but after a Ctrl+click reveal deliberately
        // the regular home position – otherwise the next hover reveal would open at the old mouse position.
        _shownLeft = fromCursorReveal ? HomeLeft(workArea, ActualWidth) : SlideLeft;

        if (fromCursorReveal)
        {
            // The Ctrl+click reveal set the bottom edge to mouse height. When hiding, pull the vertical anchor
            // back to the default bottom edge so the tab glides downward instead of sticking at the click
            // height. If the token monitor is visible, UpdateStacking stacks correctly over it again.
            _anchorBottom = workArea.Bottom - BottomMargin;
            ApplyAnchor();

            BeginAnimation(SlideLeftProperty, null);
            _isSliding = false;
            SlideLeft = HiddenEdgeLeft(workArea);

            UpdateStacking();
        }
        else
        {
            AnimateLeftTo(HiddenEdgeLeft(workArea));
        }
    }

    /// <summary>
    /// Glides the left window edge animated to <paramref name="target"/>. A running animation is cleanly taken
    /// over from the current (possibly currently animated) value, so a direction reversal mid-glide also stays
    /// smooth. The <see cref="_slideToken"/> prevents an outdated Completed handler from corrupting the result
    /// of a newer animation.
    /// </summary>
    private void AnimateLeftTo(double target)
    {
        if (Math.Abs(SlideLeft - target) < 0.5)
        {
            BeginAnimation(SlideLeftProperty, null);
            SlideLeft = target;
            _isSliding = false;
            return;
        }

        int token = ++_slideToken;
        _isSliding = true;

        var animation = new DoubleAnimation
        {
            To = target,
            Duration = TimeSpan.FromMilliseconds(SlideMs),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
        };

        animation.Completed += (_, _) =>
        {
            if (token != _slideToken)
            {
                return;
            }

            // Detach the animation and adopt the target value as a fixed base value so later direct setting of
            // Left takes effect again.
            BeginAnimation(SlideLeftProperty, null);
            SlideLeft = target;
            _isSliding = false;
        };

        BeginAnimation(SlideLeftProperty, animation);
    }

    // --- Global modifier+click to reveal (configurable, only in the hidden state) ---

    private const int WH_MOUSE_LL = 14;
    private const int WM_LBUTTONDOWN = 0x0201;
    private const int WM_RBUTTONDOWN = 0x0204;
    private const int WM_MBUTTONDOWN = 0x0207;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12; // Alt
    private const int VK_LWIN = 0x5B;
    private const int VK_RWIN = 0x5C;

    // Keep the delegate as a field so it is not collected by the GC (otherwise the hook callback crashes).
    private LowLevelMouseProc? _mouseProc;
    private nint _mouseHook;

    /// <summary>Grace period after a Ctrl+click reveal during which it does not hide.</summary>
    private static readonly TimeSpan RevealGrace = TimeSpan.FromMilliseconds(1500);

    /// <summary>How far inside the top-left corner the cursor sits on a Ctrl+click reveal (DIP).</summary>
    private const double CursorInset = 12;

    /// <summary>Time up to which it does not hide after a reveal (null = no grace period active).</summary>
    private DateTime? _revealGraceUntil;

    /// <summary>
    /// Whether the window currently sits freely at the mouse via Ctrl+click. While this holds, stacking over
    /// the token monitor rests, so the stack timer does not pull the window away from the mouse.
    /// </summary>
    private bool _revealedAtCursor;

    /// <summary>
    /// Installs or removes the global mouse hook per the setting. Without the option there is no system-wide
    /// overhead, since the hook is then not set at all.
    /// </summary>
    public void ApplyRevealOnCtrlClick()
    {
        if (_settings.RevealOnCtrlClick)
        {
            InstallMouseHook();
        }
        else
        {
            RemoveMouseHook();
        }
    }

    private void InstallMouseHook()
    {
        if (_mouseHook != 0)
        {
            return;
        }

        _mouseProc = MouseHookCallback;
        using Process current = Process.GetCurrentProcess();
        using ProcessModule module = current.MainModule!;
        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, GetModuleHandle(module.ModuleName), 0);
    }

    private void RemoveMouseHook()
    {
        if (_mouseHook == 0)
        {
            return;
        }

        UnhookWindowsHookEx(_mouseHook);
        _mouseHook = 0;
        _mouseProc = null;
    }

    // --- Hold a key combination to click „through" the window (mouse passes to the window behind) ---

    private const int WH_KEYBOARD_LL = 13;
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x20;

    // Keep the delegate alive (GC) just like the mouse hook.
    private LowLevelKeyboardProc? _keyboardProc;
    private nint _keyboardHook;
    private bool _clickThrough;
    private double _opacityBeforeClickThrough;

    /// <summary>
    /// Installs or removes the global keyboard hook per the setting. Without the option there is no system-wide
    /// overhead; when turning it off, any active click-through state is cleared so the window stays clickable.
    /// </summary>
    public void ApplyClickThrough()
    {
        if (_settings.ClickThroughEnabled)
        {
            InstallKeyboardHook();
        }
        else
        {
            RemoveKeyboardHook();
            SetClickThrough(false);
        }
    }

    private void InstallKeyboardHook()
    {
        if (_keyboardHook != 0)
        {
            return;
        }

        _keyboardProc = KeyboardHookCallback;
        using Process current = Process.GetCurrentProcess();
        using ProcessModule module = current.MainModule!;
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, GetModuleHandle(module.ModuleName), 0);
    }

    private void RemoveKeyboardHook()
    {
        if (_keyboardHook == 0)
        {
            return;
        }

        UnhookWindowsHookEx(_keyboardHook);
        _keyboardHook = 0;
        _keyboardProc = null;
    }

    /// <summary>
    /// Any key event may change the held combination, so re-evaluate on the UI thread. The hook only observes
    /// (it never swallows keys), so it always chains to the next hook.
    /// </summary>
    private nint KeyboardHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            Dispatcher.BeginInvoke(UpdateClickThroughFromKeys);
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    /// <summary>Sets click-through to match whether the configured hold combination is currently pressed.</summary>
    private void UpdateClickThroughFromKeys() =>
        SetClickThrough(_settings.ClickThroughEnabled && AreClickThroughKeysDown());

    /// <summary>
    /// True when all configured modifiers plus the main key are currently pressed. Requires at least one
    /// modifier and a main key – otherwise the combination is invalid.
    /// </summary>
    private bool AreClickThroughKeysDown()
    {
        RevealModifierKeys modifiers = _settings.ClickThroughModifiers;
        Key key = _settings.ClickThroughKey;
        if (modifiers == RevealModifierKeys.None || key == Key.None)
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Control) && !IsKeyDown(VK_CONTROL))
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Alt) && !IsKeyDown(VK_MENU))
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Shift) && !IsKeyDown(VK_SHIFT))
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Windows) && !IsKeyDown(VK_LWIN) && !IsKeyDown(VK_RWIN))
        {
            return false;
        }

        return IsKeyDown(KeyInterop.VirtualKeyFromKey(key));
    }

    /// <summary>
    /// Toggles the window's click-through style (<c>WS_EX_TRANSPARENT</c>) and gives visual feedback by dimming
    /// the window while it is active, so it is obvious the window is „pass-through".
    /// </summary>
    private void SetClickThrough(bool on)
    {
        if (on == _clickThrough)
        {
            return;
        }

        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0)
        {
            return;
        }

        _clickThrough = on;

        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        exStyle = on ? exStyle | WS_EX_TRANSPARENT : exStyle & ~WS_EX_TRANSPARENT;
        SetWindowLong(hwnd, GWL_EXSTYLE, exStyle);

        if (on)
        {
            _opacityBeforeClickThrough = Opacity;
            Opacity = Math.Min(Opacity, 0.45);
        }
        else
        {
            Opacity = _opacityBeforeClickThrough;
        }
    }

    /// <summary>
    /// Global mouse callback: in the hidden state the configured modifier+click is intercepted, reveals the
    /// widget at the mouse position and swallows the click (it does not reach the application underneath).
    /// </summary>
    private nint MouseHookCallback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0
            && _autoHidden
            && _settings.RevealOnCtrlClick
            && wParam == ExpectedButtonMessage()
            && AreRevealModifiersDown())
        {
            // Kick off the reveal asynchronously so the hook callback returns immediately; swallow the click.
            Dispatcher.BeginInvoke(RevealAtCursor);
            return 1;
        }

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    /// <summary>Returns the window message (WM_*BUTTONDOWN) for the configured mouse button.</summary>
    private nint ExpectedButtonMessage() => _settings.RevealMouseButton switch
    {
        RevealMouseButton.Right => WM_RBUTTONDOWN,
        RevealMouseButton.Middle => WM_MBUTTONDOWN,
        _ => WM_LBUTTONDOWN,
    };

    /// <summary>
    /// Checks whether all configured modifier keys are currently pressed. Without any set modifier the gesture
    /// is considered invalid (otherwise every click would be intercepted).
    /// </summary>
    private bool AreRevealModifiersDown()
    {
        RevealModifierKeys modifiers = _settings.RevealModifiers;
        if (modifiers == RevealModifierKeys.None)
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Control) && !IsKeyDown(VK_CONTROL))
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Alt) && !IsKeyDown(VK_MENU))
        {
            return false;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Shift) && !IsKeyDown(VK_SHIFT))
        {
            return false;
        }

        // Windows key: left or right counts.
        if (modifiers.HasFlag(RevealModifierKeys.Windows) && !IsKeyDown(VK_LWIN) && !IsKeyDown(VK_RWIN))
        {
            return false;
        }

        return true;
    }

    /// <summary>Whether the given virtual key is currently down (high bit of GetAsyncKeyState).</summary>
    private static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    /// <summary>
    /// Reveals the hidden widget at the current mouse position (top-left corner at the mouse, clamped to the
    /// work area). The regular auto-hide takes over hiding again afterwards.
    /// </summary>
    private void RevealAtCursor()
    {
        if (!_autoHidden || !GetCursorPos(out POINT raw))
        {
            return;
        }

        _autoHidden = false;
        _leftWindowAt = null;
        _stackedToToken = false;
        _revealedAtCursor = true;
        Topmost = true;

        // Show the own width (do not couple to the token monitor) – stacking rests meanwhile.
        Width = _ownWidth;

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        double cursorX = raw.X / dpi.DpiScaleX;
        double cursorY = raw.Y / dpi.DpiScaleY;
        Rect workArea = GetWorkArea();

        // Place the cursor minimally inside the top-left corner so it is surely within the window (otherwise a
        // small mouse move up/left would immediately count as „left").
        double left = Math.Clamp(cursorX - CursorInset, workArea.Left, Math.Max(workArea.Left, workArea.Right - ActualWidth));
        double top = Math.Clamp(cursorY - CursorInset, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - ActualHeight));

        BeginAnimation(SlideLeftProperty, null);
        _isSliding = false;
        SlideLeft = left;
        Top = top;
        _shownLeft = left;
        _anchorBottom = top + ActualHeight;

        // Keep it open briefly so the mouse can be moved into the window before auto-hide kicks in.
        _revealGraceUntil = DateTime.UtcNow + RevealGrace;

        // Deliberately NO Activate()/FocusSearch(): an active/focused window keeps OnAutoHideTick open
        // permanently (|| IsActive). This way it hides – like with the hover reveal – as soon as the mouse
        // leaves it. To search, you click into the field; the deliberate tray „Anzeigen" focuses directly.
    }

    // --- Stacking over the token monitor window ---

    /// <summary>
    /// Stacks the window over the visible token monitor window (own bottom edge just above its top edge). If
    /// the token monitor is not visible (hidden to the tray or exited), the window falls back to its own,
    /// saved anchoring.
    /// </summary>
    private void UpdateStacking(bool applyLeft = true)
    {
        if (!_positionRestored)
        {
            return;
        }

        // The window sits freely at the mouse (Ctrl+click reveal) -> do not stack over the token monitor,
        // otherwise the stack timer would immediately pull it away from the mouse position.
        if (_revealedAtCursor)
        {
            return;
        }

        Rect workArea = GetWorkArea();

        // With Side=Left the (right-hand) token monitor is deliberately ignored – no stacking.
        Rect token = Rect.Empty;
        // A token monitor on another monitor is no stacking target – otherwise it would pull the window away
        // from its home monitor.
        bool tokenFound = !HideLeft && TryGetTokenMonitorBounds(out token) && IsOnMonitor(token, workArea);
        bool tokenHidden = tokenFound && IsTokenHidden(token, workArea);

        if (tokenFound)
        {
            _stackedToToken = true;
            _lastTokenBottom = token.Bottom;
            _lastTokenRight = token.Right;

            // Always stack vertically just above the token monitor – even when it is itself hidden as a tab, so
            // the two tabs lie on top of each other at the edge.
            double desiredTop = Math.Max(token.Top - StackGap - ActualHeight, workArea.Top + 4);
            if (Math.Abs(Top - desiredTop) > 0.5)
            {
                Top = desiredTop;
            }

            if (!tokenHidden)
            {
                // Token revealed: stack over it, reveal target = left token edge. The width is deliberately NOT
                // adapted to the token – it stays constant (see _ownWidth) so the window does not jump when the
                // token monitor is hidden/revealed.
                if (Math.Abs(Width - _ownWidth) > 0.5)
                {
                    Width = _ownWidth;
                }

                _shownLeft = token.Left;
            }
            else
            {
                // Token itself at the tab: keep own width (do not stack onto the tab). As the reveal position
                // take the same right-aligned spot as the revealed token – not the old saved Left, which may
                // lie further left. As long as the token monitor runs, the switcher is coupled to its position.
                if (Math.Abs(Width - _ownWidth) > 0.5)
                {
                    Width = _ownWidth;
                }

                _shownLeft = HomeLeft(workArea, _ownWidth);
            }
        }
        else if (_stackedToToken)
        {
            // Token monitor exited/to tray -> back to own width and position.
            _stackedToToken = false;
            Width = _ownWidth;
            // Right-aligned to the freed token edge instead of the default gap to the edge – the app thus
            // adopts exactly the edge the token monitor had.
            _shownLeft = _lastTokenRight is double tokenRight
                ? tokenRight - _ownWidth
                : HomeLeft(workArea, _ownWidth);

            if (_lastTokenBottom is double tokenBottom)
            {
                // Adopt exactly the freed token bottom edge – deliberately WITHOUT the 20px minimum gap of
                // ApplyAnchor, so the app slides visually to exactly the spot of the token monitor. Only clamp
                // downward to the work area, not behind the taskbar.
                _anchorBottom = tokenBottom;
                Top = Math.Min(tokenBottom, workArea.Bottom) - ActualHeight;
            }
            else
            {
                ApplyAnchor();
            }

            if (!_autoHidden && applyLeft && !_isSliding)
            {
                SlideLeft = _shownLeft;
            }
        }

        // Track the left edge: hidden at the edge; over a *revealed* token follow its edge. If the token itself
        // is at the tab, the own reveal position stays. In pure normal operation (no auto-hide, no stack) Left
        // stays untouched.
        if (applyLeft && !_isSliding)
        {
            if (_autoHidden)
            {
                double edge = HiddenEdgeLeft(workArea);
                if (Math.Abs(SlideLeft - edge) > 0.5)
                {
                    SlideLeft = edge;
                }
            }
            else if (_stackedToToken && Math.Abs(SlideLeft - _shownLeft) > 0.5)
            {
                // As long as the token monitor runs (revealed OR at the tab), pull to the coupled target
                // position – also right after start, where RestorePosition still set the old saved Left.
                // _shownLeft is then right-aligned or the token edge.
                SlideLeft = _shownLeft;
            }
        }
    }

    /// <summary>
    /// Determines the dimensions (in device-independent pixels) of the visible token monitor window. Detection
    /// via the process "TokenMonitorForCcInWin.App" together with the window title "Token Monitor for CC in Win",
    /// so the tray menu and tooltips of the same process are not detected by mistake. Returns false when no
    /// visible (non-minimized) window is found.
    /// </summary>
    private bool TryGetTokenMonitorBounds(out Rect bounds)
    {
        bounds = Rect.Empty;

        // Stacking disabled or not configured -> no stacking target.
        if (!_settings.TokenMonitorStackingEnabled || string.IsNullOrWhiteSpace(_settings.TokenMonitorProcessName))
        {
            return false;
        }

        string expectedTitle = _settings.TokenMonitorWindowTitle;

        var tokenPids = new HashSet<int>();
        foreach (Process process in Process.GetProcessesByName(_settings.TokenMonitorProcessName))
        {
            try
            {
                tokenPids.Add(process.Id);
            }
            finally
            {
                process.Dispose();
            }
        }

        Rect? found = null;
        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out uint pid);

            // Deliberately check process AND window title: the tray context menu and tooltips are also visible
            // top-level windows of the token process, but do not carry the widget title. Without the title
            // condition the window would jump to the position of the menu.
            bool isToken = tokenPids.Contains((int)pid) && GetWindowTitle(handle) == expectedTitle;
            if (!isToken)
            {
                return true;
            }

            // Minimized windows report coordinates like -32000 -> ignore.
            if (GetWindowRect(handle, out RECT rect) && rect.Top > -10000 && rect.Bottom > rect.Top)
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(this);
                found = new Rect(
                    rect.Left / dpi.DpiScaleX,
                    rect.Top / dpi.DpiScaleY,
                    (rect.Right - rect.Left) / dpi.DpiScaleX,
                    (rect.Bottom - rect.Top) / dpi.DpiScaleY);
                return false;
            }

            return true;
        }, IntPtr.Zero);

        if (found is Rect value)
        {
            bounds = value;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the token monitor itself is hidden at the edge (only a narrow tab visible in the work area).
    /// Then its position is not suitable as a reveal stacking target – it is only coupled vertically above it,
    /// so the tabs lie on top of each other at the edge.
    /// </summary>
    private static bool IsTokenHidden(Rect token, Rect workArea)
    {
        double visibleWidth = Math.Min(token.Right, workArea.Right) - Math.Max(token.Left, workArea.Left);
        return visibleWidth < token.Width * 0.5;
    }

    /// <summary>Whether at least part of the token monitor (e.g. its peek tab) lies on the given work area.</summary>
    private static bool IsOnMonitor(Rect token, Rect workArea) =>
        MonitorSelection.ComputeHorizontalClip(token.Left, token.Width, workArea.Left, workArea.Right).Width > 0;

    private static string GetWindowTitle(IntPtr handle)
    {
        int length = GetWindowTextLength(handle);
        if (length == 0)
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(length + 1);
        GetWindowText(handle, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    private delegate nint LowLevelMouseProc(int nCode, nint wParam, nint lParam);

    private delegate nint LowLevelKeyboardProc(int nCode, nint wParam, nint lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelMouseProc callback, nint hMod, uint threadId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc callback, nint hMod, uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    private static extern nint CallNextHookEx(nint hook, int nCode, nint wParam, nint lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string moduleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr handle, out RECT rect);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder buffer, int maxCount);
}
