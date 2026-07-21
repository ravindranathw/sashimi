using NoEstimates.Core.Domain;
using NoEstimates.Core.Refinement;
using NoEstimates.Core.Slicing;

namespace NoEstimates.Core.Tests.Refinement;

public class RefinementMaterializerTests
{
    private static readonly DateTimeOffset Now = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Epic_ticket_composes_a_description_that_clears_the_thin_context_gate()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch job operations",
            Goal = "Let operators run, monitor, and control batch jobs.",
            Scope = ["List deployed jobs", "Launch a job with parameters"],
            Labels = ["batch"],
        };

        var ticket = RefinementMaterializer.ToEpicTicket(draft, Now);
        var (quality, _) = TicketContextHeuristics.Evaluate(ticket);

        Assert.Equal("Epic", ticket.IssueType);
        Assert.Equal(ContextQuality.Adequate, quality);
        Assert.Contains("Goal:", ticket.Description);
        Assert.Contains("In scope", ticket.Description);
    }

    [Fact]
    public void Epic_description_includes_repositories()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch job operations",
            Goal = "Let operators run, monitor, and control batch jobs.",
            Scope = ["List deployed jobs", "Launch a job with parameters"],
            Repos = [new Repo { Name = "batch-svc", Path = "D:/repos/batch-svc" }],
        };

        var description = RefinementMaterializer.ComposeEpicDescription(draft);

        Assert.Contains("Repositories", description);
        Assert.Contains("batch-svc", description);
        Assert.Contains("D:/repos/batch-svc", description);
    }

    [Fact]
    public void Story_materializes_with_intent_and_ided_criteria()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            AsA = "operator",
            IWant = "stop a running job",
            SoThat = "I can halt a stuck job",
            AcceptanceCriteria = ["A stop control appears for running jobs", "Stopping is confirmed in the UI"],
        };

        var story = RefinementMaterializer.ToStory(draft);

        Assert.Equal("stop a running job", story.Title);
        Assert.Equal("so that I can halt a stuck job", story.Intent);
        Assert.Equal(2, story.AcceptanceCriteria.Count);
        Assert.Equal("DRAFT-2-AC1", story.AcceptanceCriteria[0].Id);
    }

    [Fact]
    public void Story_materializes_with_repos_and_open_questions()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            AsA = "operator",
            IWant = "stop a running job",
            SoThat = "I can halt a stuck job",
            AcceptanceCriteria = ["A stop control appears for running jobs"],
            Repos = [new Repo { Name = "batch-svc" }],
            OpenQuestions = ["Does the stop control need an audit-log entry?"],
        };

        var story = RefinementMaterializer.ToStory(draft);

        Assert.Single(story.Repos);
        Assert.Equal("batch-svc", story.Repos[0].Name);
        Assert.Single(story.OpenQuestions);
        Assert.Equal("Does the stop control need an audit-log entry?", story.OpenQuestions[0]);
    }

    [Fact]
    public void Story_document_includes_description_repos_clarifications_and_open_questions()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Stop a running job",
            Description = "Operators need a fast way to halt a stuck job without paging on-call.",
            AsA = "operator",
            IWant = "stop a running job",
            SoThat = "I can halt a stuck job",
            AcceptanceCriteria = ["A stop control appears for running jobs"],
            Repos = [new Repo { Name = "batch-svc", Path = "D:/repos/batch-svc" }],
            QaLog = [new QaEntry { Question = "Which repo?", Answer = "batch-svc" }],
            OpenQuestions = ["Does the stop control need an audit-log entry?"],
        };

        var document = RefinementMaterializer.ComposeStoryDocument(draft);

        Assert.Contains("Operators need a fast way to halt a stuck job", document);
        Assert.Contains("### Acceptance Criteria", document);
        Assert.Contains("- A stop control appears for running jobs", document);
        Assert.DoesNotContain("[ ]", document);
        Assert.Contains("Repositories", document);
        Assert.Contains("batch-svc", document);
        Assert.Contains("Clarifications:", document);
        Assert.Contains("Which repo?", document);
        Assert.Contains("Open questions", document);
        Assert.Contains("audit-log entry", document);
    }

    [Fact]
    public void Story_narrative_reads_as_invest_one_liner()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            AsA = "operator",
            IWant = "stop a running job",
            SoThat = "I can halt a stuck job",
        };

        Assert.Equal(
            "As a operator, I want stop a running job so that I can halt a stuck job.",
            RefinementMaterializer.ComposeStoryNarrative(draft));
    }
}
