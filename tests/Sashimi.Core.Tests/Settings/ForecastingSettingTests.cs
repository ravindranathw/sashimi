using Sashimi.Core.Domain;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Persistence;
using Sashimi.Core.Settings;
using Sashimi.Core.Tests.TestDoubles;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Settings;

public class ForecastingSettingTests : IDisposable
{
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void Forecasting_is_off_by_default()
    {
        Assert.False(new FileSashimiSettings(_root).ForecastingEnabled);
    }

    [Fact]
    public async Task Setting_it_persists_and_can_be_switched_off_again()
    {
        var settings = new FileSashimiSettings(_root);

        await settings.SetForecastingAsync(true);
        Assert.True(new FileSashimiSettings(_root).ForecastingEnabled);

        await settings.SetForecastingAsync(false);
        Assert.False(new FileSashimiSettings(_root).ForecastingEnabled);
    }

    [Fact]
    public void A_corrupt_settings_file_leaves_forecasting_off()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, FileSashimiSettings.FileName), "{ not json");

        Assert.False(new FileSashimiSettings(_root).ForecastingEnabled);
    }

    [Theory]
    [InlineData("on", true, true)]
    [InlineData("YES", true, true)]
    [InlineData("off", true, false)]
    [InlineData("maybe", false, false)]
    public void Switch_words_are_parsed(string text, bool valid, bool expected)
    {
        Assert.Equal(valid, FileSashimiSettings.TryParseSwitch(text, out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    public async Task Forecast_and_points_are_refused_while_forecasting_is_off_and_allowed_once_on()
    {
        var clock = new MutableClock(Epoch);
        var store = new FileSystemWorkStateStore(_root, clock);
        var engine = new WorkflowEngine(store, new FakeIssueTracker(), clock);
        var settings = new FileSashimiSettings(_root);
        var service = new ForecastService(
            engine,
            new MonteCarloForecaster(new SystemRandomSource(seed: 1)),
            new ReconciledForecaster(new SystemRandomSource(seed: 1)),
            new SprintCutLineForecaster(new SystemRandomSource(seed: 1)),
            new CycleTimePointEstimator(),
            clock,
            settings: settings);

        var key = IssueKey.Parse("PROJ-1");
        await store.SaveAsync(new EpicState
        {
            EpicKey = key,
            Phase = Phase.StoriesAccepted,
            Stories = [new Story { Id = "S1", Title = "S1", SizeFlag = SizeFlag.Ok, Accepted = true }],
            CreatedAt = Epoch,
            UpdatedAt = Epoch,
        });

        await Assert.ThrowsAsync<ForecastingDisabledException>(
            () => service.ForecastAsync(key, new ForecastRequest { StartDate = Epoch }));
        await Assert.ThrowsAsync<ForecastingDisabledException>(() => service.EstimatePointsAsync(key));

        await settings.SetForecastingAsync(true);
        var state = await service.ForecastAsync(key, new ForecastRequest { StartDate = Epoch });
        Assert.NotNull(state.Forecast);
    }
}
