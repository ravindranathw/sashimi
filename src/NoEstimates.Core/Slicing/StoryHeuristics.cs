using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Slicing;

/// <summary>
/// Heuristics that flag whether a candidate story is right-sized for #NoEstimates (≤1–3 days) and, if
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
