using System.ComponentModel;
using System.Diagnostics;
using VSCodeWorkspaceSwitcher.Core.Launch;

namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Runs „git fetch" and a safe „git pull" for a repository. Host-independent (GitHub, GitLab, self-hosted …):
/// only the git CLI and the user's own credential setup are used. The process environment is controlled so
/// git never waits for input nobody can see:
/// <list type="bullet">
/// <item>LC_ALL=C – English messages, so the error classification works on localized systems.</item>
/// <item>GIT_TERMINAL_PROMPT=0 – git itself never asks on a (non-existent) terminal.</item>
/// <item>GCM_INTERACTIVE=false when not interactive – Git Credential Manager fails instead of opening a window.</item>
/// <item>ssh BatchMode only when the user configured no ssh command of their own – an SSH key with a passphrase
/// and no agent fails fast instead of hanging.</item>
/// </list>
/// </summary>
public sealed class GitSyncRunner
{
    /// <summary>Limit without a login window: a normal fetch/pull takes seconds.</summary>
    private static readonly TimeSpan NonInteractiveTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Limit with a possible login window: the user needs time to sign in.</summary>
    private static readonly TimeSpan InteractiveTimeout = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan LocalCommandTimeout = TimeSpan.FromSeconds(15);

    private const string BatchModeSshCommand = "ssh -o BatchMode=yes";

    private static readonly string GitExecutable =
        new ExecutableLocator(File.Exists, Environment.GetEnvironmentVariable).FindOnPath("git.exe") ?? "git";

    /// <summary>Runs „git fetch" with the branch's configured remote (pruning follows the user's git config).</summary>
    /// <param name="interactive">Whether a credential manager may show a login window.</param>
    public GitSyncResult Fetch(string repositoryPath, bool interactive)
    {
        GitRun run = RunGit(repositoryPath, interactive, Timeout(interactive), "fetch");
        return run.Succeeded ? new GitSyncResult(GitSyncOutcome.Fetched) : Classify(run);
    }

    /// <summary>
    /// Fast-forwards the current branch to its upstream. Refuses when the working tree is not clean (including
    /// untracked files – consistent with the dirty dot on the tile). Never merges or rebases: „--ff-only
    /// --no-rebase" also overrides a configured pull.rebase.
    /// </summary>
    /// <param name="interactive">Whether a credential manager may show a login window.</param>
    public GitSyncResult Pull(string repositoryPath, bool interactive)
    {
        GitRun status = RunGit(repositoryPath, interactive: false, LocalCommandTimeout, "status", "--porcelain");
        if (!status.Succeeded)
        {
            // Unknown state is treated as „not safe" – never pull blindly.
            return Classify(status);
        }

        if (status.Output.Trim().Length > 0)
        {
            return new GitSyncResult(GitSyncOutcome.DirtyWorkingTree);
        }

        string? before = ReadHead(repositoryPath);

        GitRun pull = RunGit(repositoryPath, interactive, Timeout(interactive), "pull", "--ff-only", "--no-rebase");
        if (!pull.Succeeded)
        {
            return Classify(pull);
        }

        string? after = ReadHead(repositoryPath);
        if (before is null || after is null || before == after)
        {
            return new GitSyncResult(GitSyncOutcome.UpToDate);
        }

        return new GitSyncResult(GitSyncOutcome.Pulled, CountCommits(repositoryPath, before, after));
    }

    private static TimeSpan Timeout(bool interactive) => interactive ? InteractiveTimeout : NonInteractiveTimeout;

    private static string? ReadHead(string repositoryPath)
    {
        GitRun run = RunGit(repositoryPath, interactive: false, LocalCommandTimeout, "rev-parse", "HEAD");
        return run.Succeeded ? run.Output.Trim() : null;
    }

    private static int CountCommits(string repositoryPath, string from, string to)
    {
        GitRun run = RunGit(repositoryPath, interactive: false, LocalCommandTimeout, "rev-list", "--count", $"{from}..{to}");
        return run.Succeeded && int.TryParse(run.Output.Trim(), out int count) ? count : 0;
    }

    /// <summary>Raw result of a git call.</summary>
    internal sealed record GitRun(int ExitCode, string Output, string Error, bool TimedOut, bool StartFailed)
    {
        public bool Succeeded => !TimedOut && !StartFailed && ExitCode == 0;
    }

    /// <summary>
    /// Maps a failed git call to an outcome. The patterns are git's/ssh's/GCM's English messages (LC_ALL=C);
    /// order matters, because ssh failures end with the generic „Could not read from remote repository".
    /// </summary>
    internal static GitSyncResult Classify(GitRun run)
    {
        if (run.StartFailed)
        {
            return new GitSyncResult(GitSyncOutcome.GitUnavailable);
        }

        if (run.TimedOut)
        {
            return new GitSyncResult(GitSyncOutcome.Timeout);
        }

        string text = run.Error + "\n" + run.Output;

        GitSyncOutcome? outcome =
            Contains(text, "Not possible to fast-forward") ? GitSyncOutcome.Diverged :
            Contains(text, "no tracking information") ? GitSyncOutcome.NoUpstream :
            Contains(text, "not currently on a branch") ? GitSyncOutcome.NotOnBranch :
            Contains(text, "Host key verification failed") ? GitSyncOutcome.SshHostKeyUnknown :
            ContainsAny(text, AuthMarkers) ? GitSyncOutcome.AuthRequired :
            ContainsAny(text, NotFoundMarkers) ? GitSyncOutcome.RepositoryNotFound :
            ContainsAny(text, UnreachableMarkers) ? GitSyncOutcome.Unreachable :
            null;

        return outcome is GitSyncOutcome known
            ? new GitSyncResult(known)
            : new GitSyncResult(GitSyncOutcome.Failed, Detail: LastErrorLine(text));
    }

    /// <summary>GCM non-interactive, git without terminal, wrong credentials (GitHub/GitLab), missing SSH key.</summary>
    private static readonly string[] AuthMarkers =
    [
        "user interactivity has been disabled",
        "terminal prompts disabled",
        "could not read Username",
        "could not read Password",
        "Authentication failed",
        "HTTP Basic: Access denied",
        "Permission denied (publickey",
    ];

    /// <summary>GitHub answers „not found" also for private repositories without access.</summary>
    private static readonly string[] NotFoundMarkers =
    [
        "Repository not found",
        "does not appear to be a git repository",
        "' not found",
    ];

    private static readonly string[] UnreachableMarkers =
    [
        "unable to access",
        "Could not resolve host",
        "Connection timed out",
        "Connection refused",
        "Could not read from remote repository",
    ];

    private static bool Contains(string text, string marker) => text.Contains(marker, StringComparison.OrdinalIgnoreCase);

    private static bool ContainsAny(string text, IEnumerable<string> markers) => markers.Any(m => Contains(text, m));

    /// <summary>The most telling line: the last „fatal:"/„error:" line, otherwise the last non-empty line.</summary>
    private static string? LastErrorLine(string text)
    {
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.LastOrDefault(l => l.StartsWith("fatal:", StringComparison.Ordinal) || l.StartsWith("error:", StringComparison.Ordinal))
            ?? lines.LastOrDefault();
    }

    /// <summary>
    /// Whether the app may force ssh BatchMode: only when the user configured no ssh command of their own (e.g.
    /// plink/Pageant or Windows OpenSSH with its agent) – that setup must stay untouched.
    /// </summary>
    internal static bool ShouldForceSshBatchMode(string? gitSshEnv, string? gitSshCommandEnv, string? coreSshCommand) =>
        string.IsNullOrWhiteSpace(gitSshEnv)
        && string.IsNullOrWhiteSpace(gitSshCommandEnv)
        && string.IsNullOrWhiteSpace(coreSshCommand);

    private static GitRun RunGit(string repositoryPath, bool interactive, TimeSpan timeout, params string[] arguments)
    {
        bool batchMode = arguments[0] is "fetch" or "pull" && ShouldForceSshBatchMode(
            Environment.GetEnvironmentVariable("GIT_SSH"),
            Environment.GetEnvironmentVariable("GIT_SSH_COMMAND"),
            ReadCoreSshCommand(repositoryPath));

        return Execute(repositoryPath, arguments, BuildEnvironment(interactive, batchMode), timeout);
    }

    /// <summary>core.sshCommand as git resolves it for this repository (local, global, system), or null.</summary>
    private static string? ReadCoreSshCommand(string repositoryPath)
    {
        GitRun run = Execute(repositoryPath, ["config", "--get", "core.sshCommand"], BuildEnvironment(false, false), LocalCommandTimeout);
        return run.Succeeded ? run.Output.Trim() : null;
    }

    internal static Dictionary<string, string> BuildEnvironment(bool interactive, bool sshBatchMode)
    {
        var environment = new Dictionary<string, string>
        {
            ["LC_ALL"] = "C",
            ["GIT_TERMINAL_PROMPT"] = "0",
        };

        if (!interactive)
        {
            environment["GCM_INTERACTIVE"] = "false";
        }

        if (sshBatchMode)
        {
            environment["GIT_SSH_COMMAND"] = BatchModeSshCommand;
        }

        return environment;
    }

    private static GitRun Execute(string repositoryPath, IEnumerable<string> arguments, Dictionary<string, string> environment, TimeSpan timeout)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = GitExecutable,
            WorkingDirectory = repositoryPath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        // ArgumentList quotes every argument correctly – no hand-made command line.
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach ((string key, string value) in environment)
        {
            startInfo.Environment[key] = value;
        }

        try
        {
            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return new GitRun(-1, string.Empty, string.Empty, TimedOut: false, StartFailed: true);
            }

            // Read both streams asynchronously: a full stderr buffer would otherwise block git (deadlock).
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeout))
            {
                process.Kill(entireProcessTree: true);
                return new GitRun(-1, string.Empty, string.Empty, TimedOut: true, StartFailed: false);
            }

            return new GitRun(process.ExitCode, output.Result, error.Result, TimedOut: false, StartFailed: false);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return new GitRun(-1, string.Empty, string.Empty, TimedOut: false, StartFailed: true);
        }
    }
}
