using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using Sashimi.Core.Auth;
using Sashimi.Core.Composition;
using Sashimi.Mcp;

// sashimi MCP server.
//
// IMPORTANT: stdout is the MCP stdio transport channel. Nothing may be written to
// stdout except protocol traffic — all diagnostics go to stderr.

var options = ServerOptions.FromEnvironment();

// One provider instance for the whole process lifetime — shared between the global handlers below and
// the DI-registered logging pipeline, so two independent writers never race on the same log file.
var fileLogging = new FileLoggerProvider(
    Path.Combine(options.StateRoot, "logs"),
    redactor: new SecretRedactor(options.ApiToken is { } token ? [token] : []));
var crashLog = fileLogging.CreateLogger("Sashimi.Mcp.Startup");

LogStartupVersion(crashLog);

// A crash in the stdio transport loop (outside any single tool call) or a truly unobserved background
// exception would otherwise kill the process with nothing recorded anywhere except the opaque error the
// host shows. Log it here so it's diagnosable from disk instead of requiring the host to be restarted
// blind.
AppDomain.CurrentDomain.UnhandledException += (_, e) =>
    crashLog.LogCritical(e.ExceptionObject as Exception, "Unhandled exception — process is terminating (terminating={Terminating})", e.IsTerminating);

TaskScheduler.UnobservedTaskException += (_, e) =>
{
    crashLog.LogError(e.Exception, "Unobserved task exception");
    e.SetObserved();
};

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Logging.AddConsole(o =>
    {
        o.LogToStandardErrorThreshold = LogLevel.Trace;
    });

    // Persist diagnostics (including the exception detail the MCP SDK otherwise only writes to stderr) to
    // a file under the state root, so opaque host errors like "An error occurred invoking '<tool>'" can be
    // diagnosed after the fact. See FileLoggerProvider.
    builder.Logging.AddProvider(fileLogging);

    builder.Services.AddSashimi(options);

    builder.Services
        .AddMcpServer()
        .WithStdioServerTransport()
        .WithToolsFromAssembly()
        .WithPromptsFromAssembly();

    // Chat sessions ('sashimi ask') run the server read-only: writing tools are removed, not just
    // discouraged, so the agent cannot slice or change a plan.
    if (Environment.GetEnvironmentVariable(ReadOnlyTools.EnvironmentVariable) == "1")
    {
        builder.Services.PostConfigure<McpServerOptions>(o =>
        {
            foreach (var tool in o.ToolCollection?.ToList() ?? [])
            {
                if (!ReadOnlyTools.Names.Contains(tool.ProtocolTool.Name))
                {
                    o.ToolCollection!.Remove(tool);
                }
            }
        });
    }

    await builder.Build().RunAsync();
}
catch (Exception ex)
{
    crashLog.LogCritical(ex, "Fatal exception — server is exiting");
    throw;
}

static void LogStartupVersion(ILogger logger)
{
    var assembly = Assembly.GetExecutingAssembly();
    var version = assembly.GetName().Version?.ToString() ?? "unknown";
    var informational = assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    var built = File.Exists(assembly.Location) ? File.GetLastWriteTimeUtc(assembly.Location).ToString("u") : "unknown";
    logger.LogInformation(
        "Starting sashimi-mcp {Version} ({Informational}) built {Built} from {Location}",
        version, informational ?? "n/a", built, assembly.Location);
}
