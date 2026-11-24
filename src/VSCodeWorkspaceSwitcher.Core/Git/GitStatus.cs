namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Git state of a workspace: current branch (or short hash for a detached HEAD), whether there are
/// uncommitted changes, and how far ahead/behind it is relative to the configured upstream.
/// </summary>
/// <param name="Branch">Branch name, short hash for a detached HEAD, or null when not determinable.</param>
/// <param name="IsDirty">Whether the working tree contains uncommitted changes.</param>
/// <param name="Ahead">Number of commits ahead of the upstream (0 when no upstream or level).</param>
/// <param name="Behind">Number of commits behind the upstream (0 when no upstream or level).</param>
public sealed record GitStatus(string? Branch, bool IsDirty, int Ahead, int Behind);
