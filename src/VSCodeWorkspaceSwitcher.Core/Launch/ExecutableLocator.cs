namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Finds executables in the directories of the PATH environment variable. File-system and environment access
/// are injected so the lookup is testable without touching the real machine.
/// </summary>
internal sealed class ExecutableLocator
{
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, string?> _getEnvironmentVariable;

    public ExecutableLocator(Func<string, bool> fileExists, Func<string, string?> getEnvironmentVariable)
    {
        _fileExists = fileExists;
        _getEnvironmentVariable = getEnvironmentVariable;
    }

    /// <summary>Value of an environment variable, or null when it is not set.</summary>
    public string? GetEnvironmentVariable(string name) => _getEnvironmentVariable(name);

    /// <summary>Whether a file exists at the given path.</summary>
    public bool FileExists(string path) => _fileExists(path);

    /// <summary>
    /// Returns the absolute path of the first <paramref name="fileName"/> found in a PATH directory, or null.
    /// </summary>
    public string? FindOnPath(string fileName) => FindAllOnPath(fileName).FirstOrDefault();

    /// <summary>All absolute paths of <paramref name="fileName"/> in the PATH directories, in PATH order.</summary>
    public IEnumerable<string> FindAllOnPath(string fileName)
    {
        string? pathVar = _getEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVar))
        {
            yield break;
        }

        foreach (string segment in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string? candidate = TryCombine(segment.Trim(), fileName);
            if (candidate is not null && _fileExists(candidate))
            {
                yield return candidate;
            }
        }
    }

    /// <summary>
    /// Returns the first path among <paramref name="candidates"/> that exists. Null entries (unresolvable base
    /// folders) are skipped.
    /// </summary>
    public string? FirstExisting(IEnumerable<string?> candidates) =>
        candidates.FirstOrDefault(candidate => candidate is not null && _fileExists(candidate));

    /// <summary>
    /// Combines a folder from an environment variable with relative parts. Null when the folder is unset or
    /// the combination is invalid (illegal characters in a PATH segment).
    /// </summary>
    public string? CombineWithVariable(string variable, params string[] parts)
    {
        string? root = _getEnvironmentVariable(variable);
        return string.IsNullOrWhiteSpace(root) ? null : TryCombine([root, .. parts]);
    }

    private static string? TryCombine(params string[] parts)
    {
        try
        {
            return Path.Combine(parts);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
