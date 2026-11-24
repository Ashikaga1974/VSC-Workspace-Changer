using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using VSCodeWorkspaceSwitcher.Core.Configuration;

namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// Loads and saves the settings as JSON under %LOCALAPPDATA%\VSCodeWorkspaceSwitcher.
/// </summary>
public sealed class AppSettingsStore
{
    // Store enums as plain text (e.g. "System"/"Light"/"Dark") – robust against reordering.
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        // The migrated legacy field RepositoryRoot is null after migration -> do not write it again.
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _settingsPath;

    /// <summary>
    /// Creates the store. Without a path, the default path in the app data directory is used.
    /// </summary>
    public AppSettingsStore(string? settingsPath = null)
    {
        _settingsPath = settingsPath ?? Path.Combine(AppPaths.AppDataDir, "settings.json");
    }

    /// <summary>
    /// Loads the settings or returns defaults when no file exists or it is invalid.
    /// </summary>
    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            var fresh = new AppSettings();
            fresh.NormalizeRoots();
            return fresh;
        }

        try
        {
            string json = File.ReadAllText(_settingsPath);
            AppSettings settings = JsonSerializer.Deserialize<AppSettings>(json, SerializerOptions) ?? new AppSettings();
            settings.NormalizeRoots();
            return settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new AppSettings();
        }
    }

    /// <summary>
    /// Saves the settings. Write errors are deliberately swallowed, since missing persistence should not
    /// impair the application.
    /// </summary>
    public void Save(AppSettings settings)
    {
        try
        {
            string? directory = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(_settingsPath, JsonSerializer.Serialize(settings, SerializerOptions));
        }
        catch (IOException)
        {
            // Persistence is optional.
        }
    }
}
