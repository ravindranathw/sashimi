using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol.Server;
using Sashimi.Core.Domain;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Settings;
using Sashimi.Core.Workflow;

namespace Sashimi.Mcp.Tools;

/// <summary>Forecasting tools: probabilistic forecast, optional points, and a narrative explanation.</summary>
[McpServerToolType]
public static class ForecastTools
{
    [McpServerTool(Name = "sashimi_set_forecasting")]
    [Description("Switch forecasting on or off for every epic. It is OFF by default, and slicing never needs it. " +
                 "Before enabling, ASK the user \"Do you want me to forecast this too?\" and pass userAgreed:true " +
                 "only if they said yes. Turning it off needs no question.")]
    public static async Task<object> SetForecastingAsync(
        ISashimiSettings settings,
        McpServer server,
        [Description("true to allow forecasts, false to switch them off.")] bool enabled,
        [Description("true only if the user said yes to forecasting in this conversation.")] bool userAgreed = false,
        CancellationToken cancellationToken = default)
    {
        if (enabled && !settings.ForecastingEnabled
            && !await HumanConfirmation.AskYesNoAsync(
                server, "Allow sashimi to produce forecasts?", userAgreed, cancellationToken).ConfigureAwait(false))
        {
            throw new ModelContextProtocol.McpException(
                "Forecasting stays off: the user has not agreed. Ask them first, then call again with userAgreed:true.");
        }

        await settings.SetForecastingAsync(enabled, cancellationToken).ConfigureAwait(false);
        return new { forecastingEnabled = settings.ForecastingEnabled };
    }

    [McpServerTool(Name = "sashimi_forecast")]
    [Description("Only when forecasting is on (see sashimi_set_forecasting; ask the user first). Produce an empirical, probabilistic forecast (P50/P85/P95) from story-count throughput " +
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

    [McpServerTool(Name = "sashimi_estimate_points")]
    [Description("Assign 1-3 points per story from cycle-time percentiles. Only valid when the run is in " +
                 "estimates mode; refuses otherwise. Never emits hours.")]
    public static async Task<StateView> EstimatePointsAsync(
        IForecastService forecasting,
        string issueKey,
        CancellationToken cancellationToken = default) =>
        StateView.FromState(await forecasting
            .EstimatePointsAsync(IssueKey.Parse(issueKey), cancellationToken).ConfigureAwait(false));

    [McpServerTool(Name = "sashimi_forecast_explain")]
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
