using System.Text.RegularExpressions;

namespace VSCodeWorkspaceSwitcher.Core.Git;

/// <summary>
/// Converts a git remote URL into the address of the repository's web page. Works generically
/// (https://host/owner/repo) for GitHub, GitLab, Gitea, Bitbucket etc.; Azure DevOps SSH remotes get their
/// own mapping because their path differs from the web path.
/// </summary>
public static partial class RemoteUrlConverter
{
    private const string AzureSshHost = "ssh.dev.azure.com";
    private const string LegacyAzureSshHostSuffix = "vs-ssh.visualstudio.com";

    /// <summary>
    /// Returns the web address for the remote URL, or null when none can be derived (empty, local path,
    /// file:// or an unknown scheme).
    /// </summary>
    public static string? ToBrowserUrl(string? remoteUrl)
    {
        if (string.IsNullOrWhiteSpace(remoteUrl))
        {
            return null;
        }

        // With „://" it is a URL – an unsupported scheme (file://, ftp://) must not fall through to the SCP
        // form, which would take the scheme for a host.
        string trimmed = remoteUrl.Trim();
        RemoteParts? parts = trimmed.Contains("://", StringComparison.Ordinal)
            ? ParseUrlForm(trimmed)
            : ParseScpForm(trimmed);
        if (parts is null)
        {
            return null;
        }

        string path = parts.Path.Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^".git".Length];
        }

        if (path.Length == 0)
        {
            return null;
        }

        return MapAzureSsh(parts.Host, path) ?? $"{parts.Scheme}://{parts.Host}{parts.Port}/{path}";
    }

    /// <summary>Host, path and (only for http/https) port of a remote, without user info.</summary>
    private sealed record RemoteParts(string Scheme, string Host, string Port, string Path);

    /// <summary>
    /// URL form with scheme (https://, http://, ssh://, git://). The user info is dropped on purpose: it can
    /// contain an access token that must never end up in a browser history.
    /// </summary>
    private static RemoteParts? ParseUrlForm(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || uri.Host.Length == 0)
        {
            return null;
        }

        bool isWeb = uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp;
        if (!isWeb && uri.Scheme != "ssh" && uri.Scheme != "git")
        {
            return null;
        }

        // An SSH/git port says nothing about the web server port, so it is kept for http(s) only.
        string port = isWeb && !uri.IsDefaultPort ? $":{uri.Port}" : string.Empty;
        string scheme = uri.Scheme == Uri.UriSchemeHttp ? Uri.UriSchemeHttp : Uri.UriSchemeHttps;
        return new RemoteParts(scheme, uri.Host, port, uri.AbsolutePath);
    }

    /// <summary>SCP-like SSH form „[user@]host:path", e.g. git@github.com:owner/repo.git.</summary>
    private static RemoteParts? ParseScpForm(string url)
    {
        Match match = ScpRegex().Match(url);
        return match.Success
            ? new RemoteParts(Uri.UriSchemeHttps, match.Groups["host"].Value.ToLowerInvariant(), string.Empty, match.Groups["path"].Value)
            : null;
    }

    /// <summary>
    /// Azure DevOps SSH paths have the form „v3/org/project/repo", the web path is „org/project/_git/repo".
    /// Null when the host is not an Azure DevOps SSH host.
    /// </summary>
    private static string? MapAzureSsh(string host, string path)
    {
        string[] segments = path.Split('/');
        bool isV3 = segments.Length == 4 && segments[0].Equals("v3", StringComparison.OrdinalIgnoreCase);
        if (!isV3)
        {
            return null;
        }

        (string org, string project, string repo) = (segments[1], segments[2], segments[3]);

        if (host.Equals(AzureSshHost, StringComparison.OrdinalIgnoreCase))
        {
            return $"https://dev.azure.com/{org}/{project}/_git/{repo}";
        }

        if (host.EndsWith(LegacyAzureSshHostSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return $"https://{org}.visualstudio.com/{project}/_git/{repo}";
        }

        return null;
    }

    // Host must be at least two characters, so a Windows drive path like „C:\repo" is not taken for a host.
    [GeneratedRegex(@"^(?:[^@/\\\s]+@)?(?<host>[A-Za-z0-9.\-]{2,}):(?<path>[^\\\s].*)$")]
    private static partial Regex ScpRegex();
}
