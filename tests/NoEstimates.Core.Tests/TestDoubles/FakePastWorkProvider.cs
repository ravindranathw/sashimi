using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Tests.TestDoubles;

/// <summary>In-memory <see cref="IPastWorkProvider"/> returning canned samples and recording the criteria.</summary>
public sealed class FakePastWorkProvider : IPastWorkProvider
{
    private readonly IReadOnlyList<FlowSample> _samples;

    public FakePastWorkProvider(params FlowSample[] samples) => _samples = samples;

    public SimilarityCriteria? LastCriteria { get; private set; }

    public Task<IReadOnlyList<FlowSample>> FindSimilarWorkAsync(
        SimilarityCriteria criteria, CancellationToken cancellationToken = default)
    {
        LastCriteria = criteria;
        return Task.FromResult(_samples);
    }
}
