using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using VSCodeWorkspaceSwitcher.App.Configuration;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.App.Mvvm;
using VSCodeWorkspaceSwitcher.Core.Detection;
using VSCodeWorkspaceSwitcher.Core.Git;
using VSCodeWorkspaceSwitcher.Core.Launch;
using VSCodeWorkspaceSwitcher.Core.Models;
using VSCodeWorkspaceSwitcher.Core.Ordering;
using VSCodeWorkspaceSwitcher.Core.Scanning;
using VSCodeWorkspaceSwitcher.Core.Search;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>
/// Main logic of the window: holds the workspace list, applies the stored customizations (name, order,
/// hidden) and polls the open VSCode windows in a timer to mark running and the active workspace. The
/// directory scan runs only at start and on manual refresh, while the running-state polling is cheap via
/// window enumeration.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    // Neutral tile color when the workspace file stores no color.
    private static readonly Brush DefaultColorBrush = CreateFrozenBrush(Color.FromRgb(0x5A, 0x5A, 0x66));

    private readonly WorkspaceScanner _scanner;
    private readonly IVSCodeWindowDetector _detector;
    private readonly WindowActivator _activator;
    private readonly VSCodeLauncher _launcher;
    private readonly GitStatusReader _gitReader;
    private readonly TerminalLauncher _terminalLauncher;
    private readonly GitRemoteReader _remoteReader;
    private readonly GitSyncRunner _syncRunner;

    // Keeps a fetch/pull message visible long enough to read; the status line is overwritten every few seconds.
    private readonly DispatcherTimer _syncMessageTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly AppSettings _settings;
    private readonly AppSettingsStore _settingsStore;
    private readonly DispatcherTimer _timer;

    // Git status is expensive (one process call per repo) -> poll less often than the running state.
    private readonly DispatcherTimer _gitTimer = new() { Interval = TimeSpan.FromSeconds(15) };

    // Rescans the directory for added/removed workspaces. Separate (and slower) than the running-state poll,
    // because a full directory scan plus list rebuild is far more expensive.
    private readonly DispatcherTimer _scanTimer = new();

    // All found workspaces (including hidden ones); Workspaces (below) is the filtered view.
    private readonly List<WorkspaceItemViewModel> _allWorkspaces = [];

    // Group VMs by group id (also the list's grouping key); survives rebuilds so the expanded state is kept.
    // The ungrouped section has its own fixed instance.
    private readonly Dictionary<string, WorkspaceGroupViewModel> _groupVmById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _groupSortById = new(StringComparer.Ordinal);
    private readonly WorkspaceGroupViewModel _ungrouped;

    private string _statusText = string.Empty;
    private string _otherWindowsText = string.Empty;
    private bool _hasOtherWindows;
    private bool _isOtherWindowsExpanded = true;
    private string _otherWindowsSignature = string.Empty;
    private int _runningCount;
    private bool _showHidden;
    private AttentionFilter _attentionFilter;
    private int _uncommittedCount;
    private int _unpushedCount;
    private string _searchText = string.Empty;

    // Increments on every rescan so a still-running git run is discarded after a rescan.
    private int _scanGeneration;
    private bool _gitRefreshRunning;

    // Reacts without delay to foreground changes (active workspace), instead of only polling in the timer.
    private readonly WinEventDelegate _foregroundProc;
    private IntPtr _foregroundHook;

    /// <summary>Creates the ViewModel with its dependencies (the composition root wires them up).</summary>
    public MainViewModel(
        WorkspaceScanner scanner,
        IVSCodeWindowDetector detector,
        WindowActivator activator,
        VSCodeLauncher launcher,
        GitStatusReader gitReader,
        TerminalLauncher terminalLauncher,
        GitRemoteReader remoteReader,
        GitSyncRunner syncRunner,
        AppSettings settings,
        AppSettingsStore settingsStore)
    {
        _scanner = scanner;
        _detector = detector;
        _activator = activator;
        _launcher = launcher;
        _gitReader = gitReader;
        _terminalLauncher = terminalLauncher;
        _remoteReader = remoteReader;
        _syncRunner = syncRunner;
        _settings = settings;
        _settingsStore = settingsStore;

        // The expanded state of the ungrouped section is deliberately not persisted (no callback).
        _ungrouped = new WorkspaceGroupViewModel(null, Loc.T("Group.Ungrouped"), isExpanded: true, onExpandedChanged: null);

        OpenWorkspaceCommand = new RelayCommand<WorkspaceItemViewModel>(OpenWorkspace);
        OpenEmptyWindowCommand = new RelayCommand(OpenEmptyWindow);
        RefreshCommand = new RelayCommand(RescanWorkspaces);
        ToggleShowHiddenCommand = new RelayCommand(() => ShowHidden = !ShowHidden);
        FetchAllCommand = new RelayCommand(() => _ = FetchAllAsync());
        DismissSyncMessageCommand = new RelayCommand(ClearSyncMessage);
        _syncMessageTimer.Tick += (_, _) => ClearSyncMessage();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Clamp(settings.RefreshIntervalSeconds, 1, 60)),
        };
        _scanTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(settings.DirectoryScanIntervalSeconds, 5, 3600));
        _timer.Tick += (_, _) => UpdateRunningState();
        _gitTimer.Tick += (_, _) => _ = RefreshGitStatusAsync();
        _scanTimer.Tick += (_, _) => RescanIfChanged();

        // Keep the delegate as a field so the GC does not collect it while the hook is active.
        _foregroundProc = OnForegroundChanged;

        // Re-render the computed texts (status line, "ungrouped" heading) when the UI language changes at
        // runtime – the {loc:T} bindings update on their own, these calculated strings do not.
        LocalizationManager.Instance.CultureChanged += OnCultureChanged;
    }

    /// <summary>Refreshes language-dependent computed texts after a runtime language switch.</summary>
    private void OnCultureChanged(object? sender, EventArgs e)
    {
        _ungrouped.DisplayName = Loc.T("Group.Ungrouped");
        OnPropertyChanged(nameof(UncommittedChipText));
        OnPropertyChanged(nameof(UnpushedChipText));
        foreach (WorkspaceItemViewModel item in _allWorkspaces)
        {
            item.RefreshFetchTooltip();
        }

        UpdateFetchFailureSummary();
        UpdateRunningState();
    }

    /// <summary>Display version of the application (from the assembly, format „v1.0.0") for the header.</summary>
    public string AppVersion
    {
        get
        {
            Version? version = typeof(MainViewModel).Assembly.GetName().Version;
            return version is null ? string.Empty : $"v{version.Major}.{version.Minor}.{version.Build}";
        }
    }

    /// <summary>The currently visible workspaces (filtered by hidden state).</summary>
    public ObservableCollection<WorkspaceItemViewModel> Workspaces { get; } = [];

    /// <summary>
    /// User-defined groups (without the „Ohne Gruppe" collection section), sorted by order. Used by the
    /// context menu for assignment and as stable grouping keys of the list.
    /// </summary>
    public ObservableCollection<WorkspaceGroupViewModel> Groups { get; } = [];

    /// <summary>Open VSCode windows without a list entry (loose folders/unknown projects), once per folder.</summary>
    public ObservableCollection<OtherWindowItemViewModel> OtherWindows { get; } = [];

    /// <summary>Opens the given workspace in VSCode.</summary>
    public ICommand OpenWorkspaceCommand { get; }

    /// <summary>Opens a new, empty VSCode window.</summary>
    public ICommand OpenEmptyWindowCommand { get; }

    /// <summary>Searches the root directory again.</summary>
    public ICommand RefreshCommand { get; }

    /// <summary>Toggles the display of hidden workspaces.</summary>
    public ICommand ToggleShowHiddenCommand { get; }

    /// <summary>Fetches all non-hidden repositories once, without login prompts.</summary>
    public ICommand FetchAllCommand { get; }

    /// <summary>Hides the fetch/pull message line (click on it).</summary>
    public ICommand DismissSyncMessageCommand { get; }

    /// <summary>
    /// Free text of the quick search. Non-empty restricts the list to fuzzy matches (name/display name) and
    /// sorts by match quality instead of the normal display order.
    /// </summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Active „Offene Baustellen" filter; reset automatically when nothing matches it anymore.</summary>
    public AttentionFilter AttentionFilter
    {
        get => _attentionFilter;
        private set
        {
            if (SetProperty(ref _attentionFilter, value))
            {
                OnPropertyChanged(nameof(IsUncommittedFilterActive));
                OnPropertyChanged(nameof(IsUnpushedFilterActive));
                ApplyFilter();
            }
        }
    }

    /// <summary>Toggle state of the „uncommitted" chip; switching it on replaces any other filter.</summary>
    public bool IsUncommittedFilterActive
    {
        get => _attentionFilter == AttentionFilter.Uncommitted;
        set => AttentionFilter = value ? AttentionFilter.Uncommitted : AttentionFilter.None;
    }

    /// <summary>Toggle state of the „unpushed" chip; switching it on replaces any other filter.</summary>
    public bool IsUnpushedFilterActive
    {
        get => _attentionFilter == AttentionFilter.Unpushed;
        set => AttentionFilter = value ? AttentionFilter.Unpushed : AttentionFilter.None;
    }

    /// <summary>Number of listable workspaces with uncommitted changes (independent of search and filter).</summary>
    public int UncommittedCount
    {
        get => _uncommittedCount;
        private set
        {
            if (SetProperty(ref _uncommittedCount, value))
            {
                OnPropertyChanged(nameof(HasAttention));
                OnPropertyChanged(nameof(HasUncommitted));
                OnPropertyChanged(nameof(UncommittedChipText));
            }
        }
    }

    /// <summary>Whether the „uncommitted" chip is shown.</summary>
    public bool HasUncommitted => _uncommittedCount > 0;

    /// <summary>Label of the „uncommitted" chip, e.g. „2 uncommittet".</summary>
    public string UncommittedChipText => Loc.T("Main.Chip.Uncommitted", _uncommittedCount);

    /// <summary>Number of listable workspaces ahead of their upstream (independent of search and filter).</summary>
    public int UnpushedCount
    {
        get => _unpushedCount;
        private set
        {
            if (SetProperty(ref _unpushedCount, value))
            {
                OnPropertyChanged(nameof(HasAttention));
                OnPropertyChanged(nameof(HasUnpushed));
                OnPropertyChanged(nameof(UnpushedChipText));
            }
        }
    }

    /// <summary>Whether the „unpushed" chip is shown.</summary>
    public bool HasUnpushed => _unpushedCount > 0;

    /// <summary>Label of the „unpushed" chip, e.g. „↑ 1 ungepusht".</summary>
    public string UnpushedChipText => Loc.T("Main.Chip.Unpushed", _unpushedCount);

    /// <summary>Whether at least one chip is shown – the chip row stays collapsed otherwise.</summary>
    public bool HasAttention => _uncommittedCount > 0 || _unpushedCount > 0;

    /// <summary>Switches the attention filter off (e.g. when changing to the taskbar bar, which has no chips).</summary>
    public void ClearAttentionFilter() => AttentionFilter = AttentionFilter.None;

    /// <summary>Whether hidden workspaces are shown (dimmed) as well.</summary>
    public bool ShowHidden
    {
        get => _showHidden;
        set
        {
            if (SetProperty(ref _showHidden, value))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Status line (number of workspaces / running instances).</summary>
    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    /// <summary>Number of currently running workspaces (for the tray badge).</summary>
    public int RunningCount
    {
        get => _runningCount;
        private set => SetProperty(ref _runningCount, value);
    }

    /// <summary>Hint line about open VSCode windows that belong to no listed workspace.</summary>
    public string OtherWindowsText
    {
        get => _otherWindowsText;
        private set => SetProperty(ref _otherWindowsText, value);
    }

    /// <summary>Whether there are open VSCode windows without a matching list entry (controls visibility).</summary>
    public bool HasOtherWindows
    {
        get => _hasOtherWindows;
        private set => SetProperty(ref _hasOtherWindows, value);
    }

    /// <summary>Whether the button list of the other VSCode instances is expanded (start: expanded).</summary>
    public bool IsOtherWindowsExpanded
    {
        get => _isOtherWindowsExpanded;
        set => SetProperty(ref _isOtherWindowsExpanded, value);
    }

    /// <summary>Raised when the number of running workspaces changes (tray update).</summary>
    public event EventHandler? RunningCountChanged;

    /// <summary>
    /// Runs the first scan, starts the fallback polling and registers the foreground hook that updates the
    /// active marking immediately on a window change.
    /// </summary>
    public void Start()
    {
        RescanWorkspaces();
        _timer.Start();
        _gitTimer.Start();
        _scanTimer.Start();
        ScheduleStartFetch();

        // OUTOFCONTEXT delivers the callback on this (UI) thread -> no dispatcher marshalling needed.
        _foregroundHook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _foregroundProc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>Stops polling and the foreground hook.</summary>
    public void Stop()
    {
        _timer.Stop();
        _gitTimer.Stop();
        _scanTimer.Stop();

        if (_foregroundHook != IntPtr.Zero)
        {
            UnhookWinEvent(_foregroundHook);
            _foregroundHook = IntPtr.Zero;
        }
    }

    private void OnForegroundChanged(IntPtr hook, uint eventType, IntPtr handle, int idObject, int idChild, uint thread, uint time) =>
        UpdateRunningState();

    /// <summary>
    /// Searches the configured root directory, applies the stored customizations and rebuilds the list.
    /// Afterwards the running state is updated immediately.
    /// </summary>
    public void RescanWorkspaces() => RebuildFrom(_scanner.Scan(_settings.RepositoryRoots));

    /// <summary>
    /// Periodic scan: reads the directory again but only rebuilds the list when the set of workspaces actually
    /// changed (one was added or removed). Avoids the rebuild – and the selection/scroll reset plus git refresh
    /// it entails – on every tick when nothing changed.
    /// </summary>
    private void RescanIfChanged()
    {
        IReadOnlyList<WorkspaceInfo> found = _scanner.Scan(_settings.RepositoryRoots);
        if (WorkspaceSetComparer.HasChanged(
                _allWorkspaces.Select(w => w.FilePath),
                found.Select(f => f.FilePath)))
        {
            RebuildFrom(found);
        }
    }

    /// <summary>Rebuilds the full workspace list from a scan result and refreshes running and git state.</summary>
    private void RebuildFrom(IReadOnlyList<WorkspaceInfo> found)
    {
        SyncGroups();

        _allWorkspaces.Clear();
        foreach ((WorkspaceInfo info, WorkspaceOverride? ov) in found
            .Select(info => (info, ov: GetOverride(info.FilePath)))
            .OrderBy(x => x.ov?.SortOrder ?? int.MaxValue)
            .ThenBy(x => x.info.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new WorkspaceItemViewModel(
                info,
                // A manually set color takes precedence over the one from the workspace file. An empty or
                // whitespace override must not shadow the file color – treat it as "no override".
                BrushFromHex(string.IsNullOrWhiteSpace(ov?.ColorOverride) ? info.Color : ov!.ColorOverride),
                ov?.CustomName,
                ov?.Hidden ?? false,
                ov?.Pinned ?? false,
                ov?.GroupId,
                PersistName)
            {
                FetchOnStart = ov?.FetchOnStart ?? false,
            };

            // Fetch state and a running sync live per repository – the new instance takes them over.
            if (item.RepositoryPath is string repo)
            {
                item.FetchStatus = FetchStatusOf(repo);
                item.IsSyncing = _syncingRepos.Contains(repo);
            }

            _allWorkspaces.Add(item);
        }

        // New item instances -> invalidate any running git run and kick off a fresh one.
        _scanGeneration++;
        ApplyFilter();
        _ = RefreshGitStatusAsync();
    }

    /// <summary>
    /// Updates branch and dirty status of all workspaces in a git repository. The git calls run bundled in
    /// the background (thread pool); the results are then applied on the UI thread. A still-running run is not
    /// started again; an intervening rescan (changed generation) discards the results, since they belong to
    /// old item instances.
    /// </summary>
    private async Task RefreshGitStatusAsync()
    {
        if (_gitRefreshRunning)
        {
            return;
        }

        _gitRefreshRunning = true;
        int generation = _scanGeneration;
        try
        {
            List<(WorkspaceItemViewModel Item, string Repo)> targets = _allWorkspaces
                .Where(w => w.RepositoryPath is not null)
                .Select(w => (w, w.RepositoryPath!))
                .ToList();

            if (targets.Count == 0)
            {
                return;
            }

            List<(WorkspaceItemViewModel Item, GitStatus? Status)> results = await Task.Run(() =>
                targets
                    .Select(t => (t.Item, Status: _gitReader.Read(t.Repo)))
                    .ToList());

            // Rescanned during the background run -> results belong to discarded items.
            if (generation != _scanGeneration)
            {
                return;
            }

            foreach ((WorkspaceItemViewModel item, GitStatus? status) in results)
            {
                item.GitBranch = status?.Branch;
                item.IsDirty = status?.IsDirty ?? false;
                item.Ahead = status?.Ahead ?? 0;
                item.Behind = status?.Behind ?? 0;
            }

            RefreshAttention();
        }
        finally
        {
            _gitRefreshRunning = false;
        }
    }

    /// <summary>
    /// Applies scan settings (root directory, depth) changed at runtime and reloads the workspaces. Called by
    /// the settings dialog so a changed folder takes effect immediately without a restart.
    /// </summary>
    public void ApplyScanSettings()
    {
        _scanner.MaxDepth = Math.Max(0, _settings.ScanDepth);
        RescanWorkspaces();
    }

    /// <summary>Applies a changed refresh interval immediately to the running timer.</summary>
    public void ApplyRefreshInterval()
    {
        _timer.Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.RefreshIntervalSeconds, 1, 60));
    }

    /// <summary>Applies a changed directory-scan interval immediately to the running timer.</summary>
    public void ApplyScanInterval()
    {
        _scanTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(_settings.DirectoryScanIntervalSeconds, 5, 3600));
    }

    /// <summary>Whether tiles render in the reduced-height compact layout (bound by the tile template).</summary>
    public bool CompactMode => _settings.CompactMode;

    /// <summary>Notifies the view that the compact-mode setting changed so the tiles re-render.</summary>
    public void ApplyCompactMode() => OnPropertyChanged(nameof(CompactMode));

    /// <summary>Opens the workspace in inline rename mode (called from the context menu).</summary>
    public void BeginRename(WorkspaceItemViewModel item) => item.BeginRename();

    /// <summary>Resets the workspace name to the original name.</summary>
    public void ResetName(WorkspaceItemViewModel item) => item.ResetName();

    /// <summary>Hides the workspace and persists.</summary>
    public void HideWorkspace(WorkspaceItemViewModel item)
    {
        item.IsHidden = true;
        GetOrCreateOverride(item.FilePath).Hidden = true;
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>Shows the workspace again and persists.</summary>
    public void ShowWorkspace(WorkspaceItemViewModel item)
    {
        item.IsHidden = false;
        GetOrCreateOverride(item.FilePath).Hidden = false;
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>Pins the workspace as a favorite (appears at the top) and persists.</summary>
    public void PinWorkspace(WorkspaceItemViewModel item)
    {
        item.IsPinned = true;
        GetOrCreateOverride(item.FilePath).Pinned = true;
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>Removes the favorite pin of the workspace and persists.</summary>
    public void UnpinWorkspace(WorkspaceItemViewModel item)
    {
        item.IsPinned = false;
        GetOrCreateOverride(item.FilePath).Pinned = false;
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>
    /// Sets a manual tile color (#RRGGBB), applies it immediately and persists. Overrides the color read from
    /// the workspace file.
    /// </summary>
    public void SetWorkspaceColor(WorkspaceItemViewModel item, string hex)
    {
        GetOrCreateOverride(item.FilePath).ColorOverride = hex;
        item.ColorBrush = BrushFromHex(hex);
        _settingsStore.Save(_settings);
    }

    /// <summary>
    /// Removes the manual color and restores the color from the workspace file (or the default).
    /// </summary>
    public void ResetWorkspaceColor(WorkspaceItemViewModel item)
    {
        GetOrCreateOverride(item.FilePath).ColorOverride = null;
        string? fileColor = WorkspaceColorExtractor.Extract(item.FilePath);
        item.ColorBrush = BrushFromHex(fileColor);
        _settingsStore.Save(_settings);
    }

    /// <summary>
    /// Moves a workspace in the base order in front of the target item and saves the complete order. The
    /// sorting deliberately acts on the stored base order, not on the visual „open first" display. Only useful
    /// in normal mode (without hidden ones shown).
    /// </summary>
    public void MoveWorkspace(WorkspaceItemViewModel item, WorkspaceItemViewModel target)
    {
        if (ReferenceEquals(item, target))
        {
            return;
        }

        int from = _allWorkspaces.IndexOf(item);
        int to = _allWorkspaces.IndexOf(target);
        if (from < 0 || to < 0)
        {
            return;
        }

        _allWorkspaces.RemoveAt(from);
        if (from < to)
        {
            // Removing before the target shifts its index one forward.
            to--;
        }

        _allWorkspaces.Insert(to, item);

        SaveOrder();
        ApplyFilter();
    }

    /// <summary>
    /// Builds the visible list from all workspaces using the hidden filter. Open workspaces are pulled to the
    /// top (purely visual – the stored order in <see cref="_allWorkspaces"/> stays untouched).
    /// </summary>
    private void ApplyFilter()
    {
        UpdateAttentionCounts();
        // Hiding/showing changes which failed repositories count for the footer badge.
        UpdateFetchFailureSummary();

        Workspaces.Clear();
        foreach (WorkspaceItemViewModel item in GetVisibleInDisplayOrder())
        {
            Workspaces.Add(item);
        }

        UpdateRunningState();
    }

    /// <summary>
    /// Counts the chips' workspaces over all listable ones (hidden only while „show hidden" is on). When the
    /// active filter no longer matches anything, it is switched off – otherwise its chip would disappear and
    /// leave an empty list without a way back. The field is reset directly, as the caller rebuilds the list.
    /// </summary>
    private void UpdateAttentionCounts()
    {
        List<WorkspaceItemViewModel> listable = _allWorkspaces.Where(IsListable).ToList();
        UncommittedCount = listable.Count(item => item.IsDirty);
        UnpushedCount = listable.Count(item => item.HasAhead);

        bool filterEmpty = _attentionFilter switch
        {
            AttentionFilter.Uncommitted => UncommittedCount == 0,
            AttentionFilter.Unpushed => UnpushedCount == 0,
            _ => false,
        };

        if (filterEmpty)
        {
            _attentionFilter = AttentionFilter.None;
            OnPropertyChanged(nameof(AttentionFilter));
            OnPropertyChanged(nameof(IsUncommittedFilterActive));
            OnPropertyChanged(nameof(IsUnpushedFilterActive));
        }
    }

    /// <summary>
    /// Re-evaluates the chips after new git results. The list is rebuilt only when an active filter now yields
    /// a different set – otherwise the 15-second git refresh would make the list flicker.
    /// </summary>
    private void RefreshAttention()
    {
        // Remember before counting: UpdateAttentionCounts may switch an emptied filter off, and then the list
        // must be rebuilt unfiltered.
        bool wasFiltered = _attentionFilter != AttentionFilter.None;
        UpdateAttentionCounts();
        if (wasFiltered && !GetVisibleInDisplayOrder().SequenceEqual(Workspaces))
        {
            ApplyFilter();
        }
    }

    /// <summary>Whether the workspace may appear in the list at all (hidden state).</summary>
    private bool IsListable(WorkspaceItemViewModel item) => _showHidden || !item.IsHidden;

    /// <summary>Whether the workspace passes the active „Offene Baustellen" filter.</summary>
    private bool MatchesAttentionFilter(WorkspaceItemViewModel item) => _attentionFilter switch
    {
        AttentionFilter.Uncommitted => item.IsDirty,
        AttentionFilter.Unpushed => item.HasAhead,
        _ => true,
    };

    /// <summary>
    /// Visible workspaces in display order: favorites at the very top (open first), then the remaining open
    /// ones, then the rest – within each group stable in the stored base order (OrderBy is stable). With an
    /// active search this order yields to match quality (fuzzy score).
    /// </summary>
    private IEnumerable<WorkspaceItemViewModel> GetVisibleInDisplayOrder()
    {
        IEnumerable<WorkspaceItemViewModel> visible = _allWorkspaces
            .Where(IsListable)
            .Where(MatchesAttentionFilter);

        if (string.IsNullOrWhiteSpace(_searchText))
        {
            // First by group (stored order; „Ohne Gruppe" last), within it favorites/open on top. OrderBy is
            // stable -> within equal keys the base order is preserved.
            List<WorkspaceItemViewModel> ordered = visible
                .OrderBy(GroupSortKey)
                .ThenBy(DisplayRank)
                .ToList();

            // Update the list's grouping key (reference per group constant -> correct groups).
            foreach (WorkspaceItemViewModel item in ordered)
            {
                item.Group = GroupVmFor(item.GroupId);
            }

            return ordered;
        }

        string query = _searchText.Trim();
        return visible
            .Select(item => (item, score: BestMatchScore(item, query)))
            .Where(x => x.score > int.MinValue)
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.item);
    }

    /// <summary>
    /// Ranking for the quick switcher overlay. Independent of the widget's own search, hidden toggle and
    /// attention filter: always all non-hidden workspaces. Empty query = favorites and open ones first;
    /// otherwise the same fuzzy ranking as the search box.
    /// </summary>
    public IReadOnlyList<QuickSwitcherItem> RankForQuickSwitcher(string query)
    {
        IEnumerable<WorkspaceItemViewModel> candidates = _allWorkspaces.Where(item => !item.IsHidden);

        IEnumerable<WorkspaceItemViewModel> ranked = string.IsNullOrWhiteSpace(query)
            ? candidates.OrderBy(DisplayRank)
            : candidates
                .Select(item => (item, score: BestMatchScore(item, query.Trim())))
                .Where(x => x.score > int.MinValue)
                .OrderByDescending(x => x.score)
                .ThenBy(x => x.item.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(x => x.item);

        return ranked
            .Select(item => new QuickSwitcherItem(item, item.GroupId is null ? null : GroupVmFor(item.GroupId).DisplayName))
            .ToList();
    }

    /// <summary>
    /// Best fuzzy score of a workspace for the query – measured over display name and original name, so both
    /// renamed and original workspaces are found.
    /// </summary>
    private static int BestMatchScore(WorkspaceItemViewModel item, string query) =>
        Math.Max(FuzzyMatcher.Score(item.DisplayName, query), FuzzyMatcher.Score(item.Name, query));

    /// <summary>
    /// Display rank of a workspace: favorites before non-favorites, within both open before closed. Yields
    /// the order favorite+open, favorite+closed, open, rest.
    /// </summary>
    private static int DisplayRank(WorkspaceItemViewModel item) =>
        (item.IsPinned ? 0 : 2) + (item.IsRunning ? 0 : 1);

    /// <summary>
    /// Pulls open workspaces visually to the top in the already-built list without rebuilding it (minimal
    /// move operations – avoids flicker and focus loss). Does not run while an entry is being renamed inline,
    /// so the editor does not lose focus.
    /// </summary>
    private void HoistRunningToTop()
    {
        // With an active search, match quality determines the order – hoisting open workspaces would mess it
        // up and shift the keyboard selection.
        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            return;
        }

        if (_allWorkspaces.Any(item => item.IsEditing))
        {
            return;
        }

        List<WorkspaceItemViewModel> desired = GetVisibleInDisplayOrder().ToList();
        if (desired.Count != Workspaces.Count)
        {
            return;
        }

        for (int i = 0; i < desired.Count; i++)
        {
            if (!ReferenceEquals(Workspaces[i], desired[i]))
            {
                Workspaces.Move(Workspaces.IndexOf(desired[i]), i);
            }
        }
    }

    /// <summary>
    /// Writes the current base order (<see cref="_allWorkspaces"/>) into the overrides and persists, so a
    /// later rescan keeps the order.
    /// </summary>
    private void SaveOrder()
    {
        for (int i = 0; i < _allWorkspaces.Count; i++)
        {
            GetOrCreateOverride(_allWorkspaces[i].FilePath).SortOrder = i;
        }

        _settingsStore.Save(_settings);
    }

    /// <summary>Persists the (changed) display name of a workspace.</summary>
    private void PersistName(WorkspaceItemViewModel item)
    {
        GetOrCreateOverride(item.FilePath).CustomName = item.CustomName;
        _settingsStore.Save(_settings);
    }

    /// <summary>
    /// Queries the open VSCode windows and marks per workspace whether it is running or in the foreground.
    /// </summary>
    private void UpdateRunningState()
    {
        IReadOnlyList<VSCodeWindow> windows = _detector.GetOpenWindows();

        var running = windows
            .Select(w => w.RootName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var foreground = windows
            .Where(w => w.IsForeground)
            .Select(w => w.RootName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        int runningCount = 0;
        foreach (WorkspaceItemViewModel item in _allWorkspaces)
        {
            // Match on the original name (= file name), not on the custom display name.
            item.IsRunning = running.Contains(item.Name);
            item.IsForeground = foreground.Contains(item.Name);
            if (item.IsRunning)
            {
                runningCount++;
            }
        }

        if (RunningCount != runningCount)
        {
            RunningCount = runningCount;
            RunningCountChanged?.Invoke(this, EventArgs.Empty);
        }

        UpdateGroupRunningState();

        // Pull open workspaces visually to the top; no-op when the order already fits.
        HoistRunningToTop();

        // Open VSCode windows that belong to no listed workspace (loose folders/unknown projects). Only the
        // first window per folder name, so multiple windows of the same folder appear only once – empty
        // windows (same generic name) stay individual, however, since each is a standalone window. Matched
        // against all known workspaces including hidden ones.
        var known = _allWorkspaces
            .Select(w => w.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<VSCodeWindow> others = windows
            .Where(w => !known.Contains(w.RootName))
            .GroupBy(w => w.RootName, StringComparer.OrdinalIgnoreCase)
            .SelectMany(g => string.Equals(g.Key, WindowTitleParser.EmptyWindowName, StringComparison.OrdinalIgnoreCase)
                ? g                                             // empty windows: show each individually
                : (IEnumerable<VSCodeWindow>)[g.First()])       // named folder: only one entry
            .ToList();

        UpdateOtherWindows(others);

        int otherCount = others.Count;
        HasOtherWindows = otherCount > 0;
        OtherWindowsText = otherCount == 1
            ? Loc.T("Status.OtherWindows.One")
            : Loc.T("Status.OtherWindows.Many", otherCount);

        int hiddenCount = _allWorkspaces.Count(w => w.IsHidden);
        if (_attentionFilter != AttentionFilter.None)
        {
            StatusText = Loc.T("Status.Filtered", Workspaces.Count, _allWorkspaces.Count(IsListable), runningCount);
            return;
        }

        StatusText = hiddenCount > 0
            ? Loc.T("Status.WithHidden", Workspaces.Count, runningCount, hiddenCount)
            : Loc.T("Status.Normal", Workspaces.Count, runningCount);
    }

    /// <summary>
    /// Rebuilds the button list of the other instances only on an actual change (signature from
    /// handle+folder name), so the frequent polling causes no flicker and no command rebuild.
    /// </summary>
    private void UpdateOtherWindows(IReadOnlyList<VSCodeWindow> others)
    {
        // Rebuild only on a changed window list (handle+folder name). The foreground state is deliberately NOT
        // included in the signature, since it changes often without changing the list – it is therefore
        // updated below independently of the rebuild.
        string signature = string.Join("|", others.Select(w => $"{w.Handle}:{w.RootName}"));
        if (signature != _otherWindowsSignature)
        {
            _otherWindowsSignature = signature;

            OtherWindows.Clear();
            foreach (VSCodeWindow window in others)
            {
                OtherWindows.Add(new OtherWindowItemViewModel(window.RootName, window.Handle, ActivateWindow));
            }
        }

        // Sync the foreground marking (blue) of the foreign-window tiles – matched via the handle.
        var foregroundHandles = others
            .Where(w => w.IsForeground)
            .Select(w => w.Handle)
            .ToHashSet();
        foreach (OtherWindowItemViewModel item in OtherWindows)
        {
            item.IsForeground = foregroundHandles.Contains(item.Handle);
        }
    }

    /// <summary>Brings the window of another instance to the foreground.</summary>
    private void ActivateWindow(IntPtr handle) => _activator.Activate(handle);

    private void OpenWorkspace(WorkspaceItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        // If the workspace is already open, activate the existing window immediately (instead of starting code
        // again). The match runs on the original name (= window rootName), not the display name.
        VSCodeWindow? openWindow = _detector.GetOpenWindows()
            .FirstOrDefault(w => string.Equals(w.RootName, item.Name, StringComparison.OrdinalIgnoreCase));
        if (openWindow is not null && _activator.Activate(openWindow.Handle))
        {
            return;
        }

        try
        {
            _launcher.OpenWorkspace(item.FilePath);
        }
        catch (WorkspaceLaunchException ex)
        {
            StatusText = Loc.T("Status.OpenFailed", DescribeLaunchError(ex.Error));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            StatusText = Loc.T("Status.OpenFailed", ex.Message);
        }
    }

    /// <summary>Maps a language-neutral launch error code from Core to a localized, user-facing reason.</summary>
    private static string DescribeLaunchError(WorkspaceLaunchError error) => error switch
    {
        WorkspaceLaunchError.EmptyPath => Loc.T("Launch.Error.EmptyPath"),
        WorkspaceLaunchError.InvalidCharacters => Loc.T("Launch.Error.InvalidCharacters"),
        WorkspaceLaunchError.FileNotFound => Loc.T("Launch.Error.FileNotFound"),
        WorkspaceLaunchError.FolderNotFound => Loc.T("Launch.Error.FolderNotFound"),
        WorkspaceLaunchError.TerminalNotFound => Loc.T("Launch.Error.TerminalNotFound"),
        WorkspaceLaunchError.InvalidUrl => Loc.T("Launch.Error.InvalidUrl"),
        _ => Loc.T("Launch.Error.Unknown"),
    };

    // --- Quick actions („Öffnen in") ---

    /// <summary>Opens the configured terminal in the workspace's working folder.</summary>
    public void OpenTerminal(WorkspaceItemViewModel item) =>
        RunQuickAction(() => _terminalLauncher.Open(_settings.Terminal, WorkingFolderOf(item)));

    /// <summary>Opens the workspace's working folder in Windows Explorer.</summary>
    public void OpenInExplorer(WorkspaceItemViewModel item) =>
        RunQuickAction(() => ShellLauncher.OpenFolder(WorkingFolderOf(item)));

    /// <summary>Opens the repository web page in the default browser.</summary>
    public void OpenInBrowser(string url) => RunQuickAction(() => ShellLauncher.OpenUrl(url));

    /// <summary>Copies the workspace's working folder to the clipboard and confirms it in the status line.</summary>
    public void CopyPath(WorkspaceItemViewModel item) => RunQuickAction(() =>
    {
        string folder = WorkingFolderOf(item);
        System.Windows.Clipboard.SetText(folder);
        StatusText = Loc.T("Status.PathCopied", folder);
    });

    /// <summary>
    /// Web address of the workspace's repository (from the „origin" remote), or null when the workspace has
    /// no repository or no convertible remote. Starts a short git call – meant for opening a menu, not for
    /// the polling loop.
    /// </summary>
    public string? GetBrowserUrl(WorkspaceItemViewModel item) =>
        item.RepositoryPath is null ? null : RemoteUrlConverter.ToBrowserUrl(_remoteReader.ReadOriginUrl(item.RepositoryPath));

    private static string WorkingFolderOf(WorkspaceItemViewModel item) =>
        WorkspaceFolder.Resolve(item.RepositoryPath, item.FilePath);

    /// <summary>
    /// Runs a quick action and reports a failure in the status line instead of letting it escape – a failed
    /// terminal start must not crash the widget.
    /// </summary>
    private void RunQuickAction(Action action)
    {
        try
        {
            action();
        }
        catch (WorkspaceLaunchException ex)
        {
            StatusText = Loc.T("Status.ActionFailed", DescribeLaunchError(ex.Error));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException or ExternalException)
        {
            // ExternalException: clipboard currently locked by another process.
            StatusText = Loc.T("Status.ActionFailed", ex.Message);
        }
    }

    /// <summary>Opens a new, empty VSCode window (without a workspace).</summary>
    private void OpenEmptyWindow()
    {
        try
        {
            _launcher.OpenEmptyWindow();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException)
        {
            StatusText = Loc.T("Status.OpenFailed", ex.Message);
        }
    }

    // --- Git sync (Fetch / Pull / Alle fetchen) ---

    private string _syncMessage = string.Empty;
    private bool _syncMessageIsWarning;
    private bool _isFetchingAll;

    /// <summary>Result line of the last fetch/pull; empty = line hidden.</summary>
    public string SyncMessage
    {
        get => _syncMessage;
        private set
        {
            if (SetProperty(ref _syncMessage, value))
            {
                OnPropertyChanged(nameof(HasSyncMessage));
            }
        }
    }

    /// <summary>Whether the message line is shown.</summary>
    public bool HasSyncMessage => _syncMessage.Length > 0;

    /// <summary>Whether the message reports a problem (tinted as warning instead of success).</summary>
    public bool SyncMessageIsWarning
    {
        get => _syncMessageIsWarning;
        private set => SetProperty(ref _syncMessageIsWarning, value);
    }

    /// <summary>Whether „Alle fetchen" is running (button disabled meanwhile).</summary>
    public bool IsFetchingAll
    {
        get => _isFetchingAll;
        private set
        {
            if (SetProperty(ref _isFetchingAll, value))
            {
                OnPropertyChanged(nameof(CanFetchAll));
            }
        }
    }

    /// <summary>Whether the „Alle fetchen" button is enabled.</summary>
    public bool CanFetchAll => !_isFetchingAll;

    /// <summary>Fetches the workspace's repository. A login window of the credential manager is allowed.</summary>
    public Task FetchAsync(WorkspaceItemViewModel item)
    {
        // Read on the UI thread – the settings dialog may change the value while git runs in the background.
        TimeSpan timeout = GitSyncLimits.SyncTimeout(_settings);
        return RunSyncAsync(item, repo => _syncRunner.Fetch(repo, interactive: true, timeout), isFetch: true);
    }

    /// <summary>
    /// Fast-forwards the workspace's branch (only when ↓ &gt; 0, the working tree is clean and no merge is
    /// needed). A login window of the credential manager is allowed.
    /// </summary>
    public Task PullAsync(WorkspaceItemViewModel item)
    {
        if (!item.CanPull)
        {
            return Task.CompletedTask;
        }

        TimeSpan timeout = GitSyncLimits.SyncTimeout(_settings);
        return RunSyncAsync(item, repo => _syncRunner.Pull(repo, interactive: true, timeout), isFetch: false);
    }

    /// <summary>
    /// Runs a fetch/pull in the background, marks all tiles of the same repository as busy (several workspace
    /// files can share one repository), then records the fetch state, re-reads the git state and reports the
    /// result.
    /// </summary>
    private async Task RunSyncAsync(WorkspaceItemViewModel item, Func<string, GitSyncResult> operation, bool isFetch)
    {
        if (item.RepositoryPath is not string repo || item.IsSyncing)
        {
            return;
        }

        SetRepositoriesSyncing([repo], true);
        try
        {
            GitSyncResult result = await Task.Run(() => operation(repo));
            SetFetchStatus(repo, NextFetchStatus(FetchStatusOf(repo), result, isFetch, DateTime.Now));
            await RefreshRepositoriesAsync([repo]);

            // A rescan during the sync replaces tile instances – describe with the current one (fresh ↓ count).
            WorkspaceItemViewModel current = _allWorkspaces.FirstOrDefault(w =>
                string.Equals(w.FilePath, item.FilePath, StringComparison.OrdinalIgnoreCase)) ?? item;
            ShowSyncMessage(DescribeSyncResult(current, result), warning: !result.IsSuccess);
        }
        finally
        {
            SetRepositoriesSyncing([repo], false);
        }
    }

    /// <summary>
    /// Fetches every non-hidden repository once (independent of search and chip filter), at most
    /// <see cref="GitSyncLimits.FetchAllParallelism"/> at a time and never with a login window – repositories that
    /// need a login are listed in the result instead.
    /// </summary>
    public async Task FetchAllAsync()
    {
        if (_isFetchingAll)
        {
            return;
        }

        Dictionary<string, WorkspaceItemViewModel> repos = WithoutRunningSyncs(
            RepositoriesOf(_allWorkspaces.Where(item => !item.IsHidden)));

        if (repos.Count == 0)
        {
            ShowSyncMessage(Loc.T("Sync.NoRepositories"), warning: false);
            return;
        }

        ShowSyncMessage(Loc.T("Sync.FetchingAll", repos.Count), warning: false, sticky: true);
        List<(string Name, GitSyncResult Result)> named = await FetchRepositoriesAsync(repos);
        ShowSyncMessage(DescribeFetchAll(named), warning: named.Any(n => !n.Result.IsSuccess));
    }

    /// <summary>
    /// Shared core of „Alle fetchen" and the start fetch: fetches the repositories in parallel without a login
    /// window, shows the progress at the footer button, records each fetch state and re-reads the git state.
    /// Returns the results named after one workspace per repository.
    /// </summary>
    private async Task<List<(string Name, GitSyncResult Result)>> FetchRepositoriesAsync(
        IReadOnlyDictionary<string, WorkspaceItemViewModel> repos)
    {
        List<string> keys = repos.Keys.ToList();
        IsFetchingAll = true;
        SetRepositoriesSyncing(keys, true);

        // Read on the UI thread – the settings dialog may change the values while the fetches run.
        TimeSpan timeout = GitSyncLimits.FetchAllTimeout(_settings);
        int parallelism = GitSyncLimits.FetchAllParallelism(_settings);

        int done = 0;
        FetchProgressText = FormatProgress(0, keys.Count);
        // Progress<T> posts to the UI thread; a report arriving after the end must not bring the text back.
        var progress = new Progress<int>(count =>
        {
            if (_isFetchingAll)
            {
                FetchProgressText = FormatProgress(count, keys.Count);
            }
        });

        try
        {
            var results = new System.Collections.Concurrent.ConcurrentDictionary<string, GitSyncResult>(StringComparer.OrdinalIgnoreCase);
            await Task.Run(() => Parallel.ForEachAsync(
                keys,
                new ParallelOptions { MaxDegreeOfParallelism = parallelism },
                (repo, _) =>
                {
                    results[repo] = _syncRunner.Fetch(repo, interactive: false, timeout);
                    ((IProgress<int>)progress).Report(Interlocked.Increment(ref done));
                    return ValueTask.CompletedTask;
                }));

            DateTime now = DateTime.Now;
            foreach ((string repo, GitSyncResult result) in results)
            {
                SetFetchStatus(repo, NextFetchStatus(FetchStatusOf(repo), result, isFetch: true, now));
            }

            await RefreshRepositoriesAsync(keys);

            return results
                .Select(r => (repos[r.Key].DisplayName, r.Value))
                .ToList();
        }
        finally
        {
            SetRepositoriesSyncing(keys, false);
            IsFetchingAll = false;
            FetchProgressText = string.Empty;
        }
    }

    /// <summary>Progress label at the footer button, e.g. „2/5".</summary>
    internal static string FormatProgress(int done, int total) => $"{done}/{total}";

    /// <summary>One workspace per repository (the first in list order names it), keyed case-insensitively.</summary>
    internal static Dictionary<string, WorkspaceItemViewModel> RepositoriesOf(IEnumerable<WorkspaceItemViewModel> items) =>
        items
            .Where(item => item.RepositoryPath is not null)
            .GroupBy(item => item.RepositoryPath!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Drops repositories with a fetch/pull already running – two git processes on the same repository would
    /// compete for its ref locks.
    /// </summary>
    private Dictionary<string, WorkspaceItemViewModel> WithoutRunningSyncs(Dictionary<string, WorkspaceItemViewModel> repos) =>
        repos
            .Where(r => !_syncingRepos.Contains(r.Key))
            .ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>Current tiles that belong to the repository.</summary>
    private List<WorkspaceItemViewModel> ItemsOfRepository(string repo) =>
        _allWorkspaces
            .Where(item => string.Equals(item.RepositoryPath, repo, StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>
    /// Marks repositories as busy (or free again). Kept per repository, so tiles created by a rescan during the
    /// sync show the running state, too.
    /// </summary>
    private void SetRepositoriesSyncing(IEnumerable<string> repos, bool syncing)
    {
        foreach (string repo in repos)
        {
            if (syncing)
            {
                _syncingRepos.Add(repo);
            }
            else
            {
                _syncingRepos.Remove(repo);
            }

            foreach (WorkspaceItemViewModel item in ItemsOfRepository(repo))
            {
                item.IsSyncing = syncing;
            }
        }
    }

    // --- Fetch state per repository, start fetch, footer summary ---

    private readonly Dictionary<string, RepoFetchStatus> _repoFetchStatus = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _syncingRepos = new(StringComparer.OrdinalIgnoreCase);
    private bool _startFetchScheduled;
    private DateTime? _startFetchDueAt;
    private DispatcherTimer? _startFetchTimer;
    private string _fetchProgressText = string.Empty;
    private int _failedFetchCount;
    private string _fetchAllTooltip = string.Empty;

    /// <summary>Progress at the footer ⤓ button while „Alle fetchen" or the start fetch runs („2/5"); empty otherwise.</summary>
    public string FetchProgressText
    {
        get => _fetchProgressText;
        private set
        {
            if (SetProperty(ref _fetchProgressText, value))
            {
                OnPropertyChanged(nameof(HasFetchProgress));
            }
        }
    }

    /// <summary>Whether the progress label is shown.</summary>
    public bool HasFetchProgress => _fetchProgressText.Length > 0;

    /// <summary>Number of (non-hidden) repositories whose last fetch failed – the red badge at the footer button.</summary>
    public int FailedFetchCount
    {
        get => _failedFetchCount;
        private set
        {
            if (SetProperty(ref _failedFetchCount, value))
            {
                OnPropertyChanged(nameof(HasFetchFailures));
            }
        }
    }

    /// <summary>Whether the red badge is shown.</summary>
    public bool HasFetchFailures => _failedFetchCount > 0;

    /// <summary>Tooltip of the footer ⤓ button; lists the failed repositories by reason when there are any.</summary>
    public string FetchAllTooltip
    {
        get => _fetchAllTooltip;
        private set => SetProperty(ref _fetchAllTooltip, value);
    }

    /// <summary>
    /// Switches „Beim Start fetchen" for the workspace and persists it. Switched on while the start fetch is still
    /// due, the repository joins it.
    /// </summary>
    public void SetFetchOnStart(WorkspaceItemViewModel item, bool enabled)
    {
        item.FetchOnStart = enabled;
        GetOrCreateOverride(item.FilePath).FetchOnStart = enabled;
        _settingsStore.Save(_settings);

        if (enabled && _startFetchDueAt is DateTime due && item.RepositoryPath is string repo
            && FetchStatusOf(repo).State == RepoFetchState.NotFetched)
        {
            SetFetchStatus(repo, new RepoFetchStatus(RepoFetchState.Pending, due));
        }
    }

    /// <summary>
    /// Schedules the start fetch once per app session (Start runs again on every display-mode switch). The marked
    /// repositories show „waiting" until the delay has passed.
    /// </summary>
    private void ScheduleStartFetch()
    {
        if (_startFetchScheduled)
        {
            return;
        }

        _startFetchScheduled = true;
        TimeSpan delay = GitSyncLimits.StartFetchDelay(_settings);
        DateTime due = DateTime.Now + delay;
        _startFetchDueAt = due;

        foreach (string repo in StartFetchCandidates(_allWorkspaces).Keys)
        {
            SetFetchStatus(repo, new RepoFetchStatus(RepoFetchState.Pending, due));
        }

        _startFetchTimer = new DispatcherTimer { Interval = delay };
        _startFetchTimer.Tick += (_, _) =>
        {
            _startFetchTimer.Stop();
            _ = RunStartFetchAsync();
        };
        _startFetchTimer.Start();
    }

    /// <summary>
    /// Runs the start fetch: only repositories still waiting (one fetched by hand meanwhile is fresh already),
    /// without a login window and without a message line – the user did not trigger it. Problems show as red
    /// symbols and the footer badge.
    /// </summary>
    private async Task RunStartFetchAsync()
    {
        _startFetchDueAt = null;

        Dictionary<string, WorkspaceItemViewModel> repos = WithoutRunningSyncs(StartFetchCandidates(_allWorkspaces)
            .Where(r => FetchStatusOf(r.Key).State == RepoFetchState.Pending)
            .ToDictionary(r => r.Key, r => r.Value, StringComparer.OrdinalIgnoreCase));

        // Still waiting but no longer selected (switched off, hidden meanwhile, sync running) – back to neutral;
        // a running sync records its own result.
        List<string> dropped = _repoFetchStatus
            .Where(s => s.Value.State == RepoFetchState.Pending && !repos.ContainsKey(s.Key))
            .Select(s => s.Key)
            .ToList();
        foreach (string repo in dropped)
        {
            SetFetchStatus(repo, RepoFetchStatus.NotFetched);
        }

        // A running „Alle fetchen" covers every non-hidden repository and records the results itself.
        if (repos.Count == 0 || _isFetchingAll)
        {
            if (_isFetchingAll)
            {
                foreach (string repo in repos.Keys)
                {
                    SetFetchStatus(repo, RepoFetchStatus.NotFetched);
                }
            }

            return;
        }

        await FetchRepositoriesAsync(repos);
    }

    /// <summary>Non-hidden workspaces marked „Beim Start fetchen", one per repository.</summary>
    internal static Dictionary<string, WorkspaceItemViewModel> StartFetchCandidates(IEnumerable<WorkspaceItemViewModel> items) =>
        RepositoriesOf(items.Where(item => item.FetchOnStart && !item.IsHidden));

    /// <summary>
    /// Fetch state after a sync: a fetch records success or failure; a successful pull counts as fresh (it fetched),
    /// a failed pull leaves the state alone – it may have failed locally (dirty tree, diverged) after a good fetch.
    /// </summary>
    internal static RepoFetchStatus NextFetchStatus(RepoFetchStatus current, GitSyncResult result, bool isFetch, DateTime now)
    {
        if (result.IsSuccess)
        {
            return new RepoFetchStatus(RepoFetchState.Succeeded, now);
        }

        return isFetch ? new RepoFetchStatus(RepoFetchState.Failed, now, result) : current;
    }

    private RepoFetchStatus FetchStatusOf(string repo) =>
        _repoFetchStatus.GetValueOrDefault(repo) ?? RepoFetchStatus.NotFetched;

    /// <summary>Stores the state for the repository and applies it to all of its current tiles.</summary>
    private void SetFetchStatus(string repo, RepoFetchStatus status)
    {
        _repoFetchStatus[repo] = status;
        foreach (WorkspaceItemViewModel item in ItemsOfRepository(repo))
        {
            item.FetchStatus = status;
        }

        UpdateFetchFailureSummary();
    }

    /// <summary>Recomputes the footer badge and the ⤓ tooltip from the failed, non-hidden repositories.</summary>
    private void UpdateFetchFailureSummary()
    {
        List<(string Name, GitSyncResult Result)> failed = RepositoriesOf(_allWorkspaces.Where(item => !item.IsHidden))
            .Select(r => (Name: r.Value.DisplayName, Status: FetchStatusOf(r.Key)))
            .Where(x => x.Status is { State: RepoFetchState.Failed, Result: not null })
            .Select(x => (x.Name, x.Status.Result!))
            .ToList();

        FailedFetchCount = failed.Count;
        FetchAllTooltip = DescribeFetchAllTooltip(failed);
    }

    /// <summary>Tooltip of the footer ⤓ button: the normal hint, or the failed repositories grouped by reason.</summary>
    internal static string DescribeFetchAllTooltip(IReadOnlyList<(string Name, GitSyncResult Result)> failed) =>
        failed.Count == 0
            ? Loc.T("Main.Tooltip.FetchAll")
            : string.Join("\n", DescribeProblems(failed).Prepend(Loc.T("Main.Tooltip.FetchAllFailed")).Append(Loc.T("Main.Tooltip.FetchAllRetry")));

    /// <summary>
    /// Re-reads branch/dirty/ahead/behind of the given repositories and applies it to their current tiles (a
    /// rescan during the sync may have replaced the tile instances – they are looked up again here).
    /// </summary>
    private async Task RefreshRepositoriesAsync(IReadOnlyList<string> repos)
    {
        List<(string Repo, GitStatus? Status)> statuses = await Task.Run(() =>
            repos.Select(repo => (repo, _gitReader.Read(repo))).ToList());

        foreach ((string repo, GitStatus? status) in statuses)
        {
            foreach (WorkspaceItemViewModel item in ItemsOfRepository(repo))
            {
                item.GitBranch = status?.Branch;
                item.IsDirty = status?.IsDirty ?? false;
                item.Ahead = status?.Ahead ?? 0;
                item.Behind = status?.Behind ?? 0;
            }
        }

        RefreshAttention();
    }

    /// <summary>Localized one-line result for a single workspace.</summary>
    internal static string DescribeSyncResult(WorkspaceItemViewModel item, GitSyncResult result) => result.Outcome switch
    {
        // After a fetch the fresh ↓ count is the interesting part.
        GitSyncOutcome.Fetched when item.Behind > 0 => Loc.T("Sync.Fetched.Behind", item.DisplayName, item.Behind),
        GitSyncOutcome.Fetched => Loc.T("Sync.Fetched.Current", item.DisplayName),
        GitSyncOutcome.Pulled => Loc.T("Sync.Pulled", item.DisplayName, result.Commits),
        GitSyncOutcome.Failed => Loc.T("Sync.Failed", item.DisplayName, result.Detail ?? string.Empty),
        GitSyncOutcome.GitUnavailable => Loc.T("Sync.GitUnavailable"),
        _ => Loc.T($"Sync.{result.Outcome}", item.DisplayName),
    };

    /// <summary>
    /// Summary of „Alle fetchen": how many succeeded, then one segment per problem kind with the affected
    /// workspaces (e.g. „Anmeldung nötig: api, web").
    /// </summary>
    internal static string DescribeFetchAll(IReadOnlyList<(string Name, GitSyncResult Result)> results)
    {
        int ok = results.Count(r => r.Result.IsSuccess);
        return string.Join(" · ", DescribeProblems(results).Prepend(Loc.T("Sync.FetchAllDone", ok, results.Count)));
    }

    /// <summary>One segment per problem kind with the affected workspaces, e.g. „Anmeldung nötig: api, web".</summary>
    internal static IEnumerable<string> DescribeProblems(IEnumerable<(string Name, GitSyncResult Result)> results) =>
        results
            .Where(r => !r.Result.IsSuccess)
            .GroupBy(r => r.Result.Outcome)
            .OrderBy(g => g.Key)
            .Select(problem =>
                $"{Loc.T($"Sync.Short.{problem.Key}")}: " +
                string.Join(", ", problem.Select(p => p.Name).Order(StringComparer.CurrentCultureIgnoreCase)));

    /// <summary>Shows the message line; non-sticky messages disappear after the timer interval.</summary>
    private void ShowSyncMessage(string message, bool warning, bool sticky = false)
    {
        _syncMessageTimer.Stop();
        SyncMessageIsWarning = warning;
        SyncMessage = message;
        if (!sticky)
        {
            _syncMessageTimer.Start();
        }
    }

    private void ClearSyncMessage()
    {
        _syncMessageTimer.Stop();
        SyncMessage = string.Empty;
    }

    private WorkspaceOverride? GetOverride(string filePath) =>
        _settings.WorkspaceOverrides.GetValueOrDefault(filePath);

    private WorkspaceOverride GetOrCreateOverride(string filePath)
    {
        if (!_settings.WorkspaceOverrides.TryGetValue(filePath, out WorkspaceOverride? ov))
        {
            ov = new WorkspaceOverride();
            _settings.WorkspaceOverrides[filePath] = ov;
        }

        return ov;
    }

    // --- Groups ---

    /// <summary>
    /// Aligns the group VMs with the stored groups: adds new ones, removes deleted ones and updates
    /// names/order. Existing VMs are reused so the expanded state is kept across rebuilds.
    /// </summary>
    private void SyncGroups()
    {
        List<WorkspaceGroup> ordered = _settings.Groups
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var liveIds = ordered.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string staleId in _groupVmById.Keys.Where(id => !liveIds.Contains(id)).ToList())
        {
            _groupVmById.Remove(staleId);
        }

        _groupSortById.Clear();
        Groups.Clear();
        for (int i = 0; i < ordered.Count; i++)
        {
            WorkspaceGroup group = ordered[i];
            _groupSortById[group.Id] = i;

            if (!_groupVmById.TryGetValue(group.Id, out WorkspaceGroupViewModel? vm))
            {
                vm = new WorkspaceGroupViewModel(group.Id, group.Name, !group.Collapsed, PersistGroupExpanded);
                _groupVmById[group.Id] = vm;
            }
            else
            {
                vm.DisplayName = group.Name;
            }

            Groups.Add(vm);
        }
    }

    /// <summary>
    /// Aggregates the running state per group: a section header shows the „running" dot as soon as at least
    /// one workspace of the group is open. First resets all groups, then marks those with running entries
    /// (including the ungrouped section).
    /// </summary>
    private void UpdateGroupRunningState()
    {
        foreach (WorkspaceGroupViewModel vm in _groupVmById.Values)
        {
            vm.HasRunning = false;
        }

        _ungrouped.HasRunning = false;

        foreach (WorkspaceItemViewModel item in _allWorkspaces)
        {
            if (item.IsRunning)
            {
                GroupVmFor(item.GroupId).HasRunning = true;
            }
        }

        UpdateGroupRunningCounts();
    }

    /// <summary>
    /// Counts the open workspaces per section over the listed tiles only (<see cref="Workspaces"/>), matching
    /// the section's item count which also covers only the listed tiles (search, hidden ones).
    /// </summary>
    private void UpdateGroupRunningCounts()
    {
        Dictionary<WorkspaceGroupViewModel, int> counts = Workspaces
            .Where(item => item.IsRunning)
            .GroupBy(item => GroupVmFor(item.GroupId))
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (WorkspaceGroupViewModel vm in _groupVmById.Values.Append(_ungrouped))
        {
            vm.RunningCount = counts.GetValueOrDefault(vm);
        }
    }

    // --- Group actions („Alle öffnen", „Alle nach vorn holen") ---

    /// <summary>
    /// Non-hidden workspaces of the group in display order (favorites, then open ones). Independent of the
    /// search, so a group action always covers the whole group.
    /// </summary>
    private List<WorkspaceItemViewModel> GroupMembers(WorkspaceGroupViewModel group) =>
        _allWorkspaces
            .Where(item => !item.IsHidden && group.Id is not null
                && string.Equals(item.GroupId, group.Id, StringComparison.Ordinal))
            .OrderBy(DisplayRank)
            .ToList();

    /// <summary>Number of workspaces of the group that are not open yet.</summary>
    public int CountClosedInGroup(WorkspaceGroupViewModel group) => GroupMembers(group).Count(item => !item.IsRunning);

    /// <summary>Number of open workspaces of the group.</summary>
    public int CountRunningInGroup(WorkspaceGroupViewModel group) => GroupMembers(group).Count(item => item.IsRunning);

    /// <summary>
    /// Opens every workspace of the group that is not open yet. Open ones are skipped (no duplicate windows,
    /// no focus jump). Failures are collected and reported once in the status line.
    /// </summary>
    public void OpenAllInGroup(WorkspaceGroupViewModel group)
    {
        List<WorkspaceItemViewModel> closed = GroupMembers(group).Where(item => !item.IsRunning).ToList();
        var failures = new List<string>();

        foreach (WorkspaceItemViewModel item in closed)
        {
            try
            {
                _launcher.OpenWorkspace(item.FilePath);
            }
            catch (WorkspaceLaunchException ex)
            {
                failures.Add($"{item.DisplayName} ({DescribeLaunchError(ex.Error)})");
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or System.IO.IOException)
            {
                failures.Add($"{item.DisplayName} ({ex.Message})");
            }
        }

        if (failures.Count > 0)
        {
            StatusText = Loc.T("Status.OpenAllFailed", failures.Count, closed.Count, string.Join(", ", failures));
        }
    }

    /// <summary>
    /// Brings the windows of all open workspaces of the group to the front; the first in display order gets
    /// the focus.
    /// </summary>
    public void BringGroupToFront(WorkspaceGroupViewModel group)
    {
        IReadOnlyList<VSCodeWindow> windows = _detector.GetOpenWindows();

        // Match on the original name (= window rootName), as in OpenWorkspace.
        List<IntPtr> handles = GroupMembers(group)
            .Select(item => windows.FirstOrDefault(w => string.Equals(w.RootName, item.Name, StringComparison.OrdinalIgnoreCase)))
            .OfType<VSCodeWindow>()
            .Select(w => w.Handle)
            .ToList();

        _activator.ActivateAll(handles);
    }

    /// <summary>Sort key of a workspace by group; unassigned ones end up last.</summary>
    private int GroupSortKey(WorkspaceItemViewModel item) =>
        item.GroupId is string id && _groupSortById.TryGetValue(id, out int order) ? order : int.MaxValue;

    /// <summary>Group VM for a group id; unknown/null ids return the ungrouped section.</summary>
    private WorkspaceGroupViewModel GroupVmFor(string? groupId) =>
        groupId is string id && _groupVmById.TryGetValue(id, out WorkspaceGroupViewModel? vm) ? vm : _ungrouped;

    /// <summary>Persists the changed expanded state of a group.</summary>
    private void PersistGroupExpanded(WorkspaceGroupViewModel vm)
    {
        WorkspaceGroup? group = _settings.Groups.FirstOrDefault(g => g.Id == vm.Id);
        if (group is not null)
        {
            group.Collapsed = !vm.IsExpanded;
            _settingsStore.Save(_settings);
        }
    }

    /// <summary>Assigns the workspace to the chosen group and rebuilds the display.</summary>
    public void AssignToGroup(WorkspaceItemViewModel item, WorkspaceGroupViewModel group)
    {
        string? previousId = item.GroupId;
        item.GroupId = group.Id;
        GetOrCreateOverride(item.FilePath).GroupId = group.Id;
        RemoveGroupIfEmpty(previousId);
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>Removes the workspace from its group (the „Ohne Gruppe" section).</summary>
    public void RemoveFromGroup(WorkspaceItemViewModel item)
    {
        string? previousId = item.GroupId;
        item.GroupId = null;
        GetOrCreateOverride(item.FilePath).GroupId = null;
        RemoveGroupIfEmpty(previousId);
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>
    /// Deletes a group once no workspace references it anymore. An empty group has no visible header and
    /// would otherwise linger in the settings. The overrides are the source of truth (not the scanned list),
    /// so assignments of workspaces under a temporarily unavailable root keep their group alive.
    /// Does not save – the caller does.
    /// </summary>
    private void RemoveGroupIfEmpty(string? groupId)
    {
        if (groupId is null
            || _settings.WorkspaceOverrides.Values.Any(o => string.Equals(o.GroupId, groupId, StringComparison.Ordinal)))
        {
            return;
        }

        if (_settings.Groups.RemoveAll(g => g.Id == groupId) > 0)
        {
            SyncGroups();
        }
    }

    /// <summary>
    /// Creates a new group with the name and assigns the workspace to it. An empty name is ignored; an
    /// already existing name (case-insensitive) is reused.
    /// </summary>
    public void CreateGroupAndAssign(WorkspaceItemViewModel item, string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        WorkspaceGroup? existing = _settings.Groups
            .FirstOrDefault(g => string.Equals(g.Name, trimmed, StringComparison.CurrentCultureIgnoreCase));

        string groupId;
        if (existing is not null)
        {
            groupId = existing.Id;
        }
        else
        {
            int nextOrder = _settings.Groups.Count == 0 ? 0 : _settings.Groups.Max(g => g.SortOrder) + 1;
            var group = new WorkspaceGroup { Name = trimmed, SortOrder = nextOrder };
            _settings.Groups.Add(group);
            groupId = group.Id;
            SyncGroups();
        }

        string? previousId = item.GroupId;
        item.GroupId = groupId;
        GetOrCreateOverride(item.FilePath).GroupId = groupId;
        if (previousId != groupId)
        {
            RemoveGroupIfEmpty(previousId);
        }

        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>
    /// Moves a group onto the position of the target group (drag-to-sort of the section headers), renumbers
    /// all groups and persists. The „Ohne Gruppe" section is neither movable nor a target – it stays last.
    /// </summary>
    public void MoveGroup(WorkspaceGroupViewModel group, WorkspaceGroupViewModel target)
    {
        if (group.Id is not string id || target.Id is not string targetId)
        {
            return;
        }

        List<WorkspaceGroup> ordered = _settings.Groups
            .OrderBy(g => g.SortOrder)
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        WorkspaceGroup? moving = ordered.FirstOrDefault(g => g.Id == id);
        WorkspaceGroup? onto = ordered.FirstOrDefault(g => g.Id == targetId);
        if (moving is null || onto is null || !ListReorder.MoveOnto(ordered, moving, onto))
        {
            return;
        }

        for (int i = 0; i < ordered.Count; i++)
        {
            ordered[i].SortOrder = i;
        }

        SyncGroups();
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>Renames a group (empty name is ignored) and updates the heading.</summary>
    public void RenameGroup(WorkspaceGroupViewModel group, string newName)
    {
        string trimmed = newName.Trim();
        WorkspaceGroup? stored = group.Id is string id
            ? _settings.Groups.FirstOrDefault(g => g.Id == id)
            : null;
        if (trimmed.Length == 0 || stored is null)
        {
            return;
        }

        stored.Name = trimmed;
        group.DisplayName = trimmed;
        _settingsStore.Save(_settings);
    }

    /// <summary>
    /// Dissolves a group: removes it and resets the assignment of its workspaces (the „Ohne Gruppe" section).
    /// The workspaces themselves are kept.
    /// </summary>
    public void DeleteGroup(WorkspaceGroupViewModel group)
    {
        if (group.Id is not string id)
        {
            return;
        }

        _settings.Groups.RemoveAll(g => g.Id == id);
        foreach (WorkspaceOverride ov in _settings.WorkspaceOverrides.Values.Where(o => o.GroupId == id))
        {
            ov.GroupId = null;
        }

        foreach (WorkspaceItemViewModel item in _allWorkspaces.Where(w => w.GroupId == id))
        {
            item.GroupId = null;
        }

        SyncGroups();
        _settingsStore.Save(_settings);
        ApplyFilter();
    }

    /// <summary>
    /// Creates a frozen brush from a hex value (#RGB/#RRGGBB) or returns the neutral default color when the
    /// value is missing or invalid.
    /// </summary>
    private static Brush BrushFromHex(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return DefaultColorBrush;
        }

        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color color)
            {
                return CreateFrozenBrush(color);
            }
        }
        catch (FormatException)
        {
            // Invalid color value -> default.
        }

        return DefaultColorBrush;
    }

    private static Brush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    // --- Foreground hook (immediate active marking on a window change) ---

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private delegate void WinEventDelegate(
        IntPtr hook, uint eventType, IntPtr handle, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr moduleHandle, WinEventDelegate callback,
        uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hook);
}
