using VSCodeWorkspaceSwitcher.App.Mvvm;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// Display representative of a workspace group. Also serves as the grouping key of the
/// <c>CollectionViewSource</c> (reference equality – all items of a group share the same instance) and as
/// the carrier of the expandable state.
/// </summary>
public sealed class WorkspaceGroupViewModel : ObservableObject
{
    private readonly Action<WorkspaceGroupViewModel>? _onExpandedChanged;
    private string _displayName;
    private bool _isExpanded;
    private bool _hasRunning;

    /// <summary>
    /// Creates the group VM. <paramref name="id"/> is null for the „Ohne Gruppe" collection section.
    /// <paramref name="onExpandedChanged"/> persists the expanded state (null for the ungrouped section,
    /// whose state is deliberately not saved).
    /// </summary>
    public WorkspaceGroupViewModel(
        string? id,
        string displayName,
        bool isExpanded,
        Action<WorkspaceGroupViewModel>? onExpandedChanged)
    {
        Id = id;
        _displayName = displayName;
        _isExpanded = isExpanded;
        _onExpandedChanged = onExpandedChanged;
    }

    /// <summary>Group id, or null for the „Ohne Gruppe" section.</summary>
    public string? Id { get; }

    /// <summary>Whether this is the collection section of unassigned workspaces.</summary>
    public bool IsUngrouped => Id is null;

    /// <summary>Heading of the section.</summary>
    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    /// <summary>
    /// Whether at least one workspace of the group is currently open. Controls the „running" dot at the
    /// section header – important mainly for a collapsed section, where the tiles are not visible.
    /// </summary>
    public bool HasRunning
    {
        get => _hasRunning;
        set => SetProperty(ref _hasRunning, value);
    }

    /// <summary>
    /// Whether the section is expanded. Bound two-way to the expander; a change persists the state via the
    /// callback.
    /// </summary>
    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (SetProperty(ref _isExpanded, value))
            {
                _onExpandedChanged?.Invoke(this);
            }
        }
    }
}
