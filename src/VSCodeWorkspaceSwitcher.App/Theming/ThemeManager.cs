using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace VSCodeWorkspaceSwitcher.App.Theming;

/// <summary>
/// Detects the Windows app mode (light/dark), listens for changes at runtime and swaps the matching color
/// ResourceDictionary in the app resources. WPF does not switch the theme on its own – so we read the mode
/// from the registry and react to <see cref="SystemEvents.UserPreferenceChanged"/>.
/// </summary>
public static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightThemeValue = "AppsUseLightTheme";

    private static ResourceDictionary? _currentThemeDictionary;

    /// <summary>The currently active color scheme.</summary>
    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    /// <summary>The chosen preference (System follows Windows, Light/Dark override).</summary>
    public static ThemePreference Preference { get; private set; } = ThemePreference.System;

    /// <summary>
    /// Determines the active scheme from the preference, loads the matching dictionary and starts listening.
    /// Must be called before creating the windows so DynamicResource bindings take effect.
    /// </summary>
    public static void Initialize(ThemePreference preference)
    {
        Preference = preference;
        Current = Resolve(preference);
        ApplyTheme(Current);
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
    }

    /// <summary>
    /// Sets the preference chosen by the user and applies the resulting scheme immediately.
    /// </summary>
    public static void SetPreference(ThemePreference preference)
    {
        Preference = preference;
        AppTheme resolved = Resolve(preference);
        if (resolved == Current)
        {
            return;
        }

        Application.Current?.Dispatcher.Invoke(() =>
        {
            Current = resolved;
            ApplyTheme(resolved);
        });
    }

    /// <summary>Stops listening for system changes (call on app shutdown).</summary>
    public static void Shutdown()
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
    }

    /// <summary>Derives the concrete scheme from the preference (System -> Windows mode).</summary>
    private static AppTheme Resolve(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => AppTheme.Light,
        ThemePreference.Dark => AppTheme.Dark,
        _ => DetectWindowsTheme(),
    };

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Only follow the Windows mode when the user has not overridden it explicitly.
        if (e.Category != UserPreferenceCategory.General || Preference != ThemePreference.System)
        {
            return;
        }

        AppTheme detected = DetectWindowsTheme();
        if (detected == Current)
        {
            return;
        }

        // SystemEvents can fire off the UI thread -> move the resource swap onto the dispatcher.
        Application.Current?.Dispatcher.Invoke(() =>
        {
            Current = detected;
            ApplyTheme(detected);
        });
    }

    private static void ApplyTheme(AppTheme theme)
    {
        if (Application.Current is null)
        {
            return;
        }

        var uri = new Uri($"pack://application:,,,/Themes/{theme}.xaml", UriKind.Absolute);
        var dict = new ResourceDictionary { Source = uri };

        var merged = Application.Current.Resources.MergedDictionaries;
        if (_currentThemeDictionary is not null)
        {
            merged.Remove(_currentThemeDictionary);
        }

        merged.Add(dict);
        _currentThemeDictionary = dict;
    }

    /// <summary>
    /// Reads the app mode from the registry. If the value is missing or not readable, dark applies.
    /// </summary>
    private static AppTheme DetectWindowsTheme()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
            if (key?.GetValue(AppsUseLightThemeValue) is int useLight)
            {
                return useLight == 0 ? AppTheme.Dark : AppTheme.Light;
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Registry not readable -> keep the default.
        }

        return AppTheme.Dark;
    }
}
