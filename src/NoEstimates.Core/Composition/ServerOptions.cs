using NoEstimates.Core.Rovo;

namespace NoEstimates.Core.Composition;

/// <summary>Where tickets are read from: a live Rovo connection, or a downloaded Jira backlog export.</summary>
public enum TicketSource
{
    Rovo,
    Excel,
}

/// <summary>
/// Server configuration read from environment variables (see README). Connectivity to Rovo is lazy, so
/// the server starts even without a token; only Jira-reading tools require it. Lives in Core (not the Mcp
/// project) so NoEstimates.Cli can depend on it without pulling in Mcp's own executable output — see
/// NoEstimates.Cli.csproj for why that matters when packing the CLI as a .NET tool.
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
        var stateRoot = Env("NOESTIMATES_STATE_ROOT")
            ?? Path.Combine(Directory.GetCurrentDirectory(), ".noestimates");

        var authMode = string.Equals(Env("ROVO_AUTH_MODE"), "oauth", StringComparison.OrdinalIgnoreCase)
            ? RovoAuthMode.OAuth
            : RovoAuthMode.ApiToken;

        var transport = string.Equals(Env("ROVO_TRANSPORT"), "mcp-remote", StringComparison.OrdinalIgnoreCase)
            ? RovoTransport.McpRemote
            : RovoTransport.Http;

        var backlogFile = Env("NOESTIMATES_BACKLOG_FILE");
        var source = string.Equals(Env("NOESTIMATES_TICKET_SOURCE"), "excel", StringComparison.OrdinalIgnoreCase)
            || (Env("NOESTIMATES_TICKET_SOURCE") is null && backlogFile is not null)
            ? TicketSource.Excel
            : TicketSource.Rovo;

        return new ServerOptions
        {
            StateRoot = stateRoot,
            ApiToken = Env("ATLASSIAN_API_TOKEN"),
            Source = source,
            BacklogFile = backlogFile,
            DraftKeyPrefix = Env("NOESTIMATES_DRAFT_PREFIX") ?? "DRAFT",
            AuthoredBacklogFile = Env("NOESTIMATES_AUTHORED_BACKLOG"),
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
