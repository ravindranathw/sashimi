using System.Text;

namespace NoEstimates.Core.Refinement;

/// <summary>Regenerates a human-readable <c>session.md</c> mirror from a <see cref="RefinementSession"/>.</summary>
public static class RefinementMarkdownRenderer
{
    public static string Render(RefinementSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var d = session.Draft;
        var sb = new StringBuilder();

        sb.Append("# ").Append(d.Kind).Append(" refinement — ").AppendLine(d.Key.Value);
        sb.Append("_Status: ").Append(d.Status).Append(" · updated ").Append(session.UpdatedAt.ToString("u"))
            .AppendLine("_").AppendLine();

        sb.Append("**Title:** ").AppendLine(string.IsNullOrWhiteSpace(d.Title) ? "_(none yet)_" : d.Title).AppendLine();

        if (d.Kind == RefinementKind.Epic)
        {
            RenderEpic(sb, d);
        }
        else
        {
            RenderStory(sb, d);
        }

        RenderList(sb, "Labels", d.Labels);
        RenderList(sb, "Components", d.Components);

        var answered = d.QaLog.Where(q => !string.IsNullOrWhiteSpace(q.Answer)).ToList();
        if (answered.Count > 0)
        {
            sb.AppendLine("## Interview");
            foreach (var qa in answered)
            {
                sb.Append("- **Q:** ").Append(qa.Question).Append(" **A:** ").AppendLine(qa.Answer);
            }

            sb.AppendLine();
        }

        RenderList(sb, "Open questions", d.OpenQuestions);

        if (session.LatestSuggestions.Count > 0)
        {
            sb.AppendLine("## Backlog suggestions");
            foreach (var s in session.LatestSuggestions)
            {
                sb.Append("- ").Append(s.Text);
                if (!string.IsNullOrWhiteSpace(s.SourceKey))
                {
                    sb.Append(" _(from ").Append(s.SourceKey).Append(')');
                }

                sb.AppendLine();
            }

            sb.AppendLine();
        }

        return sb.ToString().TrimEnd() + "\n";
    }

    private static void RenderEpic(StringBuilder sb, RefinementDraft d)
    {
        if (!string.IsNullOrWhiteSpace(d.Goal))
        {
            sb.Append("**Goal:** ").AppendLine(d.Goal).AppendLine();
        }

        if (!string.IsNullOrWhiteSpace(d.Description))
        {
            sb.AppendLine(d.Description).AppendLine();
        }

        RenderList(sb, "In scope", d.Scope);
        RenderList(sb, "Out of scope", d.NonGoals);
        RenderList(sb, "Constraints", d.Constraints);
        RenderList(sb, "Repositories", d.Repos.Select(RefinementMaterializer.FormatRepo).ToList());
    }

    private static void RenderStory(StringBuilder sb, RefinementDraft d)
    {
        sb.Append("> ").AppendLine(RefinementMaterializer.ComposeStoryNarrative(d)).AppendLine();
        RenderList(sb, "Acceptance criteria", d.AcceptanceCriteria);
        RenderList(sb, "Repositories", d.Repos.Select(RefinementMaterializer.FormatRepo).ToList());
    }

    private static void RenderList(StringBuilder sb, string heading, IReadOnlyList<string> items)
    {
        var present = items.Where(i => !string.IsNullOrWhiteSpace(i)).ToList();
        if (present.Count == 0)
        {
            return;
        }

        sb.Append("## ").AppendLine(heading);
        foreach (var item in present)
        {
            sb.Append("- ").AppendLine(item);
        }

        sb.AppendLine();
    }
}
