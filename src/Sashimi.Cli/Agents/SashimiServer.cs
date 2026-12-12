using ModelContextProtocol.Client;
using Sashimi.Core.Composition;

namespace Sashimi.Cli.Agents;

/// <summary>Finds the sashimi MCP server that matches this CLI and describes how to run it.</summary>
public sealed class SashimiServer(string stateRoot, McpConfigManager mcpConfig)
{
    public const string OverrideVariable = "SASHIMI_MCP_SERVER";

    /// <summary>
    /// An explicit override, then the server installed next to this CLI, then a source checkout's build,
    /// then whatever is registered for VS Code.
    /// </summary>
    public McpServerCommand Locate()
    {
        var exe = OperatingSystem.IsWindows() ? "sashimi-mcp.exe" : "sashimi-mcp";
        var candidates = new[]
        {
            Environment.GetEnvironmentVariable(OverrideVariable),
            Path.GetDirectoryName(Environment.ProcessPath) is { } dir ? Path.Combine(dir, exe) : null,
            SourceBuild(),
            mcpConfig.TryReadRegisteredCommand(),
        };

        var path = candidates.FirstOrDefault(c => c is not null && File.Exists(c))
            ?? throw new IOException(
                $"cannot find the sashimi MCP server. Run install.ps1, or set {OverrideVariable} to sashimi-mcp's path.");

        return path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
            ? new McpServerCommand("dotnet", [path])
            : new McpServerCommand(path, []);
    }

    /// <summary>The server's settings, with absolute paths because agents start it from another folder.
    /// The Atlassian token is deliberately left out: it is never written to a config file.</summary>
    public IReadOnlyDictionary<string, string> ServerEnvironment(bool readOnly)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in McpConfigManager.KnownConfigKeys.Where(k => k != "ATLASSIAN_API_TOKEN"))
        {
            if (Environment.GetEnvironmentVariable(key) is { Length: > 0 } value)
            {
                env[key] = key is "SASHIMI_BACKLOG_FILE" or "SASHIMI_AUTHORED_BACKLOG" ? Path.GetFullPath(value) : value;
            }
        }

        env["SASHIMI_STATE_ROOT"] = Path.GetFullPath(stateRoot);
        if (readOnly)
        {
            env[ReadOnlyTools.EnvironmentVariable] = "1";
        }

        return env;
    }

    /// <summary>Starts the server and connects to it, as an agent would.</summary>
    public async Task<McpClient> ConnectAsync(bool readOnly, CancellationToken cancellationToken)
    {
        var server = Locate();
        var transport = new StdioClientTransport(new StdioClientTransportOptions
        {
            Name = AgentCommandLine.ServerName,
            Command = server.Command,
            Arguments = [.. server.Args],
            EnvironmentVariables = ServerEnvironment(readOnly).ToDictionary(kv => kv.Key, kv => (string?)kv.Value),
        });
        return await McpClient.CreateAsync(transport, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static string? SourceBuild()
    {
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd('\\', '/'));
        for (var dir = output; dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Sashimi.sln")))
            {
                // Same configuration and framework as this build: …/bin/<Configuration>/<framework>.
                return Path.Combine(dir.FullName, "src", "Sashimi.Mcp", "bin",
                    output.Parent!.Name, output.Name, "sashimi-mcp.dll");
            }
        }

        return null;
    }
}
