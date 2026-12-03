using System.Linq;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using VSCodeWorkspaceSwitcher.Core.Display;
using Screen = System.Windows.Forms.Screen;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Resolves the „home monitor" of a widget window and converts its work area to device-independent pixels.
/// The windows deliberately do NOT derive their monitor from their current position: a window hidden at an
/// inner monitor edge mostly lies on the neighboring monitor, and <c>Screen.FromHandle</c> would then pull it
/// over there.
/// </summary>
public static class HomeMonitor
{
    /// <summary>
    /// A selectable monitor: display label and device name. The primary-monitor entry uses an empty string
    /// instead of null, since a WPF ComboBox does not reliably match a null SelectedValue.
    /// </summary>
    public sealed record Option(string Label, string DeviceName);

    /// <summary>
    /// Returns the screen with the given device name, falling back to the primary monitor if it is null or
    /// no longer connected.
    /// </summary>
    public static Screen Resolve(string? deviceName)
    {
        Screen[] screens = Screen.AllScreens;
        int index = MonitorSelection.SelectIndex(
            screens.Select(s => s.DeviceName).ToArray(),
            Array.FindIndex(screens, s => s.Primary),
            deviceName);

        return index >= 0 ? screens[index] : Screen.PrimaryScreen!;
    }

    /// <summary>Work area (without taskbar) of the home monitor in DIP, scaled with the DPI of <paramref name="window"/>.</summary>
    public static Rect GetWorkArea(Window window, string? deviceName)
    {
        System.Drawing.Rectangle wa = Resolve(deviceName).WorkingArea;
        DpiScale dpi = VisualTreeHelper.GetDpi(window);

        return new Rect(
            wa.Left / dpi.DpiScaleX,
            wa.Top / dpi.DpiScaleY,
            wa.Width / dpi.DpiScaleX,
            wa.Height / dpi.DpiScaleY);
    }

    /// <summary>
    /// Device name of the monitor the window currently lies on (mostly), or null if it has no handle yet.
    /// Used after a manual drag to adopt the drop monitor as the new home.
    /// </summary>
    public static string? CurrentDeviceName(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        return handle == 0 ? null : Screen.FromHandle(handle).DeviceName;
    }

    /// <summary>
    /// Selection list for the settings: „primary monitor" plus every connected monitor with its index and
    /// resolution, so laptop and external monitor can be told apart.
    /// </summary>
    public static IReadOnlyList<Option> GetOptions(string primaryLabel, string monitorLabelFormat)
    {
        var options = new List<Option> { new(primaryLabel, string.Empty) };
        Screen[] screens = Screen.AllScreens;

        for (int i = 0; i < screens.Length; i++)
        {
            Screen screen = screens[i];
            string label = string.Format(
                monitorLabelFormat, i + 1, screen.Bounds.Width, screen.Bounds.Height);
            options.Add(new Option(label, screen.DeviceName));
        }

        return options;
    }
}
