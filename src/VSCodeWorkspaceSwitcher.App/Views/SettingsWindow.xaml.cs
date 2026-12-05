using System.Windows;
using System.Windows.Input;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.App.ViewModels;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Settings dialog. Opens to the left of the main window (with a fixed gap) and stays coupled to its
/// position: if the main window moves or resizes, the dialog follows. If there is no room on the left, it
/// flips to the right side of the main window.
/// </summary>
public partial class SettingsWindow : Window
{
    /// <summary>Gap between the dialog and the main window.</summary>
    private const double Gap = 10;

    private readonly Window _owner;

    /// <summary>Creates the dialog with its ViewModel and couples it to the main window.</summary>
    public SettingsWindow(SettingsViewModel viewModel, Window owner)
    {
        _owner = owner;

        InitializeComponent();
        DataContext = viewModel;
        Owner = owner;

        Loaded += (_, _) => PositionNextToOwner();

        // Reposition on our own size change (e.g. switching to a taller tab with SizeToContent) so the dialog
        // does not slide off the bottom of the work area and the buttons stay reachable.
        SizeChanged += (_, _) => PositionNextToOwner();

        _owner.LocationChanged += OnOwnerChanged;
        _owner.SizeChanged += OnOwnerChanged;
        Closed += OnClosed;

        // Use tunneling events (Preview*) so the capture intercepts the click/keypress before a control inside
        // the dialog processes it.
        PreviewMouseDown += OnPreviewMouseDownForCapture;
        PreviewKeyDown += OnPreviewKeyDownForCapture;
    }

    /// <summary>
    /// During capture mode, intercepts the next mouse click and adopts it with the currently pressed
    /// modifiers as the new reveal combination. Without a modifier the click is discarded (the capture keeps
    /// running) so no gesture is created that intercepts every click.
    /// </summary>
    private void OnPreviewMouseDownForCapture(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm || !vm.IsCapturingGesture)
        {
            return;
        }

        // Intercept any click during capture so it does not trigger dialog elements.
        e.Handled = true;

        RevealMouseButton? button = e.ChangedButton switch
        {
            MouseButton.Left => RevealMouseButton.Left,
            MouseButton.Right => RevealMouseButton.Right,
            MouseButton.Middle => RevealMouseButton.Middle,
            _ => null,
        };

        if (button is null)
        {
            return; // X1/X2 not supported – keep waiting for a valid click.
        }

        RevealModifierKeys modifiers = CurrentModifiers();
        if (modifiers == RevealModifierKeys.None)
        {
            return; // Discard without a modifier and keep capturing.
        }

        vm.CommitGesture(modifiers, button.Value);
    }

    /// <summary>
    /// During gesture capture, Esc cancels. During click-through capture, Esc cancels and any modifier+key
    /// combination is adopted (a bare modifier keeps the capture running).
    /// </summary>
    private void OnPreviewKeyDownForCapture(object sender, KeyEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm)
        {
            return;
        }

        if (vm.IsCapturingGesture && e.Key == Key.Escape)
        {
            vm.CancelCaptureGesture();
            e.Handled = true;
            return;
        }

        if (!vm.IsCapturingClickThrough && !vm.IsCapturingQuickSwitcher)
        {
            return;
        }

        // Intercept every keypress during capture so it does not reach dialog controls.
        e.Handled = true;

        // With Alt held, WPF reports Key.System and the real key in SystemKey.
        Key actual = e.Key == Key.System ? e.SystemKey : e.Key;

        if (actual == Key.Escape)
        {
            if (vm.IsCapturingQuickSwitcher)
            {
                vm.CancelCaptureQuickSwitcher();
            }
            else
            {
                vm.CancelCaptureClickThrough();
            }

            return;
        }

        // Wait for a real key together with at least one modifier – a bare modifier is not a valid combination.
        if (RevealGesture.IsModifierKey(actual))
        {
            return;
        }

        RevealModifierKeys modifiers = CurrentModifiers();
        if (modifiers == RevealModifierKeys.None)
        {
            return;
        }

        if (vm.IsCapturingQuickSwitcher)
        {
            vm.CommitQuickSwitcher(modifiers, actual);
        }
        else
        {
            vm.CommitClickThrough(modifiers, actual);
        }
    }

    /// <summary>Reads the currently pressed modifier keys as <see cref="RevealModifierKeys"/>.</summary>
    private static RevealModifierKeys CurrentModifiers()
    {
        RevealModifierKeys modifiers = RevealModifierKeys.None;
        ModifierKeys pressed = Keyboard.Modifiers;

        if (pressed.HasFlag(ModifierKeys.Control))
        {
            modifiers |= RevealModifierKeys.Control;
        }

        if (pressed.HasFlag(ModifierKeys.Alt))
        {
            modifiers |= RevealModifierKeys.Alt;
        }

        if (pressed.HasFlag(ModifierKeys.Shift))
        {
            modifiers |= RevealModifierKeys.Shift;
        }

        // The Windows key is not a ModifierKeys flag – query it directly.
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin))
        {
            modifiers |= RevealModifierKeys.Windows;
        }

        return modifiers;
    }

    private void OnOwnerChanged(object? sender, EventArgs e) => PositionNextToOwner();

    /// <summary>
    /// Places the dialog to the left of the main window (top edges aligned). If there is not enough room on
    /// the left, it is placed to the right. Vertically it is clamped to the work area so the dialog does not
    /// extend past the bottom edge.
    /// </summary>
    private void PositionNextToOwner()
    {
        if (ActualWidth <= 0)
        {
            return;
        }

        Rect workArea = SystemParameters.WorkArea;

        // Prefer the left of the main window; if it does not fit there, the right. If the main window itself
        // is (almost) screen-wide – e.g. the elongated bar in taskbar mode – there is no room to the side;
        // then open the dialog above the main window (right-aligned).
        double left = _owner.Left - ActualWidth - Gap;
        bool beside = true;

        if (left < workArea.Left)
        {
            double rightOfOwner = _owner.Left + _owner.ActualWidth + Gap;
            if (rightOfOwner + ActualWidth <= workArea.Right)
            {
                left = rightOfOwner;
            }
            else
            {
                // No room to the side -> open above, right-aligned to the window's right edge.
                beside = false;
                left = _owner.Left + _owner.ActualWidth - ActualWidth;
            }
        }

        double top;
        if (beside)
        {
            // To the side: top edges aligned, only clamp downward to the work area.
            top = _owner.Top;
            if (top + ActualHeight > workArea.Bottom)
            {
                top = workArea.Bottom - ActualHeight;
            }
        }
        else
        {
            // Above the window with a gap; if nothing fits above, fall back below.
            top = _owner.Top - ActualHeight - Gap;
            if (top < workArea.Top)
            {
                top = _owner.Top + _owner.ActualHeight + Gap;
            }
        }

        // Always keep within the work area (width/height can be larger than a gap).
        Left = Math.Clamp(left, workArea.Left, Math.Max(workArea.Left, workArea.Right - ActualWidth));
        Top = Math.Clamp(top, workArea.Top, Math.Max(workArea.Top, workArea.Bottom - ActualHeight));
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _owner.LocationChanged -= OnOwnerChanged;
        _owner.SizeChanged -= OnOwnerChanged;

        // Apply deferred window height/layout values only now, so the window does not live-scale while
        // editing but only when leaving the settings.
        (DataContext as SettingsViewModel)?.ApplyPendingLayout();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    // All settings are already saved on every change; the button therefore only closes.
    private void OnSaveAndClose(object sender, RoutedEventArgs e) => Close();

    /// <summary>Opens the user language folder in the file explorer.</summary>
    private void OnOpenLanguageFolder(object sender, RoutedEventArgs e) =>
        LocalizationManager.Instance.OpenUserLanguageFolder();

    /// <summary>
    /// Asks for a culture code, writes a template file for it (English values as context), refreshes the
    /// picker and opens the folder so the user can edit the new file.
    /// </summary>
    private void OnCreateLanguageTemplate(object sender, RoutedEventArgs e)
    {
        string? culture = GroupNameDialog.Ask(this, Loc.T("Dialog.Language.TemplatePrompt"));
        if (string.IsNullOrWhiteSpace(culture))
        {
            return;
        }

        LocalizationManager.Instance.CreateTemplate(culture.Trim());
        (DataContext as SettingsViewModel)?.ReloadLanguages();
        LocalizationManager.Instance.OpenUserLanguageFolder();
    }

    /// <summary>Re-reads the external language folder (after the user edited or added a file).</summary>
    private void OnReloadLanguages(object sender, RoutedEventArgs e) =>
        (DataContext as SettingsViewModel)?.ReloadLanguages();
}
