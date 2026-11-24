using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using VSCodeWorkspaceSwitcher.App.Configuration;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Determines the screen position of the external monitor widget („Token Monitor for CC in Win") from the
/// process name and window title in the settings. Deliberately designed as a standalone helper class so it
/// can be used by the elongated <see cref="TaskbarWindow"/> without touching the vertical
/// <see cref="MainWindow"/> (which has its own, identical detection).
/// </summary>
public static class TokenMonitorLocator
{
    /// <summary>
    /// Returns the dimensions (device-independent pixels) of the visible, non-minimized token monitor window.
    /// Detection via process name AND window title so tray menu/tooltips of the same process are not detected
    /// by mistake.
    /// </summary>
    /// <param name="settings">Provides activation, process name and window title of the widget.</param>
    /// <param name="dpiSource">Visual for the DPI conversion (the calling window).</param>
    /// <param name="bounds">Found dimensions in DIP, otherwise <see cref="Rect.Empty"/>.</param>
    public static bool TryGetBounds(AppSettings settings, Visual dpiSource, out Rect bounds)
    {
        bounds = Rect.Empty;

        if (!settings.TokenMonitorStackingEnabled || string.IsNullOrWhiteSpace(settings.TokenMonitorProcessName))
        {
            return false;
        }

        string expectedTitle = settings.TokenMonitorWindowTitle;

        var tokenPids = new HashSet<int>();
        foreach (Process process in Process.GetProcessesByName(settings.TokenMonitorProcessName))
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

        if (tokenPids.Count == 0)
        {
            return false;
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(dpiSource);
        Rect? found = null;

        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out uint pid);

            bool isToken = tokenPids.Contains((int)pid) && GetWindowTitle(handle) == expectedTitle;
            if (!isToken)
            {
                return true;
            }

            // Minimized windows report coordinates like -32000 -> ignore.
            if (GetWindowRect(handle, out RECT rect) && rect.Top > -10000 && rect.Bottom > rect.Top)
            {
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
    /// Whether the token monitor itself is hidden at the edge (less than half its width visible in the work
    /// area). Then its position is not suitable as an anchoring target.
    /// </summary>
    public static bool IsHidden(Rect token, Rect workArea)
    {
        double visibleWidth = Math.Min(token.Right, workArea.Right) - Math.Max(token.Left, workArea.Left);
        return visibleWidth < token.Width * 0.5;
    }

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
