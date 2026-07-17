using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;

namespace NoEstimates.Core.Tests.Forecasting;

public class ReconciledForecasterTests
{
    private static readonly DateTimeOffset Epoch = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>A steady 1-story-per-week throughput profile (single non-idle bucket).</summary>
    private static ThroughputProfile Steady => new()
    {
        WeeklyThroughput = [1],
        MeanPerWeek = 1.0,
        SampleCount = 20,
        WindowDays = 140,
        Sufficiency = DataSufficiency.Sufficient,
    };

    // ---- ScopeReconciler ----

    [Fact]
    public void Reconcile_with_no_reference_class_anchors_on_bottom_up()
    {
        var r = ScopeReconciler.Reconcile(8, []);

        Assert.Equal(8, r.ReconciledAnchor);
        Assert.False(r.Diverges);
        Assert.False(r.FlagForHuman);
        Assert.Equal(1.0, r.WidenFactor);
    }

    [Fact]
    public void Reconcile_agrees_when_bottom_up_matches_reference_class()
    {
        var r = ScopeReconciler.Reconcile(8, [7, 8, 9]);

        Assert.Equal(8, r.ReconciledAnchor);
        Assert.False(r.Diverges);
    }

    [Fact]
    public void Reconcile_diverges_pulls_anchor_toward_geometric_mean_and_flags_human()
    {
        var r = ScopeReconciler.Reconcile(7, [10, 20, 30]); // median 20, ratio 20/7 ≈ 2.86

        Assert.True(r.Diverges);
        Assert.True(r.FlagForHuman);
        Assert.Equal(12, r.ReconciledAnchor);          // round(sqrt(7*20)) = round(11.83)
        Assert.True(r.WidenFactor > 1.0);
        Assert.Contains("disagreement", r.Summary, StringComparison.OrdinalIgnoreCase);
    }

    // ---- ReconciledForecaster ----

    [Fact]
    public void Agreeing_scope_with_steady_throughput_is_deterministic()
    {
        // Anchor 5, reference class all == 5 (relative 1.0), 1 story/week → always exactly 5 weeks.
        var forecaster = new ReconciledForecaster(new SystemRandomSource(seed: 123));

        var (forecast, rec) = forecaster.Forecast(5, [5, 5, 5], Steady, Epoch, iterations: 500);

        Assert.False(rec.Diverges);
        Assert.Equal(3, forecast.Percentiles.Count);
        Assert.All(forecast.Percentiles, p => Assert.Equal(25.0, p.WorkingDays)); // 5 weeks * 5
        Assert.All(forecast.Percentiles, p => Assert.Equal(Epoch.AddDays(35), p.Date));
    }

    [Fact]
    public void No_reference_class_forecasts_bottom_up_scope()
    {
        var forecaster = new ReconciledForecaster(new SystemRandomSource(seed: 1));

        var (forecast, rec) = forecaster.Forecast(4, [], Steady, Epoch, iterations: 500);

        Assert.Equal(4, rec.ReconciledAnchor);
        Assert.All(forecast.Percentiles, p => Assert.Equal(20.0, p.WorkingDays)); // 4 weeks * 5
        Assert.Contains(forecast.Caveats, c => c.Contains("bottom-up", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Divergent_scope_is_low_confidence_and_forecasts_a_larger_scope()
    {
        var forecaster = new ReconciledForecaster(new SystemRandomSource(seed: 42));

        var (forecast, rec) = forecaster.Forecast(7, [10, 20, 30], Steady, Epoch, iterations: 2000);

        Assert.True(rec.Diverges);
        Assert.True(forecast.LowConfidence);
        // Reconciled scope (~12) is larger than the bottom-up 7 → P50 exceeds 7 weeks of working days.
        var p50 = forecast.Percentiles.Single(p => p.Level == 50).WorkingDays!.Value;
        Assert.True(p50 > 35.0, $"expected reconciled P50 > 35 wd, got {p50}");
    }

    [Fact]
    public void Percentiles_are_monotonic_with_bursty_throughput()
    {
        var bursty = new ThroughputProfile
        {
            WeeklyThroughput = [0, 0, 8, 0, 0, 4, 0, 1, 0, 0], // idle-heavy, spiky
            MeanPerWeek = 1.3,
            SampleCount = 13,
            WindowDays = 70,
            Sufficiency = DataSufficiency.Sufficient,
            Bursty = true,
        };
        var forecaster = new ReconciledForecaster(new SystemRandomSource(seed: 7));

        var (forecast, _) = forecaster.Forecast(6, [5, 6, 7], bursty, Epoch, iterations: 3000);

        var byLevel = forecast.Percentiles.ToDictionary(p => p.Level, p => p.WorkingDays!.Value);
        Assert.True(byLevel[50] <= byLevel[85]);
        Assert.True(byLevel[85] <= byLevel[95]);
        Assert.True(forecast.LowConfidence); // bursty ⇒ low confidence
    }

    [Fact]
    public void Thin_sample_widens_the_upper_tail_but_not_the_median()
    {
        var weekly = new[] { 0, 1, 2 }; // varied pace, so the outcome distribution has a real tail
        ThroughputProfile Profile(double widen) => new()
        {
            WeeklyThroughput = weekly,
            MeanPerWeek = 1.0,
            SampleCount = 6,
            WindowDays = 183,
            Sufficiency = DataSufficiency.Sufficient,
            SampleWidenFactor = widen,
        };

        // Same seed + same throughput ⇒ identical raw simulation; only the widen factor differs.
        var narrow = new ReconciledForecaster(new SystemRandomSource(seed: 99))
            .Forecast(12, [], Profile(1.0), Epoch, iterations: 5000).Forecast;
        var widened = new ReconciledForecaster(new SystemRandomSource(seed: 99))
            .Forecast(12, [], Profile(1.5), Epoch, iterations: 5000).Forecast;

        double Wd(Forecast f, int level) => f.Percentiles.Single(p => p.Level == level).WorkingDays!.Value;

        Assert.Equal(Wd(narrow, 50), Wd(widened, 50));   // the P50 anchor is unchanged
        Assert.True(Wd(widened, 95) > Wd(narrow, 95));   // the upper tail is pushed later
        Assert.True(Wd(widened, 85) >= Wd(narrow, 85));
        Assert.True(widened.LowConfidence);              // a thin sample is flagged low-confidence
    }

    [Fact]
    public void No_usable_throughput_yields_no_percentiles()
    {
        var empty = new ThroughputProfile { Sufficiency = DataSufficiency.Insufficient };
        var forecaster = new ReconciledForecaster(new SystemRandomSource(seed: 1));

        var (forecast, _) = forecaster.Forecast(5, [5], empty, Epoch);

        Assert.Empty(forecast.Percentiles);
        Assert.True(forecast.LowConfidence);
    }
}
