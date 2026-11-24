namespace VSCodeWorkspaceSwitcher.Core.Configuration;

/// <summary>
/// Controls whether the application starts automatically at Windows login. The authoritative source is the
/// entry in the autostart store itself (not an app setting), so an external change – e.g. manually removing
/// the Run-key entry – is detected correctly.
/// </summary>
public sealed class AutostartManager
{
    private readonly IAutostartRegistry _registry;
    private readonly string _executablePath;
    private readonly string _valueName;

    /// <summary>
    /// Creates the manager. Without a path, the path of the running application is used.
    /// </summary>
    public AutostartManager(IAutostartRegistry registry, string? executablePath = null, string valueName = "VSCodeWorkspaceSwitcher")
    {
        _registry = registry;
        // ProcessPath points to the native .exe of the WPF host, not to the managed DLL.
        _executablePath = executablePath ?? Environment.ProcessPath ?? string.Empty;
        _valueName = valueName;
    }

    /// <summary>Whether the autostart entry is currently present.</summary>
    public bool IsEnabled() => _registry.GetValue(_valueName) is not null;

    /// <summary>
    /// Compares an existing autostart entry with the current path of the running application and rewrites it
    /// on a mismatch (self-healing). Needed because the entry is written with the .exe path at the time of
    /// enabling, and after moving/renaming the program folder it would point to a file that no longer exists –
    /// the autostart would then do nothing while the setting still looked active. A missing entry is
    /// deliberately not created (no silent enabling of a disabled autostart).
    /// </summary>
    /// <returns><c>true</c> when a stale entry was corrected, otherwise <c>false</c>.</returns>
    public bool SyncEntryPath()
    {
        string? current = _registry.GetValue(_valueName);
        if (current is null || string.IsNullOrEmpty(_executablePath))
        {
            return false;
        }

        if (string.Equals(current, ExpectedValue, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        _registry.SetValue(_valueName, ExpectedValue);
        return true;
    }

    /// <summary>The registry value pointing to the current .exe (path in quotes).</summary>
    private string ExpectedValue => $"\"{_executablePath}\"";

    /// <summary>Enables or disables the autostart.</summary>
    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            Enable();
        }
        else
        {
            Disable();
        }
    }

    /// <summary>
    /// Adds the application to the autostart. The path is put in quotes so spaces in the install path are not
    /// interpreted as argument separators.
    /// </summary>
    private void Enable()
    {
        if (string.IsNullOrEmpty(_executablePath))
        {
            throw new InvalidOperationException("Pfad der ausführbaren Datei konnte nicht ermittelt werden.");
        }

        _registry.SetValue(_valueName, ExpectedValue);
    }

    /// <summary>Removes the application from the autostart.</summary>
    private void Disable() => _registry.DeleteValue(_valueName);
}
