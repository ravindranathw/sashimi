using Sashimi.Cli;

namespace Sashimi.Cli.Tests;

public class McpConfigManagerTests : IDisposable
{
    private readonly string _root;
    private readonly string _mcpConfigPath;
    private readonly string _dataDir;
    private readonly string _stateDir;

    public McpConfigManagerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-mcpconfig-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _mcpConfigPath = Path.Combine(_root, "mcp.json");
        _dataDir = Path.Combine(_root, "data");
        _stateDir = Path.Combine(_dataDir, "state");
        Directory.CreateDirectory(_stateDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private void WriteMcpConfig(string backlogFile = "old-backlog.csv") =>
        File.WriteAllText(_mcpConfigPath, $$"""
            {
              "servers": {
                "sashimi": {
                  "type": "stdio",
                  "command": "C:\\nonexistent\\sashimi-mcp.exe",
                  "args": [],
                  "env": {
                    "SASHIMI_STATE_ROOT": {{System.Text.Json.JsonSerializer.Serialize(_stateDir)}},
                    "SASHIMI_TICKET_SOURCE": "excel",
                    "SASHIMI_BACKLOG_FILE": {{System.Text.Json.JsonSerializer.Serialize(Path.Combine(_dataDir, backlogFile))}}
                  }
                }
              }
            }
            """);

    private string WriteNewBacklog(string name = "new-backlog.csv")
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "Key,Summary\nPROJ-1,Sample\n");
        return path;
    }

    [Fact]
    public async Task Switch_backlog_fails_when_file_missing()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = await manager.SwitchBacklogAsync(Path.Combine(_root, "missing.csv"), output, error);

        Assert.Equal(1, code);
        Assert.Contains("not found", error.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Switch_backlog_fails_when_no_mcp_config_registered()
    {
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();
        var newBacklog = WriteNewBacklog();

        var code = await manager.SwitchBacklogAsync(newBacklog, output, error);

        Assert.Equal(1, code);
        Assert.Contains("install.ps1", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Switch_backlog_copies_file_and_updates_env()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();
        var newBacklog = WriteNewBacklog();

        var code = await manager.SwitchBacklogAsync(newBacklog, output, error);

        Assert.Equal(0, code);
        Assert.Empty(error.ToString());

        var expectedDest = Path.Combine(_dataDir, "new-backlog.csv");
        Assert.True(File.Exists(expectedDest));

        var savedJson = await File.ReadAllTextAsync(_mcpConfigPath);
        Assert.Contains(expectedDest.Replace("\\", "\\\\"), savedJson, StringComparison.Ordinal);
        Assert.Contains("\"SASHIMI_TICKET_SOURCE\": \"excel\"", savedJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Switch_backlog_reports_friendly_error_when_destination_file_is_locked()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();
        var newBacklog = WriteNewBacklog();

        // Simulate another process (e.g. Excel, or a still-running MCP server) holding the destination
        // file open with no sharing allowed, which previously made File.Copy throw an unhandled IOException.
        var destPath = Path.Combine(_dataDir, "new-backlog.csv");
        File.WriteAllText(destPath, "stale");
        using (new FileStream(destPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var code = await manager.SwitchBacklogAsync(newBacklog, output, error);

            Assert.Equal(1, code);
            Assert.Contains("could not copy backlog", error.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TryReadRegisteredEnv_returns_null_when_no_mcp_config_exists()
    {
        var manager = new McpConfigManager(_mcpConfigPath);

        Assert.Null(manager.TryReadRegisteredEnv());
    }

    [Fact]
    public void TryReadRegisteredEnv_returns_null_when_no_sashimi_server_is_registered()
    {
        File.WriteAllText(_mcpConfigPath, """{ "servers": { "some-other-server": { "env": {} } } }""");
        var manager = new McpConfigManager(_mcpConfigPath);

        Assert.Null(manager.TryReadRegisteredEnv());
    }

    [Fact]
    public void TryReadRegisteredEnv_returns_the_registered_env_block()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);

        var env = manager.TryReadRegisteredEnv();

        Assert.NotNull(env);
        Assert.Equal(_stateDir, env["SASHIMI_STATE_ROOT"]);
        Assert.Equal("excel", env["SASHIMI_TICKET_SOURCE"]);
        Assert.Equal(Path.Combine(_dataDir, "old-backlog.csv"), env["SASHIMI_BACKLOG_FILE"]);
    }

    [Fact]
    public void Restart_fails_when_no_mcp_config_registered()
    {
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = manager.Restart(output, error);

        Assert.Equal(1, code);
        Assert.Contains("install.ps1", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Restart_reports_no_running_process_for_nonexistent_exe()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = manager.Restart(output, error);

        Assert.Equal(0, code);
        Assert.Contains("No running server process found", output.ToString(), StringComparison.Ordinal);
    }
}
