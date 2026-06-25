using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Server;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Mcp.Tools;

/// <summary>Forecasting tools: probabilistic forecast, optional points, and a narrative explanation.</summary>
[McpServerToolType]
public static class ForecastTools
{
    [McpServerTool(Name = "noestimates_forecast")]
    [Description("Produce an empirical, probabilistic forecast (P50/P85/P95) from story-count throughput " +
                 "and a Monte Carlo bootstrap over similar past work. mode: 'when' or 'howmany'. Never hours.")]
    public static async Task<StateView> ForecastAsync(
        IForecastService forecasting,
        string issueKey,
        [Description("'when' (date for all stories) or 'howmany' (stories by targetDate).")] string mode = "when",
        [Description("ISO date anchor for projecting dates; defaults to now.")] string? startDate = null,
        [Description("ISO target date, required for 'howmany'.")] string? targetDate = null,
        int iterations = 10000,
        int[]? confidenceLevels = null,
        CancellationToken cancellationToken = default)
    {
        var request = new ForecastRequest
        {
            Mode = ParseMode(mode),
            StartDate = ParseDate(startDate),
            TargetDate = ParseDate(targetDate),
            Iterations = iterations,
            ConfidenceLevels = confidenceLevels is { Length: > 0 } ? confidenceLevels : [50, 85, 95],
        };
        return StateView.FromState(await forecasting
            .ForecastAsync(IssueKey.Parse(issueKey), request, cancellationToken).ConfigureAwait(false));
    }

    [McpServerTool(Name = "noestimates_estimate_points")]
    [Description("Assign 1-3 points per story from cycle-time percentiles. Only valid when the run is in " +
                 "estimates mode; refuses otherwise. Never emits hours.")]
    public static async Task<StateView> EstimatePointsAsync(
        IForecastService forecasting,
        string issueKey,
        CancellationToken cancellationToken = default) =>
        StateView.FromState(await forecasting
            .EstimatePointsAsync(IssueKey.Parse(issueKey), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "noestimates_forecast_explain")]
    [Description("Explain the stored forecast in prose: method, throughput, percentiles, and data-quality " +
                 "caveats. Presents a range, not a single date.")]
    public static async Task<string> ExplainAsync(
        IForecastService forecasting,
        IWorkflowEngine engine,
        string issueKey,
        CancellationToken cancellationToken = default)
    {
        var state = await engine.ResumeAsync(IssueKey.Parse(issueKey), cancellationToken).ConfigureAwait(false);
        return forecasting.Explain(state);
    }

    private static ForecastMode ParseMode(string mode) => mode.ToLowerInvariant() switch
    {
        "when" => ForecastMode.When,
        "howmany" or "how_many" => ForecastMode.HowMany,
        _ => throw new ArgumentException($"Unknown mode '{mode}'. Use 'when' or 'howmany'."),
    };

    private static DateTimeOffset? ParseDate(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
}
