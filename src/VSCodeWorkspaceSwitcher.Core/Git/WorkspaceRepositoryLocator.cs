using System.Text.Json;

namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Determines the git repository root a .code-workspace file belongs to. To do so, the folders referenced in
/// the file are resolved and searched upwards from there for a .git entry.
/// </summary>
public static class WorkspaceRepositoryLocator
{
    // .code-workspace is JSONC: allow comments and trailing commas.
    private static readonly JsonDocumentOptions DocOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// Returns the git repository root (folder containing .git) for the workspace, or null when none of the
    /// referenced folders lie within a git repository.
    /// </summary>
    public static string? FindRepositoryRoot(string workspaceFilePath)
    {
        foreach (string folder in GetWorkspaceFolders(workspaceFilePath))
        {
            if (FindGitRootUpwards(folder) is string root)
            {
                return root;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the folders stored in the .code-workspace file, resolved relative to the file's location. Falls
    /// back to the file's own folder when the folders entry is missing or unreadable.
    /// </summary>
    private static IEnumerable<string> GetWorkspaceFolders(string workspaceFilePath)
    {
        string baseDirectory = Path.GetDirectoryName(workspaceFilePath) ?? workspaceFilePath;

        List<string> folders = ReadFolderPaths(workspaceFilePath)
            .Select(path => ResolveFolder(baseDirectory, path))
            .Where(Directory.Exists)
            .ToList();

        // Without usable folders info: the folder of the .code-workspace file as the best clue.
        return folders.Count > 0 ? folders : [baseDirectory];
    }

    /// <summary>
    /// Resolves a folders path relative to the workspace folder. Absolute paths are left unchanged.
    /// </summary>
    private static string ResolveFolder(string baseDirectory, string path) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(baseDirectory, path));

    /// <summary>
    /// Reads the path values from the folders array of the workspace file. Empty list when the array is
    /// missing or on a read error.
    /// </summary>
    private static List<string> ReadFolderPaths(string workspaceFilePath)
    {
        var paths = new List<string>();
        try
        {
            using FileStream stream = File.OpenRead(workspaceFilePath);
            using JsonDocument doc = JsonDocument.Parse(stream, DocOptions);

            if (!doc.RootElement.TryGetProperty("folders", out JsonElement folders)
                || folders.ValueKind != JsonValueKind.Array)
            {
                return paths;
            }

            foreach (JsonElement folder in folders.EnumerateArray())
            {
                if (folder.TryGetProperty("path", out JsonElement path)
                    && path.ValueKind == JsonValueKind.String
                    && path.GetString() is string value)
                {
                    paths.Add(value);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable file -> no folders, the caller falls back to the file's folder.
        }

        return paths;
    }

    /// <summary>
    /// Searches upwards from the given folder for a .git entry (folder, or file for worktrees) and returns
    /// the repository folder found, otherwise null.
    /// </summary>
    private static string? FindGitRootUpwards(string startDirectory)
    {
        DirectoryInfo? current = new(startDirectory);
        while (current is not null)
        {
            string gitPath = Path.Combine(current.FullName, ".git");
            if (Directory.Exists(gitPath) || File.Exists(gitPath))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return null;
    }
}
