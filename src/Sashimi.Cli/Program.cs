using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Sashimi.Core.Composition;
using Sashimi.Core.Export;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Workflow;
using Sashimi.Cli;
using Sashimi.Core.Rovo;
using Sashimi.Core.Ticketing.Jira;
using Spectre.Console;

// Windows consoles often start on a legacy code page, which prints Japanese (and ✓) as '?'.
// This must happen before anything is written.
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

Banner.PrintIfInteractive();

// A standalone `sashimi` invocation (outside VS Code) has no SASHIMI_STATE_ROOT of its own — without
// this, ServerOptions.FromEnvironment() silently defaults to ./.sashimi under the current directory,
// which is almost never where install.ps1/install-lite.ps1 actually put the data. Default to whatever
// is registered for the MCP server instead, so 'sashimi list'/'status' see the same planning runs the
// host agent does. Explicit env vars (e.g. set by hand, or by a script) always win.
ApplyRegisteredMcpDefaults();

// The CLI shares the MCP server's composition root so both adapters run identical Core logic.
var options = ServerOptions.FromEnvironment();

// --backlog <file> switches this invocation to the downloaded-Excel ticket source (no token needed).
var backlog = OptionValue(args, "--backlog");
if (backlog is not null)
{
    options = options with { Source = TicketSource.Excel, BacklogFile = backlog };
    // The MCP server that ask and slice start reads these, so it sees the same backlog.
    Environment.SetEnvironmentVariable("SASHIMI_BACKLOG_FILE", Path.GetFullPath(backlog));
    Environment.SetEnvironmentVariable("SASHIMI_TICKET_SOURCE", "excel");
}

var services = new ServiceCollection().AddSashimi(options).BuildServiceProvider();

var runner = new CliRunner(
    services.GetRequiredService<IWorkflowEngine>(),
    services.GetRequiredService<IForecastService>(),
    services.GetRequiredService<ReportExportService>(),
    options.StateRoot,
    assistant: new AssistantCommands(
        options,
        new McpConfigManager(),
        services.GetRequiredService<IRovoClient>(),
        services.GetRequiredService<BacklogPuller>()));

// Typed one-shot ('sashimi status PROJ-1') keeps working for scripts. Bare 'sashimi' in a real
// terminal drops into a REPL instead of printing usage-and-exit, so you don't relaunch the process (and
// re-pay DI/state-load cost) for every command in a planning session.
if (args.Length == 0 && !Console.IsInputRedirected && !Console.IsOutputRedirected)
{
    return await RunReplAsync(runner);
}

return await runner.RunAsync(StripSlash(args), Console.Out, Console.Error);

static string[] StripSlash(string[] args) =>
    args.Length > 0 && args[0].StartsWith('/') ? [args[0][1..], .. args[1..]] : args;

static async Task<int> RunReplAsync(CliRunner runner)
{
    CancellationTokenSource? running = null;
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        if (running is { } current)
        {
            // Cancels the question or check in progress. During 'slice' the agent handles Ctrl+C itself.
            current.Cancel();
            return;
        }

        Console.WriteLine();
        Environment.Exit(0);
    };

    AnsiConsole.MarkupLine("[grey]Ask a question (try 'how do you estimate?'), or type a command: /dashboard, /health, /new, help, exit.[/]");
    Console.WriteLine();

    while (true)
    {
        AnsiConsole.Markup("[salmon1]sashimi>[/] ");
        var line = Console.ReadLine();
        if (line is null)
        {
            Console.WriteLine();
            return 0;
        }

        var (action, text) = ReplRouter.Route(line);
        switch (action)
        {
            case ReplAction.Nothing:
                continue;
            case ReplAction.Exit:
                return 0;
            case ReplAction.NewConversation:
                runner.NewConversation();
                Console.WriteLine("Started a new conversation.");
                break;
            default:
                // A question is passed whole, so quotes and apostrophes in it survive.
                string[] args = action == ReplAction.Question ? ["ask", text] : [.. ReplTokenizer.Tokenize(text)];
                using (var source = new CancellationTokenSource())
                {
                    running = source;
                    try
                    {
                        await runner.RunAsync(args, Console.Out, Console.Error, source.Token);
                    }
                    finally
                    {
                        running = null;
                    }
                }

                break;
        }

        Console.WriteLine();
    }
}

static void ApplyRegisteredMcpDefaults()
{
    if (Environment.GetEnvironmentVariable("SASHIMI_STATE_ROOT") is not null)
    {
        return;
    }

    var registered = new McpConfigManager().TryReadRegisteredEnv();
    if (registered is null)
    {
        return;
    }

    // The token is excluded: it comes from the secret store, never from mcp.json.
    foreach (var key in McpConfigManager.KnownConfigKeys.Where(k => k != "ATLASSIAN_API_TOKEN"))
    {
        if (registered.TryGetValue(key, out var value) && Environment.GetEnvironmentVariable(key) is null)
        {
            Environment.SetEnvironmentVariable(key, value);
        }
    }

    if (!Console.IsOutputRedirected && registered.TryGetValue("SASHIMI_STATE_ROOT", out var stateRoot))
    {
        Console.Error.WriteLine($"(using data directory registered in VS Code: {stateRoot} — set SASHIMI_STATE_ROOT to override)");
    }
}

static string? OptionValue(string[] args, string name)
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
