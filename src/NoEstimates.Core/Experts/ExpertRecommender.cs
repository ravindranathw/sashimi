using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Experts;

/// <summary>
/// Combines several <see cref="IExpertFinder"/>s (git history + ticket history), merging people found
/// by more than one signal — their scores add, so a person who both wrote the code and shipped similar
/// tickets ranks above someone seen through a single lens.
/// </summary>
public sealed class ExpertRecommender : IExpertFinder
{
    private readonly IReadOnlyList<IExpertFinder> _finders;

    public ExpertRecommender(params IExpertFinder[] finders)
    {
        ArgumentNullException.ThrowIfNull(finders);
        _finders = finders;
    }

    public async Task<IReadOnlyList<Expert>> FindExpertsAsync(
        ExpertQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var merged = new Dictionary<string, Expert>(StringComparer.OrdinalIgnoreCase);

        foreach (var finder in _finders)
        {
            var experts = await finder.FindExpertsAsync(query, cancellationToken).ConfigureAwait(false);
            foreach (var expert in experts)
            {
                if (merged.TryGetValue(expert.Name, out var existing))
                {
                    merged[expert.Name] = existing with
                    {
                        Score = existing.Score + expert.Score,
                        Reason = $"{existing.Reason} {expert.Reason}",
                        Email = existing.Email ?? expert.Email,
                        Source = existing.Source == expert.Source ? existing.Source : "git+tickets",
                    };
                }
                else
                {
                    merged[expert.Name] = expert;
                }
            }
        }

        return merged.Values
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .Take(query.MaxExperts)
            .ToList();
    }
}
