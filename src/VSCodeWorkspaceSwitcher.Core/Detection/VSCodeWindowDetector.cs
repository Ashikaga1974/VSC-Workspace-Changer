using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace VSCodeWorkspaceSwitcher.Core.Detection;

/// <summary>
/// Determines open VSCode windows by enumerating all visible top-level windows and matching the associated
/// process name ("Code"). The open workspace/folder name is derived from the window title; the current
/// foreground window is marked. Window enumeration (instead of a plain process query) also captures multiple
/// windows of the same VSCode instance.
/// </summary>
public sealed class VSCodeWindowDetector : IVSCodeWindowDetector
{
    private const string VSCodeProcessName = "Code";

    /// <inheritdoc />
    public IReadOnlyList<VSCodeWindow> GetOpenWindows()
    {
        // Collect the process IDs of all Code.exe instances once (process name without .exe extension).
        var codeProcessIds = new HashSet<int>();
        foreach (Process process in Process.GetProcessesByName(VSCodeProcessName))
        {
            try
            {
                codeProcessIds.Add(process.Id);
            }
            finally
            {
                process.Dispose();
            }
        }

        if (codeProcessIds.Count == 0)
        {
            return [];
        }

        IntPtr foreground = GetForegroundWindow();
        var windows = new List<VSCodeWindow>();

        EnumWindows((handle, _) =>
        {
            if (!IsWindowVisible(handle))
            {
                return true;
            }

            GetWindowThreadProcessId(handle, out uint processId);
            if (!codeProcessIds.Contains((int)processId))
            {
                return true;
            }

            string title = GetWindowTitle(handle);
            string? rootName = WindowTitleParser.ExtractRootName(title);
            if (rootName is null)
            {
                return true;
            }

            windows.Add(new VSCodeWindow
            {
                Handle = handle,
                RootName = rootName,
                Title = title,
                IsForeground = handle == foreground,
            });

            return true;
        }, IntPtr.Zero);

        return windows;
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

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextLength(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr handle, StringBuilder buffer, int maxCount);
}
