namespace Sashimi.Core.Slicing;

/// <summary>
/// The single definition of what makes a story well-formed, shared by both paths that produce one: the
/// authoring path (<c>refine</c>) and the slicing path (<c>propose_stories</c>). Lives in Slicing because
/// both Refinement and Planning already depend on it, and because a divergent second opinion on "is this
/// story ready" is worse than no opinion — a host model given two subtly different answers has no way to
/// choose. Deterministic and side-effect free, so it holds regardless of which model is driving.
/// </summary>
public static class StoryQuality
{
    /// <summary>
    /// True when a slice states no user benefit — the 'V' of INVEST. Missing and blank obviously count;
    /// so does merely echoing the title back, which is the common failure when a model is asked to fill
    /// a field it has no answer for. The leading "so that" is stripped before comparing, since the two
    /// paths store the benefit differently (the slicer keeps the whole phrase, refinement keeps the
    /// bare clause) and "so that add receipt email" against "Add receipt email" is still an echo.
    /// </summary>
    public static bool LacksValueStatement(string title, string? intent)
    {
        if (string.IsNullOrWhiteSpace(intent))
        {
            return true;
        }

        return string.Equals(StripSoThat(intent), StripSoThat(title), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The id for a story's Nth acceptance criterion (1-based). Centralised so criterion ids stay stable
    /// and identical no matter which path created the story — they are quoted back by
    /// <c>verify_criterion</c>, so a path-dependent format would break verification.
    /// </summary>
    public static string CriterionId(string ownerId, int oneBasedIndex) => $"{ownerId}-AC{oneBasedIndex}";

    private static string StripSoThat(string text)
    {
        var trimmed = text.Trim();
        return trimmed.StartsWith("so that ", StringComparison.OrdinalIgnoreCase)
            ? trimmed["so that ".Length..].Trim()
            : trimmed;
    }
}
