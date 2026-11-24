namespace VSCodeWorkspaceSwitcher.Core.Configuration;

/// <summary>
/// Abstraction over the storage location of the autostart entry (usually the Windows Run key).
/// Used to make the autostart manager testable without real registry access.
/// </summary>
public interface IAutostartRegistry
{
    /// <summary>
    /// Reads the value of the autostart entry with the given name, or null when it does not exist.
    /// </summary>
    string? GetValue(string name);

    /// <summary>
    /// Sets the autostart entry with the given name to the value.
    /// </summary>
    void SetValue(string name, string value);

    /// <summary>
    /// Removes the autostart entry with the given name, if present.
    /// </summary>
    void DeleteValue(string name);
}
