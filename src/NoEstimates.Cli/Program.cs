using Microsoft.Extensions.DependencyInjection;
using NoEstimates.Core.Export;
using NoEstimates.Core.Forecasting;
using NoEstimates.Core.Workflow;
using NoEstimates.Cli;
using NoEstimates.Mcp;

// The CLI shares the MCP server's composition root so both adapters run identical Core logic.
var options = ServerOptions.FromEnvironment();
var services = new ServiceCollection().AddNoEstimates(options).BuildServiceProvider();

var runner = new CliRunner(
    services.GetRequiredService<IWorkflowEngine>(),
    services.GetRequiredService<IForecastService>(),
    services.GetRequiredService<ReportExportService>(),
    options.StateRoot);

return await runner.RunAsync(args, Console.Out, Console.Error);
