namespace VSCodeWorkspaceSwitcher.Core.Display;

/// <summary>
/// Pure helper logic for multi-monitor placement: choosing the home monitor of a widget and computing which
/// part of a window lies on it. Kept free of WinForms/WPF types so it stays unit-testable.
/// </summary>
public static class MonitorSelection
{
    /// <summary>
    /// Returns the index of the monitor to place the widget on: the monitor with the preferred device name if
    /// it is (still) connected, otherwise the primary monitor, otherwise the first one.
    /// </summary>
    /// <param name="deviceNames">Device names of all connected monitors (e.g. <c>\\.\DISPLAY2</c>).</param>
    /// <param name="primaryIndex">Index of the primary monitor in <paramref name="deviceNames"/>, or -1.</param>
    /// <param name="preferredDeviceName">Configured device name; null/empty means „primary monitor".</param>
    /// <returns>Index into <paramref name="deviceNames"/>, or -1 if the list is empty.</returns>
    public static int SelectIndex(IReadOnlyList<string> deviceNames, int primaryIndex, string? preferredDeviceName)
    {
        ArgumentNullException.ThrowIfNull(deviceNames);

        if (deviceNames.Count == 0)
        {
            return -1;
        }

        if (!string.IsNullOrWhiteSpace(preferredDeviceName))
        {
            for (int i = 0; i < deviceNames.Count; i++)
            {
                if (string.Equals(deviceNames[i], preferredDeviceName, StringComparison.OrdinalIgnoreCase))
                {
                    return i;
                }
            }
        }

        return primaryIndex >= 0 && primaryIndex < deviceNames.Count ? primaryIndex : 0;
    }

    /// <summary>
    /// Computes the horizontal part of a window that lies on its home monitor, in window-local coordinates.
    /// Everything outside this range would spill onto a neighboring monitor and is clipped away.
    /// </summary>
    /// <param name="windowLeft">Left edge of the window (screen coordinates).</param>
    /// <param name="windowWidth">Width of the window.</param>
    /// <param name="monitorLeft">Left edge of the home monitor (same coordinate space).</param>
    /// <param name="monitorRight">Right edge of the home monitor (same coordinate space).</param>
    /// <returns>Start offset and width of the visible range; width 0 if nothing lies on the monitor.</returns>
    public static (double Offset, double Width) ComputeHorizontalClip(
        double windowLeft, double windowWidth, double monitorLeft, double monitorRight)
    {
        double visibleLeft = Math.Max(windowLeft, monitorLeft);
        double visibleRight = Math.Min(windowLeft + windowWidth, monitorRight);
        double width = visibleRight - visibleLeft;

        return width > 0 ? (visibleLeft - windowLeft, width) : (0, 0);
    }
}
