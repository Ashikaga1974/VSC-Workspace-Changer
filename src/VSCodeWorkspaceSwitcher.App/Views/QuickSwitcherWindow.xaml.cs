using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.ViewModels;
using Screen = System.Windows.Forms.Screen;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Keyboard-first overlay opened by the global hotkey: type, pick with arrow keys, Enter opens. Appears on the
/// monitor with the mouse cursor and closes as soon as it loses focus.
/// </summary>
public partial class QuickSwitcherWindow : Window
{
    /// <summary>Vertical position of the overlay: upper third, where launchers usually sit.</summary>
    private const double TopFraction = 0.22;

    private readonly QuickSwitcherViewModel _viewModel;
    private bool _closing;

    public QuickSwitcherWindow(QuickSwitcherViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;

        SourceInitialized += (_, _) => PlaceOnCursorMonitor();
        Loaded += (_, _) =>
        {
            Activate();
            QueryBox.Focus();
        };
        // Clicking elsewhere closes the overlay, like a launcher.
        Deactivated += (_, _) => CloseOnce();
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(QuickSwitcherViewModel.SelectedItem) && _viewModel.SelectedItem is not null)
            {
                ResultList.ScrollIntoView(_viewModel.SelectedItem);
            }
        };
    }

    /// <summary>
    /// Centers the overlay horizontally in the work area of the monitor under the mouse cursor. Runs on
    /// SourceInitialized (handle exists, nothing rendered yet), so the overlay does not jump.
    /// </summary>
    private void PlaceOnCursorMonitor()
    {
        string deviceName = Screen.FromPoint(System.Windows.Forms.Cursor.Position).DeviceName;
        Rect workArea = HomeMonitor.GetWorkArea(this, deviceName);
        Left = workArea.Left + (workArea.Width - Width) / 2;
        Top = workArea.Top + workArea.Height * TopFraction;
    }

    private void OnQueryKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                _viewModel.MoveSelection(+1);
                e.Handled = true;
                break;
            case Key.Up:
                _viewModel.MoveSelection(-1);
                e.Handled = true;
                break;
            case Key.Enter:
                OpenAndClose();
                e.Handled = true;
                break;
            case Key.Escape:
                CloseOnce();
                e.Handled = true;
                break;
        }
    }

    private void OnResultClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is QuickSwitcherItem item)
        {
            _viewModel.SelectedItem = item;
            OpenAndClose();
        }
    }

    /// <summary>
    /// Opens first, then closes: only while the overlay is in the foreground may this process hand the focus
    /// to an already open VS Code window.
    /// </summary>
    private void OpenAndClose()
    {
        if (_viewModel.OpenSelected())
        {
            CloseOnce();
        }
    }

    /// <summary>
    /// Closes exactly once. Deactivated also fires while the window is closing, and a second Close() at that
    /// point throws – so the guard must also cover a Close() from outside (hotkey pressed again).
    /// </summary>
    private void CloseOnce()
    {
        if (!_closing)
        {
            Close();
        }
    }

    /// <summary>Marks the window as closing for every close path, including Close() called by the app.</summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }
}
