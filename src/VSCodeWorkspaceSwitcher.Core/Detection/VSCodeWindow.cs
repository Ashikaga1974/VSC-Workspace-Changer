namespace VSCodeWorkspaceSwitcher.Core.Detection;

/// <summary>
/// An open VSCode window with the workspace/folder name read from the title.
/// </summary>
public sealed class VSCodeWindow
{
    /// <summary>Window handle (HWND) to activate the window when needed.</summary>
    public required IntPtr Handle { get; init; }

    /// <summary>Workspace/folder name (rootName) from the window title.</summary>
    public required string RootName { get; init; }

    /// <summary>Full window title (for diagnostics/tooltip).</summary>
    public required string Title { get; init; }

    /// <summary>Whether this window is currently the Windows foreground window.</summary>
    public bool IsForeground { get; init; }
}
