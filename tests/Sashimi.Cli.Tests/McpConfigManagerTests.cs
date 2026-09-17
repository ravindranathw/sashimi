using Sashimi.Cli;
using Sashimi.Core.Auth;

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

    [Fact]
    public void Config_list_reports_not_set_for_unset_keys()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = manager.ConfigList(output, error);

        Assert.Equal(0, code);
        Assert.Contains(_stateDir, output.ToString(), StringComparison.Ordinal);
        Assert.Contains("ATLASSIAN_API_TOKEN", output.ToString(), StringComparison.Ordinal);
        Assert.Contains("(not set)", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Config_get_unknown_key_fails()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = manager.ConfigGet("NOT_A_REAL_KEY", output, error);

        Assert.Equal(1, code);
        Assert.Contains("unknown config key", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_set_then_get_then_unset_round_trips_a_plain_key()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var setCode = await manager.ConfigSetAsync("SASHIMI_DRAFT_PREFIX", "FEAT", output, error);
        Assert.Equal(0, setCode);

        var getOutput = new StringWriter();
        manager.ConfigGet("SASHIMI_DRAFT_PREFIX", getOutput, error);
        Assert.Contains("FEAT", getOutput.ToString(), StringComparison.Ordinal);

        var unsetCode = await manager.ConfigUnsetAsync("SASHIMI_DRAFT_PREFIX", output, error);
        Assert.Equal(0, unsetCode);

        var getAfterOutput = new StringWriter();
        manager.ConfigGet("SASHIMI_DRAFT_PREFIX", getAfterOutput, error);
        Assert.Contains("(not set)", getAfterOutput.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_set_secret_stores_it_encrypted_and_never_in_mcp_json()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = await manager.ConfigSetAsync("ATLASSIAN_API_TOKEN", "super-secret-token", output, error);

        Assert.Equal(0, code);
        Assert.Contains("Stored ATLASSIAN_API_TOKEN securely", output.ToString(), StringComparison.Ordinal);

        var rawConfig = await File.ReadAllTextAsync(_mcpConfigPath);
        Assert.DoesNotContain("super-secret-token", rawConfig, StringComparison.Ordinal);

        // The secret store's own on-disk file must not contain the plaintext either (DPAPI/base64 at rest).
        var secretsDir = SecretStoreFactory.SecretsDirectory(_stateDir);
        Assert.True(Directory.Exists(secretsDir));
        var rawSecretFiles = string.Join('\n', Directory.EnumerateFiles(secretsDir).Select(File.ReadAllText));
        Assert.DoesNotContain("super-secret-token", rawSecretFiles, StringComparison.Ordinal);

        var getOutput = new StringWriter();
        manager.ConfigGet("ATLASSIAN_API_TOKEN", getOutput, error);
        Assert.Contains("(set)", getOutput.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret-token", getOutput.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_set_secret_without_state_root_registered_fails()
    {
        // A registered server, but with no SASHIMI_STATE_ROOT in its env — nowhere to encrypt the secret at rest.
        File.WriteAllText(_mcpConfigPath, """
            {
              "servers": {
                "sashimi": {
                  "type": "stdio",
                  "command": "C:\\nonexistent\\sashimi-mcp.exe",
                  "args": [],
                  "env": {}
                }
              }
            }
            """);
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var code = await manager.ConfigSetAsync("ATLASSIAN_API_TOKEN", "x", output, error);

        Assert.Equal(1, code);
        Assert.Contains("SASHIMI_STATE_ROOT", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_unset_secret_removes_it_from_the_secret_store()
    {
        WriteMcpConfig();
        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        await manager.ConfigSetAsync("ATLASSIAN_API_TOKEN", "super-secret-token", output, error);
        var unsetCode = await manager.ConfigUnsetAsync("ATLASSIAN_API_TOKEN", output, error);

        Assert.Equal(0, unsetCode);
        var getOutput = new StringWriter();
        manager.ConfigGet("ATLASSIAN_API_TOKEN", getOutput, error);
        Assert.Contains("(not set)", getOutput.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_set_secret_scrubs_a_preexisting_legacy_plaintext_value()
    {
        WriteMcpConfig();

        // Simulate a config hand-edited per the older README instructions (plaintext token in mcp.json),
        // from before this at-rest secret store existed.
        var legacyJson = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(_mcpConfigPath))!.AsObject();
        legacyJson["servers"]!["sashimi"]!["env"]!["ATLASSIAN_API_TOKEN"] = "legacy-plaintext-token";
        await File.WriteAllTextAsync(_mcpConfigPath, legacyJson.ToJsonString());

        var manager = new McpConfigManager(_mcpConfigPath);
        var output = new StringWriter();
        var error = new StringWriter();

        var getBefore = new StringWriter();
        manager.ConfigGet("ATLASSIAN_API_TOKEN", getBefore, error);
        Assert.Contains("(set)", getBefore.ToString(), StringComparison.Ordinal);

        await manager.ConfigSetAsync("ATLASSIAN_API_TOKEN", "new-secret-token", output, error);

        var rawConfigAfter = await File.ReadAllTextAsync(_mcpConfigPath);
        Assert.DoesNotContain("legacy-plaintext-token", rawConfigAfter, StringComparison.Ordinal);
        Assert.DoesNotContain("new-secret-token", rawConfigAfter, StringComparison.Ordinal);
    }
}
