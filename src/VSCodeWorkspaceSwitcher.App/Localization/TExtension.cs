using System.Windows.Data;
using System.Windows.Markup;

namespace VSCodeWorkspaceSwitcher.App.Localization;

/// <summary>
/// XAML markup extension for translated text: <c>Text="{loc:T Settings.Title}"</c>. Produces a one-way
/// binding to the <see cref="LocalizationManager"/> indexer, so the text updates automatically when the
/// language changes at runtime. The class is named <c>TExtension</c> so XAML addresses it as <c>T</c>
/// (WPF drops the "Extension" suffix).
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TExtension : MarkupExtension
{
    public TExtension()
    {
    }

    public TExtension(string key)
    {
        Key = key;
    }

    /// <summary>The translation key, e.g. "Settings.Title".</summary>
    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        // Bind to Instance["<Key>"]; PropertyChanged("Item[]") on a culture switch refreshes the target.
        var binding = new Binding($"[{Key}]")
        {
            Source = LocalizationManager.Instance,
            Mode = BindingMode.OneWay,
        };

        return binding.ProvideValue(serviceProvider);
    }
}
