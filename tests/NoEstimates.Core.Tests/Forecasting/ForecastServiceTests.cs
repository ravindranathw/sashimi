using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Forecasting;

public class ForecastServiceTests : IDisposable
{
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string _root;
    private readonly MutableClock _clock = new(Epoch);
    private readonly FileSystemWorkStateStore _store;
    private readonly WorkflowEngine _engine;
    private readonly ForecastService _service;

    public ForecastServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));
        _store = new FileSystemWorkStateStore(_root, _clock);
        _engine = new WorkflowEngine(_store, new FakeIssueTracker(), _clock);
        _service = new ForecastService(
            _engine,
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

    private async Task SeedAcceptedAsync(bool estimatesMode)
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

        var stories = new[] { "S1", "S2", "S3" }
            .Select(id => new Story { Id = id, Title = id, SizeFlag = SizeFlag.Ok, Accepted = true })
            .ToList();

        await _store.SaveAsync(new EpicState
        {
            EpicKey = Key,
            Phase = Phase.StoriesAccepted,
            EstimatesMode = estimatesMode,
            Ticket = new Ticket { Key = Key, Summary = "Epic under test", Description = "Reference-class wiring." },
            SimilarWork = history,
            Stories = stories,
            CreatedAt = Epoch,
            UpdatedAt = Epoch,
        });
    }

    [Fact]
    public async Task Forecast_advances_phase_and_stores_percentiles()
    {
        await SeedAcceptedAsync(estimatesMode: false);

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.Equal(Phase.Forecasted, state.Phase);
        Assert.NotNull(state.Forecast);
        Assert.Equal(3, state.Forecast!.Percentiles.Count);
        Assert.Equal(Epoch, state.Forecast.GeneratedAt);
    }

    [Fact]
    public async Task Estimate_points_refuses_when_estimates_mode_is_off()
    {
        await SeedAcceptedAsync(estimatesMode: false);
        await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        await Assert.ThrowsAsync<EstimatesDisabledException>(() => _service.EstimatePointsAsync(Key));
    }

    [Fact]
    public async Task Estimate_points_assigns_one_to_three_when_estimates_mode_is_on()
    {
        await SeedAcceptedAsync(estimatesMode: true);
        await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        var state = await _service.EstimatePointsAsync(Key);

        Assert.Equal(Phase.PointsEstimated, state.Phase);
        Assert.All(state.Stories, s =>
        {
            Assert.NotNull(s.Points);
            Assert.InRange(s.Points!.Value, 1, 3);
        });
    }

    [Fact]
    public async Task Explain_describes_the_forecast_without_hours()
    {
        await SeedAcceptedAsync(estimatesMode: false);
        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        var explanation = _service.Explain(state);

        Assert.Contains("throughput", explanation, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("No hour estimates", explanation, StringComparison.Ordinal);
        Assert.DoesNotContain("hour(s)", explanation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Forecast_without_a_reference_class_provider_is_bottom_up_only()
    {
        await SeedAcceptedAsync(estimatesMode: false);

        var state = await _service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.NotNull(state.Forecast);
        Assert.NotNull(state.Throughput);
        Assert.NotNull(state.SprintCutLine);
        Assert.NotNull(state.Reconciliation);
        Assert.Equal(0, state.Reconciliation!.ReferenceClassSize); // no outside view available
        Assert.False(state.Reconciliation.Diverges);
    }

    [Fact]
    public async Task Forecast_reconciles_inside_and_outside_and_flags_divergence()
    {
        await SeedAcceptedAsync(estimatesMode: false);
        var service = new ForecastService(
            _engine,
            new MonteCarloForecaster(new SystemRandomSource(seed: 42)),
            new ReconciledForecaster(new SystemRandomSource(seed: 42)),
            new SprintCutLineForecaster(new SystemRandomSource(seed: 42)),
            new CycleTimePointEstimator(),
            _clock,
            new FakeReferenceClassProvider(20, 22, 24, 26, 28));

        var state = await service.ForecastAsync(Key, new ForecastRequest { StartDate = Epoch });

        Assert.NotNull(state.Forecast);
        Assert.NotNull(state.Reconciliation);
        Assert.Equal(24, state.Reconciliation!.ReferenceClassMedian); // median of 20,22,24,26,28
        // 3 sliced stories vs a ~24-story reference class → the two views disagree and a human is flagged.
        Assert.True(state.Reconciliation.Diverges);
        Assert.True(state.Reconciliation.FlagForHuman);
        Assert.True(state.Reconciliation.ReconciledAnchor > 3);       // scope pulled toward the reference class
        Assert.True(state.Forecast!.LowConfidence);

        Assert.Contains("disagree", service.Explain(state), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FakeReferenceClassProvider : IReferenceClassProvider
    {
        private readonly IReadOnlyList<EpicOutcome> _epics;

        public FakeReferenceClassProvider(params int[] storyCounts) =>
            _epics = storyCounts
                .Select((c, i) => new EpicOutcome
                {
                    Key = IssueKey.Parse($"REF-{i + 1}"),
                    Summary = $"ref {i}",
                    StoryCount = c,
                })
                .ToList();

        public Task<IReadOnlyList<EpicOutcome>> FindComparableEpicsAsync(
            ReferenceClassCriteria criteria, CancellationToken cancellationToken = default) =>
            Task.FromResult(_epics);
    }
}
