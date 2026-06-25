using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Ticketing;

/// <summary>
/// Scores how well a candidate past ticket matches the similarity criteria, in [0, 1].
/// Combines free-text term overlap, label overlap, and component overlap, weighting and
/// renormalizing over only the dimensions the criteria actually specify.
/// </summary>
public static class SimilarityScorer
{
    private const double TermWeight = 0.5;
    private const double LabelWeight = 0.3;
    private const double ComponentWeight = 0.2;

    public static double Score(Ticket candidate, SimilarityCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(criteria);

        double weightSum = 0;
        double weighted = 0;

        if (criteria.Terms.Count > 0)
        {
            var haystack = $"{candidate.Summary} {candidate.Description}".ToLowerInvariant();
            var matched = criteria.Terms.Count(t => haystack.Contains(t.ToLowerInvariant(), StringComparison.Ordinal));
            weighted += TermWeight * ((double)matched / criteria.Terms.Count);
            weightSum += TermWeight;
        }

        if (criteria.Labels.Count > 0)
        {
            weighted += LabelWeight * OverlapFraction(criteria.Labels, candidate.Labels);
            weightSum += LabelWeight;
        }

        if (criteria.Components.Count > 0)
        {
            weighted += ComponentWeight * OverlapFraction(criteria.Components, candidate.Components);
            weightSum += ComponentWeight;
        }

        return weightSum == 0 ? 0.0 : weighted / weightSum;
    }

    /// <summary>Fraction of the desired values that appear in the candidate's set (case-insensitive).</summary>
    private static double OverlapFraction(IReadOnlyList<string> desired, IReadOnlyList<string> actual)
    {
        if (desired.Count == 0)
        {
            return 0.0;
        }

        var actualSet = new HashSet<string>(actual, StringComparer.OrdinalIgnoreCase);
        var hits = desired.Count(actualSet.Contains);
        return (double)hits / desired.Count;
    }
}
