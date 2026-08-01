using Microsoft.Extensions.DependencyInjection;
using NoEstimates.Core.Composition;
using NoEstimates.Core.Export;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Workflow;
using NoEstimates.Cli;
using Spectre.Console;

Banner.PrintIfInteractive();

// The CLI shares the MCP server's composition root so both adapters run identical Core logic.
var options = ServerOptions.FromEnvironment();

// --backlog <file> switches this invocation to the downloaded-Excel ticket source (no token needed).
var backlog = OptionValue(args, "--backlog");
if (backlog is not null)
{
    options = options with { Source = TicketSource.Excel, BacklogFile = backlog };
}

var services = new ServiceCollection().AddNoEstimates(options).BuildServiceProvider();

var runner = new CliRunner(
    services.GetRequiredService<IWorkflowEngine>(),
    services.GetRequiredService<IForecastService>(),
    services.GetRequiredService<ReportExportService>(),
    options.StateRoot);

// Typed one-shot ('noestimates status PROJ-1') keeps working for scripts. Bare 'noestimates' in a real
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
        AnsiConsole.Markup("[springgreen1]noestimates>[/] ");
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
