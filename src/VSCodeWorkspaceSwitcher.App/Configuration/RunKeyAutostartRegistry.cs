using Microsoft.Win32;
using VSCodeWorkspaceSwitcher.Core.Configuration;

namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// Autostart store based on the Windows Run key under
/// HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run. Entries there start the application
/// automatically at the current user's login (without admin rights).
/// </summary>
public sealed class RunKeyAutostartRegistry : IAutostartRegistry
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <inheritdoc />
    public string? GetValue(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return key?.GetValue(name) as string;
    }

    /// <inheritdoc />
    public void SetValue(string name, string value)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
        key.SetValue(name, value, RegistryValueKind.String);
    }

    /// <inheritdoc />
    public void DeleteValue(string name)
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
