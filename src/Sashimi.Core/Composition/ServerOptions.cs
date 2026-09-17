using System.Security.Cryptography;
using Sashimi.Core.Auth;
using Sashimi.Core.Rovo;

namespace Sashimi.Core.Composition;

/// <summary>Where tickets are read from: a live Rovo connection, or a downloaded Jira backlog export.</summary>
public enum TicketSource
{
    Rovo,
    Excel,
}

/// <summary>
/// Server configuration read from environment variables (see README). Connectivity to Rovo is lazy, so
/// the server starts even without a token; only Jira-reading tools require it. Lives in Core (not the Mcp
/// project) so Sashimi.Cli can depend on it without pulling in Mcp's own executable output — see
/// Sashimi.Cli.csproj for why that matters when packing the CLI as a .NET tool.
/// </summary>
public sealed record ServerOptions
{
    public required string StateRoot { get; init; }

    public required RovoConnectionOptions Rovo { get; init; }

    public string? ApiToken { get; init; }

    /// <summary>Which ticket backend to use. Defaults to Rovo for backward compatibility.</summary>
    public TicketSource Source { get; init; } = TicketSource.Rovo;

    /// <summary>Path to the Jira backlog export, used when <see cref="Source"/> is Excel.</summary>
    public string? BacklogFile { get; init; }

    /// <summary>Key prefix for brand-new items authored via the refine tool (e.g. DRAFT-1).</summary>
    public string DraftKeyPrefix { get; init; } = "DRAFT";

    /// <summary>Where finalized authored items are appended. Never the source export. Defaults under the state root.</summary>
    public string? AuthoredBacklogFile { get; init; }

    /// <summary>The effective authored-backlog path (explicit, or the default under the state root).</summary>
    public string AuthoredBacklogPath =>
        AuthoredBacklogFile ?? Path.Combine(StateRoot, "authored-backlog.csv");

    public static ServerOptions FromEnvironment()
    {
        var stateRoot = Env("SASHIMI_STATE_ROOT")
            ?? Path.Combine(Directory.GetCurrentDirectory(), ".sashimi");

        var authMode = string.Equals(Env("ROVO_AUTH_MODE"), "oauth", StringComparison.OrdinalIgnoreCase)
            ? RovoAuthMode.OAuth
            : RovoAuthMode.ApiToken;

        var transport = string.Equals(Env("ROVO_TRANSPORT"), "mcp-remote", StringComparison.OrdinalIgnoreCase)
            ? RovoTransport.McpRemote
            : RovoTransport.Http;

        var backlogFile = Env("SASHIMI_BACKLOG_FILE");
        var source = string.Equals(Env("SASHIMI_TICKET_SOURCE"), "excel", StringComparison.OrdinalIgnoreCase)
            || (Env("SASHIMI_TICKET_SOURCE") is null && backlogFile is not null)
            ? TicketSource.Excel
            : TicketSource.Rovo;

        return new ServerOptions
        {
            StateRoot = stateRoot,
            // The env var wins when set (e.g. CI, `SASHIMI_IT` integration tests); otherwise fall back to
            // whatever 'sashimi config set ATLASSIAN_API_TOKEN' stored at rest, so the token never has to
            // sit in plaintext in the MCP host's own config file.
            ApiToken = Env("ATLASSIAN_API_TOKEN") ?? TryReadStoredSecret(stateRoot, "ATLASSIAN_API_TOKEN"),
            Source = source,
            BacklogFile = backlogFile,
            DraftKeyPrefix = Env("SASHIMI_DRAFT_PREFIX") ?? "DRAFT",
            AuthoredBacklogFile = Env("SASHIMI_AUTHORED_BACKLOG"),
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

    // A missing/corrupted/inaccessible secret store must never block startup — it just leaves the token
    // unset, same as if the env var had never been set (falls through to MissingTokenProvider).
    private static string? TryReadStoredSecret(string stateRoot, string key)
    {
        try
        {
            return SecretStoreFactory.Create(stateRoot).RetrieveAsync(key).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return null;
        }
    }
}
