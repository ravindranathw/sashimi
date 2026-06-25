namespace NoEstimates.Core.Rovo;

/// <summary>A tool advertised by the Rovo MCP server, as discovered via <c>ListTools</c>.</summary>
public sealed record RovoToolInfo(string Name, string? Description = null);

/// <summary>The result of invoking a Rovo MCP tool. <see cref="Text"/> is the concatenated text content.</summary>
public sealed record RovoToolResult(string Text, bool IsError = false);

public enum RovoAuthMode
{
    ApiToken,
    OAuth,
}

public enum RovoTransport
{
    /// <summary>Connect to the remote Streamable-HTTP endpoint directly from C#.</summary>
    Http,

    /// <summary>Spawn the Node <c>npx mcp-remote</c> proxy over stdio (fallback, handles OAuth).</summary>
    McpRemote,
}

/// <summary>Connection + auth configuration for the Rovo MCP server. Secrets are resolved at use-time, never logged.</summary>
public sealed class RovoConnectionOptions
{
    public string Endpoint { get; set; } = "https://mcp.atlassian.com/v1/mcp";

    public RovoAuthMode AuthMode { get; set; } = RovoAuthMode.ApiToken;

    public RovoTransport Transport { get; set; } = RovoTransport.Http;

    public string? CloudId { get; set; }

    /// <summary>Atlassian account email (used with API-token auth on some endpoints).</summary>
    public string? UserEmail { get; set; }
}
