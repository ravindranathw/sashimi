using Sashimi.Core.Domain;
using Sashimi.Core.Experts;
using Sashimi.Core.Persistence;
using Sashimi.Core.Planning;
using Sashimi.Core.Tests.TestDoubles;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Planning;

/// <summary>
/// The 'V' of INVEST: slicing raises a story-scoped question for any slice with no stated benefit, so a
/// value-less story blocks acceptance until a human supplies the "so that …".
/// </summary>
public class StoryValueQuestionTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly WorkflowEngine _engine;
    private readonly PlanningService _planning;

    public StoryValueQuestionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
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

    private async Task ReadyToSliceAsync()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.RecordReposAsync(Key, [new Repo { Name = "shop" }]);
    }

    [Fact]
    public async Task Story_without_an_intent_gets_a_story_scoped_question()
    {
        await ReadyToSliceAsync();

        var state = await _planning.ProposeStoriesAsync(Key,
        [
            new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" },
            new StoryDraft { Title = "Add receipt email" },
        ]);

        var question = Assert.Single(state.Questions, q => q.StoryId == "S2");
        Assert.False(question.Resolved);
        Assert.Contains("no user value stated", question.Question, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(state.Questions, q => q.StoryId == "S1");
    }

    [Fact]
    public async Task Intent_that_merely_echoes_the_title_still_counts_as_missing()
    {
        await ReadyToSliceAsync();

        var state = await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email", Intent = " add receipt email " }]);

        Assert.Contains(state.Questions, q => q.StoryId == "S1" && !q.Resolved);
    }

    [Fact]
    public async Task A_value_less_story_cannot_be_accepted()
    {
        await ReadyToSliceAsync();
        await _planning.ProposeStoriesAsync(Key, [new StoryDraft { Title = "Add receipt email" }]);
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["A receipt arrives after checkout"]);
        var state = await _planning.VerifyCriterionAsync(Key, "S1", "S1-AC1", AcceptanceStatus.Verified, "QA");
        Assert.Equal(AcceptanceStatus.Verified, state.Stories[0].AcceptanceCriteria[0].Status);

        var ex = await Assert.ThrowsAsync<StoryNotReadyException>(() => _planning.AcceptStoryAsync(Key, "S1", force: false));
        Assert.Contains("unresolved open questions", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Supplying_the_intent_via_refine_resolves_the_question_and_unblocks_acceptance()
    {
        await ReadyToSliceAsync();
        await _planning.ProposeStoriesAsync(Key, [new StoryDraft { Title = "Add receipt email" }]);
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["A receipt arrives after checkout"]);
        await _planning.VerifyCriterionAsync(Key, "S1", "S1-AC1", AcceptanceStatus.Verified, "QA");

        var refined = await _planning.RefineStoryAsync(Key, "S1",
            new StoryChange { Intent = "so that shoppers have proof of purchase" });

        Assert.All(refined.Questions.Where(q => q.StoryId == "S1"), q => Assert.True(q.Resolved));

        // Refining cleared acceptance, so re-verify before accepting.
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["A receipt arrives after checkout"]);
        await _planning.VerifyCriterionAsync(Key, "S1", "S1-AC1", AcceptanceStatus.Verified, "QA");

        var accepted = await _planning.AcceptStoryAsync(Key, "S1", force: false);
        Assert.True(accepted.Stories[0].Accepted);
    }

    [Fact]
    public async Task Re_slicing_drops_the_previous_passes_value_questions()
    {
        await ReadyToSliceAsync();
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email" }, new StoryDraft { Title = "Add cart page" }]);

        // Re-slice into a single, properly-intended story: the stale S2 question must not survive to
        // block a story id that now describes something else (or nothing at all).
        var state = await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email", Intent = "so that shoppers have proof of purchase" }]);

        Assert.DoesNotContain(state.Questions, q => q.StoryId is not null && !q.Resolved);
    }

    [Fact]
    public async Task Value_questions_do_not_collide_with_recorded_question_ids()
    {
        await ReadyToSliceAsync();
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email" }, new StoryDraft { Title = "Add cart page" }]);

        var state = await _planning.RecordOpenQuestionAsync(Key, "S1", "Which mail provider?");

        Assert.Equal(state.Questions.Select(q => q.Id).Distinct().Count(), state.Questions.Count);
    }

    [Fact]
    public async Task Sliced_stories_carry_the_epics_repos()
    {
        await ReadyToSliceAsync(); // records repo "shop"

        var state = await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email", Intent = "so that shoppers have proof of purchase" }]);

        Assert.Equal("shop", Assert.Single(state.Stories[0].Repos).Name);
    }

    [Fact]
    public async Task Repos_recorded_after_slicing_are_backfilled_onto_existing_stories()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());

        // Sliced before the repos were known — the common case, since propose_stories doesn't require them.
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email", Intent = "so that shoppers have proof of purchase" }]);

        var state = await _planning.RecordReposAsync(Key, [new Repo { Name = "shop", Path = "/shop" }]);

        Assert.Equal("shop", Assert.Single(state.Stories[0].Repos).Name);
    }

    [Fact]
    public async Task Question_ids_stay_unique_when_re_slicing_shrinks_the_question_list()
    {
        await ReadyToSliceAsync();

        // Two value questions, then a recorded one — which lands at Q3.
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email" }, new StoryDraft { Title = "Add cart page" }]);
        var seeded = await _planning.RecordOpenQuestionAsync(Key, "S1", "Which mail provider?");
        Assert.Contains(seeded.Questions, q => q.Id == "Q3");

        // Re-slicing drops both value questions, so the count falls to 1. A naive Count+1 allocator would
        // now hand out Q2 and then re-issue the live Q3.
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add receipt email", Intent = "so that shoppers have proof of purchase" }]);
        await _planning.RecordOpenQuestionAsync(Key, "S1", "Which template?");
        var state = await _planning.RecordOpenQuestionAsync(Key, "S1", "Which sender address?");

        Assert.Equal(state.Questions.Select(q => q.Id).Distinct().Count(), state.Questions.Count);
    }
}
