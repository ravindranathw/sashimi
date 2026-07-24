using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// An incremental change to a draft, recording what the user answered in the interview. Every field is
/// optional: a non-null scalar overwrites, a non-null list replaces, and <see cref="AddQa"/> is appended
/// to the transcript. Applied idempotently by the service under the session lock.
/// </summary>
public sealed record DraftPatch
{
    public string? Title { get; init; }

    public string? Description { get; init; }

    public IReadOnlyList<string>? Labels { get; init; }

    public IReadOnlyList<string>? Components { get; init; }

    /// <summary>Repositories relevant to this item. ASK the human for path(s); never guess. Replaces.</summary>
    public IReadOnlyList<Repo>? Repos { get; init; }

    /// <summary>Questions still unresolved after asking the human/searching the repo(s). Pass the full
    /// remaining list — replaces, like AcceptanceCriteria.</summary>
    public IReadOnlyList<string>? OpenQuestions { get; init; }

    // Epic
    public string? Goal { get; init; }

    public IReadOnlyList<string>? Scope { get; init; }

    public IReadOnlyList<string>? NonGoals { get; init; }

    public IReadOnlyList<string>? Constraints { get; init; }

    // Story

    /// <summary>The parent epic issue key, when the human supplies one (e.g. it wasn't on the
    /// tracker ticket, or this is a brand-new draft). Parsed with <see cref="IssueKey.Parse"/>.</summary>
    public string? ParentKey { get; init; }

    public string? AsA { get; init; }

    public string? IWant { get; init; }

    public string? SoThat { get; init; }

    public IReadOnlyList<string>? AcceptanceCriteria { get; init; }

    /// <summary>Interview questions/answers to append to the transcript.</summary>
    public IReadOnlyList<QaEntry>? AddQa { get; init; }

    /// <summary>Returns a new draft with this patch applied.</summary>
    public RefinementDraft ApplyTo(RefinementDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return draft with
        {
            Title = Title ?? draft.Title,
            Description = Description ?? draft.Description,
            Labels = Labels ?? draft.Labels,
            Components = Components ?? draft.Components,
            Repos = Repos ?? draft.Repos,
            OpenQuestions = OpenQuestions ?? draft.OpenQuestions,
            Goal = Goal ?? draft.Goal,
            Scope = Scope ?? draft.Scope,
            NonGoals = NonGoals ?? draft.NonGoals,
            Constraints = Constraints ?? draft.Constraints,
            ParentKey = ParentKey is { Length: > 0 } pk ? IssueKey.Parse(pk) : draft.ParentKey,
            AsA = AsA ?? draft.AsA,
            IWant = IWant ?? draft.IWant,
            SoThat = SoThat ?? draft.SoThat,
            AcceptanceCriteria = AcceptanceCriteria ?? draft.AcceptanceCriteria,
            QaLog = AddQa is { Count: > 0 } ? [.. draft.QaLog, .. AddQa] : draft.QaLog,
        };
    }
}
