using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Slicing;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Workflow;

public class ContextGateTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly WorkflowEngine _engine;

    public ContextGateTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));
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

        Assert.Contains("noestimates_record_open_question", action, StringComparison.Ordinal);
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
    public async Task Begin_evaluates_context_and_flags_a_description_less_ticket()
    {
        _tracker.With(FakeIssueTracker.SampleTicket("PROJ-9", "Bare title epic"));

        var result = await _engine.BeginAsync(IssueKey.Parse("PROJ-9"));

        Assert.Equal(ContextQuality.Poor, result.State.ContextQuality);
        Assert.NotEmpty(result.State.ContextGaps);
        Assert.Contains("noestimates_record_open_question", result.State.NextAction, StringComparison.Ordinal);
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
        Assert.DoesNotContain("noestimates_record_open_question", result.State.NextAction, StringComparison.Ordinal);
    }
}
