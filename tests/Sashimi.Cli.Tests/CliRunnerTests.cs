using Sashimi.Cli;
using Sashimi.Core.Domain;
using Sashimi.Core.Export;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Persistence;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;

namespace Sashimi.Cli.Tests;

public class CliRunnerTests : IDisposable
{
    private readonly string _root;
    private readonly WorkflowEngine _engine;
    private readonly IForecastService _forecasting;
    private readonly CliRunner _runner;

    public CliRunnerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "sashimi-cli-tests", Guid.NewGuid().ToString("N"));
        var store = new FileSystemWorkStateStore(_root);
        _engine = new WorkflowEngine(store, new FakeTracker());
        _forecasting = new ForecastService(
            _engine,
            new MonteCarloForecaster(new SystemRandomSource(1)),
            new ReconciledForecaster(new SystemRandomSource(1)),
            new SprintCutLineForecaster(new SystemRandomSource(1)),
            new CycleTimePointEstimator());
        _runner = new CliRunner(_engine, _forecasting, ReportExportService.CreateDefault(), _root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private async Task<(int Code, string Out, string Err)> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await _runner.RunAsync(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    [Fact]
    public async Task No_args_prints_usage_with_exit_2()
    {
        var (code, output, _) = await RunAsync();

        Assert.Equal(2, code);
        Assert.Contains("Usage:", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unknown_command_exits_2()
    {
        var (code, _, err) = await RunAsync("frobnicate");

        Assert.Equal(2, code);
        Assert.Contains("unknown command", err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Begin_then_status_prints_phase()
    {
        var (beginCode, beginOut, _) = await RunAsync("begin", "PROJ-1");
        Assert.Equal(0, beginCode);
        Assert.Contains("Started planning PROJ-1", beginOut, StringComparison.Ordinal);

        var (statusCode, statusOut, _) = await RunAsync("status", "PROJ-1");
        Assert.Equal(0, statusCode);
        Assert.Contains("IssueFetched", statusOut, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Begin_with_estimates_flag_enables_estimates_mode()
    {
        await RunAsync("begin", "PROJ-2", "--estimates");
        var (_, output, _) = await RunAsync("status", "PROJ-2");

        Assert.Contains("estimates:   on", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resume_unknown_epic_exits_1()
    {
        var (code, _, err) = await RunAsync("resume", "ZZ-9");

        Assert.Equal(1, code);
        Assert.Contains("error:", err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Invalid_key_exits_1()
    {
        var (code, _, err) = await RunAsync("status", "not-a-key!");

        Assert.Equal(1, code);
        Assert.Contains("error:", err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_writes_a_markdown_file()
    {
        await SeedForecastableAsync("PROJ-3");

        var (code, output, _) = await RunAsync("export", "PROJ-3", "--format", "md");

        Assert.Equal(0, code);
        Assert.Contains("Exported PROJ-3", output, StringComparison.Ordinal);
        var path = Path.Combine(_root, "epics", "PROJ-3", "exports", "plan.md");
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task List_shows_started_epics()
    {
        await RunAsync("begin", "PROJ-1");

        var (code, output, _) = await RunAsync("list");

        Assert.Equal(0, code);
        Assert.Contains("PROJ-1", output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Switch_backlog_without_a_path_exits_1()
    {
        var (code, _, err) = await RunAsync("switch-backlog");

        Assert.Equal(1, code);
        Assert.Contains("requires a file path", err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Restart_with_no_mcp_config_registered_exits_1()
    {
        var mcpConfigPath = Path.Combine(_root, "no-such-mcp.json");
        var runnerWithMcp = new CliRunner(
            _engine, _forecasting, ReportExportService.CreateDefault(), _root, new McpConfigManager(mcpConfigPath));

        var output = new StringWriter();
        var error = new StringWriter();
        var code = await runnerWithMcp.RunAsync(["restart"], output, error);

        Assert.Equal(1, code);
        Assert.Contains("install.ps1", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stop_with_no_mcp_config_registered_exits_1()
    {
        var mcpConfigPath = Path.Combine(_root, "no-such-mcp.json");
        var runnerWithMcp = new CliRunner(
            _engine, _forecasting, ReportExportService.CreateDefault(), _root, new McpConfigManager(mcpConfigPath));

        var output = new StringWriter();
        var error = new StringWriter();
        var code = await runnerWithMcp.RunAsync(["stop"], output, error);

        Assert.Equal(1, code);
        Assert.Contains("install.ps1", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_list_with_no_mcp_config_registered_exits_1()
    {
        var mcpConfigPath = Path.Combine(_root, "no-such-mcp.json");
        var runnerWithMcp = new CliRunner(
            _engine, _forecasting, ReportExportService.CreateDefault(), _root, new McpConfigManager(mcpConfigPath));

        var (code, _, err) = await RunWithAsync(runnerWithMcp, "config", "list");

        Assert.Equal(1, code);
        Assert.Contains("install.ps1", err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_set_forecasting_switches_it_without_needing_mcp_json_and_shows_in_dashboard()
    {
        var runner = new CliRunner(
            _engine, _forecasting, ReportExportService.CreateDefault(), _root,
            new McpConfigManager(Path.Combine(_root, "no-such-mcp.json")));

        var (offCode, offOut, _) = await RunWithAsync(runner, "dashboard");
        Assert.Equal(0, offCode);
        Assert.Contains("Forecasting          off", offOut, StringComparison.Ordinal);

        var (setCode, _, _) = await RunWithAsync(runner, "config", "set", "FORECASTING", "on");
        Assert.Equal(0, setCode);

        var (_, getOut, _) = await RunWithAsync(runner, "config", "get", "FORECASTING");
        Assert.Equal("on", getOut.Trim());

        var (_, onOut, _) = await RunWithAsync(runner, "dashboard");
        Assert.Contains("Forecasting          on", onOut, StringComparison.Ordinal);

        var (badCode, _, badErr) = await RunWithAsync(runner, "config", "set", "FORECASTING", "maybe");
        Assert.Equal(1, badCode);
        Assert.Contains("on or off", badErr, StringComparison.Ordinal);
    }

    // Deeper McpConfigManager behavior (round-trip, secret storage, legacy-plaintext scrubbing, etc.) is
    // covered directly against the manager in McpConfigManagerTests.cs. These stay at the CliRunner level
    // to prove the "config" subcommand's own arg-parsing/dispatch wiring.

    [Fact]
    public async Task Config_set_unknown_key_exits_1()
    {
        // ValidateKnownKey short-circuits before any mcp.json is touched, so no config needs registering.
        var runnerWithMcp = new CliRunner(
            _engine, _forecasting, ReportExportService.CreateDefault(), _root,
            new McpConfigManager(Path.Combine(_root, "no-such-mcp.json")));

        var (code, _, err) = await RunWithAsync(runnerWithMcp, "config", "set", "NOT_A_REAL_KEY", "x");

        Assert.Equal(1, code);
        Assert.Contains("unknown config key", err, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Config_set_without_value_exits_1()
    {
        var runnerWithMcp = new CliRunner(
            _engine, _forecasting, ReportExportService.CreateDefault(), _root,
            new McpConfigManager(Path.Combine(_root, "no-such-mcp.json")));

        var (code, _, err) = await RunWithAsync(runnerWithMcp, "config", "set", "SASHIMI_DRAFT_PREFIX");

        Assert.Equal(1, code);
        Assert.Contains("requires a key and a value", err, StringComparison.Ordinal);
    }

    private static async Task<(int Code, string Out, string Err)> RunWithAsync(CliRunner runner, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await runner.RunAsync(args, output, error);
        return (code, output.ToString(), error.ToString());
    }

    private async Task SeedForecastableAsync(string key)
    {
        var store = new FileSystemWorkStateStore(_root);
        await store.SaveAsync(new EpicState
        {
            EpicKey = IssueKey.Parse(key),
            Phase = Phase.StoriesAccepted,
            Ticket = new Ticket { Key = IssueKey.Parse(key), Summary = "Seeded epic" },
            Stories = [new Story { Id = "S1", Title = "do it", Accepted = true }],
            CreatedAt = DateTimeOffset.UnixEpoch,
            UpdatedAt = DateTimeOffset.UnixEpoch,
        });
    }

    private sealed class FakeTracker : IIssueTracker
    {
        public Task<Ticket> GetTicketAsync(IssueKey key, CancellationToken cancellationToken = default) =>
            Task.FromResult(new Ticket { Key = key, Summary = "CLI test epic", IssueType = "Epic" });
    }
}
