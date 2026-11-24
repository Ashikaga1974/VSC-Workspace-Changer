using VSCodeWorkspaceSwitcher.App.Mvvm;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// ViewModel for the about dialog. Provides the static application metadata from <see cref="AppInfo"/>
/// for binding in the <c>AboutWindow</c>.
/// </summary>
public sealed class AboutViewModel : ObservableObject
{
    /// <summary>Display version, e.g. „v0.0.10".</summary>
    public string Version => AppInfo.Version;

    /// <summary>Manufacturer name.</summary>
    public string Manufacturer => AppInfo.Manufacturer;

    /// <summary>Project website (shown as a link).</summary>
    public string Website => AppInfo.Website;

    /// <summary>Copyright and license line.</summary>
    public string Copyright => AppInfo.Copyright;
}
