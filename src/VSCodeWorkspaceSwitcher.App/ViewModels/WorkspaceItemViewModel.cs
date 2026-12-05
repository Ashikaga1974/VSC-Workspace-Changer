using System.Windows.Media;
using VSCodeWorkspaceSwitcher.App.Mvvm;
using VSCodeWorkspaceSwitcher.Core.Models;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// Representation of a single workspace in the list: name (possibly renamed), color tile, running state, as
/// well as inline renaming and hidden state.
/// </summary>
public sealed class WorkspaceItemViewModel : ObservableObject
{
    private readonly Action<WorkspaceItemViewModel> _onNameChanged;

    private string? _customName;
    private bool _isRunning;
    private bool _isForeground;
    private bool _isEditing;
    private bool _isHidden;
    private bool _isPinned;
    private string? _gitBranch;
    private bool _isDirty;
    private int _ahead;
    private int _behind;
    private bool _isSyncing;
    private bool _fetchOnStart;
    private RepoFetchStatus _fetchStatus = RepoFetchStatus.NotFetched;
    private Brush _colorBrush;
    private string _editName = string.Empty;
    private string? _groupId;
    private WorkspaceGroupViewModel? _group;

    /// <summary>
    /// Creates the item from the scan data, the color brush and the stored customizations.
    /// </summary>
    public WorkspaceItemViewModel(
        WorkspaceInfo info,
        Brush colorBrush,
        string? customName,
        bool isHidden,
        bool isPinned,
        string? groupId,
        Action<WorkspaceItemViewModel> onNameChanged)
    {
        Name = info.Name;
        FilePath = info.FilePath;
        RepositoryPath = info.RepositoryPath;
        _colorBrush = colorBrush;
        _customName = customName;
        _isHidden = isHidden;
        _isPinned = isPinned;
        _groupId = groupId;
        _onNameChanged = onNameChanged;
    }

    /// <summary>
    /// Id of the assigned group (<see cref="Configuration.WorkspaceGroup.Id"/>), or null when the workspace
    /// belongs to no group.
    /// </summary>
    public string? GroupId
    {
        get => _groupId;
        set => _groupId = value;
    }

    /// <summary>
    /// Group display VM, which also serves as the list's grouping key. Set by the ViewModel once the group
    /// structure is built.
    /// </summary>
    public WorkspaceGroupViewModel? Group
    {
        get => _group;
        set => SetProperty(ref _group, value);
    }

    /// <summary>Original name (file name without extension).</summary>
    public string Name { get; }

    /// <summary>Path to the .code-workspace file (tooltip/open/key).</summary>
    public string FilePath { get; }

    /// <summary>Git repository root of the workspace, or null when not in a git repository.</summary>
    public string? RepositoryPath { get; }

    /// <summary>
    /// Color of the tile: user override, otherwise from the workspace file, otherwise default gray. Settable
    /// so a color changed in the context menu is applied immediately without a rescan.
    /// </summary>
    public Brush ColorBrush
    {
        get => _colorBrush;
        set => SetProperty(ref _colorBrush, value);
    }

    /// <summary>Custom display name, or null for the original name.</summary>
    public string? CustomName
    {
        get => _customName;
        private set
        {
            if (SetProperty(ref _customName, value))
            {
                OnPropertyChanged(nameof(DisplayName));
            }
        }
    }

    /// <summary>Displayed name: custom name, otherwise original name.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(CustomName) ? Name : CustomName!;

    /// <summary>Whether a VSCode window with this workspace is currently open.</summary>
    public bool IsRunning
    {
        get => _isRunning;
        set => SetProperty(ref _isRunning, value);
    }

    /// <summary>Whether this workspace runs in the Windows foreground window (active).</summary>
    public bool IsForeground
    {
        get => _isForeground;
        set => SetProperty(ref _isForeground, value);
    }

    /// <summary>Whether the workspace is hidden in the normal view.</summary>
    public bool IsHidden
    {
        get => _isHidden;
        set => SetProperty(ref _isHidden, value);
    }

    /// <summary>Whether the workspace is pinned as a favorite (appears at the top of the list).</summary>
    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    /// <summary>Current git branch, or null when the workspace is not in a git repository.</summary>
    public string? GitBranch
    {
        get => _gitBranch;
        set
        {
            if (SetProperty(ref _gitBranch, value))
            {
                OnPropertyChanged(nameof(HasGit));
            }
        }
    }

    /// <summary>Whether the git repository has uncommitted changes.</summary>
    public bool IsDirty
    {
        get => _isDirty;
        set => SetProperty(ref _isDirty, value);
    }

    /// <summary>Number of commits the branch is ahead of the upstream (0 = no upstream or level).</summary>
    public int Ahead
    {
        get => _ahead;
        set
        {
            if (SetProperty(ref _ahead, value))
            {
                OnPropertyChanged(nameof(HasAhead));
            }
        }
    }

    /// <summary>Number of commits the branch is behind the upstream (0 = no upstream or level).</summary>
    public int Behind
    {
        get => _behind;
        set
        {
            if (SetProperty(ref _behind, value))
            {
                OnPropertyChanged(nameof(HasBehind));
                OnPropertyChanged(nameof(CanPull));
            }
        }
    }

    /// <summary>Whether the workspace belongs to a git repository (controls the Fetch/Pull menu entries).</summary>
    public bool HasRepository => RepositoryPath is not null;

    /// <summary>Whether a fetch or pull is currently running for this workspace's repository.</summary>
    public bool IsSyncing
    {
        get => _isSyncing;
        set
        {
            if (SetProperty(ref _isSyncing, value))
            {
                OnPropertyChanged(nameof(CanFetch));
                OnPropertyChanged(nameof(CanPull));
                NotifyFetchSymbol();
            }
        }
    }

    /// <summary>Whether the repository is fetched once after the app start (context menu „Beim Start fetchen").</summary>
    public bool FetchOnStart
    {
        get => _fetchOnStart;
        set
        {
            if (SetProperty(ref _fetchOnStart, value))
            {
                NotifyFetchSymbol();
            }
        }
    }

    /// <summary>Fetch state of the repository in this session (shared by all tiles of the same repository).</summary>
    public RepoFetchStatus FetchStatus
    {
        get => _fetchStatus;
        set
        {
            if (SetProperty(ref _fetchStatus, value))
            {
                NotifyFetchSymbol();
            }
        }
    }

    /// <summary>
    /// Whether the ⤓ symbol is shown: for „fetch on start" workspaces always, for the others only while a
    /// fetch/pull runs – so a running sync is visible on every tile.
    /// </summary>
    public bool ShowsFetchSymbol => HasRepository && (_fetchOnStart || _isSyncing);

    /// <summary>Appearance of the ⤓ symbol.</summary>
    public FetchSymbolVisual FetchSymbolVisual => _fetchStatus.ToVisual(_isSyncing);

    /// <summary>Tooltip of the ⤓ symbol (state, time, click action).</summary>
    public string FetchSymbolTooltip => _fetchStatus.Describe(_isSyncing);

    /// <summary>Re-reads the localized tooltip after a language switch.</summary>
    public void RefreshFetchTooltip() => OnPropertyChanged(nameof(FetchSymbolTooltip));

    private void NotifyFetchSymbol()
    {
        OnPropertyChanged(nameof(ShowsFetchSymbol));
        OnPropertyChanged(nameof(FetchSymbolVisual));
        OnPropertyChanged(nameof(FetchSymbolTooltip));
    }

    /// <summary>Whether „Fetch" is available: a repository and no sync running.</summary>
    public bool CanFetch => HasRepository && !_isSyncing;

    /// <summary>Whether „Pull" is available: known incoming commits (↓ &gt; 0) and no sync running.</summary>
    public bool CanPull => HasRepository && _behind > 0 && !_isSyncing;

    /// <summary>Whether the branch is ahead of the upstream (controls the ↑ display).</summary>
    public bool HasAhead => _ahead > 0;

    /// <summary>Whether the branch is behind the upstream (controls the ↓ display).</summary>
    public bool HasBehind => _behind > 0;

    /// <summary>Whether a git branch is known for the workspace (controls the branch display).</summary>
    public bool HasGit => !string.IsNullOrEmpty(_gitBranch);

    /// <summary>Whether the inline editor for the name is currently active.</summary>
    public bool IsEditing
    {
        get => _isEditing;
        private set => SetProperty(ref _isEditing, value);
    }

    /// <summary>Buffer for the inline editor.</summary>
    public string EditName
    {
        get => _editName;
        set => SetProperty(ref _editName, value);
    }

    /// <summary>Starts inline renaming and fills the buffer with the current display name.</summary>
    public void BeginRename()
    {
        EditName = DisplayName;
        IsEditing = true;
    }

    /// <summary>
    /// Applies the entered name. Empty or equal to the original name resets to the original name. Persisted
    /// via the callback.
    /// </summary>
    public void CommitRename()
    {
        if (!IsEditing)
        {
            return;
        }

        IsEditing = false;
        string trimmed = EditName.Trim();
        CustomName = string.IsNullOrEmpty(trimmed) || trimmed == Name ? null : trimmed;
        _onNameChanged(this);
    }

    /// <summary>Cancels renaming without a change.</summary>
    public void CancelRename() => IsEditing = false;

    /// <summary>Resets to the original name and persists.</summary>
    public void ResetName()
    {
        CustomName = null;
        _onNameChanged(this);
    }
}
