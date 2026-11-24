namespace VSCodeWorkspaceSwitcher.Core.Configuration;

/// <summary>
/// Provides the storage paths of the application.
/// </summary>
public static class AppPaths
{
    /// <summary>
    /// Data directory under %LOCALAPPDATA%\VSCodeWorkspaceSwitcher (settings).
    /// </summary>
    public static string AppDataDir
    {
        get
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "VSCodeWorkspaceSwitcher");
        }
    }
}
