using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Planning;

/// <summary>Builds tracker-agnostic <see cref="SimilarityCriteria"/> from a target ticket.</summary>
public static class SimilarityCriteriaFactory
{
    // Common words that add noise rather than signal to a similarity search.
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "that", "this", "from", "into", "your", "you",
        "are", "was", "will", "add", "fix", "support", "make", "use", "new", "via",
        "when", "then", "should", "able", "have", "has", "but", "not", "all", "any",
    };

    public static SimilarityCriteria FromTicket(
        Ticket ticket,
        IReadOnlyList<string>? extraTerms = null,
        IReadOnlyList<string>? labels = null,
        IReadOnlyList<string>? components = null,
        int maxResults = 20)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        var terms = ExtractTerms(ticket.Summary)
            .Concat(extraTerms ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        return new SimilarityCriteria
        {
            ProjectKey = ticket.Key.ProjectKey,
            Terms = terms,
            Labels = (labels ?? ticket.Labels).ToList(),
            Components = (components ?? ticket.Components).ToList(),
            IssueTypes = [],
            OnlyResolved = true,
            MaxResults = maxResults,
        };
    }

    private static IEnumerable<string> ExtractTerms(string summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
        {
            return [];
        }

        return summary
            .Split([' ', '\t', '\n', '\r', ',', '.', ':', ';', '(', ')', '[', ']', '/', '-', '"', '\''],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => w.Length > 3 && !StopWords.Contains(w))
            .Select(w => w.ToLowerInvariant())
            .Distinct(StringComparer.Ordinal)
            .Take(6)
            .ToList();
    }
}
