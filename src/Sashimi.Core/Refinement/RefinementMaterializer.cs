using System.Text;
using Sashimi.Core.Domain;

namespace Sashimi.Core.Refinement;

/// <summary>
/// Turns a <see cref="RefinementDraft"/> into the canonical domain shapes the rest of the Core consumes:
/// a <see cref="Ticket"/> for the epic hand-off into the slicing pipeline, and a <see cref="Story"/> for
/// the story finalize path. Deterministic and side-effect free.
/// </summary>
public static class RefinementMaterializer
{
    /// <summary>
    /// Assembles a single rich description from the epic draft's structured fields and interview answers.
    /// This is what lifts the epic above the thin-context gate (<see cref="Slicing.TicketContextHeuristics"/>):
    /// the goal + scope + constraints together give the slicer real scope instead of a bare title.
    /// </summary>
    public static string ComposeEpicDescription(RefinementDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(draft.Goal))
        {
            sb.Append("Goal: ").AppendLine(draft.Goal.Trim()).AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(draft.Description))
        {
            sb.AppendLine(draft.Description.Trim()).AppendLine();
        }

        AppendBullets(sb, "In scope", draft.Scope);
        AppendBullets(sb, "Out of scope", draft.NonGoals);
        AppendBullets(sb, "Constraints", draft.Constraints);
        AppendBullets(sb, "Repositories", draft.Repos.Select(FormatRepo).ToList());
        AppendQaLog(sb, draft.QaLog);
        AppendBullets(sb, "Open questions (unresolved — ask the human)", draft.OpenQuestions);

        return sb.ToString().TrimEnd();
    }

    /// <summary>Builds the enriched epic ticket seeded into the pipeline at <c>IssueFetched</c>.</summary>
    public static Ticket ToEpicTicket(RefinementDraft draft, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(draft);

        return new Ticket
        {
            Key = draft.Key,
            Summary = draft.Title,
            Description = ComposeEpicDescription(draft),
            IssueType = "Epic",
            Status = "To Do",
            StatusCategory = "To Do",
            Labels = draft.Labels.ToList(),
            Components = draft.Components.ToList(),
            Created = createdAt,
        };
    }

    /// <summary>Builds the finalized user story from a story draft.</summary>
    public static Story ToStory(RefinementDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var acs = draft.AcceptanceCriteria
            .Select((text, i) => new AcceptanceCriterion
            {
                Id = Slicing.StoryQuality.CriterionId(draft.Key.Value, i + 1),
                Text = text,
            })
            .ToList();

        return new Story
        {
            Id = draft.Key.Value,
            Title = string.IsNullOrWhiteSpace(draft.IWant) ? draft.Title : draft.IWant!.Trim(),
            Intent = string.IsNullOrWhiteSpace(draft.SoThat) ? null : $"so that {draft.SoThat!.Trim()}",
            GroundedIn = StoryGrounding.TicketDescription,
            AcceptanceCriteria = acs,
            Repos = draft.Repos,
            OpenQuestions = draft.OpenQuestions,
        };
    }

    /// <summary>The canonical "As a … I want … so that …" one-liner for a story draft.</summary>
    public static string ComposeStoryNarrative(RefinementDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var role = string.IsNullOrWhiteSpace(draft.AsA) ? "user" : draft.AsA!.Trim();
        var want = string.IsNullOrWhiteSpace(draft.IWant) ? draft.Title : draft.IWant!.Trim();
        var benefit = string.IsNullOrWhiteSpace(draft.SoThat) ? "" : $" so that {draft.SoThat!.Trim()}";
        return $"As a {role}, I want {want}{benefit}.";
    }

    /// <summary>Renders the finalized user story as a self-contained Markdown document.</summary>
    public static string ComposeStoryDocument(RefinementDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);

        var sb = new StringBuilder();
        sb.Append("# ").AppendLine(string.IsNullOrWhiteSpace(draft.Title) ? draft.Key.Value : draft.Title);
        sb.AppendLine().Append("> ").AppendLine(ComposeStoryNarrative(draft)).AppendLine();

        if (!string.IsNullOrWhiteSpace(draft.Description))
        {
            sb.AppendLine(draft.Description.Trim()).AppendLine();
        }

        var acs = draft.AcceptanceCriteria.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (acs.Count > 0)
        {
            sb.AppendLine("### Acceptance Criteria");
            foreach (var ac in acs)
            {
                sb.Append("- ").AppendLine(ac.Trim());
            }

            sb.AppendLine();
        }

        AppendBullets(sb, "Repositories", draft.Repos.Select(FormatRepo).ToList());
        AppendQaLog(sb, draft.QaLog);
        AppendBullets(sb, "Open questions (unresolved — ask the human)", draft.OpenQuestions);

        return sb.ToString().TrimEnd() + "\n";
    }

    private static void AppendQaLog(StringBuilder sb, IReadOnlyList<QaEntry> qaLog)
    {
        var answered = qaLog.Where(q => !string.IsNullOrWhiteSpace(q.Answer)).ToList();
        if (answered.Count == 0)
        {
            return;
        }

        sb.AppendLine("Clarifications:");
        foreach (var qa in answered)
        {
            sb.Append("- ").Append(qa.Question.Trim()).Append(" — ").AppendLine(qa.Answer!.Trim());
        }

        sb.AppendLine();
    }

    /// <summary>Formats a repo for inclusion in a composed description/document.</summary>
    public static string FormatRepo(Repo repo)
    {
        var extra = new List<string>();
        if (!string.IsNullOrWhiteSpace(repo.Path))
        {
            extra.Add($"path: {repo.Path.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(repo.Url))
        {
            extra.Add($"url: {repo.Url.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(repo.Notes))
        {
            extra.Add(repo.Notes.Trim());
        }

        return extra.Count > 0 ? $"{repo.Name} ({string.Join("; ", extra)})" : repo.Name;
    }

    private static void AppendBullets(StringBuilder sb, string heading, IReadOnlyList<string> items)
    {
        var present = items.Where(i => !string.IsNullOrWhiteSpace(i)).ToList();
        if (present.Count == 0)
        {
            return;
        }

        sb.Append(heading).AppendLine(":");
        foreach (var item in present)
        {
            sb.Append("- ").AppendLine(item.Trim());
        }

        sb.AppendLine();
    }
}
