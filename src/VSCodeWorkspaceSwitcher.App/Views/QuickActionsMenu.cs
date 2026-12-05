using System.Windows;
using System.Windows.Controls;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.App.ViewModels;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Builds the „Öffnen in" submenu of a workspace tile. Shared by the upright widget and the taskbar bar so
/// both offer exactly the same entries.
/// </summary>
internal static class QuickActionsMenu
{
    /// <summary>
    /// Handles SubmenuOpened of the „Öffnen in" entry: rebuilds the submenu for the tile's workspace. The
    /// browser entry is resolved only now (short git call), so it reflects the current remote.
    /// </summary>
    public static void OnSubmenuOpened(object sender, RoutedEventArgs e, MainViewModel viewModel,
        Func<object, WorkspaceItemViewModel?> itemFrom)
    {
        // SubmenuOpened bubbles; only react to this entry itself.
        if (!ReferenceEquals(e.OriginalSource, sender) || sender is not MenuItem menu
            || itemFrom(menu) is not WorkspaceItemViewModel item)
        {
            return;
        }

        Populate(menu, item, viewModel);
    }

    private static void Populate(MenuItem menu, WorkspaceItemViewModel item, MainViewModel viewModel)
    {
        menu.Items.Clear();
        menu.Items.Add(Entry(Loc.T("Ctx.OpenIn.Terminal"), () => viewModel.OpenTerminal(item)));
        menu.Items.Add(Entry(Loc.T("Ctx.OpenIn.Explorer"), () => viewModel.OpenInExplorer(item)));
        menu.Items.Add(BrowserEntry(viewModel.GetBrowserUrl(item), viewModel));
        menu.Items.Add(new Separator());
        menu.Items.Add(Entry(Loc.T("Ctx.OpenIn.CopyPath"), () => viewModel.CopyPath(item)));
    }

    /// <summary>Browser entry with the host in the label; disabled when no web address could be derived.</summary>
    private static MenuItem BrowserEntry(string? url, MainViewModel viewModel)
    {
        if (url is null || !Uri.TryCreate(url, UriKind.Absolute, out Uri? uri))
        {
            return new MenuItem { Header = Loc.T("Ctx.OpenIn.Browser"), IsEnabled = false };
        }

        MenuItem entry = Entry(Loc.T("Ctx.OpenIn.BrowserHost", uri.Host), () => viewModel.OpenInBrowser(url));
        entry.ToolTip = url;
        return entry;
    }

    private static MenuItem Entry(string header, Action onClick)
    {
        var entry = new MenuItem { Header = header };
        entry.Click += (_, _) => onClick();
        return entry;
    }
}
