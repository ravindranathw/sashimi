using NoEstimates.Core.Domain;
using NoEstimates.Core.Experts;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Planning;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Planning;

public class StoryGroundingTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly WorkflowEngine _engine;
    private readonly PlanningService _planning;

    public StoryGroundingTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));
        var store = new FileSystemWorkStateStore(_root, _clock);
        _engine = new WorkflowEngine(store, _tracker, _clock);
        _tracker.With(FakeIssueTracker.SampleTicket("PROJ-1", "Build checkout flow"));
        var pastWork = new FakePastWorkProvider(
            new FlowSample
            {
                Key = IssueKey.Parse("PROJ-100"), Summary = "old checkout", CycleTime = TimeSpan.FromDays(2),
                SimilarityScore = 0.8, People = [new Person("Alice")],
            });
        _planning = new PlanningService(_engine, pastWork, new TicketHistoryExpertFinder());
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
    public async Task Proposed_stories_carry_their_grounding()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.RecordReposAsync(Key, [new Repo { Name = "shop" }]);

        var state = await _planning.ProposeStoriesAsync(Key,
        [
            new StoryDraft { Title = "Add cart page", GroundedIn = StoryGrounding.TicketDescription },
            new StoryDraft { Title = "Support gift cards", GroundedIn = StoryGrounding.GeneralKnowledge },
            new StoryDraft { Title = "Add receipt email" },
        ]);

        Assert.Equal(StoryGrounding.TicketDescription, state.Stories[0].GroundedIn);
        Assert.Equal(StoryGrounding.GeneralKnowledge, state.Stories[1].GroundedIn);
        Assert.Equal(StoryGrounding.Unspecified, state.Stories[2].GroundedIn);
    }

    [Fact]
    public async Task Refining_a_story_preserves_its_grounding()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.RecordReposAsync(Key, [new Repo { Name = "shop" }]);
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Support gift cards", GroundedIn = StoryGrounding.GeneralKnowledge }]);
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["Gift card balance applies at checkout"]);

        var state = await _planning.RefineStoryAsync(Key, "S1", new StoryChange { Title = "Redeem gift cards" });

        Assert.Equal(StoryGrounding.GeneralKnowledge, state.Stories[0].GroundedIn);
    }
}
