using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Workflow;

public class WorkflowEngineTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly FileSystemWorkStateStore _store;
    private readonly WorkflowEngine _engine;

    public WorkflowEngineTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));
        _store = new FileSystemWorkStateStore(_root, _clock);
        _engine = new WorkflowEngine(_store, _tracker, _clock);
        _tracker.With(FakeIssueTracker.SampleTicket("PROJ-1", "Login epic"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static IssueKey Key => IssueKey.Parse("PROJ-1");

    [Fact]
    public async Task Begin_fetches_ticket_and_creates_state()
    {
        var result = await _engine.BeginAsync(Key, estimatesMode: true);

        Assert.False(result.Resumed);
        Assert.Equal(Phase.IssueFetched, result.State.Phase);
        Assert.True(result.State.EstimatesMode);
        Assert.Equal("Login epic", result.State.Ticket?.Summary);
        Assert.Equal(1, _tracker.FetchCount);
        Assert.False(string.IsNullOrWhiteSpace(result.State.NextAction));
    }

    [Fact]
    public async Task Begin_is_idempotent_and_does_not_refetch()
    {
        await _engine.BeginAsync(Key);
        var second = await _engine.BeginAsync(Key);

        Assert.True(second.Resumed);
        Assert.Equal(1, _tracker.FetchCount); // not fetched again
    }

    [Fact]
    public async Task Status_returns_null_before_begin() =>
        Assert.Null(await _engine.StatusAsync(Key));

    [Fact]
    public async Task Resume_throws_when_no_run_exists() =>
        await Assert.ThrowsAsync<EpicNotFoundException>(() => _engine.ResumeAsync(Key));

    [Fact]
    public async Task Resume_returns_persisted_state_after_begin()
    {
        await _engine.BeginAsync(Key);

        var resumed = await _engine.ResumeAsync(Key);

        Assert.Equal(Phase.IssueFetched, resumed.Phase);
    }

    [Fact]
    public async Task List_includes_started_epics()
    {
        _tracker.With(FakeIssueTracker.SampleTicket("PROJ-2"));
        await _engine.BeginAsync(Key);
        await _engine.BeginAsync(IssueKey.Parse("PROJ-2"));

        var list = await _engine.ListAsync();

        Assert.Equal(2, list.Count);
    }

    [Fact]
    public async Task Advance_applies_legal_transition_and_stamps_metadata()
    {
        await _engine.BeginAsync(Key);
        _clock.Advance(TimeSpan.FromMinutes(5));

        var advanced = await _engine.AdvanceAsync(
            Key,
            Phase.ComplexityAssessed,
            s => s with { Complexity = "simple" });

        Assert.Equal(Phase.ComplexityAssessed, advanced.Phase);
        Assert.Equal("simple", advanced.Complexity);
        Assert.Equal(_clock.UtcNow, advanced.UpdatedAt);
        // The sample ticket has no description, so the context gate augments the base guidance.
        Assert.StartsWith(WorkflowTransitions.NextAction(Phase.ComplexityAssessed), advanced.NextAction, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Advance_rejects_out_of_order_transition()
    {
        await _engine.BeginAsync(Key);

        await Assert.ThrowsAsync<InvalidPhaseTransitionException>(
            () => _engine.AdvanceAsync(Key, Phase.Forecasted, s => s));
    }

    [Fact]
    public async Task Advance_throws_when_no_run_exists() =>
        await Assert.ThrowsAsync<EpicNotFoundException>(
            () => _engine.AdvanceAsync(Key, Phase.ComplexityAssessed, s => s));

    [Fact]
    public async Task Advance_persists_so_a_fresh_engine_resumes_exact_phase()
    {
        await _engine.BeginAsync(Key);
        await _engine.AdvanceAsync(Key, Phase.ComplexityAssessed, s => s with { Complexity = "needs_research" });

        // Simulate a process restart: brand-new engine + store over the same folder.
        var freshEngine = new WorkflowEngine(new FileSystemWorkStateStore(_root, _clock), _tracker, _clock);
        var resumed = await freshEngine.ResumeAsync(Key);

        Assert.Equal(Phase.ComplexityAssessed, resumed.Phase);
        Assert.Equal("needs_research", resumed.Complexity);
    }
}
