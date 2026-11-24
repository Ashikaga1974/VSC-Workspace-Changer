using VSCodeWorkspaceSwitcher.Core.Git;
using VSCodeWorkspaceSwitcher.Core.Models;

namespace VSCodeWorkspaceSwitcher.Core.Scanning;

/// <summary>
/// Searches a root directory (bounded depth) for .code-workspace files and reads the stored workspace color
/// per file. Noise directories (node_modules, .git, build artifacts) are skipped to keep the scan fast.
/// </summary>
public sealed class WorkspaceScanner
{
    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", ".git", ".vs", ".vscode", "bin", "obj", "out",
        ".alpackages", ".alcache", "packages", ".snapshots",
    };

    /// <summary>
    /// Bounds the recursion depth relative to the root. Settable so a change of the setting takes effect on
    /// the next scan without rebuilding the scanner (and without an app restart).
    /// </summary>
    public int MaxDepth { get; set; }

    /// <summary>
    /// Creates the scanner. <paramref name="maxDepth"/> bounds the recursion depth relative to the root.
    /// </summary>
    public WorkspaceScanner(int maxDepth = 4) => MaxDepth = maxDepth;

    /// <summary>
    /// Returns all found workspaces sorted alphabetically by name.
    /// </summary>
    public IReadOnlyList<WorkspaceInfo> Scan(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory) || !Directory.Exists(rootDirectory))
        {
            return [];
        }

        var results = new List<WorkspaceInfo>();
        CollectWorkspaceFiles(rootDirectory, 0, results);

        return SortAndDeduplicate(results);
    }

    /// <summary>
    /// Searches multiple root directories and merges the results. Overlapping roots (one folder lies under
    /// another) produce no duplicate entries – deduplication is by file path.
    /// </summary>
    public IReadOnlyList<WorkspaceInfo> Scan(IEnumerable<string> rootDirectories)
    {
        var results = new List<WorkspaceInfo>();
        foreach (string root in rootDirectories)
        {
            if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root))
            {
                CollectWorkspaceFiles(root, 0, results);
            }
        }

        return SortAndDeduplicate(results);
    }

    /// <summary>
    /// Removes duplicate entries by file path and sorts alphabetically by name.
    /// </summary>
    private static List<WorkspaceInfo> SortAndDeduplicate(List<WorkspaceInfo> results) =>
        results
            .GroupBy(w => w.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(w => w.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private void CollectWorkspaceFiles(string directory, int depth, List<WorkspaceInfo> results)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*.code-workspace"))
            {
                results.Add(new WorkspaceInfo
                {
                    Name = Path.GetFileNameWithoutExtension(file),
                    FilePath = file,
                    Color = WorkspaceColorExtractor.Extract(file),
                    RepositoryPath = WorkspaceRepositoryLocator.FindRepositoryRoot(file),
                });
            }

            if (depth >= MaxDepth)
            {
                return;
            }

            foreach (string sub in Directory.EnumerateDirectories(directory))
            {
                string name = Path.GetFileName(sub);
                if (IgnoredDirectories.Contains(name) || name.StartsWith('.'))
                {
                    continue;
                }

                CollectWorkspaceFiles(sub, depth + 1, results);
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Skip unreadable directories instead of aborting the whole scan.
        }
    }
}
