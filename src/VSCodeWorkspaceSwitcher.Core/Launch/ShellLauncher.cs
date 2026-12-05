using System.Diagnostics;

namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Opens folders in Windows Explorer and web addresses in the default browser.
/// </summary>
public static class ShellLauncher
{
    /// <summary>Opens the folder in Windows Explorer.</summary>
    /// <exception cref="WorkspaceLaunchException">
    /// <see cref="WorkspaceLaunchError.FolderNotFound"/> when the folder does not exist,
    /// <see cref="WorkspaceLaunchError.InvalidCharacters"/> when it contains a quote or control character.
    /// </exception>
    public static void OpenFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            throw new WorkspaceLaunchException(WorkspaceLaunchError.FolderNotFound, folder);
        }

        if (folder.Any(c => c == '"' || char.IsControl(c)))
        {
            throw new WorkspaceLaunchException(WorkspaceLaunchError.InvalidCharacters, folder);
        }

        using Process? _ = Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = QuoteFolderArgument(folder),
            UseShellExecute = true,
        });
    }

    /// <summary>Opens an absolute http/https address in the default browser.</summary>
    /// <exception cref="WorkspaceLaunchException"><see cref="WorkspaceLaunchError.InvalidUrl"/> for any other address.</exception>
    public static void OpenUrl(string url)
    {
        // Only web addresses: the URL comes from repository config and must never start a local program or
        // a file:// target via the shell.
        if (!IsWebUrl(url))
        {
            throw new WorkspaceLaunchException(WorkspaceLaunchError.InvalidUrl);
        }

        using Process? _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    /// <summary>Whether the text is an absolute http or https URL.</summary>
    public static bool IsWebUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    /// <summary>
    /// Quotes the folder for the command line. A trailing backslash (drive root „C:\") would escape the
    /// closing quote, so „." is appended there – „C:\." still points to the same folder.
    /// </summary>
    internal static string QuoteFolderArgument(string folder) =>
        folder.EndsWith('\\') ? $"\"{folder}.\"" : $"\"{folder}\"";
}
