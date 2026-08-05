using Sashimi.Core.Domain;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Persistence;
using Sashimi.Core.Tests.TestDoubles;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Forecasting;

/// <summary>
/// Epic-scope questions deliberately block no story — but they threaten the story COUNT, which is the
/// forecast's only input, so the forecast must not present a confident range while any remain open.
/// </summary>
public class ScopeQuestionForecastTests : IDisposable
{
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string _root;
    private readonly MutableClock _clock = new(Epoch);
    private readonly FileSystemWorkStateStore _store;
    private readonly ForecastService _service;

    public ScopeQuestionForecastTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
        _store = new FileSystemWorkStateStore(_root, _clock);
        var engine = new WorkflowEngine(_store, new FakeIssueTracker(), _clock);
        _service = new ForecastService(
            engine,
            new MonteCarloForecaster(new SystemRandomSource(seed: 42)),
            new ReconciledForecaster(new SystemRandomSource(seed: 42)),
            new SprintCutLineForecaster(new SystemRandomSource(seed: 42)),
            new CycleTimePointEstimator(),
            _clock);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static IssueKey Key => IssueKey.Parse("PROJ-1");

    /// <summary>Plenty of clean history, so any low confidence must come from the questions, not the data.</summary>
    private async Task SeedAsync(params OpenQuestion[] questions)
    {
        var history = Enumerable.Range(0, 12)
            .Select(i => new FlowSample
            {
                Key = IssueKey.Parse($"PROJ-{100 + i}"),
                Summary = $"old {i}",
                Resolved = Epoch.AddDays(i * 7),
                CycleTime = TimeSpan.FromDays(2),
            })
            .ToList();

        await _store.SaveAsync(new EpicState
        {
            EpicKey = Key,
            Phase = Phase.StoriesAccepted,
            Ticket = new Ticket { Key = Key, Summary = "Epic under test", Description = "Scope questions." },
            SimilarWork = history,
            Stories = new[] { "S1", "S2", "S3" }
                .Select(id => new Story { Id = id, Title = id, SizeFlag = SizeFlag.Ok, Accepted = true })
                .ToList(),
            Questions = questions.ToList(),
            CreatedAt = Epoch,
            UpdatedAt = Epoch,
        });
    }

    [Fact]
    public async Task Unresolved_epic_scope_question_lowers_confidence_and_adds_a_caveat()
    {
        await SeedAsync(new OpenQuestion { Id = "Q1", Question = "Is this one epic or two?" });

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.True(state.Forecast!.LowConfidence);
        Assert.Contains(state.Forecast.Caveats, c => c.Contains("epic-scope question", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Resolved_questions_do_not_affect_the_forecast()
    {
        await SeedAsync(new OpenQuestion
        {
            Id = "Q1", Question = "Is this one epic or two?", Resolved = true, Answer = "One.",
        });

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.DoesNotContain(state.Forecast!.Caveats, c => c.Contains("epic-scope question", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Story_scoped_questions_do_not_touch_the_forecast()
    {
        // These already block their own story at acceptance; double-counting them here would punish the
        // forecast for detail-level doubt that can't change how many stories there are.
        await SeedAsync(new OpenQuestion { Id = "Q1", Question = "Which mail provider?", StoryId = "S1" });

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.DoesNotContain(state.Forecast!.Caveats, c => c.Contains("epic-scope question", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_auto_repos_question_does_not_degrade_the_forecast()
    {
        // Not knowing where the code lives is a hand-off gap, not a scope gap — it cannot change the story
        // count, so it must not cry wolf on every forecast where repos weren't recorded.
        await SeedAsync(new OpenQuestion
        {
            Id = "Q-repos", Question = "Which repositories does this epic touch?", AffectsScope = false,
        });

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.DoesNotContain(state.Forecast!.Caveats, c => c.Contains("epic-scope question", StringComparison.Ordinal));
    }

    [Fact]
    public async Task How_many_mode_is_degraded_too()
    {
        await SeedAsync(new OpenQuestion { Id = "Q1", Question = "Is the migration in scope?" });

        var state = await _service.ForecastAsync(Key, new ForecastRequest
        {
            Mode = ForecastMode.HowMany,
            StartDate = Epoch,
            TargetDate = Epoch.AddDays(30),
        });

        Assert.True(state.Forecast!.LowConfidence);
        Assert.Contains(state.Forecast.Caveats, c => c.Contains("epic-scope question", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Caveat_counts_only_the_open_scope_questions()
    {
        await SeedAsync(
            new OpenQuestion { Id = "Q1", Question = "One epic or two?" },
            new OpenQuestion { Id = "Q2", Question = "Migration in scope?" },
            new OpenQuestion { Id = "Q3", Question = "Answered already", Resolved = true },
            new OpenQuestion { Id = "Q4", Question = "Story detail", StoryId = "S2" },
            new OpenQuestion { Id = "Q-repos", Question = "Which repos?", AffectsScope = false });

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.Contains(state.Forecast!.Caveats, c => c.StartsWith("2 epic-scope question", StringComparison.Ordinal));
    }
}
