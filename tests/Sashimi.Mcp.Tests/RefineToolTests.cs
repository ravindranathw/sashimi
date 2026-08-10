using System.Text.Json;
using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;
using Sashimi.Core.Refinement;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;
using Sashimi.Mcp.Tools;

namespace Sashimi.Mcp.Tests;

public class RefineToolTests : IDisposable
{
    private readonly string _root;
    private readonly WorkflowEngine _engine;
    private readonly RefinementService _service;

    public RefineToolTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-mcp-tests", Guid.NewGuid().ToString("N"));
        _engine = new WorkflowEngine(new FileSystemWorkStateStore(_root), new FakeTracker());
        _service = new RefinementService(
            new FileSystemRefinementStore(_root),
            new EmptySuggester(),
            new FileSystemDraftKeyAllocator(_root, "DRAFT"),
            new FakeTracker(),
            _engine);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static string Json(object o) => JsonSerializer.Serialize(o);

    [Fact]
    public async Task Start_action_authors_a_new_epic_draft()
    {
        var result = await RefineTools.RefineAsync(_service, "start", target: "Batch job operations", kind: "epic");
        var json = Json(result);

        Assert.Contains("DRAFT-1", json);
        Assert.Contains("\"kind\":\"Epic\"", json);
        Assert.Contains("\"ready\":false", json);
    }

    [Fact]
    public async Task Apply_then_finalize_hands_the_epic_to_the_pipeline()
    {
        var started = await RefineTools.RefineAsync(_service, "start", target: "Batch job operations", kind: "epic");
        var key = JsonDocument.Parse(Json(started)).RootElement.GetProperty("key").GetString()!;

        await RefineTools.RefineAsync(
            _service, "apply", key: key,
            goal: "Let operators run, monitor, and control batch jobs from the admin surfaces.",
            scope: ["List deployed jobs", "Launch a job with parameters", "Stop a running job"],
            labels: ["batch"]);

        var finalized = await RefineTools.RefineAsync(_service, "finalize", key: key);
        Assert.Contains("\"handedToPipeline\":true", Json(finalized));

        var state = await _engine.StatusAsync(IssueKey.Parse(key));
        Assert.NotNull(state);
        Assert.Equal(Phase.IssueFetched, state!.Phase);
    }

    [Fact]
    public async Task Story_finalize_does_not_hand_off_to_the_pipeline()
    {
        var started = await RefineTools.RefineAsync(_service, "start", target: "Export the report", kind: "story");
        var key = JsonDocument.Parse(Json(started)).RootElement.GetProperty("key").GetString()!;

        await RefineTools.RefineAsync(
            _service, "apply", key: key,
            asA: "analyst", iWant: "export the report as CSV", soThat: "I can reconcile it",
            acceptanceCriteria: ["A CSV download is offered"]);

        var finalized = await RefineTools.RefineAsync(_service, "finalize", key: key);
        Assert.Contains("\"handedToPipeline\":false", Json(finalized));
        Assert.Null(await _engine.StatusAsync(IssueKey.Parse(key)));
    }

    [Fact]
    public async Task Apply_accepts_repos_and_open_questions_and_they_appear_in_status()
    {
        var started = await RefineTools.RefineAsync(_service, "start", target: "Export the report", kind: "story");
        var key = JsonDocument.Parse(Json(started)).RootElement.GetProperty("key").GetString()!;

        await RefineTools.RefineAsync(
            _service, "apply", key: key,
            repos: [new RepoArg { Name = "reporting-service", Path = "D:/repos/reporting-service" }],
            openQuestions: ["Which auth scheme does the export endpoint use?"]);

        var status = await RefineTools.RefineAsync(_service, "status", key: key);
        var root = JsonDocument.Parse(Json(status)).RootElement;

        var repos = root.GetProperty("draft").GetProperty("Repos");
        Assert.Equal(1, repos.GetArrayLength());
        Assert.Equal("reporting-service", repos[0].GetProperty("Name").GetString());

        var openQuestions = root.GetProperty("draft").GetProperty("OpenQuestions");
        Assert.Equal(1, openQuestions.GetArrayLength());
    }

    [Fact]
    public async Task View_exposes_non_blocking_warnings_alongside_gaps()
    {
        var started = await RefineTools.RefineAsync(_service, "start", target: "Export the report", kind: "story");
        var key = JsonDocument.Parse(Json(started)).RootElement.GetProperty("key").GetString()!;

        var applied = await RefineTools.RefineAsync(
            _service, "apply", key: key,
            asA: "analyst", iWant: "export the report as CSV", soThat: "I can reconcile it",
            acceptanceCriteria: ["A CSV download is offered"]);

        var root = JsonDocument.Parse(Json(applied)).RootElement;
        Assert.True(root.GetProperty("ready").GetBoolean());
        Assert.True(root.GetProperty("warnings").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Finalize_still_succeeds_when_repos_and_open_questions_are_never_set()
    {
        var started = await RefineTools.RefineAsync(_service, "start", target: "Export the report", kind: "story");
        var key = JsonDocument.Parse(Json(started)).RootElement.GetProperty("key").GetString()!;

        await RefineTools.RefineAsync(
            _service, "apply", key: key,
            asA: "analyst", iWant: "export the report as CSV", soThat: "I can reconcile it",
            acceptanceCriteria: ["A CSV download is offered"]);

        var finalized = await RefineTools.RefineAsync(_service, "finalize", key: key);
        Assert.Contains("\"handedToPipeline\":false", Json(finalized));
    }

    [Fact]
    public async Task Convert_promotes_a_too_big_story_and_finalize_then_hands_it_to_the_pipeline()
    {
        var started = await RefineTools.RefineAsync(_service, "start", target: "Monthly close automation", kind: "story");
        var key = JsonDocument.Parse(Json(started)).RootElement.GetProperty("key").GetString()!;

        var applied = await RefineTools.RefineAsync(
            _service, "apply", key: key,
            asA: "finance analyst", iWant: "import the file, validate it, and publish the report",
            soThat: "the monthly cycle is fully automated",
            acceptanceCriteria: ["The file is imported", "The file is validated", "The report is published"],
            labels: ["monthly-close"]);
        Assert.Contains("more than one slice", Json(applied));

        var converted = await RefineTools.RefineAsync(_service, "convert", key: key);
        Assert.Contains("\"kind\":\"Epic\"", Json(converted));

        var finalized = await RefineTools.RefineAsync(_service, "finalize", key: key);
        Assert.Contains("\"handedToPipeline\":true", Json(finalized));

        var state = await _engine.StatusAsync(IssueKey.Parse(key));
        Assert.NotNull(state);
        Assert.Equal(Phase.IssueFetched, state!.Phase);
    }

    [Fact]
    public async Task Status_for_unknown_key_reports_not_existing()
    {
        var result = await RefineTools.RefineAsync(_service, "status", key: "DRAFT-99");
        Assert.Contains("\"exists\":false", Json(result));
    }

    [Fact]
    public async Task Unknown_action_is_rejected()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => RefineTools.RefineAsync(_service, "frobnicate"));
    }

    private sealed class FakeTracker : IIssueTracker
    {
        public Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Ticket { Key = key, Summary = "Test epic", IssueType = "Epic" });
    }

    private sealed class EmptySuggester : IRefinementSuggester
    {
        public Task<IReadOnlyList<RefinementSuggestion>> SuggestAsync(
            RefinementDraft draft, string? focus = null, int maxResults = 8, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<RefinementSuggestion>>([]);

        public Task<GroundingResult> FindGroundingAsync(
            RefinementDraft draft, string? focus = null, int maxResults = 10, CancellationToken cancellationToken = default) =>
            Task.FromResult(new GroundingResult { Samples = [], FromSibling = false });
    }
}
