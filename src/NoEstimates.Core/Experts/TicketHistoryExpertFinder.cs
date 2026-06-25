using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Experts;

/// <summary>
/// Ranks experts by their participation in similar past tickets, weighted by each ticket's similarity
/// to the target. People who repeatedly delivered comparable work rank highest.
/// </summary>
public sealed class TicketHistoryExpertFinder : IExpertFinder
{
    public Task<IReadOnlyList<Expert>> FindExpertsAsync(
        ExpertQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var tally = new Dictionary<string, Tally>(StringComparer.OrdinalIgnoreCase);

        foreach (var sample in query.SimilarWork)
        {
            // Weight by relevance; treat a missing/zero score as a small positive weight.
            var weight = sample.SimilarityScore > 0 ? sample.SimilarityScore : 0.1;
            foreach (var person in sample.People)
            {
                if (string.IsNullOrWhiteSpace(person.DisplayName))
                {
                    continue;
                }

                var current = tally.TryGetValue(person.DisplayName, out var value) ? value : new Tally();
                tally[person.DisplayName] = current with
                {
                    Weight = current.Weight + weight,
                    Count = current.Count + 1,
                    Email = current.Email ?? person.Email,
                };
            }
        }

        if (tally.Count == 0)
        {
            return Task.FromResult<IReadOnlyList<Expert>>([]);
        }

        var max = tally.Values.Max(t => t.Weight);
        var experts = tally
            .Select(kv => new Expert
            {
                Name = kv.Key,
                Email = kv.Value.Email,
                Score = kv.Value.Weight / max,
                Reason = $"Worked on {kv.Value.Count} similar past ticket(s).",
                Source = "tickets",
            })
            .OrderByDescending(e => e.Score)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .Take(query.MaxExperts)
            .ToList();

        return Task.FromResult<IReadOnlyList<Expert>>(experts);
    }

    private readonly record struct Tally
    {
        public double Weight { get; init; }

        public int Count { get; init; }

        public string? Email { get; init; }
    }
}
