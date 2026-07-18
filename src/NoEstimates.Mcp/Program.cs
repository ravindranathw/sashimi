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

var options = ServerOptions.FromEnvironment();

// Persist diagnostics (including the exception detail the MCP SDK otherwise only writes to stderr) to a
// file under the state root, so opaque host errors like "An error occurred invoking '<tool>'" can be
// diagnosed after the fact. See FileLoggerProvider.
builder.Logging.AddProvider(new FileLoggerProvider(Path.Combine(options.StateRoot, "logs")));

builder.Services.AddNoEstimates(options);

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithPromptsFromAssembly();

await builder.Build().RunAsync();
