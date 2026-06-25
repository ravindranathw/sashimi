using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Persistence;

/// <summary>
/// Durable, resumable store for epic planning state. The v1 implementation is filesystem-backed
/// (<see cref="FileSystemWorkStateStore"/>); the abstraction keeps the workflow engine testable and
/// leaves room for other backends later.
/// </summary>
public interface IWorkStateStore
{
    /// <summary>Persists state atomically (canonical JSON + phase mirror + Markdown mirror).</summary>
    Task SaveAsync(EpicState state, CancellationToken cancellationToken = default);

    /// <summary>Loads canonical state, or null if no run exists for the key.</summary>
    Task<EpicState?> LoadAsync(IssueKey key, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(IssueKey key, CancellationToken cancellationToken = default);

    /// <summary>Lists all known epics (rebuilt from folders, so it survives a lost index).</summary>
    Task<IReadOnlyList<EpicSummary>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Acquires an advisory per-epic lock so two processes don't interleave a load-mutate-save.
    /// Throws <see cref="WorkStateLockedException"/> if a fresh lock is already held; stale locks are
    /// reclaimed. Dispose the returned handle to release.
    /// </summary>
    Task<IAsyncDisposable> AcquireLockAsync(IssueKey key, CancellationToken cancellationToken = default);
}
