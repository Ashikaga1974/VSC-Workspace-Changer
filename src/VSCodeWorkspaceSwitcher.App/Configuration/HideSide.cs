namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// Screen side the window is hidden to and where it starts by default.
/// </summary>
public enum HideSide
{
    /// <summary>Right screen edge (default, side of the token monitor).</summary>
    Right,

    /// <summary>Left screen edge. Stacking on top of the (right-hand) token monitor is not available.</summary>
    Left,
}
