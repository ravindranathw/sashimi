namespace NoEstimates.Core.Auth;

/// <summary>Supplies a bearer access token for the Rovo MCP server (API token or refreshed OAuth token).</summary>
public interface ITokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}

/// <summary>Persists secrets (OAuth tokens, API tokens) at rest. Implementations must never log values.</summary>
public interface ISecretStore
{
    Task StoreAsync(string key, string secret, CancellationToken cancellationToken = default);

    Task<string?> RetrieveAsync(string key, CancellationToken cancellationToken = default);

    Task DeleteAsync(string key, CancellationToken cancellationToken = default);
}
