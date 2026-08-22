using Microsoft.Extensions.DependencyInjection;
using Sashimi.Core.Composition;
using Sashimi.Core.Export;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Workflow;
using Sashimi.Cli;
using Spectre.Console;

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
}

var services = new ServiceCollection().AddSashimi(options).BuildServiceProvider();

var runner = new CliRunner(
    services.GetRequiredService<IWorkflowEngine>(),
    services.GetRequiredService<IForecastService>(),
    services.GetRequiredService<ReportExportService>(),
    options.StateRoot);

// Typed one-shot ('sashimi status PROJ-1') keeps working for scripts. Bare 'sashimi' in a real
// terminal drops into a REPL instead of printing usage-and-exit, so you don't relaunch the process (and
// re-pay DI/state-load cost) for every command in a planning session.
if (args.Length == 0 && !Console.IsInputRedirected && !Console.IsOutputRedirected)
{
    return await RunReplAsync(runner);
}

return await runner.RunAsync(args, Console.Out, Console.Error);

static async Task<int> RunReplAsync(CliRunner runner)
{
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        Console.WriteLine();
        Environment.Exit(0);
    };

    AnsiConsole.MarkupLine("[grey]Interactive mode — type a command (e.g. 'status PROJ-123'), 'help', or 'exit'.[/]");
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

        line = line.Trim();
        if (line.Length == 0)
        {
            continue;
        }

        if (line is "exit" or "quit")
        {
            return 0;
        }

        await runner.RunAsync(ReplTokenizer.Tokenize(line), Console.Out, Console.Error);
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

    foreach (var key in new[] { "SASHIMI_STATE_ROOT", "SASHIMI_BACKLOG_FILE", "SASHIMI_TICKET_SOURCE" })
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
