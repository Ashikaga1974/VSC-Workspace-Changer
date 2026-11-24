namespace VSCodeWorkspaceSwitcher.Core.Detection;

/// <summary>
/// Determines the currently open VSCode windows. Kept as an interface so the display logic stays testable
/// without a real window query.
/// </summary>
public interface IVSCodeWindowDetector
{
    /// <summary>Returns all detected open VSCode windows.</summary>
    IReadOnlyList<VSCodeWindow> GetOpenWindows();
}
