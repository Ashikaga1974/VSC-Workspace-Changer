namespace VSCodeWorkspaceSwitcher.App.Configuration;

/// <summary>
/// Allowed ranges of the git sync settings and their effective values. The settings dialog's sliders use the
/// same bounds (x:Static), and every read is clamped – a hand-edited settings.json must never yield a zero
/// timeout or an unbounded number of parallel git processes.
/// </summary>
public static class GitSyncLimits
{
    /// <summary>Lower bound of the „fetch all" timeout per repository (seconds).</summary>
    public const int FetchAllTimeoutMinSeconds = 15;

    /// <summary>Upper bound of the „fetch all" timeout per repository (seconds).</summary>
    public const int FetchAllTimeoutMaxSeconds = 300;

    /// <summary>Slider step of the „fetch all" timeout (seconds).</summary>
    public const int FetchAllTimeoutStepSeconds = 15;

    /// <summary>Lower bound of the single fetch/pull timeout, which includes a possible login (minutes).</summary>
    public const int SyncTimeoutMinMinutes = 1;

    /// <summary>Upper bound of the single fetch/pull timeout (minutes).</summary>
    public const int SyncTimeoutMaxMinutes = 15;

    /// <summary>Lower bound of the parallel git processes of „fetch all".</summary>
    public const int FetchAllParallelismMin = 1;

    /// <summary>Upper bound of the parallel git processes of „fetch all".</summary>
    public const int FetchAllParallelismMax = 8;

    /// <summary>Lower bound of the start-fetch delay (seconds); 0 fetches right after the first scan.</summary>
    public const int StartFetchDelayMinSeconds = 0;

    /// <summary>Upper bound of the start-fetch delay (seconds).</summary>
    public const int StartFetchDelayMaxSeconds = 300;

    /// <summary>Slider step of the start-fetch delay (seconds).</summary>
    public const int StartFetchDelayStepSeconds = 15;

    /// <summary>Effective delay after the app start before the „fetch on start" workspaces are fetched.</summary>
    public static TimeSpan StartFetchDelay(AppSettings settings) =>
        TimeSpan.FromSeconds(Math.Clamp(settings.StartFetchDelaySeconds, StartFetchDelayMinSeconds, StartFetchDelayMaxSeconds));

    /// <summary>Effective timeout per repository of „fetch all" (never with a login window).</summary>
    public static TimeSpan FetchAllTimeout(AppSettings settings) =>
        TimeSpan.FromSeconds(Math.Clamp(settings.FetchAllTimeoutSeconds, FetchAllTimeoutMinSeconds, FetchAllTimeoutMaxSeconds));

    /// <summary>Effective timeout of a single fetch/pull (a login window may appear meanwhile).</summary>
    public static TimeSpan SyncTimeout(AppSettings settings) =>
        TimeSpan.FromMinutes(Math.Clamp(settings.SyncTimeoutMinutes, SyncTimeoutMinMinutes, SyncTimeoutMaxMinutes));

    /// <summary>Effective number of git processes „fetch all" runs at once.</summary>
    public static int FetchAllParallelism(AppSettings settings) =>
        Math.Clamp(settings.FetchAllParallelism, FetchAllParallelismMin, FetchAllParallelismMax);
}
