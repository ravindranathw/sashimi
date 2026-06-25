using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace NoEstimates.Core.Auth;

/// <summary>
/// Windows secret store that encrypts values at rest with DPAPI (per-user scope) before writing them
/// to disk. Falls back to base64 (via <see cref="FileSecretStore"/>) only if constructed on a
/// non-Windows OS, which callers should avoid.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretStore : FileSecretStore
{
    private static readonly byte[] Entropy = "no-estimates/v1"u8.ToArray();

    public DpapiSecretStore(string directory)
        : base(directory)
    {
    }

    protected override byte[] Protect(byte[] plaintext)
    {
        if (!OperatingSystem.IsWindows())
        {
            return base.Protect(plaintext);
        }

        return ProtectedData.Protect(plaintext, Entropy, DataProtectionScope.CurrentUser);
    }

    protected override byte[] Unprotect(byte[] stored)
    {
        if (!OperatingSystem.IsWindows())
        {
            return base.Unprotect(stored);
        }

        return ProtectedData.Unprotect(stored, Entropy, DataProtectionScope.CurrentUser);
    }
}
