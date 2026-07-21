using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Durable storage for finalized standalone stories — the promoted counterpart to a refine session,
/// parallel to how a finalized epic is promoted into <c>IWorkStateStore</c>. A story never enters the
/// epic pipeline, so it gets its own canonical location instead of being folded into <c>epics/</c>.
/// </summary>
public interface IStoryStore
{
    Task SaveAsync(Story story, string markdown, DateTimeOffset updatedAt, CancellationToken cancellationToken = default);
}
