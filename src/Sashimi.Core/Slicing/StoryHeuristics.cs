using Sashimi.Core.Domain;

namespace Sashimi.Core.Slicing;

/// <summary>
/// Heuristics that flag whether a candidate story is right-sized for sashimi slicing (≤1–3 days) and, if
/// not, suggests splits. Deterministic and side-effect free. Compound stories ("do X and Y and Z")
/// are the strongest signal of an oversized slice; when comparable past work tends to run long, the
/// bar for "compound" is lowered.
/// </summary>
public static class StoryHeuristics
{
    private static readonly string[] Conjunctions =
        [" and ", " & ", ",", " then ", "/", " plus ", " as well as "];

    /// <summary>The day count above which past work is considered "long" and slicing should be stricter.</summary>
    public const double LongCycleDays = 3.0;

    /// <summary>
    /// Architecture-layer language, grouped. A title/intent naming terms from exactly ONE group reads as
    /// a horizontal slice ("Build the REST API", "The UI for the job list") — the anti-pattern
    /// sashimi_slicing_rubric warns against. Terms from two-or-more groups mean the slice deliberately
    /// spans layers, which is the whole point of a vertical slice, so that case is never flagged.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string[]> LayerGroups = new Dictionary<string, string[]>
    {
        ["API"] = ["rest api", "graphql api", "the api", "an api", "api endpoint", "api endpoints", "grpc endpoint", "grpc endpoints", "endpoint", "endpoints"],
        ["UI"] = ["the ui", "user interface", "front end", "frontend", "the screen", "the page", "the form"],
        ["data"] = ["database schema", "db schema", "the schema", "database migration", "db migration", "the table", "stored procedure"],
        ["service"] = ["service layer", "repository layer", "business logic layer", "the controller", "the dto"],
    };

    public static (SizeFlag Flag, IReadOnlyList<string> Splits) Evaluate(
        string title,
        string? intent,
        IReadOnlyList<FlowSample> similarWork)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var text = $" {title} {intent} ".ToLowerInvariant();
        var conjunctionCount = Conjunctions.Sum(c => CountOccurrences(text, c));

        // If comparable past work tends to run long, even a single conjunction is enough to flag.
        var median = MedianCycleDays(similarWork);
        var threshold = median is > LongCycleDays ? 1 : 2;

        if (conjunctionCount >= threshold)
        {
            return (SizeFlag.TooBig, SuggestSplits(title));
        }

        // No historical grounding → we can't confidently call it right-sized.
        return similarWork.Count == 0 ? (SizeFlag.Unknown, []) : (SizeFlag.Ok, []);
    }

    /// <summary>
    /// Flags a title/intent that names only one architecture layer instead of a customer-facing capability
    /// that happens to cross layers. Heuristic, not a gate — a genuinely single-layer product surface (an
    /// API-only integration point, say) can read the same way, so this is a nudge to ask the human, never
    /// a block.
    /// </summary>
    public static (bool LooksLayerOnly, string? Layer) EvaluateShape(string title, string? intent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        var text = $" {title} {intent} ".ToLowerInvariant();
        var hitGroups = LayerGroups
            .Where(g => g.Value.Any(term => text.Contains(term, StringComparison.Ordinal)))
            .Select(g => g.Key)
            .ToList();

        return hitGroups.Count == 1 ? (true, hitGroups[0]) : (false, null);
    }

    /// <summary>Median cycle time of the samples in days, or null when none have a cycle time.</summary>
    public static double? MedianCycleDays(IReadOnlyList<FlowSample> samples)
    {
        var days = samples
            .Where(s => s.CycleTime is not null)
            .Select(s => s.CycleTime!.Value.TotalDays)
            .OrderBy(d => d)
            .ToList();

        if (days.Count == 0)
        {
            return null;
        }

        var mid = days.Count / 2;
        return days.Count % 2 == 1 ? days[mid] : (days[mid - 1] + days[mid]) / 2.0;
    }

    private static IReadOnlyList<string> SuggestSplits(string title)
    {
        var parts = title.Split(
            Conjunctions,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return parts.Length > 1 ? parts : [];
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }

        return count;
    }
}
