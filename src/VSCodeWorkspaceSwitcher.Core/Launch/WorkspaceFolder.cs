namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Determines the folder the quick actions (terminal, Explorer, copy path) work in.
/// </summary>
public static class WorkspaceFolder
{
    /// <summary>
    /// The git repository root when the workspace belongs to one, otherwise the folder that contains the
    /// .code-workspace file. The repository root is preferred because that is where git, package managers
    /// and build tools are run.
    /// </summary>
    public static string Resolve(string? repositoryPath, string workspaceFilePath) =>
        !string.IsNullOrWhiteSpace(repositoryPath)
            ? repositoryPath
            : Path.GetDirectoryName(workspaceFilePath) ?? workspaceFilePath;
}
