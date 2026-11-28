namespace VSCodeWorkspaceSwitcher.Core.Launch;

/// <summary>
/// Language-neutral reason why a workspace could not be opened. The UI maps this to a localized message;
/// Core itself never produces user-facing (and therefore translatable) text.
/// </summary>
public enum WorkspaceLaunchError
{
    /// <summary>The supplied workspace path was empty or whitespace.</summary>
    EmptyPath,

    /// <summary>The path contained characters that are invalid for a Windows file path (quotes, control chars).</summary>
    InvalidCharacters,

    /// <summary>No file exists at the supplied workspace path.</summary>
    FileNotFound,
}

/// <summary>
/// Thrown by <see cref="VSCodeLauncher"/> when a workspace cannot be opened for a caller-correctable reason.
/// Carries a language-neutral <see cref="Error"/> code that the UI translates. The base message is an English
/// fallback meant for logs and debugging only – never show it to the user.
/// </summary>
public sealed class WorkspaceLaunchException : Exception
{
    public WorkspaceLaunchException(WorkspaceLaunchError error, string? workspacePath = null)
        : base($"Workspace launch failed ({error}).")
    {
        Error = error;
        WorkspacePath = workspacePath;
    }

    /// <summary>The language-neutral reason the launch failed.</summary>
    public WorkspaceLaunchError Error { get; }

    /// <summary>The workspace path involved, when available (may be null for an empty path).</summary>
    public string? WorkspacePath { get; }
}
