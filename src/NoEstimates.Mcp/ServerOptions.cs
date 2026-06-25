using NoEstimates.Core.Rovo;

namespace NoEstimates.Mcp;

/// <summary>
/// Server configuration read from environment variables (see README). Connectivity to Rovo is lazy, so
/// the server starts even without a token; only Jira-reading tools require it.
/// </summary>
public sealed class ServerOptions
{
    public required string StateRoot { get; init; }

    public required RovoConnectionOptions Rovo { get; init; }

    public string? ApiToken { get; init; }

    public static ServerOptions FromEnvironment()
    {
        var stateRoot = Env("NOESTIMATES_STATE_ROOT")
            ?? Path.Combine(Directory.GetCurrentDirectory(), ".noestimates");

        var authMode = string.Equals(Env("ROVO_AUTH_MODE"), "oauth", StringComparison.OrdinalIgnoreCase)
            ? RovoAuthMode.OAuth
            : RovoAuthMode.ApiToken;

        var transport = string.Equals(Env("ROVO_TRANSPORT"), "mcp-remote", StringComparison.OrdinalIgnoreCase)
            ? RovoTransport.McpRemote
            : RovoTransport.Http;

        return new ServerOptions
        {
            StateRoot = stateRoot,
            ApiToken = Env("ATLASSIAN_API_TOKEN"),
            Rovo = new RovoConnectionOptions
            {
                Endpoint = Env("ROVO_ENDPOINT") ?? "https://mcp.atlassian.com/v1/mcp",
                AuthMode = authMode,
                Transport = transport,
                CloudId = Env("ROVO_CLOUD_ID"),
                UserEmail = Env("ATLASSIAN_USER_EMAIL"),
            },
        };
    }

    private static string? Env(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
