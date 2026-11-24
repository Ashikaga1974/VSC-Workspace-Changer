using System.Windows;
using System.Windows.Input;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Simple, theme-conformant input dialog for a group name (create and rename). Returns the trimmed name via
/// <see cref="Prompt"/>, or null when cancelled.
/// </summary>
public partial class GroupNameDialog : Window
{
    private GroupNameDialog()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Shows the dialog modally over <paramref name="owner"/> and returns the entered name, or null on cancel
    /// or empty input. <paramref name="prompt"/> labels the field, <paramref name="initial"/> pre-fills it
    /// (for renaming).
    /// </summary>
    public static string? Ask(Window owner, string prompt, string initial = "")
    {
        var dialog = new GroupNameDialog { Owner = owner };
        dialog.PromptText.Text = prompt;
        dialog.NameBox.Text = initial;
        dialog.Loaded += (_, _) =>
        {
            dialog.NameBox.Focus();
            dialog.NameBox.SelectAll();
        };

        bool confirmed = dialog.ShowDialog() == true;
        string name = dialog.NameBox.Text.Trim();
        return confirmed && name.Length > 0 ? name : null;
    }

    private void OnNameBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            DialogResult = true;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
