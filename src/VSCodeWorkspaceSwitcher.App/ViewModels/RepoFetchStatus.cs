using System.Globalization;
using VSCodeWorkspaceSwitcher.App.Localization;
using VSCodeWorkspaceSwitcher.Core.Git;

namespace VSCodeWorkspaceSwitcher.App.ViewModels;

/// <summary>Fetch state of a repository within the current app session.</summary>
public enum RepoFetchState
{
    /// <summary>Not fetched by the app in this session.</summary>
    NotFetched,

    /// <summary>Marked for the start fetch, which has not run yet.</summary>
    Pending,

    /// <summary>The last fetch (or a successful pull) succeeded.</summary>
    Succeeded,

    /// <summary>The last fetch failed.</summary>
    Failed,
}

/// <summary>How the ⤓ symbol on a tile is drawn.</summary>
public enum FetchSymbolVisual
{
    /// <summary>Waiting or not fetched yet – dimmed.</summary>
    Faded,

    /// <summary>A fetch or pull is running – accent color, pulsing.</summary>
    Running,

    /// <summary>Fetched successfully – plain, unobtrusive.</summary>
    Normal,

    /// <summary>The last fetch failed – red.</summary>
    Error,
}

/// <summary>
/// Fetch state of a repository plus when it happened (for <see cref="RepoFetchState.Pending"/>: when the start
/// fetch is due) and the failing result. Kept per repository in the main ViewModel so it survives rescans, which
/// replace the tile instances.
/// </summary>
public sealed record RepoFetchStatus(RepoFetchState State, DateTime? At = null, GitSyncResult? Result = null)
{
    /// <summary>Initial state of every repository.</summary>
    public static RepoFetchStatus NotFetched { get; } = new(RepoFetchState.NotFetched);

    /// <summary>Symbol appearance for this state; a running fetch/pull takes precedence.</summary>
    public FetchSymbolVisual ToVisual(bool isSyncing) => isSyncing
        ? FetchSymbolVisual.Running
        : State switch
        {
            RepoFetchState.Succeeded => FetchSymbolVisual.Normal,
            RepoFetchState.Failed => FetchSymbolVisual.Error,
            _ => FetchSymbolVisual.Faded,
        };

    /// <summary>Localized tooltip of the ⤓ symbol: state, time and – where clicking helps – the click action.</summary>
    public string Describe(bool isSyncing)
    {
        if (isSyncing)
        {
            return Loc.T("FetchSymbol.Running");
        }

        return State switch
        {
            RepoFetchState.Pending => Loc.T("FetchSymbol.Pending", FormatTime(At)) + "\n" + Loc.T("FetchSymbol.ClickFetch"),
            RepoFetchState.Succeeded => Loc.T("FetchSymbol.Succeeded", FormatTime(At)) + "\n" + Loc.T("FetchSymbol.ClickFetch"),
            RepoFetchState.Failed => Loc.T("FetchSymbol.Failed", FormatTime(At), DescribeFailure(Result))
                + "\n" + Loc.T("FetchSymbol.ClickRetry"),
            _ => Loc.T("FetchSymbol.NotFetched") + "\n" + Loc.T("FetchSymbol.ClickFetch"),
        };
    }

    /// <summary>Short reason of a failed fetch (e.g. „nicht erreichbar"); unknown errors show git's own line.</summary>
    internal static string DescribeFailure(GitSyncResult? result) => result switch
    {
        null => Loc.T("Sync.Short.Failed"),
        { Outcome: GitSyncOutcome.Failed, Detail: { Length: > 0 } detail } => detail,
        _ => Loc.T($"Sync.Short.{result.Outcome}"),
    };

    private static string FormatTime(DateTime? at) => at?.ToString("t", CultureInfo.CurrentCulture) ?? string.Empty;
}
