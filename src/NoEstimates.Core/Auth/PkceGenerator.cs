using System.Security.Cryptography;
using System.Text;

namespace NoEstimates.Core.Auth;

/// <summary>A PKCE verifier/challenge pair (RFC 7636), used by the OAuth 2.1 authorization-code flow.</summary>
public sealed record PkceCodes(string Verifier, string Challenge)
{
    public string Method => "S256";
}

public static class PkceGenerator
{
    public static PkceCodes Create()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return new PkceCodes(verifier, ComputeChallenge(verifier));
    }

    public static string ComputeChallenge(string verifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(verifier);
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Base64Url(hash);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
