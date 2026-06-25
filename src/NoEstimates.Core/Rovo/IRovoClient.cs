namespace NoEstimates.Core.Rovo;

/// <summary>
/// Low-level transport to the Atlassian Rovo MCP server. Intentionally thin so that the parsing /
/// orchestration logic above it stays fully unit-testable with a fake implementation. v1 only ever
/// calls read tools.
/// </summary>
public interface IRovoClient : IAsyncDisposable
{
    Task<IReadOnlyList<RovoToolInfo>> ListToolsAsync(CancellationToken cancellationToken = default);

    Task<RovoToolResult> CallToolAsync(
        string toolName,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken = default);
}
