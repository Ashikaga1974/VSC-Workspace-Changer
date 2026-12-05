using System.Diagnostics;

namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Detects installed terminal programs and opens one in a given folder. When the preferred terminal is not
/// installed, Windows PowerShell (part of every Windows installation) is used instead, so the action never
/// silently does nothing.
/// </summary>
public sealed class TerminalLauncher
{
    /// <summary>Terminal that is used when the preferred one is not installed.</summary>
    public const TerminalKind Fallback = TerminalKind.WindowsPowerShell;

    private readonly ExecutableLocator _locator;

    /// <summary>Creates a launcher that inspects the real file system and environment.</summary>
    public TerminalLauncher()
        : this(new ExecutableLocator(File.Exists, Environment.GetEnvironmentVariable))
    {
    }

    internal TerminalLauncher(ExecutableLocator locator)
    {
        _locator = locator;
    }

    /// <summary>Whether the given terminal is installed on this machine.</summary>
    public bool IsAvailable(TerminalKind kind) => ResolveExecutable(kind) is not null;

    /// <summary>
    /// Opens the preferred terminal (or <see cref="Fallback"/> when it is not installed) with
    /// <paramref name="folder"/> as its starting directory.
    /// </summary>
    /// <exception cref="WorkspaceLaunchException">
    /// <see cref="WorkspaceLaunchError.FolderNotFound"/> when the folder does not exist,
    /// <see cref="WorkspaceLaunchError.TerminalNotFound"/> when neither terminal can be found.
    /// </exception>
    public void Open(TerminalKind preferred, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            throw new WorkspaceLaunchException(WorkspaceLaunchError.FolderNotFound, folder);
        }

        TerminalKind kind = ResolveEffective(preferred);
        string executable = ResolveExecutable(kind)
            ?? throw new WorkspaceLaunchException(WorkspaceLaunchError.TerminalNotFound);

        using Process? _ = Process.Start(BuildStartInfo(kind, executable, folder));
    }

    /// <summary>The terminal that is actually started: the preferred one if installed, otherwise the fallback.</summary>
    internal TerminalKind ResolveEffective(TerminalKind preferred) => IsAvailable(preferred) ? preferred : Fallback;

    /// <summary>
    /// Builds the start info. The folder is passed only as working directory, never as part of the argument
    /// string: Windows Terminal treats „;" as a command separator and a trailing backslash would break
    /// quoting. „-d ." and „--cd=." therefore point the terminals to their own working directory.
    /// </summary>
    internal static ProcessStartInfo BuildStartInfo(TerminalKind kind, string executable, string folder) => new()
    {
        FileName = executable,
        Arguments = kind switch
        {
            TerminalKind.WindowsTerminal => "-d .",
            TerminalKind.GitBash => "--cd=.",
            _ => string.Empty,
        },
        WorkingDirectory = folder,
        UseShellExecute = true,
    };

    /// <summary>Absolute path of the terminal's executable, or null when it is not installed.</summary>
    internal string? ResolveExecutable(TerminalKind kind) => kind switch
    {
        TerminalKind.WindowsTerminal => _locator.FirstExisting(
        [
            // App execution alias of the Store package (stable and Preview both register wt.exe here).
            _locator.CombineWithVariable("LOCALAPPDATA", "Microsoft", "WindowsApps", "wt.exe"),
            _locator.FindOnPath("wt.exe"),
        ]),
        TerminalKind.PowerShell7 => _locator.FirstExisting(
        [
            _locator.CombineWithVariable("ProgramFiles", "PowerShell", "7", "pwsh.exe"),
            _locator.CombineWithVariable("LOCALAPPDATA", "Microsoft", "WindowsApps", "pwsh.exe"),
            _locator.FindOnPath("pwsh.exe"),
        ]),
        TerminalKind.WindowsPowerShell => _locator.FirstExisting(
        [
            _locator.CombineWithVariable("SystemRoot", "System32", "WindowsPowerShell", "v1.0", "powershell.exe"),
        ]),
        TerminalKind.Cmd => _locator.FirstExisting(
        [
            _locator.GetEnvironmentVariable("ComSpec"),
            _locator.CombineWithVariable("SystemRoot", "System32", "cmd.exe"),
        ]),
        TerminalKind.GitBash => _locator.FirstExisting(
        [
            _locator.CombineWithVariable("ProgramFiles", "Git", "git-bash.exe"),
            _locator.CombineWithVariable("LOCALAPPDATA", "Programs", "Git", "git-bash.exe"),
            .. GitBashNextToGitOnPath(),
        ]),
        _ => null,
    };

    /// <summary>
    /// Candidates for git-bash.exe derived from a git.exe on PATH. Git for Windows puts git.exe in „cmd" or
    /// „bin" (sometimes „mingw64\bin") below its install root, where git-bash.exe lives.
    /// </summary>
    private IEnumerable<string?> GitBashNextToGitOnPath()
    {
        foreach (string gitExe in _locator.FindAllOnPath("git.exe"))
        {
            DirectoryInfo? folder = Directory.GetParent(gitExe);
            for (int level = 0; level < 3 && folder?.Parent is not null; level++)
            {
                folder = folder.Parent;
                yield return Path.Combine(folder.FullName, "git-bash.exe");
            }
        }
    }
}
