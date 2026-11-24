namespace VSCodeWorkspaceSwitcher.Core.Scanning;

/// <summary>
/// Compares two sets of workspace file paths to decide whether a periodic rescan actually needs to rebuild
/// the list. Keeps the expensive rebuild (and the git refresh it triggers) out of the common case where the
/// directory is unchanged.
/// </summary>
public static class WorkspaceSetComparer
{
    /// <summary>
    /// True when the set of workspace file paths differs between <paramref name="current"/> and
    /// <paramref name="found"/> (a workspace was added or removed). Comparison is case-insensitive and
    /// ignores order and duplicates.
    /// </summary>
    public static bool HasChanged(IEnumerable<string> current, IEnumerable<string> found)
    {
        var currentSet = current.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var foundSet = found.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return !currentSet.SetEquals(foundSet);
    }
}
