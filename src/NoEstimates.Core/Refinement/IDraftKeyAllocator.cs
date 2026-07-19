using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>Hands out locally-unique keys for brand-new authored items, e.g. <c>DRAFT-1</c>, <c>DRAFT-2</c>.</summary>
public interface IDraftKeyAllocator
{
    Task<IssueKey> AllocateAsync(CancellationToken cancellationToken = default);
}
