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

    /// <summary>
    /// Folder for user-supplied language catalogs (*.json). Users drop or edit translation files here; the app
    /// scans it at startup and on reload. Lives next to settings.json under the app data directory.
    /// </summary>
    public static string LanguageDir => Path.Combine(AppDataDir, "lang");
}
