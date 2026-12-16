using System.Text;
using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;
using Sashimi.Core.Planning;
using Sashimi.Core.Settings;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Forecasting;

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
    private readonly ReconciledForecaster _reconciled;
    private readonly SprintCutLineForecaster _sprintCutLine;
    private readonly CycleTimePointEstimator _points;
    private readonly IClock _clock;
    private readonly IReferenceClassProvider? _referenceClass;
    private readonly ISashimiSettings? _settings;

    public ForecastService(
        IWorkflowEngine engine,
        IForecaster forecaster,
        ReconciledForecaster reconciled,
        SprintCutLineForecaster sprintCutLine,
        CycleTimePointEstimator points,
        IClock? clock = null,
        IReferenceClassProvider? referenceClass = null,
        ISashimiSettings? settings = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _forecaster = forecaster ?? throw new ArgumentNullException(nameof(forecaster));
        _reconciled = reconciled ?? throw new ArgumentNullException(nameof(reconciled));
        _sprintCutLine = sprintCutLine ?? throw new ArgumentNullException(nameof(sprintCutLine));
        _points = points ?? throw new ArgumentNullException(nameof(points));
        _clock = clock ?? SystemClock.Instance;
        _referenceClass = referenceClass;
        _settings = settings;
    }

    public async Task<EpicState> ForecastAsync(
        IssueKey key, ForecastRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        RequireForecasting();

        var state = await _engine.ResumeAsync(key, cancellationToken).ConfigureAwait(false);
        var startDate = request.StartDate ?? _clock.UtcNow;

        // "how many by a date" keeps the plain Monte Carlo; the method's headline "when" forecast runs the
        // reconciled inside+outside single Monte Carlo over recent-window throughput.
        if (request.Mode == ForecastMode.HowMany)
        {
            var howMany = _forecaster.Forecast(new ForecastInput
            {
                RemainingStories = state.Stories.Count,
                History = state.SimilarWork,
                Mode = ForecastMode.HowMany,
                StartDate = startDate,
                TargetDate = request.TargetDate,
                Iterations = request.Iterations,
                ConfidenceLevels = request.ConfidenceLevels,
            }) with { GeneratedAt = _clock.UtcNow };

            howMany = WithScopeQuestionCaveat(howMany, state);

            return await _engine.AdvanceToAtLeastAsync(
                key, Phase.Forecasted, s => s with { Forecast = howMany }, cancellationToken).ConfigureAwait(false);
        }

        // Step 1 — measure the team's throughput from a recent (3–6 month) window, with a sufficiency verdict.
        var throughput = TeamThroughputAnalyzer.Analyze(state.SimilarWork, _clock.UtcNow);

        // Step 2 — the outside view: how many stories comparable past epics actually needed.
        var referenceCounts = await ReferenceClassCountsAsync(state, cancellationToken).ConfigureAwait(false);

        // Step 3 — one reconciled Monte Carlo (inside + outside), and where a sprint likely cuts off.
        var (forecast, reconciliation) = _reconciled.Forecast(
            state.Stories.Count, referenceCounts, throughput, startDate, request.Iterations, request.ConfidenceLevels);
        var cutLine = _sprintCutLine.Compute(throughput);

        // Surface the cut-line alongside the reconciliation + data-sufficiency notes the forecaster already
        // packed into Caveats, so every exporter and the Markdown mirror show it with no extra plumbing.
        forecast = WithScopeQuestionCaveat(
            forecast with
            {
                GeneratedAt = _clock.UtcNow,
                Caveats = [.. forecast.Caveats, cutLine.Summary],
            },
            state);

        return await _engine.AdvanceToAtLeastAsync(
            key,
            Phase.Forecasted,
            s => s with
            {
                Forecast = forecast,
                Throughput = throughput,
                Reconciliation = reconciliation,
                SprintCutLine = cutLine,
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Degrades the forecast while epic-scope questions are open. Story-scoped questions already block
    /// their own story at acceptance; epic-scoped ones deliberately block nothing (that would be
    /// paralysing) and so, until now, reached nobody. The forecast is where they belong: they threaten the
    /// story count, and the count is all the forecast has.
    /// </summary>
    private static Forecast WithScopeQuestionCaveat(Forecast forecast, EpicState state)
    {
        var unresolved = state.Questions.Count(q => q.StoryId is null && !q.Resolved && q.AffectsScope);
        if (unresolved == 0)
        {
            return forecast;
        }

        return forecast with
        {
            LowConfidence = true,
            Caveats = [.. forecast.Caveats, ForecastDataQuality.ScopeQuestionCaveat(unresolved)],
        };
    }

    /// <summary>
    /// The reference-class scope sample: how many stories comparable completed epics actually needed. Empty
    /// (⇒ pure bottom-up forecast) when no provider is wired, the ticket is unknown, or nothing comparable
    /// exists. This is the outside view the reconciler folds into the single forecast.
    /// </summary>
    private async Task<IReadOnlyList<int>> ReferenceClassCountsAsync(
        EpicState state, CancellationToken cancellationToken)
    {
        if (_referenceClass is null || state.Ticket is not { } ticket)
        {
            return [];
        }

        var criteria = ReferenceClassCriteriaFactory.FromTicket(ticket);
        var comparable = await _referenceClass.FindComparableEpicsAsync(criteria, cancellationToken).ConfigureAwait(false);
        return comparable.Select(e => e.StoryCount).Where(c => c > 0).ToList();
    }

    /// <summary>No settings wired (tests, embedding) means forecasting is allowed; the server always wires them.</summary>
    private void RequireForecasting()
    {
        if (_settings is { ForecastingEnabled: false })
        {
            throw new ForecastingDisabledException();
        }
    }

    public async Task<EpicState> EstimatePointsAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        RequireForecasting();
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

        if (state.Reconciliation is { FlagForHuman: true })
        {
            sb.AppendLine();
            sb.AppendLine("⚠ Inside and outside views disagree on scope — a human should confirm before committing.");
        }

        return sb.ToString();
    }
}
