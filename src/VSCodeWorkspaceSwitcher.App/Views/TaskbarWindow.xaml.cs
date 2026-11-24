using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.ViewModels;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Elongated display variant: a borderless window that floats horizontally at the bottom screen edge
/// (right-aligned, with a configurable gap) above the taskbar. Shows the same workspaces and other VSCode
/// windows as <see cref="MainWindow"/> as a horizontal tile row. Auto-hide and token monitor stacking are
/// deliberately not provided in this mode.
/// </summary>
public partial class TaskbarWindow : Window, ISwitcherWindow
{
    private readonly MainViewModel _viewModel;
    private readonly AppSettings _settings;
    private readonly AppSettingsStore _settingsStore;
    private bool _positioned;

    /// <summary>Gap between the bar and the token monitor when anchoring to its left.</summary>
    private const double StackGap = 12;

    // Periodically checks whether the token monitor window is visible and anchors the bar to its left.
    private readonly DispatcherTimer _tokenTimer = new() { Interval = TimeSpan.FromMilliseconds(750) };

    /// <summary>Creates the elongated window with ViewModel and settings.</summary>
    public TaskbarWindow(MainViewModel viewModel, AppSettings settings, AppSettingsStore settingsStore)
    {
        _viewModel = viewModel;
        _settings = settings;
        _settingsStore = settingsStore;

        InitializeComponent();
        DataContext = viewModel;

        Topmost = settings.Topmost;
        Opacity = Math.Clamp(settings.Opacity, 0.3, 1.0);

        Loaded += OnLoaded;
        Closing += OnClosing;
        SizeChanged += OnSizeChanged;
        ContentRendered += (_, _) => Reposition();

        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Reposition();
        _positioned = true;
        _viewModel.Start();

        _tokenTimer.Tick += (_, _) => Reposition();
        _tokenTimer.Start();
    }

    /// <summary>
    /// Applies changed layout values (gaps) and repositions. Called by the settings dialog on close. The
    /// width follows dynamically and is set in <see cref="Reposition"/>.
    /// </summary>
    public void ApplyLayout() => Reposition();

    /// <summary>Applies reset settings (topmost, opacity, width/position).</summary>
    public void ResetToDefaults()
    {
        Topmost = _settings.Topmost;
        Opacity = Math.Clamp(_settings.Opacity, 0.3, 1.0);
        Reposition();
    }

    /// <summary>
    /// Places and sizes the bar. It always keeps its flat height fitted to the content. The width adapts
    /// dynamically to the monitor width (minus the side gaps). If the token monitor is shown, the bar is
    /// anchored to its left with a gap and its bottom edge aligned to it; otherwise it sits at the bottom
    /// above the taskbar and reaches to the right side gap.
    /// </summary>
    private void Reposition()
    {
        if (!IsLoaded && !_positioned)
        {
            return;
        }

        Rect workArea = GetWorkArea();

        double gap = _settings.TaskbarSideGap;
        double left = workArea.Left + gap;
        double top;
        double right;

        if (TokenMonitorLocator.TryGetBounds(_settings, this, out Rect token)
            && !TokenMonitorLocator.IsHidden(token, workArea))
        {
            // Anchor to the left of the token monitor, bottom edge aligned to it; own height kept.
            top = token.Bottom - ActualHeight;
            right = token.Left - StackGap;
        }
        else
        {
            // No token monitor: at the bottom above the taskbar.
            top = workArea.Bottom - ActualHeight - _settings.TaskbarBottomGap;
            right = workArea.Right - gap;
        }

        double width = Math.Max(200, right - left);

        Width = width;
        Left = Math.Clamp(left, workArea.Left, Math.Max(workArea.Left, workArea.Right - width));
        Top = Math.Clamp(top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - ActualHeight));
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_positioned)
        {
            Reposition();
        }
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_positioned && e.PropertyName == nameof(SystemParameters.WorkArea))
        {
            Dispatcher.BeginInvoke(Reposition);
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        _tokenTimer.Stop();
        _viewModel.Stop();
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
    }

    /// <summary>
    /// Returns the work area (without the taskbar) of the monitor the window is on, in device-independent
    /// pixels. Falls back to the primary monitor when the window handle is missing.
    /// </summary>
    private Rect GetWorkArea()
    {
        nint handle = new WindowInteropHelper(this).Handle;
        if (handle == 0)
        {
            return SystemParameters.WorkArea;
        }

        System.Drawing.Rectangle wa = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);

        return new Rect(
            wa.Left / dpi.DpiScaleX,
            wa.Top / dpi.DpiScaleY,
            wa.Width / dpi.DpiScaleX,
            wa.Height / dpi.DpiScaleY);
    }

    // The X only hides the window to the tray; real exit goes through the tray menu.
    private void OnClose(object sender, RoutedEventArgs e) => Hide();

    /// <summary>Scrolls the tile row horizontally with the mouse wheel (vertical wheel -> horizontal offset).</summary>
    private void OnOverlayScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer viewer && viewer.ScrollableWidth > 0)
        {
            viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset - e.Delta);
            e.Handled = true;
        }
    }

    // --- Workspace interaction (open, rename, hide/show, color) ---

    private void OnTileClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemFrom(sender) is not WorkspaceItemViewModel item || item.IsEditing)
        {
            return;
        }

        _viewModel.OpenWorkspaceCommand.Execute(item);
    }

    private void WithWorkspaceItem(object sender, Action<WorkspaceItemViewModel> action)
    {
        if (ItemFrom(sender) is WorkspaceItemViewModel item)
        {
            action(item);
        }
    }

    private void OnMenuOpen(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.OpenWorkspaceCommand.Execute);

    private void OnMenuPin(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.PinWorkspace);

    private void OnMenuUnpin(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.UnpinWorkspace);

    private void OnMenuRename(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.BeginRename);

    private void OnMenuResetName(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.ResetName);

    private void OnMenuHide(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.HideWorkspace);

    private void OnMenuShow(object sender, RoutedEventArgs e) => WithWorkspaceItem(sender, _viewModel.ShowWorkspace);

    /// <summary>Opens the color picker dialog and applies the chosen tile color (initial value = current color).</summary>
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
}
