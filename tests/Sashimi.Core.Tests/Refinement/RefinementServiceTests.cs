using Sashimi.Core.Domain;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Persistence;
using Sashimi.Core.Refinement;
using Sashimi.Core.Slicing;
using Sashimi.Core.Tests.TestDoubles;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Refinement;

public class RefinementServiceTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
    private readonly FakeIssueTracker _tracker = new();
    private readonly FakePastWorkProvider _pastWork = new();

    public RefinementServiceTests() =>
        _root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    private IWorkflowEngine NewEngine() =>
        new WorkflowEngine(new FileSystemWorkStateStore(_root, _clock), _tracker, _clock);

    private string AuthoredPath => Path.Combine(_root, "authored-backlog.csv");

    private RefinementService NewService(
        IRefinementSuggester? suggester = null, IWorkflowEngine? engine = null, IStoryStore? stories = null,
        CycleTimePointEstimator? points = null) => new(
        new FileSystemRefinementStore(_root, _clock),
        suggester ?? new BacklogRefinementSuggester(_pastWork),
        new FileSystemDraftKeyAllocator(_root, "DRAFT", _clock),
        _tracker,
        engine ?? NewEngine(),
        new CsvAuthoredBacklogWriter(AuthoredPath, _clock),
        clock: _clock,
        stories: stories,
        points: points);

    [Fact]
    public async Task Start_with_a_name_authors_a_new_draft_epic_with_a_draft_key()
    {
        var service = NewService();

        var view = await service.StartAsync("Batch job operations", RefinementKind.Epic);

        Assert.False(view.Resumed);
        Assert.Equal("DRAFT-1", view.Session.Draft.Key.Value);
        Assert.Equal(RefinementOrigin.New, view.Session.Draft.Origin);
        Assert.Equal("Batch job operations", view.Session.Draft.Title);
        Assert.False(view.Readiness.Ready); // just a title so far
    }

    [Fact]
    public async Task Start_with_an_existing_key_seeds_the_draft_from_the_ticket()
    {
        _tracker.With(new Ticket
        {
            Key = IssueKey.Parse("XD-996"),
            Summary = "Batch functionality",
            Description = "Existing description",
            IssueType = "Epic",
            Labels = ["batch"],
        });
        var service = NewService();

        var view = await service.StartAsync("XD-996", RefinementKind.Epic);

        Assert.Equal(RefinementOrigin.Existing, view.Session.Draft.Origin);
        Assert.Equal("Batch functionality", view.Session.Draft.Title);
        Assert.Equal("Existing description", view.Session.Draft.Description);
        Assert.Equal(1, _tracker.FetchCount);
    }

    [Fact]
    public async Task Start_from_an_existing_story_auto_detects_its_parent_epic_from_the_ticket()
    {
        _tracker.With(new Ticket
        {
            Key = IssueKey.Parse("XD-500"),
            Summary = "Export the monthly report",
            IssueType = "Story",
            ParentKey = IssueKey.Parse("XD-100"),
        });
        var service = NewService();

        var view = await service.StartAsync("XD-500", RefinementKind.Story);

        Assert.Equal("XD-100", view.Session.Draft.ParentKey?.Value);
        // No nudge to ask the human — it was already found on the ticket.
        Assert.DoesNotContain(view.Readiness.Warnings, w => w.Contains("parent epic", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Start_from_an_existing_story_key_resolves_kind_from_the_ticket_even_if_epic_was_requested()
    {
        _tracker.With(new Ticket
        {
            Key = IssueKey.Parse("XD-500"),
            Summary = "Export the monthly report",
            IssueType = "Story",
            Labels = ["reporting"],
        });
        var service = NewService();

        // Caller asked for 'epic' (e.g. the default when a host forgets to pass kind) — the ticket's own
        // type must win, or finalize would wrongly hand a story off into the epic pipeline.
        var view = await service.StartAsync("XD-500", RefinementKind.Epic);

        Assert.Equal(RefinementKind.Story, view.Session.Draft.Kind);
    }

    [Fact]
    public async Task Start_from_an_existing_epic_key_keeps_epic_kind()
    {
        _tracker.With(new Ticket
        {
            Key = IssueKey.Parse("XD-501"),
            Summary = "Batch job operations",
            IssueType = "Epic",
        });
        var service = NewService();

        var view = await service.StartAsync("XD-501", RefinementKind.Story);

        Assert.Equal(RefinementKind.Epic, view.Session.Draft.Kind);
    }

    [Fact]
    public async Task Finalize_story_promotes_it_to_the_dedicated_story_store_not_the_epics_folder()
    {
        var service = NewService(stories: new FileSystemStoryStore(_root));
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered"],
        });

        await service.FinalizeAsync(key);

        Assert.True(File.Exists(Path.Combine(_root, "stories", key.Value, "story.json")));
        Assert.True(File.Exists(Path.Combine(_root, "stories", key.Value, "story.md")));
        Assert.True(File.Exists(Path.Combine(_root, "stories", key.Value, "phase.json")));
        Assert.False(Directory.Exists(Path.Combine(_root, "epics", key.Value)));
    }

    [Fact]
    public async Task Start_on_an_existing_session_resumes_without_refetching()
    {
        _tracker.With(FakeIssueTracker.SampleTicket("XD-996"));
        var service = NewService();

        await service.StartAsync("XD-996", RefinementKind.Epic);
        var again = await service.StartAsync("XD-996", RefinementKind.Epic);

        Assert.True(again.Resumed);
        Assert.Equal(1, _tracker.FetchCount); // fetched only the first time
    }

    [Fact]
    public async Task Apply_lifts_an_epic_above_the_thin_context_gate()
    {
        var service = NewService();
        var started = await service.StartAsync("Batch job operations", RefinementKind.Epic);
        Assert.False(started.Readiness.Ready);

        var view = await service.ApplyAsync(started.Session.Draft.Key, new DraftPatch
        {
            Goal = "Let operators run, monitor, and control batch jobs from the admin surfaces.",
            Scope = ["List deployed jobs", "Launch a job with parameters", "Stop a running job"],
            Labels = ["batch"],
            AddQa = [new QaEntry { Question = "Which surfaces?", Answer = "REST + shell + UI" }],
        });

        Assert.True(view.Readiness.Ready);
        Assert.Empty(view.Readiness.Gaps);
        Assert.Single(view.Session.Draft.QaLog);
    }

    [Fact]
    public async Task Apply_records_repos_and_open_questions_and_a_later_apply_replaces_the_open_question_list()
    {
        var service = NewService();
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;

        var afterFirst = await service.ApplyAsync(key, new DraftPatch
        {
            Repos = [new Repo { Name = "reporting-service", Path = "D:/repos/reporting-service" }],
            OpenQuestions = ["Which auth scheme does the export endpoint use?", "Is CSV the only export format?"],
        });

        Assert.Single(afterFirst.Session.Draft.Repos);
        Assert.Equal("reporting-service", afterFirst.Session.Draft.Repos[0].Name);
        Assert.Equal(2, afterFirst.Session.Draft.OpenQuestions.Count);

        // Resolving one question: drop it from the open list, log it as answered.
        var afterSecond = await service.ApplyAsync(key, new DraftPatch
        {
            OpenQuestions = ["Is CSV the only export format?"],
            AddQa = [new QaEntry { Question = "Which auth scheme?", Answer = "Bearer token via the gateway" }],
        });

        Assert.Single(afterSecond.Session.Draft.OpenQuestions);
        Assert.Equal("Is CSV the only export format?", afterSecond.Session.Draft.OpenQuestions[0]);
        Assert.Single(afterSecond.Session.Draft.QaLog);
        // Repos were not re-supplied on this patch, so they carry forward unchanged.
        Assert.Single(afterSecond.Session.Draft.Repos);
    }

    [Fact]
    public async Task Finalize_succeeds_without_force_even_with_open_questions_pending()
    {
        var service = NewService();
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered"],
            OpenQuestions = ["Is CSV the only export format?"],
        });

        var result = await service.FinalizeAsync(key); // no force — warnings must not block

        Assert.False(result.HandedToPipeline);
        Assert.NotNull(result.Story);
        Assert.Single(result.Story!.OpenQuestions);
    }

    [Fact]
    public async Task Suggest_snapshots_backlog_grounded_ideas()
    {
        var pastWork = new FakePastWorkProvider(new FlowSample
        {
            Key = IssueKey.Parse("XD-1"),
            Summary = "\"Stop a running job over REST\"",
            SimilarityScore = 0.6,
        });
        var service = NewService(new BacklogRefinementSuggester(pastWork));
        var started = await service.StartAsync("Batch jobs", RefinementKind.Epic);

        var view = await service.SuggestAsync(started.Session.Draft.Key, focus: "acceptance criteria");

        Assert.Single(view.Session.LatestSuggestions);
        Assert.Equal("Stop a running job over REST", view.Session.LatestSuggestions[0].Text);
    }

    [Fact]
    public async Task Suggestions_degrade_to_empty_when_the_backlog_source_is_unavailable()
    {
        var service = NewService(new ThrowingSuggester());

        var view = await service.StartAsync("Batch jobs", RefinementKind.Epic);

        Assert.Empty(view.Session.LatestSuggestions); // start still succeeds
    }

    [Fact]
    public async Task Finalize_blocks_an_epic_that_has_not_cleared_the_thin_context_gate()
    {
        var service = NewService();
        var started = await service.StartAsync("Batch jobs", RefinementKind.Epic);

        await Assert.ThrowsAsync<RefinementNotReadyException>(
            () => service.FinalizeAsync(started.Session.Draft.Key));
    }

    [Fact]
    public async Task Finalize_epic_hands_an_enriched_ticket_to_the_pipeline_at_issue_fetched()
    {
        var engine = NewEngine();
        var service = NewService(engine: engine);
        var started = await service.StartAsync("Batch job operations", RefinementKind.Epic);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            Goal = "Let operators run, monitor, and control batch jobs from the admin surfaces.",
            Scope = ["List deployed jobs", "Launch a job with parameters", "Stop a running job"],
            Labels = ["batch"],
        });

        var result = await service.FinalizeAsync(key);

        Assert.True(result.HandedToPipeline);
        Assert.Equal(RefinementKind.Epic, result.Kind);

        // The pipeline now has a run for the same key, seeded at IssueFetched with the enriched ticket.
        var state = await engine.StatusAsync(key);
        Assert.NotNull(state);
        Assert.Equal(Phase.IssueFetched, state!.Phase);
        Assert.Equal(ContextQuality.Adequate, state.ContextQuality);
        Assert.Contains("Goal:", state.Ticket!.Description);

        // The session is marked Ready.
        var session = await service.StatusAsync(key);
        Assert.Equal(RefinementStatus.Ready, session!.Session.Draft.Status);

        // The finalized epic is appended to the local authored backlog (a separate, owned file).
        Assert.True(File.Exists(AuthoredPath));
        var csv = await File.ReadAllTextAsync(AuthoredPath);
        Assert.Contains(key.Value, csv);
        Assert.Contains("Epic", csv);
    }

    [Fact]
    public async Task Finalize_story_completes_without_touching_the_pipeline()
    {
        var engine = NewEngine();
        var service = NewService(engine: engine);
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered", "The CSV includes all visible columns"],
            Repos = [new Repo { Name = "reporting-service" }],
            OpenQuestions = ["Is CSV the only export format?"],
        });

        var result = await service.FinalizeAsync(key);

        Assert.False(result.HandedToPipeline);
        Assert.Equal(RefinementKind.Story, result.Kind);
        Assert.NotNull(result.Story);
        Assert.Equal(2, result.Story!.AcceptanceCriteria.Count);
        Assert.Single(result.Story!.Repos);
        Assert.Single(result.Story!.OpenQuestions);
        Assert.StartsWith("As a finance analyst", result.Narrative);

        // No pipeline run was created for a single story.
        Assert.Null(await engine.StatusAsync(key));

        // A finalized story document was emitted, carrying repos and open questions.
        var doc = Path.Combine(_root, "refine", key.Value, "story.md");
        Assert.True(File.Exists(doc));
        var docText = await File.ReadAllTextAsync(doc);
        Assert.Contains("Acceptance Criteria", docText);
        Assert.Contains("Repositories", docText);
        Assert.Contains("reporting-service", docText);
        Assert.Contains("Open questions", docText);
    }

    [Fact]
    public async Task Finalize_story_with_estimates_mode_copies_a_matching_siblings_own_cycle_time()
    {
        var epicKey = IssueKey.Parse("XD-1");
        var pastWork = new FakePastWorkProvider(criteria => criteria.ParentKey == epicKey
            ? [new FlowSample { Key = IssueKey.Parse("XD-10"), Summary = "Sibling", CycleTime = TimeSpan.FromHours(12) }]
            : []);
        var service = NewService(new BacklogRefinementSuggester(pastWork), points: new CycleTimePointEstimator());
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered"],
            ParentKey = epicKey.Value,
        });

        var result = await service.FinalizeAsync(key, estimatesMode: true);

        // 0.5 days -> 1 point (PointsFromDays); the DEFAULT (no history) would have been 2, proving this
        // came from the sibling's own cycle time, not a generic default or a blended median.
        Assert.Equal(1, result.Story!.Points);
        Assert.Equal(StoryGrounding.SimilarWork, result.Story!.GroundedIn);
    }

    [Fact]
    public async Task Finalize_story_with_estimates_mode_falls_back_to_the_median_when_no_sibling_is_found()
    {
        var pastWork = new FakePastWorkProvider(
            new FlowSample { Key = IssueKey.Parse("XD-20"), Summary = "A", CycleTime = TimeSpan.FromDays(3) },
            new FlowSample { Key = IssueKey.Parse("XD-21"), Summary = "B", CycleTime = TimeSpan.FromDays(4) });
        var service = NewService(new BacklogRefinementSuggester(pastWork), points: new CycleTimePointEstimator());
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered"],
        });

        var result = await service.FinalizeAsync(key, estimatesMode: true);

        // No parent epic known, so this is the whole-backlog median (3.5 days) -> 3 points.
        Assert.Equal(3, result.Story!.Points);
        Assert.Equal(StoryGrounding.SimilarWork, result.Story!.GroundedIn);
    }

    [Fact]
    public async Task Finalize_story_with_estimates_mode_leaves_points_null_when_no_history_exists()
    {
        var service = NewService(points: new CycleTimePointEstimator());
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered"],
        });

        var result = await service.FinalizeAsync(key, estimatesMode: true);

        Assert.Null(result.Story!.Points);
    }

    [Fact]
    public async Task Finalize_story_without_estimates_mode_never_assigns_points_even_with_a_sibling_match()
    {
        var epicKey = IssueKey.Parse("XD-1");
        var pastWork = new FakePastWorkProvider(
            new FlowSample { Key = IssueKey.Parse("XD-10"), Summary = "Sibling", CycleTime = TimeSpan.FromHours(12) });
        var service = NewService(new BacklogRefinementSuggester(pastWork), points: new CycleTimePointEstimator());
        var started = await service.StartAsync("Export the monthly report", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered"],
            ParentKey = epicKey.Value,
        });

        var result = await service.FinalizeAsync(key); // estimatesMode defaults to false

        Assert.Null(result.Story!.Points);
    }

    [Fact]
    public async Task Convert_promotes_a_too_big_story_to_an_epic_and_finalize_then_hands_it_to_the_pipeline()
    {
        var engine = NewEngine();
        var service = NewService(engine: engine);
        var started = await service.StartAsync("Monthly close automation", RefinementKind.Story);
        var key = started.Session.Draft.Key;
        var applied = await service.ApplyAsync(key, new DraftPatch
        {
            AsA = "finance analyst",
            IWant = "import the file, validate it, and publish the report",
            SoThat = "the monthly cycle is fully automated",
            AcceptanceCriteria = ["The file is imported", "The file is validated", "The report is published"],
            Repos = [new Repo { Name = "reporting-service" }],
            Labels = ["monthly-close"],
        });
        Assert.Contains(applied.Readiness.Warnings, w => w.Contains("more than one slice", StringComparison.OrdinalIgnoreCase));

        var converted = await service.ConvertToEpicAsync(key);

        Assert.Equal(RefinementKind.Epic, converted.Session.Draft.Kind);
        // Carried over from the story shape rather than starting from zero.
        Assert.Equal("the monthly cycle is fully automated", converted.Session.Draft.Goal);
        Assert.Equal(3, converted.Session.Draft.Scope.Count);
        Assert.Single(converted.Session.Draft.Repos);

        var result = await service.FinalizeAsync(key);

        Assert.True(result.HandedToPipeline);
        Assert.Equal(RefinementKind.Epic, result.Kind);
        var state = await engine.StatusAsync(key);
        Assert.NotNull(state);
        Assert.Equal(Phase.IssueFetched, state!.Phase);
    }

    [Fact]
    public async Task Convert_is_a_no_op_when_the_draft_is_already_an_epic()
    {
        var service = NewService();
        var started = await service.StartAsync("Batch job operations", RefinementKind.Epic);
        var key = started.Session.Draft.Key;
        await service.ApplyAsync(key, new DraftPatch { Goal = "Existing goal" });

        var converted = await service.ConvertToEpicAsync(key);

        Assert.Equal(RefinementKind.Epic, converted.Session.Draft.Kind);
        Assert.Equal("Existing goal", converted.Session.Draft.Goal);
    }

    [Fact]
    public async Task Status_is_null_before_start_and_present_after()
    {
        var service = NewService();
        Assert.Null(await service.StatusAsync(IssueKey.Parse("DRAFT-1")));

        var started = await service.StartAsync("Batch jobs", RefinementKind.Epic);
        Assert.NotNull(await service.StatusAsync(started.Session.Draft.Key));
    }

    private sealed class ThrowingSuggester : IRefinementSuggester
    {
        public Task<IReadOnlyList<RefinementSuggestion>> SuggestAsync(
            RefinementDraft draft, string? focus = null, int maxResults = 8, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No token configured.");

        public Task<GroundingResult> FindGroundingAsync(
            RefinementDraft draft, string? focus = null, int maxResults = 10, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No token configured.");
    }
}
