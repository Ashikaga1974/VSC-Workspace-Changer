using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace VSCodeWorkspaceSwitcher.App.Converters;

/// <summary>
/// Returns <see cref="Visibility.Visible"/> for false and <see cref="Visibility.Collapsed"/> for true.
/// Counterpart to the built-in BooleanToVisibilityConverter (e.g. to show an element exactly when a flag is
/// not set).
/// </summary>
public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Collapsed;
}
