using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Reads the git state of a repository folder. The branch name is read cheaply straight from .git/HEAD (no
/// process start); dirty status and ahead/behind require a git call and are accordingly more expensive –
/// both are determined in a single git call.
/// </summary>
public sealed partial class GitStatusReader
{
    /// <summary>Maximum wait time for the git process so a hanging call does not block.</summary>
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Absolute path to git.exe, resolved once via the PATH environment variable. An absolute path prevents
    /// a git.exe from the current working directory being started accidentally with <c>UseShellExecute=false</c>.
    /// Falls back to „git" when nothing is found.
    /// </summary>
    private static readonly string GitExecutable = ResolveGitExecutable();

    /// <summary>
    /// Determines branch, dirty status and ahead/behind for the repository folder. Returns null when the
    /// folder is not a readable git repository.
    /// </summary>
    public GitStatus? Read(string repositoryPath)
    {
        string? branch = ReadBranch(repositoryPath);
        if (branch is null)
        {
            return null;
        }

        WorkingState state = ReadWorkingState(repositoryPath);
        return new GitStatus(branch, state.IsDirty, state.Ahead, state.Behind);
    }

    /// <summary>
    /// Reads the current branch straight from .git/HEAD. For a detached HEAD (no ref) the short hash (first 7
    /// characters) is returned. Null when HEAD is not readable.
    /// </summary>
    public static string? ReadBranch(string repositoryPath)
    {
        string headPath = Path.Combine(repositoryPath, ".git", "HEAD");
        if (!File.Exists(headPath))
        {
            // .git can be a file for worktrees/submodules – then the branch is not cheaply readable here.
            // Deliberately no fallback to git, to keep the cheap path cheap.
            return null;
        }

        try
        {
            string content = File.ReadAllText(headPath).Trim();

            // Normal case: "ref: refs/heads/<branch>".
            const string refPrefix = "ref: refs/heads/";
            if (content.StartsWith(refPrefix, StringComparison.Ordinal))
            {
                return content[refPrefix.Length..];
            }

            // Detached HEAD: the file contains the commit hash directly.
            return content.Length >= 7 ? content[..7] : content;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Working-tree state: uncommitted changes and ahead/behind relative to the upstream.</summary>
    internal readonly record struct WorkingState(bool IsDirty, int Ahead, int Behind);

    /// <summary>
    /// Determines in a single call, via git status --porcelain --branch, whether the working tree has
    /// uncommitted changes and how far the branch is ahead/behind the upstream. On a failure (git not found,
    /// timeout) the result is conservatively treated as „clean, level" to avoid a false display.
    /// </summary>
    private static WorkingState ReadWorkingState(string repositoryPath)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = GitExecutable,
                // --porcelain = stable format; --branch adds the header line with upstream + [ahead/behind].
                Arguments = "status --porcelain --branch",
                WorkingDirectory = repositoryPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return default;
            }

            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(GitTimeout))
            {
                // Abort a hanging process so no git call stays stuck permanently.
                process.Kill(entireProcessTree: true);
                return default;
            }

            if (process.ExitCode != 0)
            {
                return default;
            }

            return ParseStatus(output);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            // git not installed/not found or process error -> conservatively treat as clean.
            return default;
        }
    }

    /// <summary>
    /// Searches for git.exe once in the directories of the PATH environment variable and returns the absolute
    /// path. If nothing is found (or PATH is missing), „git" is returned – then Windows' default search
    /// applies again.
    /// </summary>
    private static string ResolveGitExecutable()
    {
        string? pathVar = Environment.GetEnvironmentVariable("PATH");
        if (pathVar is null)
        {
            return "git";
        }

        foreach (string segment in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(segment.Trim(), "git.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // Invalid PATH segment (illegal characters) -> skip.
            }
        }

        return "git";
    }

    /// <summary>
    /// Parses the output of git status --porcelain --branch. Dirty = there is at least one line that is not
    /// the branch header line starting with "##". Ahead/behind come from the header line. Kept as an internal
    /// method so it is testable (no git process needed).
    /// </summary>
    internal static WorkingState ParseStatus(string output)
    {
        string[] lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        bool isDirty = false;
        int ahead = 0;
        int behind = 0;

        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("##", StringComparison.Ordinal))
            {
                (ahead, behind) = ParseAheadBehind(line);
            }
            else if (line.Length > 0)
            {
                isDirty = true;
            }
        }

        return new WorkingState(isDirty, ahead, behind);
    }

    /// <summary>
    /// Reads ahead/behind from the branch header line (e.g. "## main...origin/main [ahead 1, behind 2]").
    /// If the upstream or the bracket is missing, both values are 0.
    /// </summary>
    internal static (int Ahead, int Behind) ParseAheadBehind(string branchLine)
    {
        Match aheadMatch = AheadRegex().Match(branchLine);
        Match behindMatch = BehindRegex().Match(branchLine);

        int ahead = aheadMatch.Success ? int.Parse(aheadMatch.Groups[1].Value) : 0;
        int behind = behindMatch.Success ? int.Parse(behindMatch.Groups[1].Value) : 0;
        return (ahead, behind);
    }

    [GeneratedRegex(@"ahead (\d+)")]
    private static partial Regex AheadRegex();

    [GeneratedRegex(@"behind (\d+)")]
    private static partial Regex BehindRegex();
}
