using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Opens a workspace in VSCode. Primarily via the VSCode CLI (code.cmd) – this reliably opens in VSCode,
/// regardless of whether .code-workspace is registered as a file type. The Windows file association is only
/// used as a last resort.
/// </summary>
public sealed class VSCodeLauncher
{
    /// <summary>
    /// Opens the given .code-workspace file in a new VSCode window (--new-window).
    /// </summary>
    public void OpenWorkspace(string workspaceFilePath)
    {
        if (string.IsNullOrWhiteSpace(workspaceFilePath))
        {
            throw new ArgumentException("Workspace-Pfad ist leer.", nameof(workspaceFilePath));
        }

        // Defense-in-depth before the file-system access: a double quote would break the argument quoting of
        // the CLI calls (TryStartCli); control characters likewise have no place in a file path. Valid Windows
        // paths never contain such characters – such a path would be tampered with.
        if (workspaceFilePath.Any(c => c == '"' || char.IsControl(c)))
        {
            throw new ArgumentException("Workspace-Pfad enthält unzulässige Zeichen.", nameof(workspaceFilePath));
        }

        if (!File.Exists(workspaceFilePath))
        {
            throw new FileNotFoundException("Workspace-Datei nicht gefunden.", workspaceFilePath);
        }

        // 1) Specific code.cmd next to a running or installed VSCode instance.
        if (ResolveCodeCli() is string cli && TryStartCli(cli, "--new-window", workspaceFilePath))
        {
            return;
        }

        // 2) "code" via PATH (ShellExecute uses Windows path resolution for .cmd).
        if (TryStartCli("code", "--new-window", workspaceFilePath))
        {
            return;
        }

        // 3) Last resort: open via the Windows file association.
        Process.Start(new ProcessStartInfo(workspaceFilePath) { UseShellExecute = true });
    }

    /// <summary>
    /// Opens a new, empty VSCode window (without a workspace/folder). Uses the same CLI resolution as
    /// <see cref="OpenWorkspace"/>.
    /// </summary>
    public void OpenEmptyWindow()
    {
        // 1) Specific code.cmd next to a running or installed VSCode instance.
        if (ResolveCodeCli() is string cli && TryStartCli(cli, "--new-window"))
        {
            return;
        }

        // 2) "code" via PATH.
        TryStartCli("code", "--new-window");
    }

    /// <summary>
    /// Starts the VSCode CLI hidden (no flashing console window). Returns false when the call fails (CLI not
    /// found/not executable) so the next path can take over.
    /// </summary>
    private static bool TryStartCli(string cli, string flag, string workspaceFilePath) =>
        TryStartCli(cli, $"{flag} \"{workspaceFilePath}\"");

    /// <summary>
    /// Starts the VSCode CLI hidden with arbitrary arguments. Returns false on failure so the next path can
    /// take over.
    /// </summary>
    private static bool TryStartCli(string cli, string arguments)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = cli,
                Arguments = arguments,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            return true;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Determines the path to code.cmd. First from a running Code.exe (its install folder), then from the
    /// common install paths (user and machine setup). Null when nothing matches.
    /// </summary>
    private static string? ResolveCodeCli()
    {
        foreach (Process process in Process.GetProcessesByName("Code"))
        {
            try
            {
                string? exe = process.MainModule?.FileName;
                string? directory = exe is null ? null : Path.GetDirectoryName(exe);
                if (directory is not null)
                {
                    string candidate = Path.Combine(directory, "bin", "code.cmd");
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                // MainModule not readable (e.g. permissions) -> try the next process.
            }
            finally
            {
                process.Dispose();
            }
        }

        string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] knownPaths =
        [
            Path.Combine(localApp, "Programs", "Microsoft VS Code", "bin", "code.cmd"),
            Path.Combine(programFiles, "Microsoft VS Code", "bin", "code.cmd"),
        ];

        return knownPaths.FirstOrDefault(File.Exists);
    }
}
