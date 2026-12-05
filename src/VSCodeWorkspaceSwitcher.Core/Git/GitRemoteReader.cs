using System.ComponentModel;
using System.Diagnostics;
using VSCodeWorkspaceSwitcher.Core.Launch;

namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Reads the URL of the „origin" remote of a repository. Uses git itself instead of parsing .git/config, so
/// worktrees, includes and „insteadOf" rewrites resolve exactly as git sees them.
/// </summary>
public sealed class GitRemoteReader
{
    /// <summary>Short timeout: the call runs when a context menu opens and must not stall the UI noticeably.</summary>
    private static readonly TimeSpan GitTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Absolute path to git.exe from PATH (avoids starting a git.exe from the working directory); „git" as
    /// fallback.
    /// </summary>
    private static readonly string GitExecutable =
        new ExecutableLocator(File.Exists, Environment.GetEnvironmentVariable).FindOnPath("git.exe") ?? "git";

    /// <summary>
    /// Returns the configured URL of the „origin" remote, or null when there is none or git is unavailable.
    /// </summary>
    public string? ReadOriginUrl(string repositoryPath)
    {
        if (string.IsNullOrWhiteSpace(repositoryPath) || !Directory.Exists(repositoryPath))
        {
            return null;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = GitExecutable,
                Arguments = "config --get remote.origin.url",
                WorkingDirectory = repositoryPath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using Process? process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(GitTimeout))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            // Exit code 1 = key not set (no origin remote).
            string url = output.Trim();
            return process.ExitCode == 0 && url.Length > 0 ? url : null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
