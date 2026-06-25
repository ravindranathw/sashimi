using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NoEstimates.Mcp;

// no-estimates MCP server.
//
// IMPORTANT: stdout is the MCP stdio transport channel. Nothing may be written to
// stdout except protocol traffic — all diagnostics go to stderr.

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

builder.Services.AddNoEstimates(ServerOptions.FromEnvironment());

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithPromptsFromAssembly();

await builder.Build().RunAsync();
