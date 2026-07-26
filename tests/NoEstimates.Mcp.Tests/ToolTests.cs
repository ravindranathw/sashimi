using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Workflow;
using NoEstimates.Mcp;
using NoEstimates.Mcp.Tools;

namespace NoEstimates.Mcp.Tests;

public class ToolTests : IDisposable
{
    private readonly string _root;
    private readonly WorkflowEngine _engine;

    public ToolTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "noestimates-mcp-tests", Guid.NewGuid().ToString("N"));
        var store = new FileSystemWorkStateStore(_root);
        _engine = new WorkflowEngine(store, new FakeTracker());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Begin_then_status_round_trips_through_tools()
    {
        var begun = await LifecycleTools.BeginAsync(_engine, "PROJ-1");
        Assert.NotNull(begun);

        var status = await LifecycleTools.StatusAsync(_engine, "PROJ-1");

        Assert.NotNull(status);
        Assert.Equal("PROJ-1", status!.EpicKey);
        Assert.Equal(Phase.IssueFetched.ToString(), status.Phase);
        Assert.False(string.IsNullOrWhiteSpace(status.NextAction));
    }

    [Fact]
    public async Task Status_is_null_before_begin() =>
        Assert.Null(await LifecycleTools.StatusAsync(_engine, "ZZ-9"));

    [Fact]
    public async Task GetReferenceTicket_returns_the_fetched_ticket_directly()
    {
        var tracker = new FakeTracker();

        var view = await PlanningTools.GetReferenceTicketAsync(tracker, "PROJ-1");

        Assert.Equal("PROJ-1", view.Key);
        Assert.Equal("Test epic", view.Summary);
    }

    private sealed class FakeTracker : IIssueTracker
    {
        public Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Ticket { Key = key, Summary = "Test epic", IssueType = "Epic" });
    }
}
