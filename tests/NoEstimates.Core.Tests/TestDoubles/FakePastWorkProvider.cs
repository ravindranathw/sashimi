using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Tests.TestDoubles;

/// <summary>In-memory <see cref="IPastWorkProvider"/> returning canned samples and recording the criteria
/// of every call made, so callers that issue more than one query (e.g. sibling-first-else-broad) can be
/// asserted precisely.</summary>
public sealed class FakePastWorkProvider : IPastWorkProvider
{
    private readonly Func<SimilarityCriteria, IReadOnlyList<FlowSample>> _responder;

    public FakePastWorkProvider(params FlowSample[] samples) : this(_ => samples)
    {
    }

    /// <summary>Responds differently per call — e.g. sibling-scoped criteria vs. the whole-backlog fallback.</summary>
    public FakePastWorkProvider(Func<SimilarityCriteria, IReadOnlyList<FlowSample>> responder) =>
        _responder = responder ?? throw new ArgumentNullException(nameof(responder));

    public SimilarityCriteria? LastCriteria { get; private set; }

    public List<SimilarityCriteria> Calls { get; } = [];

    public Task<IReadOnlyList<FlowSample>> FindSimilarWorkAsync(
        SimilarityCriteria criteria, CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;
        Calls.Add(criteria);
        return Task.FromResult(_responder(criteria));
    }
}
