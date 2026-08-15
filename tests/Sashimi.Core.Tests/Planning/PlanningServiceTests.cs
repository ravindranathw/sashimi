using Sashimi.Core.Domain;
using Sashimi.Core.Experts;
using Sashimi.Core.Persistence;
using Sashimi.Core.Planning;
using Sashimi.Core.Tests.TestDoubles;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Planning;

public class PlanningServiceTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly FakePastWorkProvider _pastWork;
    private readonly WorkflowEngine _engine;
    private readonly PlanningService _planning;

    public PlanningServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
        var store = new FileSystemWorkStateStore(_root, _clock);
        _engine = new WorkflowEngine(store, _tracker, _clock);
        _tracker.With(FakeIssueTracker.SampleTicket("PROJ-1", "Build checkout flow"));
        _pastWork = new FakePastWorkProvider(
            new FlowSample
            {
                Key = IssueKey.Parse("PROJ-100"), Summary = "old checkout", CycleTime = TimeSpan.FromDays(2),
                SimilarityScore = 0.8, People = [new Person("Alice")],
            });
        _planning = new PlanningService(_engine, _pastWork, new TicketHistoryExpertFinder());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static IssueKey Key => IssueKey.Parse("PROJ-1");

    private async Task<EpicState> WalkToStoriesProposedAsync()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", "epic spans several areas");
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.RecordReposAsync(Key, [new Repo { Name = "shop", Path = "/shop" }]);
        return await _planning.ProposeStoriesAsync(Key,
        [
            // Intents are set throughout: a story without one raises its own blocking value question,
            // which these sizing/acceptance tests aren't about. See StoryValueQuestionTests for that.
            new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" },
            new StoryDraft
            {
                Title = "Add payment and refund and receipt", // compound → too big
                Intent = "so that shoppers can pay",
            },
        ]);
    }

    [Fact]
    public async Task Find_similar_work_stores_samples_and_advances_phase()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);

        var state = await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());

        Assert.Equal(Phase.SimilarWorkGathered, state.Phase);
        Assert.Single(state.SimilarWork);
        Assert.NotNull(state.SimilarWorkCriteria);
        Assert.Contains("checkout", _pastWork.LastCriteria!.Terms);
    }

    [Fact]
    public async Task Propose_stories_assigns_ids_and_flags_oversized_stories()
    {
        var state = await WalkToStoriesProposedAsync();

        Assert.Equal(Phase.StoriesProposed, state.Phase);
        Assert.Equal("S1", state.Stories[0].Id);
        Assert.Equal(SizeFlag.Ok, state.Stories[0].SizeFlag);
        Assert.Equal(SizeFlag.TooBig, state.Stories[1].SizeFlag);
        Assert.NotEmpty(state.Stories[1].SplitSuggestions);
        Assert.Empty(state.Questions); // repos were recorded, so no missing-repos nudge
    }

    [Fact]
    public async Task Propose_stories_flags_a_single_layer_title_as_layer_only()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.RecordReposAsync(Key, [new Repo { Name = "shop", Path = "/shop" }]);

        var state = await _planning.ProposeStoriesAsync(Key,
        [
            new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" },
            new StoryDraft { Title = "Build the REST API for checkout", Intent = "so that clients can integrate" },
        ]);

        Assert.False(state.Stories[0].LooksLayerOnly);
        Assert.True(state.Stories[1].LooksLayerOnly);
        Assert.Equal("API", state.Stories[1].Layer);
    }

    [Fact]
    public async Task Refine_recomputes_layer_only_flag()
    {
        var state = await WalkToStoriesProposedAsync();
        Assert.False(state.Stories[0].LooksLayerOnly);
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["works"]);
        await _planning.VerifyCriterionAsync(Key, "S1", "S1-AC1", AcceptanceStatus.Verified, "Dev");

        var refined = await _planning.RefineStoryAsync(Key, "S1",
            new StoryChange { Title = "Rework the UI for the cart page" });

        var s1 = refined.Stories.Single(s => s.Id == "S1");
        Assert.True(s1.LooksLayerOnly);
        Assert.Equal("UI", s1.Layer);
    }

    [Fact]
    public async Task Propose_stories_without_repos_skips_the_gate_and_notes_an_open_question()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());

        // No RecordReposAsync call — proposing stories straight from SimilarWorkGathered must not throw.
        var state = await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" }]);

        Assert.Equal(Phase.StoriesProposed, state.Phase);
        var question = Assert.Single(state.Questions);
        Assert.Null(question.StoryId); // epic-level — must never block AcceptStoryAsync
        Assert.False(question.Resolved);
        Assert.Contains("repositor", question.Question, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Proposing_stories_again_without_repos_does_not_duplicate_the_open_question()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" }]);

        var state = await _planning.ProposeStoriesAsync(Key,
        [
            new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" },
            new StoryDraft { Title = "Add checkout page", Intent = "so that shoppers can pay" },
        ]);

        Assert.Single(state.Questions);
    }

    [Fact]
    public async Task Recording_repos_after_slicing_resolves_the_open_question_without_rewinding_the_phase()
    {
        await _engine.BeginAsync(Key);
        await _planning.AssessComplexityAsync(Key, "needs_research", null);
        await _planning.FindSimilarWorkAsync(Key, new FindSimilarWorkRequest());
        await _planning.ProposeStoriesAsync(Key,
            [new StoryDraft { Title = "Add cart page", Intent = "so that shoppers can review items" }]);

        var state = await _planning.RecordReposAsync(Key, [new Repo { Name = "shop", Path = "/shop" }]);

        Assert.Equal(Phase.StoriesProposed, state.Phase); // stayed put, did not rewind to ReposRecorded
        Assert.Single(state.Repos);
        var question = Assert.Single(state.Questions);
        Assert.True(question.Resolved);
    }

    [Fact]
    public async Task Accept_is_blocked_until_acceptance_criteria_are_verified()
    {
        await WalkToStoriesProposedAsync();
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["Cart shows items"]);

        // Not yet verified → blocked.
        await Assert.ThrowsAsync<StoryNotReadyException>(() => _planning.AcceptStoryAsync(Key, "S1", force: false));

        await _planning.VerifyCriterionAsync(Key, "S1", "S1-AC1", AcceptanceStatus.Verified, "PO");
        var state = await _planning.AcceptStoryAsync(Key, "S1", force: false);

        Assert.True(state.Stories.Single(s => s.Id == "S1").Accepted);
    }

    [Fact]
    public async Task Accept_all_stories_advances_to_stories_accepted()
    {
        await WalkToStoriesProposedAsync();
        foreach (var id in new[] { "S1", "S2" })
        {
            await _planning.SetAcceptanceCriteriaAsync(Key, id, ["works"]);
            await _planning.VerifyCriterionAsync(Key, id, $"{id}-AC1", AcceptanceStatus.Verified, "Dev");
        }

        await _planning.AcceptStoryAsync(Key, "S1", force: false);
        var state = await _planning.AcceptStoryAsync(Key, "S2", force: false);

        Assert.Equal(Phase.StoriesAccepted, state.Phase);
        Assert.All(state.Stories, s => Assert.True(s.Accepted));
    }

    [Fact]
    public async Task Open_question_surfaces_candidate_experts_and_relay_message()
    {
        await WalkToStoriesProposedAsync();

        var state = await _planning.RecordOpenQuestionAsync(Key, "S1", "Which payment gateway?");

        var question = Assert.Single(state.Questions);
        Assert.False(question.Resolved);
        Assert.Contains(question.CandidateExperts, e => e.Name == "Alice"); // from similar-work people
        Assert.Contains("Alice", question.RelayMessage!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Recommend_answer_resolves_the_question()
    {
        await WalkToStoriesProposedAsync();
        await _planning.RecordOpenQuestionAsync(Key, "S1", "Which payment gateway?");

        var state = await _planning.RecommendAnswerAsync(
            Key, "Q1", AnswerSource.PastWork, "Stripe, as in PROJ-100", ["PROJ-100"]);

        var question = Assert.Single(state.Questions);
        Assert.True(question.Resolved);
        Assert.Equal(AnswerSource.PastWork, question.AnswerSource);
    }

    [Fact]
    public async Task Accept_is_blocked_by_unresolved_open_question()
    {
        await WalkToStoriesProposedAsync();
        await _planning.SetAcceptanceCriteriaAsync(Key, "S1", ["works"]);
        await _planning.VerifyCriterionAsync(Key, "S1", "S1-AC1", AcceptanceStatus.Verified, "Dev");
        await _planning.RecordOpenQuestionAsync(Key, "S1", "open?");

        await Assert.ThrowsAsync<StoryNotReadyException>(() => _planning.AcceptStoryAsync(Key, "S1", force: false));
    }

    [Fact]
    public async Task Refine_recomputes_size_and_clears_acceptance()
    {
        await WalkToStoriesProposedAsync();
        await _planning.SetAcceptanceCriteriaAsync(Key, "S2", ["works"]);
        await _planning.VerifyCriterionAsync(Key, "S2", "S2-AC1", AcceptanceStatus.Verified, "Dev");

        // Refine the oversized S2 down to a single concern.
        var state = await _planning.RefineStoryAsync(Key, "S2",
            new StoryChange { Title = "Add payment" });

        var s2 = state.Stories.Single(s => s.Id == "S2");
        Assert.Equal(SizeFlag.Ok, s2.SizeFlag);
        Assert.False(s2.Accepted);
        Assert.Equal(Phase.InThreeAmigosReview, state.Phase);
    }

    [Fact]
    public async Task Acknowledge_story_sets_the_flag_and_survives_a_non_text_refine()
    {
        var state = await WalkToStoriesProposedAsync();
        Assert.Equal(SizeFlag.TooBig, state.Stories.Single(s => s.Id == "S2").SizeFlag);

        var acknowledged = await _planning.AcknowledgeStoryAsync(Key, "S2", sizeFlag: true, layerOnly: false);
        var s2 = acknowledged.Stories.Single(s => s.Id == "S2");
        Assert.True(s2.SizeFlagAcknowledged);
        Assert.False(s2.LayerOnlyAcknowledged);

        // RefineStoryAsync requires the epic at/past AcceptanceCriteriaDrafted.
        await _planning.SetAcceptanceCriteriaAsync(Key, "S2", ["works"]);
        await _planning.VerifyCriterionAsync(Key, "S2", "S2-AC1", AcceptanceStatus.Verified, "Dev");

        // Refining acceptance criteria only (no title/intent change) must not clear the acknowledgment.
        var refined = await _planning.RefineStoryAsync(Key, "S2", new StoryChange { AcceptanceCriteria = ["still works"] });
        Assert.True(refined.Stories.Single(s => s.Id == "S2").SizeFlagAcknowledged);
    }

    [Fact]
    public async Task Refining_the_title_clears_a_stale_acknowledgment()
    {
        await WalkToStoriesProposedAsync();
        await _planning.AcknowledgeStoryAsync(Key, "S2", sizeFlag: true, layerOnly: false);
        await _planning.SetAcceptanceCriteriaAsync(Key, "S2", ["works"]);
        await _planning.VerifyCriterionAsync(Key, "S2", "S2-AC1", AcceptanceStatus.Verified, "Dev");

        // New wording deserves a fresh judgment, not an inherited dismissal from the old text.
        var refined = await _planning.RefineStoryAsync(Key, "S2", new StoryChange { Title = "Add payment" });

        Assert.False(refined.Stories.Single(s => s.Id == "S2").SizeFlagAcknowledged);
    }

    [Fact]
    public async Task Acknowledge_requires_at_least_one_flag()
    {
        await WalkToStoriesProposedAsync();

        await Assert.ThrowsAsync<ArgumentException>(
            () => _planning.AcknowledgeStoryAsync(Key, "S2", sizeFlag: false, layerOnly: false));
    }

    [Fact]
    public async Task Unknown_story_id_throws()
    {
        await WalkToStoriesProposedAsync();

        await Assert.ThrowsAsync<StoryNotFoundException>(
            () => _planning.SetAcceptanceCriteriaAsync(Key, "S99", ["x"]));
    }
}
