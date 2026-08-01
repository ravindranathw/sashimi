using Microsoft.Extensions.DependencyInjection;
using NoEstimates.Core.Export;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Workflow;
using NoEstimates.Cli;
using NoEstimates.Mcp;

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

return await runner.RunAsync(args, Console.Out, Console.Error);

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
