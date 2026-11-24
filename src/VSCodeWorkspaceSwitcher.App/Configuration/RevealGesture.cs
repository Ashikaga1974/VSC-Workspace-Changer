using System.Windows.Input;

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

    /// <summary>
    /// Formats a keyboard combination (modifiers + key) as a readable string (e.g. „Strg + Alt + C"). Returns
    /// „– nicht gesetzt –" when no modifier or no key is set, since both are required for a valid combination.
    /// </summary>
    public static string DescribeKeyCombo(RevealModifierKeys modifiers, Key key)
    {
        if (modifiers == RevealModifierKeys.None || key == Key.None)
        {
            return "– nicht gesetzt –";
        }

        List<string> parts = [];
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

        parts.Add(key.ToString());
        return string.Join(" + ", parts);
    }

    /// <summary>
    /// True when the key is a pure modifier (Ctrl/Alt/Shift/Win) and therefore not valid as the main key of a
    /// combination. Used by the capture to wait for a „real" key.
    /// </summary>
    public static bool IsModifierKey(Key key) => key is
        Key.LeftCtrl or Key.RightCtrl or
        Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or
        Key.LWin or Key.RWin or
        Key.System;
}
