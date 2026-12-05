using System.Collections.ObjectModel;
using VSCodeWorkspaceSwitcher.App.Mvvm;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>A result row of the quick switcher: the workspace plus the name of its group (null = ungrouped).</summary>
public sealed record QuickSwitcherItem(WorkspaceItemViewModel Workspace, string? GroupName);

/// <summary>
/// Logic of the quick switcher overlay: re-ranks the workspaces on every keystroke and opens the selected one
/// (or the best match). Search and opening are injected, so the overlay shares the ranking and the
/// „activate if open" behavior of the main list.
/// </summary>
public sealed class QuickSwitcherViewModel : ObservableObject
{
    private readonly Func<string, IReadOnlyList<QuickSwitcherItem>> _search;
    private readonly Action<WorkspaceItemViewModel> _open;
    private string _query = string.Empty;
    private QuickSwitcherItem? _selectedItem;

    public QuickSwitcherViewModel(Func<string, IReadOnlyList<QuickSwitcherItem>> search, Action<WorkspaceItemViewModel> open)
    {
        _search = search;
        _open = open;
        Refresh();
    }

    /// <summary>Ranked results for the current query.</summary>
    public ObservableCollection<QuickSwitcherItem> Results { get; } = [];

    /// <summary>Search text; every change re-ranks and selects the best match.</summary>
    public string Query
    {
        get => _query;
        set
        {
            if (SetProperty(ref _query, value ?? string.Empty))
            {
                Refresh();
            }
        }
    }

    /// <summary>Currently highlighted row (keyboard or mouse).</summary>
    public QuickSwitcherItem? SelectedItem
    {
        get => _selectedItem;
        set => SetProperty(ref _selectedItem, value);
    }

    /// <summary>Whether the query matches nothing (shows the „nothing found" line).</summary>
    public bool IsEmpty => Results.Count == 0;

    /// <summary>Moves the selection by <paramref name="delta"/> rows, clamped to the list (no wrap-around).</summary>
    public void MoveSelection(int delta)
    {
        if (Results.Count == 0)
        {
            return;
        }

        int current = _selectedItem is null ? -1 : Results.IndexOf(_selectedItem);
        int next = Math.Clamp(current + delta, 0, Results.Count - 1);
        SelectedItem = Results[next];
    }

    /// <summary>
    /// Opens the selected workspace, or the best match when nothing is selected. Returns false when there is
    /// nothing to open (the overlay then stays open).
    /// </summary>
    public bool OpenSelected()
    {
        QuickSwitcherItem? target = _selectedItem ?? Results.FirstOrDefault();
        if (target is null)
        {
            return false;
        }

        _open(target.Workspace);
        return true;
    }

    private void Refresh()
    {
        Results.Clear();
        foreach (QuickSwitcherItem item in _search(_query.Trim()))
        {
            Results.Add(item);
        }

        SelectedItem = Results.FirstOrDefault();
        OnPropertyChanged(nameof(IsEmpty));
    }
}
