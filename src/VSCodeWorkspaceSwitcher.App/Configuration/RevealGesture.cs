namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// Modifier keys that, together with a mouse click, reveal the hidden widget. Designed as [Flags] so several
/// keys can be combined (e.g. Ctrl+Alt).
/// </summary>
[Flags]
public enum RevealModifierKeys
{
    /// <summary>No modifier key – a bare mouse click would intercept every click, hence invalid.</summary>
    None = 0,

    /// <summary>Control key (Strg / Ctrl).</summary>
    Control = 1,

    /// <summary>Alt key.</summary>
    Alt = 2,

    /// <summary>Shift key.</summary>
    Shift = 4,

    /// <summary>Windows key.</summary>
    Windows = 8,
}

/// <summary>Mouse button that, together with the modifiers, triggers the reveal.</summary>
public enum RevealMouseButton
{
    /// <summary>Left mouse button.</summary>
    Left,

    /// <summary>Right mouse button.</summary>
    Right,

    /// <summary>Middle mouse button (wheel click).</summary>
    Middle,
}

/// <summary>Helper functions around the configurable reveal gesture.</summary>
public static class RevealGesture
{
    /// <summary>
    /// Formats modifiers and mouse button as a readable combination (e.g. „Strg + Alt + Linksklick").
    /// Without a modifier, „– nicht gesetzt –" is returned, since a gesture without a modifier is invalid.
    /// </summary>
    public static string Describe(RevealModifierKeys modifiers, RevealMouseButton button)
    {
        if (modifiers == RevealModifierKeys.None)
        {
            return "– nicht gesetzt –";
        }

        List<string> parts = [];
        // Order deliberately fixed (Ctrl, Alt, Shift, Win) so the display stays stable.
        if (modifiers.HasFlag(RevealModifierKeys.Control))
        {
            parts.Add("Strg");
        }

        if (modifiers.HasFlag(RevealModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(RevealModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(RevealModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(ButtonLabel(button));
        return string.Join(" + ", parts);
    }

    /// <summary>German label of the mouse button including the word „klick".</summary>
    private static string ButtonLabel(RevealMouseButton button) => button switch
    {
        RevealMouseButton.Right => "Rechtsklick",
        RevealMouseButton.Middle => "Mittelklick",
        _ => "Linksklick",
    };
}
