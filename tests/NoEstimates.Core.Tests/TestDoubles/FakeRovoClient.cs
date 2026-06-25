using NoEstimates.Core.Rovo;

namespace NoEstimates.Core.Tests.TestDoubles;

/// <summary>Hand-rolled fake of <see cref="IRovoClient"/> that records calls and returns canned results.</summary>
public sealed class FakeRovoClient : IRovoClient
{
    private readonly IReadOnlyList<RovoToolInfo> _tools;
    private readonly Dictionary<string, RovoToolResult> _responses = new(StringComparer.Ordinal);

    public List<(string Tool, IReadOnlyDictionary<string, object?> Args)> Calls { get; } = [];

    public FakeRovoClient(params string[] toolNames)
    {
        _tools = toolNames.Select(n => new RovoToolInfo(n)).ToList();
    }

    public FakeRovoClient RespondsTo(string tool, string text, bool isError = false)
    {
        _responses[tool] = new RovoToolResult(text, isError);
        return this;
    }

    public Task<IReadOnlyList<RovoToolInfo>> ListToolsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_tools);

    public Task<RovoToolResult> CallToolAsync(
        string toolName,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken = default)
    {
        Calls.Add((toolName, arguments));
        return Task.FromResult(_responses.TryGetValue(toolName, out var r)
            ? r
            : new RovoToolResult("{}"));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
