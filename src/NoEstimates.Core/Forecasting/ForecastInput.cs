using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Forecasting;

/// <summary>Everything a forecaster needs. Notably absent: any notion of hours.</summary>
public sealed record ForecastInput
{
    public required int RemainingStories { get; init; }

    public IReadOnlyList<FlowSample> History { get; init; } = [];

    public ForecastMode Mode { get; init; } = ForecastMode.When;

    /// <summary>Anchor for projecting completion dates (When mode) / the window start (HowMany mode).</summary>
    public DateTimeOffset? StartDate { get; init; }

    /// <summary>The deadline to count stories against (HowMany mode).</summary>
    public DateTimeOffset? TargetDate { get; init; }

    public int Iterations { get; init; } = 10_000;

    public IReadOnlyList<int> ConfidenceLevels { get; init; } = [50, 85, 95];
}

/// <summary>Produces an empirical <see cref="Forecast"/> from historical flow. Never emits hours.</summary>
public interface IForecaster
{
    Forecast Forecast(ForecastInput input);
}
