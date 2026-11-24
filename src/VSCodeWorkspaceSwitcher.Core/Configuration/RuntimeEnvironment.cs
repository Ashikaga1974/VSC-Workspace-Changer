using System.Security.Cryptography;
using System.Text;

namespace VSCodeWorkspaceSwitcher.Core.Configuration;

/// <summary>
/// Classifies the host the application runs on. A small number of managed environments are recognised by
/// the SHA-256 hash of their Windows account domain, so the plain domain names never appear in source.
/// Hash comparison keeps the identifying values out of the public repository; it is obfuscation, not a
/// security boundary.
/// </summary>
public static class RuntimeEnvironment
{
    /// <summary>
    /// Hashes of account domains that are treated as managed hosts. SHA-256 over the lower-cased domain,
    /// uppercase hex. Extend the set to recognise further environments.
    /// </summary>
    private static readonly HashSet<string> ManagedDomainHashes = new(StringComparer.OrdinalIgnoreCase)
    {
        "BE22B89ED144C977DC0311DE61E14E5C696CB20B14AEE7804DB762849E1F4EFD",
    };

    /// <summary>
    /// True when the current Windows account domain is one of the known managed hosts.
    /// Reads <see cref="Environment.UserDomainName"/>.
    /// </summary>
    public static bool IsManagedHost() => IsManagedHost(Environment.UserDomainName);

    /// <summary>
    /// True when <paramref name="accountDomain"/> matches a known managed host. Exposed for tests so the
    /// classification can be checked without depending on the machine the tests run on.
    /// </summary>
    public static bool IsManagedHost(string? accountDomain) =>
        IsManagedHost(accountDomain, ManagedDomainHashes);

    /// <summary>
    /// Core classification against an explicit set of domain hashes. Exposed for tests so the hashing and
    /// matching can be verified with test values, without the real managed hashes.
    /// </summary>
    internal static bool IsManagedHost(string? accountDomain, ISet<string> managedHashes)
    {
        if (string.IsNullOrWhiteSpace(accountDomain))
        {
            return false;
        }

        var hash = HashDomain(accountDomain);
        return managedHashes.Contains(hash);
    }

    /// <summary>SHA-256 over the lower-cased domain as uppercase hex, matching the stored hashes.</summary>
    private static string HashDomain(string accountDomain)
    {
        var normalised = accountDomain.Trim().ToLowerInvariant();
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalised));
        return Convert.ToHexString(bytes);
    }
}
