using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using VSCodeWorkspaceSwitcher.App.Configuration;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// System-wide keyboard shortcut via RegisterHotKey. Unlike a low-level keyboard hook, Windows itself filters
/// the combination and swallows it for other applications, and the receiving process may take the foreground
/// – exactly what the quick switcher overlay needs. Messages arrive at an invisible message-only window.
/// </summary>
internal sealed class GlobalHotkey : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0x5157;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;

    private readonly HwndSource _source;
    private bool _registered;

    /// <summary>Raised on the UI thread when the registered combination is pressed.</summary>
    public event EventHandler? Pressed;

    public GlobalHotkey()
    {
        _source = new HwndSource(new HwndSourceParameters("VSCodeWorkspaceSwitcher.Hotkey")
        {
            ParentWindow = HWND_MESSAGE,
            Width = 0,
            Height = 0,
            WindowStyle = 0,
        });
        _source.AddHook(WndProc);
    }

    /// <summary>Whether a combination is currently registered.</summary>
    public bool IsRegistered => _registered;

    /// <summary>
    /// Registers the combination (replacing a previous one). Returns false when it is invalid or already taken
    /// by another application.
    /// </summary>
    public bool Register(RevealModifierKeys modifiers, Key key)
    {
        Unregister();
        if (modifiers == RevealModifierKeys.None || key == Key.None)
        {
            return false;
        }

        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        // MOD_NOREPEAT: holding the keys must not toggle the overlay open and closed repeatedly.
        _registered = RegisterHotKey(_source.Handle, HotkeyId, ToNativeModifiers(modifiers) | MOD_NOREPEAT, virtualKey);
        return _registered;
    }

    /// <summary>Releases the combination, so other applications (or the settings capture) receive it again.</summary>
    public void Unregister()
    {
        if (_registered)
        {
            UnregisterHotKey(_source.Handle, HotkeyId);
            _registered = false;
        }
    }

    public void Dispose()
    {
        Unregister();
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    /// <summary>Maps the app's modifier flags to the RegisterHotKey MOD_* flags.</summary>
    internal static uint ToNativeModifiers(RevealModifierKeys modifiers)
    {
        uint native = 0;
        if (modifiers.HasFlag(RevealModifierKeys.Alt))
        {
            native |= MOD_ALT;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Control))
        {
            native |= MOD_CONTROL;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Shift))
        {
            native |= MOD_SHIFT;
        }

        if (modifiers.HasFlag(RevealModifierKeys.Windows))
        {
            native |= MOD_WIN;
        }

        return native;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
