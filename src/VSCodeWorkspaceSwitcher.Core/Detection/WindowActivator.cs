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

    /// <summary>
    /// Brings several windows to the front; the first one ends up on top and gets the focus. Windows only lets
    /// the foreground process hand over the focus once – after the first activation this process no longer
    /// owns the foreground and further SetForegroundWindow calls would only flash the taskbar. Therefore the
    /// remaining windows are raised in the z-order without activation first, and only the first one is
    /// activated at the very end. Returns false when no window could be activated.
    /// </summary>
    public bool ActivateAll(IReadOnlyList<IntPtr> handlesTopFirst)
    {
        List<IntPtr> handles = handlesTopFirst.Where(h => h != IntPtr.Zero).Distinct().ToList();
        if (handles.Count == 0)
        {
            return false;
        }

        foreach (IntPtr handle in RaiseOrder(handles))
        {
            RaiseWithoutActivating(handle);
        }

        return Activate(handles[0]);
    }

    /// <summary>
    /// Order in which the non-focused windows are raised: from the last to the second, so that each raise
    /// lands above the previous one and the second window ends up directly below the first.
    /// </summary>
    internal static IEnumerable<IntPtr> RaiseOrder(IReadOnlyList<IntPtr> handlesTopFirst)
    {
        for (int i = handlesTopFirst.Count - 1; i >= 1; i--)
        {
            yield return handlesTopFirst[i];
        }
    }

    /// <summary>Restores a minimized window and puts it on top of the z-order without giving it the focus.</summary>
    private static void RaiseWithoutActivating(IntPtr handle)
    {
        if (IsIconic(handle))
        {
            ShowWindow(handle, SW_SHOWNOACTIVATE);
        }

        SetWindowPos(handle, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private const int SW_SHOWNOACTIVATE = 4;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr handle, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr handle, int command);
}
