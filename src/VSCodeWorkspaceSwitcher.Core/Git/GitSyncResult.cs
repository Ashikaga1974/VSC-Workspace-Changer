namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Language-neutral outcome of a fetch or pull. The UI maps it to a localized message; Core produces no
/// user-facing text.
/// </summary>
public enum GitSyncOutcome
{
    /// <summary>Fetch finished successfully.</summary>
    Fetched,

    /// <summary>Pull fast-forwarded the branch by <see cref="GitSyncResult.Commits"/> commits.</summary>
    Pulled,

    /// <summary>Pull found nothing new.</summary>
    UpToDate,

    /// <summary>Pull skipped: uncommitted or untracked changes in the working tree.</summary>
    DirtyWorkingTree,

    /// <summary>The current branch has no upstream to fetch from or pull.</summary>
    NoUpstream,

    /// <summary>Detached HEAD – there is no branch to pull into.</summary>
    NotOnBranch,

    /// <summary>Local and remote branch diverged – a fast-forward is not possible.</summary>
    Diverged,

    /// <summary>Credentials or an SSH key are needed but could not be used without prompting.</summary>
    AuthRequired,

    /// <summary>The SSH host key of the server is unknown (first connection was never confirmed).</summary>
    SshHostKeyUnknown,

    /// <summary>The server reports the repository as missing – or hides it because access is denied.</summary>
    RepositoryNotFound,

    /// <summary>The server could not be reached (network, DNS, proxy).</summary>
    Unreachable,

    /// <summary>git did not finish within the time limit and was stopped.</summary>
    Timeout,

    /// <summary>git could not be started (not installed or not on PATH).</summary>
    GitUnavailable,

    /// <summary>Any other git error; <see cref="GitSyncResult.Detail"/> carries git's message.</summary>
    Failed,
}

/// <summary>Result of a fetch or pull.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Commits">Number of commits a pull fast-forwarded (only for <see cref="GitSyncOutcome.Pulled"/>).</param>
/// <param name="Detail">git's own error line for <see cref="GitSyncOutcome.Failed"/>, otherwise null.</param>
public sealed record GitSyncResult(GitSyncOutcome Outcome, int Commits = 0, string? Detail = null)
{
    /// <summary>Whether the operation did what was asked (including „nothing to pull").</summary>
    public bool IsSuccess => Outcome is GitSyncOutcome.Fetched or GitSyncOutcome.Pulled or GitSyncOutcome.UpToDate;
}
