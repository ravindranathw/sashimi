using System.Text;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Planning;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Forecasting;

/// <summary>Thrown when points are requested but the run is not in estimates mode.</summary>
public sealed class EstimatesDisabledException : Exception
{
    public EstimatesDisabledException(IssueKey key)
        : base($"Points were requested for {key.Value} but estimates mode is off. " +
               "Start the run with estimatesMode=true to opt in (1–3 points per story; never hours).")
    {
    }
}

/// <summary>Parameters for a forecast run.</summary>
public sealed record ForecastRequest
{
    public ForecastMode Mode { get; init; } = ForecastMode.When;

    public DateTimeOffset? StartDate { get; init; }

    public DateTimeOffset? TargetDate { get; init; }

    public int Iterations { get; init; } = 10_000;

    public IReadOnlyList<int> ConfidenceLevels { get; init; } = [50, 85, 95];
}

/// <summary>Forecasting + optional points over the workflow. Never produces hour estimates.</summary>
public interface IForecastService
{
    Task<EpicState> ForecastAsync(IssueKey key, ForecastRequest request, CancellationToken cancellationToken = default);

    Task<EpicState> EstimatePointsAsync(IssueKey key, CancellationToken cancellationToken = default);

    /// <summary>Human-readable explanation of the stored forecast (percentiles, assumptions, caveats).</summary>
    string Explain(EpicState state);
}

/// <inheritdoc />
public sealed class ForecastService : IForecastService
{
    private readonly IWorkflowEngine _engine;
    private readonly IForecaster _forecaster;
    private readonly CycleTimePointEstimator _points;
    private readonly IClock _clock;
    private readonly IReferenceClassProvider? _referenceClass;
    private readonly ReferenceClassForecaster? _referenceClassForecaster;

    public ForecastService(
        IWorkflowEngine engine,
        IForecaster forecaster,
        CycleTimePointEstimator points,
        IClock? clock = null,
        IReferenceClassProvider? referenceClass = null,
        ReferenceClassForecaster? referenceClassForecaster = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _forecaster = forecaster ?? throw new ArgumentNullException(nameof(forecaster));
        _points = points ?? throw new ArgumentNullException(nameof(points));
        _clock = clock ?? SystemClock.Instance;
        _referenceClass = referenceClass;
        _referenceClassForecaster = referenceClassForecaster;
    }

    public async Task<EpicState> ForecastAsync(
        IssueKey key, ForecastRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var state = await _engine.ResumeAsync(key, cancellationToken).ConfigureAwait(false);

        var input = new ForecastInput
        {
            RemainingStories = state.Stories.Count,
            History = state.SimilarWork,
            Mode = request.Mode,
            StartDate = request.StartDate ?? _clock.UtcNow,
            TargetDate = request.TargetDate,
            Iterations = request.Iterations,
            ConfidenceLevels = request.ConfidenceLevels,
        };

        var forecast = _forecaster.Forecast(input) with { GeneratedAt = _clock.UtcNow };

        var (outside, divergence) = await ComputeOutsideViewAsync(state, request, forecast, cancellationToken)
            .ConfigureAwait(false);

        return await _engine.AdvanceToAtLeastAsync(
            key,
            Phase.Forecasted,
            s => s with { Forecast = forecast, OutsideForecast = outside, Divergence = divergence },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The reference-class (outside) view: how many stories comparable epics actually needed, run through the
    /// same throughput engine, then compared to the inside view. Skipped — leaving behaviour unchanged — when
    /// no reference-class provider is wired, the mode isn't "when", the ticket is unknown, or no comparable
    /// completed epics exist. Both lenses stay in #NoEstimates currency (story count + throughput).
    /// </summary>
    private async Task<(Forecast? Outside, ForecastDivergence? Divergence)> ComputeOutsideViewAsync(
        EpicState state, ForecastRequest request, Forecast insideView, CancellationToken cancellationToken)
    {
        if (_referenceClass is null || _referenceClassForecaster is null
            || request.Mode != ForecastMode.When || state.Ticket is not { } ticket)
        {
            return (null, null);
        }

        var criteria = ReferenceClassCriteriaFactory.FromTicket(ticket);
        var comparable = await _referenceClass.FindComparableEpicsAsync(criteria, cancellationToken).ConfigureAwait(false);
        if (comparable.Count == 0)
        {
            return (null, null);
        }

        var outside = _referenceClassForecaster.Forecast(
            comparable,
            state.SimilarWork,
            request.StartDate ?? _clock.UtcNow,
            request.Iterations,
            request.ConfidenceLevels) with { GeneratedAt = _clock.UtcNow };

        return (outside, ForecastComparer.Compare(insideView, outside));
    }

    public async Task<EpicState> EstimatePointsAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var state = await _engine.ResumeAsync(key, cancellationToken).ConfigureAwait(false);
        if (!state.EstimatesMode)
        {
            throw new EstimatesDisabledException(key);
        }

        return await _engine.AdvanceToAtLeastAsync(
            key,
            Phase.PointsEstimated,
            s => s with
            {
                Stories = s.Stories
                    .Select(story => story with { Points = _points.EstimateStoryPoints(story, s.SimilarWork) })
                    .ToList(),
            },
            cancellationToken).ConfigureAwait(false);
    }

    public string Explain(EpicState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        if (state.Forecast is not { } forecast)
        {
            return "No forecast has been produced yet.";
        }

        var sb = new StringBuilder();
        sb.Append("Forecast for ").Append(state.EpicKey.Value)
            .Append(" — ").Append(forecast.RemainingStoryCount).AppendLine(" story(ies) remaining.");
        sb.Append("Method: empirical (story-count throughput + Monte Carlo). No hour estimates. ");
        if (forecast.ThroughputPerWeek is { } tput)
        {
            sb.Append("Observed throughput ≈ ").Append(tput).Append(" stories/week from ")
                .Append(forecast.SampleSize).Append(" similar past item(s).");
        }

        sb.AppendLine();

        if (forecast.Percentiles.Count == 0)
        {
            sb.AppendLine("Insufficient data to produce percentiles.");
        }

        foreach (var p in forecast.Percentiles)
        {
            sb.Append("  P").Append(p.Level).Append(": ");
            if (forecast.Mode == ForecastMode.HowMany)
            {
                sb.Append(p.StoryCount).Append(" story(ies) by the target date.");
            }
            else
            {
                sb.Append(p.WorkingDays).Append(" working day(s)");
                if (p.Date is { } date)
                {
                    sb.Append(" (≈ ").Append(date.ToString("yyyy-MM-dd")).Append(')');
                }
            }

            sb.AppendLine();
        }

        if (forecast.LowConfidence)
        {
            sb.AppendLine("⚠ Low confidence — read these as a wide range, not a commitment.");
        }

        foreach (var caveat in forecast.Caveats)
        {
            sb.Append("  • ").AppendLine(caveat);
        }

        AppendOutsideView(sb, state);

        return sb.ToString();
    }

    /// <summary>Appends the reference-class (outside) view and the inside-vs-outside divergence, when present.</summary>
    private static void AppendOutsideView(StringBuilder sb, EpicState state)
    {
        if (state.OutsideForecast is not { } outside)
        {
            return;
        }

        sb.AppendLine();
        sb.Append("Outside view (reference class): comparable epics ≈ ")
            .Append(outside.RemainingStoryCount).AppendLine(" story(ies) (median).");

        foreach (var p in outside.Percentiles)
        {
            sb.Append("  P").Append(p.Level).Append(": ").Append(p.WorkingDays).Append(" working day(s)");
            if (p.Date is { } date)
            {
                sb.Append(" (≈ ").Append(date.ToString("yyyy-MM-dd")).Append(')');
            }

            sb.AppendLine();
        }

        foreach (var caveat in outside.Caveats)
        {
            sb.Append("  • ").AppendLine(caveat);
        }

        if (state.Divergence is { } divergence)
        {
            sb.AppendLine();
            sb.AppendLine(divergence.Summary);
        }
    }
}
