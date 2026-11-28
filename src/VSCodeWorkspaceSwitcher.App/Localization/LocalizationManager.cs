using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Windows.Data;
using VSCodeWorkspaceSwitcher.App.Mvvm;
using VSCodeWorkspaceSwitcher.Core.Configuration;
using VSCodeWorkspaceSwitcher.Core.Localization;

namespace VSCodeWorkspaceSwitcher.App.Localization;

/// <summary>
/// Central access point for UI translations. Loads built-in and external catalogs, holds the active culture
/// and exposes an indexer that XAML binds to via the <see cref="TranslateExtension"/>. On a culture change or
/// reload it raises the indexer change notification so every bound text updates live – mirroring the runtime
/// theme switch, without a window restart.
/// </summary>
public sealed class LocalizationManager : ObservableObject
{
    // WPF listens for this special property name to refresh indexer bindings ({Binding [Key]}).
    private const string IndexerName = "Item[]";

    private static readonly LocalizationManager _instance = new();

    private readonly string _userLangDir;
    private IReadOnlyList<LanguageCatalog> _builtIns = [];
    private LocalizationData _data = new(
        new Dictionary<string, LanguageCatalog>(), [], "en", []);
    private CultureInfo _formatCulture = CultureInfo.InvariantCulture;

    private LocalizationManager()
    {
        _userLangDir = AppPaths.LanguageDir;
    }

    /// <summary>The process-wide instance (bound from XAML).</summary>
    public static LocalizationManager Instance => _instance;

    /// <summary>Raised after the active language changed, so non-binding code can refresh too.</summary>
    public event EventHandler? CultureChanged;

    /// <summary>Active culture code (lower-cased), e.g. "de".</summary>
    public string ActiveCulture { get; private set; } = "en";

    /// <summary>Languages available in the picker (built-in and user-supplied).</summary>
    public IReadOnlyList<LanguageInfo> Languages => _data.Languages;

    /// <summary>Non-fatal problems from loading external files (for a status hint).</summary>
    public IReadOnlyList<string> Warnings => _data.Warnings;

    /// <summary>Binding entry point: returns the translated value for a key (fallback chain applied).</summary>
    public string this[string key] => _data.Resolve(ActiveCulture, key);

    /// <summary>
    /// Loads catalogs and selects the starting language. Call once before any window is created (like
    /// ThemeManager.Initialize) so bindings resolve immediately.
    /// </summary>
    public void Initialize(string? preferredCulture)
    {
        _builtIns = BuiltInCatalogProvider.Load();
        ReloadData();
        ActiveCulture = ResolveInitialCulture(preferredCulture);
        _formatCulture = ResolveFormatCulture(ActiveCulture);
    }

    /// <summary>Translates a key and, when arguments are given, formats it in the active culture.</summary>
    public string Translate(string key, params object[] args)
    {
        string value = _data.Resolve(ActiveCulture, key);
        return args.Length == 0 ? value : string.Format(_formatCulture, value, args);
    }

    /// <summary>Switches the active language and refreshes all bound texts. No-op for an unknown culture.</summary>
    public void SetCulture(string? culture)
    {
        if (string.IsNullOrWhiteSpace(culture))
        {
            return;
        }

        string normalized = culture.Trim().ToLowerInvariant();
        if (normalized == ActiveCulture || !_data.HasCulture(normalized))
        {
            return;
        }

        ActiveCulture = normalized;
        _formatCulture = ResolveFormatCulture(normalized);
        RaiseLanguageRefreshed();
    }

    /// <summary>Re-reads the external language folder (after the user edited or added a file).</summary>
    public void Reload()
    {
        ReloadData();

        // The active culture may have vanished (file deleted) -> fall back.
        if (!_data.HasCulture(ActiveCulture))
        {
            ActiveCulture = _data.HasCulture("en") ? "en" : ActiveCulture;
            _formatCulture = ResolveFormatCulture(ActiveCulture);
        }

        RaiseLanguageRefreshed();
    }

    /// <summary>
    /// Writes a template file for a new culture into the user language folder (all keys present, English
    /// values as context) and returns its path.
    /// </summary>
    public string CreateTemplate(string targetCulture)
    {
        Directory.CreateDirectory(_userLangDir);

        LanguageCatalog baseCatalog =
            _builtIns.FirstOrDefault(c => LocalizationData.Normalize(c.Meta.Culture) == "en")
            ?? _builtIns.FirstOrDefault()
            ?? new LanguageCatalog(new LanguageMeta(), new Dictionary<string, string>(), true, null);

        string json = LocalizationCatalogSerializer.CreateTemplateJson(baseCatalog, targetCulture, AppVersion());
        string safeCulture = MakeFileNameSafe(targetCulture);
        string path = Path.Combine(_userLangDir, $"template.{safeCulture}.json");
        File.WriteAllText(path, json);
        return path;
    }

    /// <summary>Opens the user language folder in the file explorer (creating it if needed).</summary>
    public string OpenUserLanguageFolder()
    {
        Directory.CreateDirectory(_userLangDir);
        Process.Start(new ProcessStartInfo(_userLangDir) { UseShellExecute = true });
        return _userLangDir;
    }

    private void ReloadData() => _data = new LocalizationLoader(_builtIns).Load(_userLangDir);

    private void RaiseLanguageRefreshed()
    {
        OnPropertyChanged(IndexerName);
        OnPropertyChanged(nameof(ActiveCulture));
        CultureChanged?.Invoke(this, EventArgs.Empty);
    }

    // Preferred culture if available; else the OS UI culture; else the fallback.
    private string ResolveInitialCulture(string? preferred)
    {
        if (!string.IsNullOrWhiteSpace(preferred) && _data.HasCulture(preferred))
        {
            return LocalizationData.Normalize(preferred);
        }

        string osCulture = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (_data.HasCulture(osCulture))
        {
            return LocalizationData.Normalize(osCulture);
        }

        return _data.FallbackCulture;
    }

    private static CultureInfo ResolveFormatCulture(string culture)
    {
        try
        {
            return CultureInfo.GetCultureInfo(culture);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static string AppVersion() =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? string.Empty;

    private static string MakeFileNameSafe(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        return new string(value.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
