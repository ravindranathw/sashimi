using NoEstimates.Core.Domain;
using NoEstimates.Core.Export;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Planning;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Cli;

/// <summary>
/// Thin CLI over the same Core services the MCP server uses. Handles the non-LLM-driven commands:
/// begin, status, resume, list, forecast, export. Logic is isolated here (not in Program) so it can be
/// unit-tested against an in-memory store with no console or environment dependency.
/// </summary>
public sealed class CliRunner
{
    private readonly IWorkflowEngine _engine;
    private readonly IForecastService _forecasting;
    private readonly ReportExportService _exporter;
    private readonly string _stateRoot;
    private readonly McpConfigManager _mcpConfig;

    public CliRunner(
        IWorkflowEngine engine,
        IForecastService forecasting,
        ReportExportService exporter,
        string stateRoot,
        McpConfigManager? mcpConfig = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _forecasting = forecasting ?? throw new ArgumentNullException(nameof(forecasting));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
        _stateRoot = stateRoot;
        _mcpConfig = mcpConfig ?? new McpConfigManager();
    }

    public async Task<int> RunAsync(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintUsage(output);
            return args.Length == 0 ? 2 : 0;
        }

        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "begin" => await BeginAsync(args, output),
                "status" => await StatusAsync(args, output),
                "resume" => await ResumeAsync(args, output),
                "list" => await ListAsync(output),
                "forecast" => await ForecastAsync(args, output),
                "export" => await ExportAsync(args, output),
                "switch-backlog" => await SwitchBacklogAsync(args, output, error),
                "restart" => _mcpConfig.Restart(output, error),
                "stop" => _mcpConfig.Restart(output, error),
                _ => Unknown(args[0], error),
            };
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or EpicNotFoundException
            or InvalidPhaseTransitionException or EstimatesDisabledException or StoryNotReadyException
            or IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private async Task<int> BeginAsync(string[] args, TextWriter output)
    {
        var key = RequireKey(args);
        var estimates = HasFlag(args, "--estimates");
        var result = await _engine.BeginAsync(key, estimates);
        output.WriteLine(result.Resumed ? $"Resumed {key.Value}." : $"Started planning {key.Value}.");
        PrintState(result.State, output);
        return 0;
    }

    private async Task<int> StatusAsync(string[] args, TextWriter output)
    {
        var key = RequireKey(args);
        var state = await _engine.StatusAsync(key);
        if (state is null)
        {
            output.WriteLine($"No planning run for {key.Value}.");
            return 0;
        }

        PrintState(state, output);
        return 0;
    }

    private async Task<int> ResumeAsync(string[] args, TextWriter output)
    {
        var state = await _engine.ResumeAsync(RequireKey(args));
        PrintState(state, output);
        return 0;
    }

    private async Task<int> ListAsync(TextWriter output)
    {
        var list = await _engine.ListAsync();
        if (list.Count == 0)
        {
            output.WriteLine("No planning runs yet.");
            return 0;
        }

        foreach (var s in list)
        {
            output.WriteLine($"{s.Key.Value,-12} {s.Phase,-22} {s.Summary}");
        }

        return 0;
    }

    private async Task<int> ForecastAsync(string[] args, TextWriter output)
    {
        var key = RequireKey(args);
        var mode = GetOption(args, "--mode") ?? "when";
        var request = new ForecastRequest
        {
            Mode = string.Equals(mode, "howmany", StringComparison.OrdinalIgnoreCase)
                ? ForecastMode.HowMany
                : ForecastMode.When,
            TargetDate = GetOption(args, "--target") is { } t ? DateTimeOffset.Parse(t) : null,
        };

        var state = await _forecasting.ForecastAsync(key, request);
        output.WriteLine(_forecasting.Explain(state));
        return 0;
    }

    private async Task<int> ExportAsync(string[] args, TextWriter output)
    {
        var key = RequireKey(args);
        var format = ParseFormat(GetOption(args, "--format")
            ?? throw new ArgumentException("export requires --format md|txt|docx|xlsx."));
        var state = await _engine.ResumeAsync(key);
        var path = GetOption(args, "--out") ?? _exporter.DefaultPath(_stateRoot, state, format);
        var written = await _exporter.ExportToFileAsync(state, format, path);
        output.WriteLine($"Exported {key.Value} to {written}");
        return 0;
    }

    private async Task<int> SwitchBacklogAsync(string[] args, TextWriter output, TextWriter error)
    {
        var file = args.Skip(1).FirstOrDefault(a => !a.StartsWith('-'));
        if (file is null)
        {
            error.WriteLine("error: switch-backlog requires a file path, e.g. noestimates switch-backlog C:\\exports\\jira.csv");
            return 1;
        }

        return await _mcpConfig.SwitchBacklogAsync(file, output, error);
    }

    private static int Unknown(string command, TextWriter error)
    {
        error.WriteLine($"error: unknown command '{command}'. Run with --help for usage.");
        return 2;
    }

    private static void PrintState(EpicState state, TextWriter output)
    {
        output.WriteLine($"{state.EpicKey.Value}: {state.Ticket?.Summary}");
        output.WriteLine($"  phase:       {state.Phase}");
        output.WriteLine($"  next:        {state.NextAction}");
        output.WriteLine($"  estimates:   {(state.EstimatesMode ? "on" : "off")}");
        if (state.Complexity is { Length: > 0 })
        {
            output.WriteLine($"  complexity:  {state.Complexity}");
        }

        if (state.Stories.Count > 0)
        {
            output.WriteLine($"  stories ({state.Stories.Count}):");
            foreach (var s in state.Stories)
            {
                var points = s.Points is { } p ? $" [{p}pt]" : "";
                var accepted = s.Accepted ? " ✓" : "";
                output.WriteLine($"    {s.Id}: {s.Title} ({s.SizeFlag}){points}{accepted}");
            }
        }

        if (state.Forecast is { } f && f.Percentiles.Count > 0)
        {
            output.WriteLine("  forecast:");
            foreach (var pct in f.Percentiles)
            {
                var value = pct.StoryCount is { } c ? $"{c} stories" : $"{pct.WorkingDays} working days";
                output.WriteLine($"    P{pct.Level}: {value}");
            }
        }
    }

    private static void PrintUsage(TextWriter output)
    {
        output.WriteLine("Usage:");
        output.WriteLine("  noestimates begin <KEY> [--estimates]");
        output.WriteLine("  noestimates status <KEY>");
        output.WriteLine("  noestimates resume <KEY>");
        output.WriteLine("  noestimates list");
        output.WriteLine("  noestimates forecast <KEY> [--mode when|howmany] [--target <ISO date>]");
        output.WriteLine("  noestimates export <KEY> --format md|txt|docx|xlsx [--out <path>]");
        output.WriteLine("  noestimates switch-backlog <file.csv|file.xlsx>");
        output.WriteLine("  noestimates restart");
        output.WriteLine("  noestimates stop");
        output.WriteLine();
        output.WriteLine("Add --backlog <file.xlsx> to read tickets from a downloaded Jira backlog export");
        output.WriteLine("instead of a live Rovo connection (no Atlassian token required).");
        output.WriteLine();
        output.WriteLine("switch-backlog points the VS Code MCP server (registered by install.ps1) at a new");
        output.WriteLine("backlog file, stopping the running server first so it releases the old file (it");
        output.WriteLine("relaunches automatically on the next tool call). 'restart'/'stop' just bounce the");
        output.WriteLine("running server process on their own — same effect, no config change.");
        output.WriteLine();
        output.WriteLine("Story slicing and three-amigos refinement are driven by an MCP host agent.");
    }

    private static bool IsHelp(string arg) => arg is "--help" or "-h" or "help";

    private static IssueKey RequireKey(string[] args)
    {
        var positional = args.Skip(1).FirstOrDefault(a => !a.StartsWith('-'));
        if (positional is null)
        {
            throw new ArgumentException("an issue key is required, e.g. PROJ-123.");
        }

        return IssueKey.Parse(positional);
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static ReportFormat ParseFormat(string format) => format.ToLowerInvariant() switch
    {
        "md" or "markdown" => ReportFormat.Markdown,
        "txt" or "text" => ReportFormat.PlainText,
        "docx" or "word" => ReportFormat.Word,
        "xlsx" or "excel" => ReportFormat.Excel,
        _ => throw new ArgumentException($"unknown format '{format}'. Use md, txt, docx, or xlsx."),
    };
}
