namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Terminal programs the quick action „open terminal here" can start. Persisted by name (string enum), so the
/// member names must stay stable.
/// </summary>
public enum TerminalKind
{
    /// <summary>Windows Terminal (wt.exe, also the Preview build via its app execution alias).</summary>
    WindowsTerminal,

    /// <summary>PowerShell 7+ (pwsh.exe).</summary>
    PowerShell7,

    /// <summary>Windows PowerShell 5.1 (powershell.exe) – part of every Windows installation.</summary>
    WindowsPowerShell,

    /// <summary>Command Prompt (cmd.exe).</summary>
    Cmd,

    /// <summary>Git Bash from Git for Windows (git-bash.exe).</summary>
    GitBash,
}
