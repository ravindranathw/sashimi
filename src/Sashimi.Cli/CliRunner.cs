using Sashimi.Core.Settings;
using Sashimi.Core.Domain;
using Sashimi.Core.Export;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Persistence;
using Sashimi.Core.Planning;
using Sashimi.Core.Workflow;

namespace Sashimi.Cli;

/// <summary>
/// Thin CLI over the same Core services the MCP server uses. Handles the commands that read and manage
/// plans, and hands questions and slicing to <see cref="AssistantCommands"/>. Logic is isolated here (not in Program) so it can be
/// unit-tested against an in-memory store with no console or environment dependency.
/// </summary>
public sealed class CliRunner
{
    private readonly IWorkflowEngine _engine;
    private readonly IForecastService _forecasting;
    private readonly ReportExportService _exporter;
    private readonly string _stateRoot;
    private readonly McpConfigManager _mcpConfig;

    private readonly AssistantCommands? _assistant;

    public CliRunner(
        IWorkflowEngine engine,
        IForecastService forecasting,
        ReportExportService exporter,
        string stateRoot,
        McpConfigManager? mcpConfig = null,
        AssistantCommands? assistant = null)
    {
        _assistant = assistant;
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _forecasting = forecasting ?? throw new ArgumentNullException(nameof(forecasting));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
        _stateRoot = stateRoot;
        _mcpConfig = mcpConfig ?? new McpConfigManager();
    }

    public void NewConversation() => _assistant?.NewConversation();

    public async Task<int> RunAsync(
        string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken = default)
    {
        if (args.Length == 0 || IsHelp(args[0]))
        {
            PrintUsage(output);
            return args.Length == 0 ? 2 : 0;
        }

        try
        {
            var command = args[0].ToLowerInvariant();
            if (command is "ask" or "slice" or "agent" or "health" or "pull" or "persona" && _assistant is null)
            {
                error.WriteLine($"error: '{command}' is not available here.");
                return 1;
            }

            return command switch
            {
                "dashboard" => await Dashboard.PrintAsync(_engine, _stateRoot, output),
                "health" => await _assistant!.HealthAsync(output, cancellationToken),
                "agent" => _assistant!.Agent(args, output),
                "persona" => _assistant!.ChoosePersona(args, output),
                "ask" => await _assistant!.AskAsync(args, output, error, cancellationToken),
                "slice" => await _assistant!.SliceAsync(args, output, cancellationToken),
                "pull" => await _assistant!.PullAsync(args, output, error, cancellationToken),
                "begin" => await BeginAsync(args, output),
                "status" => await StatusAsync(args, output),
                "resume" => await ResumeAsync(args, output),
                "list" => await ListAsync(output),
                "forecast" => await ForecastAsync(args, output),
                "export" => await ExportAsync(args, output),
                "switch-backlog" => await SwitchBacklogAsync(args, output, error),
                "config" => await ConfigAsync(args, output, error),
                "restart" => _mcpConfig.Restart(output, error),
                "stop" => _mcpConfig.Restart(output, error),
                _ => Unknown(args[0], error),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            error.WriteLine("cancelled.");
            return 130;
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
            error.WriteLine("error: switch-backlog requires a file path, e.g. sashimi switch-backlog C:\\exports\\jira.csv");
            return 1;
        }

        return await _mcpConfig.SwitchBacklogAsync(file, output, error);
    }

    private async Task<int> ConfigAsync(string[] args, TextWriter output, TextWriter error)
    {
        var sub = args.Skip(1).FirstOrDefault();
        switch (sub?.ToLowerInvariant())
        {
            case "list":
            case null:
                output.WriteLine($"{"FORECASTING",-24} {(new FileSashimiSettings(_stateRoot).ForecastingEnabled ? "on" : "off")}");
                return _mcpConfig.ConfigList(output, error);

            case "get":
                var getKey = args.Skip(2).FirstOrDefault();
                if (getKey is null)
                {
                    error.WriteLine("error: config get requires a key, e.g. sashimi config get SASHIMI_STATE_ROOT");
                    return 1;
                }

                if (IsForecastingKey(getKey))
                {
                    output.WriteLine(new FileSashimiSettings(_stateRoot).ForecastingEnabled ? "on" : "off");
                    return 0;
                }

                return _mcpConfig.ConfigGet(getKey, output, error);

            case "set":
                var setArgs = args.Skip(2).ToArray();
                if (setArgs is ["ATLASSIAN_API_TOKEN"] && !Console.IsInputRedirected)
                {
                    // Typed hidden, so it stays out of shell history and the process list.
                    setArgs = [setArgs[0], ReadHidden("Atlassian API token: ", output)];
                }

                if (setArgs.Length < 2 || setArgs[1].Length == 0)
                {
                    error.WriteLine("error: config set requires a key and a value, e.g. sashimi config set SASHIMI_DRAFT_PREFIX FOO");
                    return 1;
                }

                if (IsForecastingKey(setArgs[0]))
                {
                    if (!FileSashimiSettings.TryParseSwitch(setArgs[1], out var forecasting))
                    {
                        error.WriteLine("error: FORECASTING takes on or off, e.g. sashimi config set FORECASTING on");
                        return 1;
                    }

                    // Read on every call by the server, so there is nothing to restart.
                    await new FileSashimiSettings(_stateRoot).SetForecastingAsync(forecasting);
                    output.WriteLine($"Forecasting is now {(forecasting ? "on" : "off")}.");
                    return 0;
                }

                return await _mcpConfig.ConfigSetAsync(setArgs[0], setArgs[1], output, error);

            case "unset":
                var unsetKey = args.Skip(2).FirstOrDefault();
                if (unsetKey is null)
                {
                    error.WriteLine("error: config unset requires a key, e.g. sashimi config unset SASHIMI_DRAFT_PREFIX");
                    return 1;
                }

                return await _mcpConfig.ConfigUnsetAsync(unsetKey, output, error);

            default:
                error.WriteLine($"error: unknown config subcommand '{sub}'. Use list, get, set, or unset.");
                return 2;
        }
    }

    private static bool IsForecastingKey(string key) =>
        string.Equals(key, "FORECASTING", StringComparison.OrdinalIgnoreCase);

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
        output.WriteLine("  sashimi begin <KEY> [--estimates]");
        output.WriteLine("  sashimi status <KEY>");
        output.WriteLine("  sashimi resume <KEY>");
        output.WriteLine("  sashimi list");
        output.WriteLine("  sashimi forecast <KEY> [--mode when|howmany] [--target <ISO date>]");
        output.WriteLine("  sashimi export <KEY> --format md|txt|docx|xlsx [--out <path>]");
        output.WriteLine("  sashimi switch-backlog <file.csv|file.xlsx>");
        output.WriteLine("  sashimi config list");
        output.WriteLine("  sashimi config get <KEY>");
        output.WriteLine("  sashimi config set <KEY> <VALUE>");
        output.WriteLine("  sashimi config unset <KEY>");
        output.WriteLine("  sashimi restart");
        output.WriteLine("  sashimi stop");
        output.WriteLine("  sashimi dashboard");
        output.WriteLine("  sashimi health");
        output.WriteLine("  sashimi ask <question> [--agent claude|copilot]");
        output.WriteLine("  sashimi agent [claude|copilot]");
        output.WriteLine("  sashimi persona [samurai|plain]");
        output.WriteLine("  sashimi slice <KEY> [--repo <dir>] [--doc <file>] [--url <link>] [--note <text>]");
        output.WriteLine("                [--agent claude|copilot] [--estimates]");
        output.WriteLine("  sashimi pull <PROJECT> [--months <n>] [--jql <query>] [--out <file.csv>] [--use]");
        output.WriteLine();
        output.WriteLine("Run 'sashimi' alone for a prompt where anything that is not a command is a question");
        output.WriteLine("for Claude or Copilot. Commands may start with '/' (/dashboard, /health, /new, /exit).");
        output.WriteLine();
        output.WriteLine("Add --backlog <file.xlsx> to read tickets from a downloaded Jira backlog export");
        output.WriteLine("instead of a live Rovo connection (no Atlassian token required).");
        output.WriteLine();
        output.WriteLine("switch-backlog points the VS Code MCP server (registered by install.ps1) at a new");
        output.WriteLine("backlog file, stopping the running server first so it releases the old file (it");
        output.WriteLine("relaunches automatically on the next tool call). 'restart'/'stop' just bounce the");
        output.WriteLine("running server process on their own — same effect, no config change.");
        output.WriteLine();
        output.WriteLine("config edits the same registered server's environment directly (SASHIMI_STATE_ROOT,");
        output.WriteLine("SASHIMI_TICKET_SOURCE, SASHIMI_BACKLOG_FILE, SASHIMI_DRAFT_PREFIX,");
        output.WriteLine("SASHIMI_AUTHORED_BACKLOG, ROVO_AUTH_MODE, ROVO_TRANSPORT, ROVO_ENDPOINT,");
        output.WriteLine("ROVO_CLOUD_ID, ATLASSIAN_API_TOKEN, ATLASSIAN_USER_EMAIL) and restarts the server so");
        output.WriteLine("the change takes effect. Requires install.ps1/install-lite.ps1 to have run first.");
        output.WriteLine();
        output.WriteLine("Questions are read-only. Slicing and three-amigos refinement happen in the agent that");
        output.WriteLine("'slice' opens, or in any other MCP host.");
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

    private static string ReadHidden(string prompt, TextWriter output)
    {
        output.Write(prompt);
        var value = new System.Text.StringBuilder();
        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                {
                    value.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                value.Append(key.KeyChar);
            }
        }

        output.WriteLine();
        return value.ToString().Trim();
    }
}
