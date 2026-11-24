namespace VSCodeWorkspaceSwitcher.Core.Models;

/// <summary>
/// A VSCode workspace found in the repository directory, including an optional Peacock/theme color.
/// </summary>
public sealed class WorkspaceInfo
{
    /// <summary>
    /// Display name of the workspace – the file name of the .code-workspace without extension. Also serves as
    /// the matching key against the rootName read from the VSCode window title.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>Full path to the .code-workspace file.</summary>
    public required string FilePath { get; init; }

    /// <summary>
    /// Hex color (#RRGGBB) from the .code-workspace file, or null when no color is stored.
    /// </summary>
    public string? Color { get; init; }

    /// <summary>
    /// Root of the git repository the workspace belongs to (folder with .git), or null when the workspace is
    /// not located in any git repository.
    /// </summary>
    public string? RepositoryPath { get; init; }
}
