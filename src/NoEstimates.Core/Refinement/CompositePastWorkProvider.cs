using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Unions several <see cref="IPastWorkProvider"/>s into one — used to fold the locally authored backlog in
/// alongside the primary source (the downloaded export or Rovo), so suggestions compound as more items are
/// authored. Results are de-duplicated by key, re-sorted by similarity, and capped. A provider that fails
/// (e.g. the authored file doesn't exist yet) contributes nothing rather than breaking the whole query.
/// </summary>
public sealed class CompositePastWorkProvider : IPastWorkProvider
{
    private readonly IReadOnlyList<IPastWorkProvider> _providers;

    public CompositePastWorkProvider(params IPastWorkProvider[] providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _providers = providers.Where(p => p is not null).ToList();
    }

    public async Task<IReadOnlyList<FlowSample>> FindSimilarWorkAsync(
        SimilarityCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var merged = new Dictionary<string, FlowSample>(StringComparer.Ordinal);
        foreach (var provider in _providers)
        {
            foreach (var sample in await SafeQueryAsync(provider, criteria, cancellationToken).ConfigureAwait(false))
            {
                // Keep the highest-scoring instance if the same key appears in more than one source.
                if (!merged.TryGetValue(sample.Key.Value, out var existing) || sample.SimilarityScore > existing.SimilarityScore)
                {
                    merged[sample.Key.Value] = sample;
                }
            }
        }

        return merged.Values
            .OrderByDescending(s => s.SimilarityScore)
            .ThenByDescending(s => s.Resolved ?? DateTimeOffset.MinValue)
            .Take(criteria.MaxResults)
            .ToList();
    }

    private static async Task<IReadOnlyList<FlowSample>> SafeQueryAsync(
        IPastWorkProvider provider, SimilarityCriteria criteria, CancellationToken cancellationToken)
    {
        try
        {
            return await provider.FindSimilarWorkAsync(criteria, cancellationToken).ConfigureAwait(false);
        }
        catch (BacklogException)
        {
            return []; // e.g. the authored backlog file doesn't exist yet
        }
    }
}
