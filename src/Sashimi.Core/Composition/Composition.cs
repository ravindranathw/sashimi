using Microsoft.Extensions.DependencyInjection;
using Sashimi.Core.Auth;
using Sashimi.Core.Experts;
using Sashimi.Core.Export;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Persistence;
using Sashimi.Core.Planning;
using Sashimi.Core.Refinement;
using Sashimi.Core.Rovo;
using Sashimi.Core.Settings;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Ticketing.Excel;
using Sashimi.Core.Ticketing.Jira;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Composition;

/// <summary>Wires the full Core object graph shared by the MCP server and the CLI. Rovo connectivity is lazy.</summary>
public static class Composition
{
    public static IServiceCollection AddSashimi(this IServiceCollection services, ServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        services.AddSingleton(options);
        services.AddSingleton(options.Rovo);
        services.AddSingleton<IClock>(SystemClock.Instance);

        // Auth: a real token in API-token mode; otherwise a provider that fails clearly if actually used.
        if (!string.IsNullOrWhiteSpace(options.ApiToken))
        {
            services.AddSingleton<ITokenProvider>(new ApiTokenProvider(options.ApiToken));
        }
        else
        {
            services.AddSingleton<ITokenProvider, MissingTokenProvider>();
        }

        // Rovo client + Jira backend (read-only). Registered even in Excel mode so it stays available,
        // but the Excel registrations below win (last-registered wins for a single-service resolve).
        services.AddSingleton<IRovoClient>(sp =>
            new RovoMcpClient(options.Rovo, sp.GetRequiredService<ITokenProvider>()));
        services.AddSingleton(sp => new JiraRovoGateway(sp.GetRequiredService<IRovoClient>(), options.Rovo));
        services.AddSingleton(sp => new BacklogPuller(sp.GetRequiredService<JiraRovoGateway>()));
        services.AddSingleton<IIssueTracker>(sp => new JiraRovoIssueTracker(sp.GetRequiredService<JiraRovoGateway>()));
        services.AddSingleton<IPastWorkProvider>(sp => new JiraRovoPastWorkProvider(sp.GetRequiredService<JiraRovoGateway>()));

        // Excel backlog backend: read tickets and similar work from a downloaded Jira export, no token needed.
        if (options.Source == TicketSource.Excel)
        {
            services.AddSingleton(_ => new ExcelBacklog(options.BacklogFile, BacklogTableReaderFor(options.BacklogFile)));
            services.AddSingleton<IIssueTracker>(sp => new ExcelBacklogIssueTracker(sp.GetRequiredService<ExcelBacklog>()));
            services.AddSingleton<IPastWorkProvider>(sp =>
                new ExcelBacklogPastWorkProvider(sp.GetRequiredService<ExcelBacklog>(), sp.GetRequiredService<IClock>()));
            // Outside-view reference class from the same backlog. (No Rovo equivalent in v1 — the outside
            // view is simply skipped when this isn't registered, leaving the inside view unchanged.)
            services.AddSingleton<IReferenceClassProvider>(sp =>
                new ExcelReferenceClassProvider(sp.GetRequiredService<ExcelBacklog>()));
        }

        // Persistence + workflow.
        services.AddSingleton<IWorkStateStore>(sp =>
            new FileSystemWorkStateStore(options.StateRoot, sp.GetRequiredService<IClock>()));
        services.AddSingleton<IWorkflowEngine, WorkflowEngine>();

        // Experts: git history + ticket history.
        services.AddSingleton<IGitLogReader, GitCommandLogReader>();
        services.AddSingleton<IExpertFinder>(sp => new ExpertRecommender(
            new GitHistoryExpertFinder(sp.GetRequiredService<IGitLogReader>()),
            new TicketHistoryExpertFinder()));

        // Refinement (authoring front-end): durable sessions, DRAFT-key allocation, and backlog-grounded
        // suggestions over whichever IPastWorkProvider is registered (backlog export or Rovo).
        services.AddSingleton<IRefinementStore>(sp =>
            new FileSystemRefinementStore(options.StateRoot, sp.GetRequiredService<IClock>()));
        // Finalized standalone stories are promoted here — the story counterpart to epics/<key>/epic.json.
        services.AddSingleton<IStoryStore>(_ => new FileSystemStoryStore(options.StateRoot));
        services.AddSingleton<IDraftKeyAllocator>(sp =>
            new FileSystemDraftKeyAllocator(options.StateRoot, options.DraftKeyPrefix, sp.GetRequiredService<IClock>()));
        // Finalized authored items are appended here (a separate, owned file — never the source export).
        services.AddSingleton<IAuthoredBacklogWriter>(sp =>
            new CsvAuthoredBacklogWriter(options.AuthoredBacklogPath, sp.GetRequiredService<IClock>()));
        // Suggestions draw on the primary source (export or Rovo) unioned with the authored backlog, so
        // authored work compounds. The authored provider is tolerant of the file not existing yet.
        services.AddSingleton<IRefinementSuggester>(sp =>
        {
            var authored = new ExcelBacklogPastWorkProvider(
                new ExcelBacklog(options.AuthoredBacklogPath, new CsvBacklogTableReader()),
                sp.GetRequiredService<IClock>());
            var combined = new CompositePastWorkProvider(sp.GetRequiredService<IPastWorkProvider>(), authored);
            return new BacklogRefinementSuggester(combined);
        });
        services.AddSingleton<CycleTimePointEstimator>();
        services.AddSingleton(sp => new RefinementService(
            sp.GetRequiredService<IRefinementStore>(),
            sp.GetRequiredService<IRefinementSuggester>(),
            sp.GetRequiredService<IDraftKeyAllocator>(),
            sp.GetRequiredService<IIssueTracker>(),
            sp.GetRequiredService<IWorkflowEngine>(),
            sp.GetRequiredService<IAuthoredBacklogWriter>(),
            sp.GetRequiredService<IClock>(),
            sp.GetRequiredService<IStoryStore>(),
            sp.GetRequiredService<CycleTimePointEstimator>()));

        // Planning + forecasting.
        services.AddSingleton<ISashimiSettings>(_ => new FileSashimiSettings(options.StateRoot));
        services.AddSingleton<IPlanningService, PlanningService>();
        services.AddSingleton<IForecaster>(_ => new MonteCarloForecaster(new SystemRandomSource()));
        services.AddSingleton(_ => new ReconciledForecaster(new SystemRandomSource()));
        services.AddSingleton(_ => new SprintCutLineForecaster(new SystemRandomSource()));
        // Reference-class provider is resolved optionally (GetService): present in Excel mode, absent for Rovo.
        // When absent the reconciler forecasts bottom-up only (no outside view to fold in).
        services.AddSingleton<IForecastService>(sp => new ForecastService(
            sp.GetRequiredService<IWorkflowEngine>(),
            sp.GetRequiredService<IForecaster>(),
            sp.GetRequiredService<ReconciledForecaster>(),
            sp.GetRequiredService<SprintCutLineForecaster>(),
            sp.GetRequiredService<CycleTimePointEstimator>(),
            sp.GetRequiredService<IClock>(),
            sp.GetService<IReferenceClassProvider>(),
            sp.GetRequiredService<ISashimiSettings>()));

        // Export.
        services.AddSingleton(_ => ReportExportService.CreateDefault());

        return services;
    }

    /// <summary>
    /// Picks the backlog reader by file extension: <c>.csv</c> is parsed as RFC 4180 text, anything else
    /// (typically <c>.xlsx</c>) is read with ClosedXML. A null path defaults to the Excel reader; the
    /// lazy <see cref="ExcelBacklog"/> only surfaces the "no file configured" error when actually used.
    /// </summary>
    private static IBacklogTableReader BacklogTableReaderFor(string? filePath) =>
        filePath is not null && Path.GetExtension(filePath).Equals(".csv", StringComparison.OrdinalIgnoreCase)
            ? new CsvBacklogTableReader()
            : new ClosedXmlBacklogTableReader();
}

/// <summary>Fails with a clear message when a Rovo token is needed but none was configured.</summary>
internal sealed class MissingTokenProvider : ITokenProvider
{
    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException(
            "No Atlassian token configured. Set ATLASSIAN_API_TOKEN (api_token mode) " +
            "or use ROVO_AUTH_MODE=oauth with ROVO_TRANSPORT=mcp-remote.");
}
