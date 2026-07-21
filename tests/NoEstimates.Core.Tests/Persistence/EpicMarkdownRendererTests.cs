using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Slicing;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Persistence;

public class EpicMarkdownRendererTests
{
    private static EpicState Sample() => new()
    {
        EpicKey = IssueKey.Parse("PROJ-42"),
        Phase = Phase.AcceptanceCriteriaDrafted,
        Complexity = "needs_research",
        ContextQuality = ContextQuality.Poor,
        ContextGaps = ["The ticket has no description — the title alone cannot define scope."],
        Ticket = new Ticket
        {
            Key = IssueKey.Parse("PROJ-42"),
            Summary = "Big epic",
            IssueType = "Epic",
            Status = "Open",
            StatusCategory = "To Do",
            Created = new DateTimeOffset(2024, 1, 1, 9, 0, 0, TimeSpan.Zero),
        },
        Stories =
        [
            new Story
            {
                Id = "S1",
                Title = "First slice",
                Intent = "so that value lands early",
                SizeFlag = SizeFlag.Ok,
                Accepted = true,
                AcceptanceCriteria =
                [
                    new AcceptanceCriterion { Id = "S1-AC1", Text = "It works", Status = AcceptanceStatus.Verified, VerifiedBy = "PO" },
                    new AcceptanceCriterion { Id = "S1-AC2", Text = "It is tested" },
                ],
            },
            new Story
            {
                Id = "S2",
                Title = "Second slice",
                SizeFlag = SizeFlag.TooBig,
                GroundedIn = StoryGrounding.GeneralKnowledge,
                SplitSuggestions = ["part one", "part two"],
            },
        ],
        SimilarWork =
        [
            new FlowSample
            {
                Key = IssueKey.Parse("PROJ-7"),
                Summary = "Comparable past ticket",
                CycleTime = TimeSpan.FromDays(2.5),
            },
        ],
        Questions =
        [
            new OpenQuestion
            {
                Id = "Q1",
                Question = "Which engine first?",
                CandidateExperts = [new Expert { Name = "Alice", Reason = "Owns the module", Score = 0.9 }],
            },
        ],
        Forecast = new Forecast
        {
            Mode = ForecastMode.When,
            RemainingStoryCount = 2,
            SampleSize = 12,
            ThroughputPerWeek = 1.5,
            Percentiles = [new ForecastPercentile { Level = 85, WorkingDays = 9.5 }],
            LowConfidence = true,
        },
        UpdatedAt = new DateTimeOffset(2024, 1, 2, 9, 0, 0, TimeSpan.Zero),
        NextAction = "Review stories.",
    };

    [Fact]
    public void Renders_stories_with_acceptance_criteria()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("## Stories (1/2 accepted)", md, StringComparison.Ordinal);
        Assert.Contains("### S1: First slice ✓", md, StringComparison.Ordinal);
        Assert.Contains("_so that value lands early_", md, StringComparison.Ordinal);
        Assert.Contains("#### Acceptance Criteria", md, StringComparison.Ordinal);
        Assert.Contains("- It works ✓ — PO", md, StringComparison.Ordinal);
        Assert.Contains("- It is tested", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_size_flag_and_split_suggestions()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("- **Size:** TooBig", md, StringComparison.Ordinal);
        Assert.Contains("- **Suggested splits:** part one; part two", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_context_quality_with_gaps()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("- **Context quality:** Poor ⚠ raise open questions before slicing", md, StringComparison.Ordinal);
        Assert.Contains("  - The ticket has no description", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_story_grounding_with_caution_for_guesses()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("- **Grounded in:** general knowledge ⚠ verify with a human", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Omits_context_and_grounding_when_unrecorded()
    {
        var bare = new EpicState
        {
            EpicKey = IssueKey.Parse("PROJ-1"),
            Stories = [new Story { Id = "S1", Title = "A slice" }],
            NextAction = "Begin.",
        };

        var md = EpicMarkdownRenderer.Render(bare);

        Assert.DoesNotContain("Context quality", md, StringComparison.Ordinal);
        Assert.DoesNotContain("Grounded in", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_similar_work_with_cycle_time()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("## Similar past work (1)", md, StringComparison.Ordinal);
        Assert.Contains("- **PROJ-7** Comparable past ticket — 2.5 days", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_open_questions_with_experts()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("- Q1 (open): Which engine first?", md, StringComparison.Ordinal);
        Assert.Contains("  - Ask: Alice", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Renders_forecast_percentiles_and_caveats()
    {
        var md = EpicMarkdownRenderer.Render(Sample());

        Assert.Contains("## Forecast", md, StringComparison.Ordinal);
        Assert.Contains("- **Throughput:** 1.5 stories/week (from 12 samples)", md, StringComparison.Ordinal);
        Assert.Contains("- **P85:** 9.5 working days", md, StringComparison.Ordinal);
        Assert.Contains("⚠ Low confidence", md, StringComparison.Ordinal);
    }

    [Fact]
    public void Omits_sections_with_no_content()
    {
        var bare = new EpicState
        {
            EpicKey = IssueKey.Parse("PROJ-1"),
            NextAction = "Begin.",
        };

        var md = EpicMarkdownRenderer.Render(bare);

        Assert.DoesNotContain("## Stories", md, StringComparison.Ordinal);
        Assert.DoesNotContain("## Similar past work", md, StringComparison.Ordinal);
        Assert.DoesNotContain("## Open questions", md, StringComparison.Ordinal);
        Assert.DoesNotContain("## Forecast", md, StringComparison.Ordinal);
    }
}
