namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Common interface of the two display variants (vertical <see cref="MainWindow"/> and elongated
/// <see cref="TaskbarWindow"/>). Bundles only the operations the settings dialog or the app calls
/// independently of the concrete window type. Window-type-specific functions (e.g. auto-hide at the edge)
/// are deliberately left out and addressed via type checks.
/// </summary>
public interface ISwitcherWindow
{
    /// <summary>Applies layout-affecting settings (size, max entry counts) to the window.</summary>
    void ApplyLayout();

    /// <summary>Applies settings that were reset to default to the running window.</summary>
    void ResetToDefaults();
}
