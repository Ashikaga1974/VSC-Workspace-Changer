namespace VSCodeWorkspaceSwitcher.Core.Ordering;

/// <summary>Reorders list entries for drag-to-sort.</summary>
public static class ListReorder
{
    /// <summary>
    /// Moves <paramref name="item"/> onto the position of <paramref name="target"/>. Dragging downwards lands
    /// after the target, dragging upwards before it – so every position (including the last) is reachable.
    /// Returns false (list untouched) when either entry is missing or both are the same.
    /// </summary>
    public static bool MoveOnto<T>(IList<T> list, T item, T target)
        where T : class
    {
        if (ReferenceEquals(item, target))
        {
            return false;
        }

        int from = list.IndexOf(item);
        int to = list.IndexOf(target);
        if (from < 0 || to < 0)
        {
            return false;
        }

        list.RemoveAt(from);
        list.Insert(to, item);
        return true;
    }
}
