using System.Collections.Concurrent;

namespace NoEstimates.Core.Auth;

/// <summary>Non-persistent secret store for tests and ephemeral runs.</summary>
public sealed class InMemorySecretStore : ISecretStore
{
    private readonly ConcurrentDictionary<string, string> _values = new(StringComparer.Ordinal);

    public Task StoreAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        _values[key] = secret;
        return Task.CompletedTask;
    }

    public Task<string?> RetrieveAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        _values.TryRemove(key, out _);
        return Task.CompletedTask;
    }
}
