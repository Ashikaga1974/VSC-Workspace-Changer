using System.Runtime.InteropServices;

namespace VSCodeWorkspaceSwitcher.Core.Detection;

/// <summary>
/// Brings an existing window to the foreground. Used to activate an already open workspace immediately,
/// instead of starting the (slower) VSCode CLI again.
/// </summary>
public sealed class WindowActivator
{
    private const int SW_RESTORE = 9;

    /// <summary>
    /// Activates the window with the given handle. A minimized window is restored first. Returns false when
    /// there is no valid handle or activation is refused by the Windows focus rules.
    /// </summary>
    public bool Activate(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return false;
        }

        if (IsIconic(handle))
        {
            ShowWindow(handle, SW_RESTORE);
        }

        return SetForegroundWindow(handle);
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr handle, int command);
}
