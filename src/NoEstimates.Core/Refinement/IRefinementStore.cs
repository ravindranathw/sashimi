using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Durable, resumable storage for refinement sessions — the authoring counterpart to
/// <c>IWorkStateStore</c>. All writes are atomic and each session can be locked for a read-mutate-save.
/// </summary>
public interface IRefinementStore
{
    Task SaveAsync(RefinementSession session, CancellationToken cancellationToken = default);

    Task<RefinementSession?> LoadAsync(IssueKey key, CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(IssueKey key, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefinementSummary>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>Writes a generated artifact (e.g. a finalized <c>story.md</c>) into the session folder.</summary>
    Task WriteArtifactAsync(IssueKey key, string fileName, string content, CancellationToken cancellationToken = default);

    Task<IAsyncDisposable> AcquireLockAsync(IssueKey key, CancellationToken cancellationToken = default);
}
