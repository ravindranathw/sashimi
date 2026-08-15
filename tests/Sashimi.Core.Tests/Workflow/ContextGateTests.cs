using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;
using Sashimi.Core.Slicing;
using Sashimi.Core.Tests.TestDoubles;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Workflow;

public class ContextGateTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly WorkflowEngine _engine;

    public ContextGateTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
        _engine = new WorkflowEngine(new FileSystemWorkStateStore(_root, _clock), _tracker, _clock);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Poor_context_before_slicing_steers_to_open_questions()
    {
        var action = WorkflowTransitions.NextAction(Phase.ReposRecorded, estimatesMode: false, ContextQuality.Poor, openQuestionCount: 0);

        Assert.Contains("sashimi_record_open_question", action, StringComparison.Ordinal);
    }

    [Fact]
    public void Nudge_stops_once_a_question_is_recorded()
    {
        var action = WorkflowTransitions.NextAction(Phase.ReposRecorded, estimatesMode: false, ContextQuality.Poor, openQuestionCount: 1);

        Assert.Equal(WorkflowTransitions.NextAction(Phase.ReposRecorded), action);
    }

    [Fact]
    public void Adequate_context_gets_plain_guidance()
    {
        var action = WorkflowTransitions.NextAction(Phase.IssueFetched, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0);

        Assert.Equal(WorkflowTransitions.NextAction(Phase.IssueFetched), action);
    }

    [Fact]
    public void Nudge_does_not_apply_after_stories_exist()
    {
        var action = WorkflowTransitions.NextAction(Phase.StoriesProposed, estimatesMode: false, ContextQuality.Poor, openQuestionCount: 0);

        Assert.Equal(WorkflowTransitions.NextAction(Phase.StoriesProposed), action);
    }

    [Fact]
    public void TooBig_story_steers_to_splitting_before_criteria()
    {
        var stories = new[]
        {
            new Story { Id = "S1", Title = "Fine story", SizeFlag = SizeFlag.Ok },
            new Story { Id = "S2", Title = "Big story", SizeFlag = SizeFlag.TooBig },
        };

        var action = WorkflowTransitions.NextAction(
            Phase.StoriesProposed, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0, stories);

        Assert.Contains("S2", action, StringComparison.Ordinal);
        Assert.Contains("too_big", action, StringComparison.Ordinal);
        Assert.Contains("splitSuggestions", action, StringComparison.Ordinal);
    }

    [Fact]
    public void Unknown_story_steers_to_confirming_sizing()
    {
        var stories = new[] { new Story { Id = "S1", Title = "Unclear story", SizeFlag = SizeFlag.Unknown } };

        var action = WorkflowTransitions.NextAction(
            Phase.StoriesProposed, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0, stories);

        Assert.Contains("S1", action, StringComparison.Ordinal);
        Assert.Contains("unknown", action, StringComparison.Ordinal);
    }

    [Fact]
    public void All_ok_stories_still_get_the_epic_scope_check_but_no_story_nudges()
    {
        var stories = new[] { new Story { Id = "S1", Title = "Fine story", SizeFlag = SizeFlag.Ok } };

        var action = WorkflowTransitions.NextAction(
            Phase.StoriesProposed, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0, stories);

        // Well-sized slices say nothing about whether the EPIC's boundary is right — cutting it up is
        // exactly what surfaces that — so the scope check is asked regardless of the story flags.
        Assert.Contains("SCOPE CHECK", action, StringComparison.Ordinal);
        Assert.StartsWith(WorkflowTransitions.NextAction(Phase.StoriesProposed), action, StringComparison.Ordinal);
        Assert.DoesNotContain("too_big", action, StringComparison.Ordinal);
        Assert.DoesNotContain("unknown", action, StringComparison.Ordinal);
        Assert.DoesNotContain("single architecture layer", action, StringComparison.Ordinal);
    }

    [Fact]
    public void LayerOnly_story_steers_to_asking_whether_it_spans_layers()
    {
        var stories = new[]
        {
            new Story { Id = "S1", Title = "Fine story", SizeFlag = SizeFlag.Ok },
            new Story { Id = "S2", Title = "Build the REST API", SizeFlag = SizeFlag.Ok, LooksLayerOnly = true, Layer = "API" },
        };

        var action = WorkflowTransitions.NextAction(
            Phase.StoriesProposed, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0, stories);

        Assert.Contains("S2", action, StringComparison.Ordinal);
        Assert.Contains("single architecture layer", action, StringComparison.Ordinal);
    }

    [Fact]
    public void Acknowledged_tooBig_story_is_excluded_from_the_nudge()
    {
        var stories = new[]
        {
            new Story { Id = "S1", Title = "Big story", SizeFlag = SizeFlag.TooBig, SizeFlagAcknowledged = true },
        };

        var action = WorkflowTransitions.NextAction(
            Phase.StoriesProposed, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0, stories);

        Assert.DoesNotContain("too_big", action, StringComparison.Ordinal);
    }

    [Fact]
    public void Acknowledged_layerOnly_story_is_excluded_from_the_nudge()
    {
        var stories = new[]
        {
            new Story { Id = "S1", Title = "Build the REST API", LooksLayerOnly = true, Layer = "API", LayerOnlyAcknowledged = true },
        };

        var action = WorkflowTransitions.NextAction(
            Phase.StoriesProposed, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0, stories);

        Assert.DoesNotContain("single architecture layer", action, StringComparison.Ordinal);
    }

    [Fact]
    public void LayerOnly_nudge_is_scoped_to_the_stories_proposed_phase()
    {
        var stories = new[] { new Story { Id = "S1", Title = "Build the REST API", LooksLayerOnly = true, Layer = "API" } };

        var action = WorkflowTransitions.NextAction(
            Phase.AcceptanceCriteriaDrafted, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0,
            stories);

        Assert.Equal(WorkflowTransitions.NextAction(Phase.AcceptanceCriteriaDrafted), action);
    }

    [Fact]
    public void Epic_scope_check_is_scoped_to_the_stories_proposed_phase()
    {
        var stories = new[] { new Story { Id = "S1", Title = "Fine story", SizeFlag = SizeFlag.Ok } };

        var action = WorkflowTransitions.NextAction(
            Phase.AcceptanceCriteriaDrafted, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0,
            stories);

        Assert.DoesNotContain("SCOPE CHECK", action, StringComparison.Ordinal);
    }

    [Fact]
    public void TooBig_nudge_is_scoped_to_the_stories_proposed_phase()
    {
        var stories = new[] { new Story { Id = "S1", Title = "Big story", SizeFlag = SizeFlag.TooBig } };

        var action = WorkflowTransitions.NextAction(
            Phase.AcceptanceCriteriaDrafted, estimatesMode: false, ContextQuality.Adequate, openQuestionCount: 0,
            stories);

        Assert.Equal(WorkflowTransitions.NextAction(Phase.AcceptanceCriteriaDrafted), action);
    }

    [Fact]
    public async Task Begin_evaluates_context_and_flags_a_description_less_ticket()
    {
        _tracker.With(FakeIssueTracker.SampleTicket("PROJ-9", "Bare title epic"));

        var result = await _engine.BeginAsync(IssueKey.Parse("PROJ-9"));

        Assert.Equal(ContextQuality.Poor, result.State.ContextQuality);
        Assert.NotEmpty(result.State.ContextGaps);
        Assert.Contains("sashimi_record_open_question", result.State.NextAction, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Begin_marks_a_described_ticket_adequate()
    {
        var described = FakeIssueTracker.SampleTicket("PROJ-10", "Documented epic") with
        {
            Description = string.Join(" ", Enumerable.Repeat("Execute batch jobs across the runtime.", 8)),
        };
        _tracker.With(described);

        var result = await _engine.BeginAsync(IssueKey.Parse("PROJ-10"));

        Assert.Equal(ContextQuality.Adequate, result.State.ContextQuality);
        Assert.DoesNotContain("sashimi_record_open_question", result.State.NextAction, StringComparison.Ordinal);
    }
}
