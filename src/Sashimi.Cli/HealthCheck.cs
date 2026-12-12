using Sashimi.Cli.Agents;
using Sashimi.Core.Composition;
using Sashimi.Core.Rovo;
using Sashimi.Core.Ticketing.Excel;

namespace Sashimi.Cli;

/// <summary>Checks the pieces chat and slicing depend on, without spending any agent quota.</summary>
public sealed class HealthCheck(ServerOptions options, SashimiServer server, IRovoClient rovo)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    public async Task<int> RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        var failures = 0;
        void Report(string status, string name, string detail)
        {
            failures += status == "FAIL" ? 1 : 0;
            output.WriteLine($"{status,-5} {name,-14} {detail}");
        }

        Report("OK", "Data folder", Path.GetFullPath(options.StateRoot));
        CheckTickets(Report);
        await CheckMcpAsync(Report, cancellationToken);
        await CheckJiraAsync(Report, cancellationToken);
        await CheckAgentAsync(Report, AgentKind.Claude, cancellationToken);
        await CheckAgentAsync(Report, AgentKind.Copilot, cancellationToken);
        return failures == 0 ? 0 : 1;
    }

    private void CheckTickets(Action<string, string, string> report)
    {
        // Read the live variable first: switch-backlog changes it while the prompt is open.
        var file = Environment.GetEnvironmentVariable("SASHIMI_BACKLOG_FILE") ?? options.BacklogFile;
        if (options.Source != TicketSource.Excel)
        {
            report("OK", "Tickets from", "live Jira (Rovo)");
            return;
        }

        if (file is null || !File.Exists(file))
        {
            report("FAIL", "Backlog file", file is null ? "not configured" : $"not found: {file}");
            return;
        }

        try
        {
            IBacklogTableReader reader = Path.GetExtension(file).Equals(".csv", StringComparison.OrdinalIgnoreCase)
                ? new CsvBacklogTableReader()
                : new ClosedXmlBacklogTableReader();
            var count = JiraBacklogParser.Parse(reader.Read(file)).Count;
            var age = (int)(DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalDays;
            report("OK", "Backlog file", $"{count} issues, file {age} day(s) old: {file}");
        }
        catch (Exception ex)
        {
            report("FAIL", "Backlog file", ex.Message);
        }
    }

    private async Task CheckMcpAsync(Action<string, string, string> report, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);

            var command = server.Locate();
            await using var full = await server.ConnectAsync(readOnly: false, timeout.Token);
            var all = await full.ListToolsAsync(cancellationToken: timeout.Token);
            report("OK", "MCP server", $"{all.Count} tools ({command.Args.FirstOrDefault() ?? command.Command})");

            await using var limited = await server.ConnectAsync(readOnly: true, timeout.Token);
            var reading = await limited.ListToolsAsync(cancellationToken: timeout.Token);
            var older = reading.Any(t => !ReadOnlyTools.Names.Contains(t.Name));
            report(older ? "WARN" : "OK", "Chat mode", older
                ? "this server has no read-only mode (older build); re-run install.ps1"
                : $"{reading.Count} read-only tools");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            report("FAIL", "MCP server", ex is OperationCanceledException ? "did not answer in time" : ex.Message);
        }
    }

    private async Task CheckJiraAsync(Action<string, string, string> report, CancellationToken cancellationToken)
    {
        if (options.Rovo.AuthMode == RovoAuthMode.OAuth || options.Rovo.Transport == RovoTransport.McpRemote)
        {
            report("SKIP", "Jira (Rovo)", "OAuth sign-in opens a browser, so it is not tested here");
            return;
        }

        if (string.IsNullOrWhiteSpace(options.ApiToken))
        {
            // Only a problem when tickets come from Jira; a backlog file needs no token.
            report(options.Source == TicketSource.Rovo ? "FAIL" : "SKIP", "Jira (Rovo)",
                "no token (needed for pull): config set ATLASSIAN_API_TOKEN <token>");
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            var tools = await rovo.ListToolsAsync(timeout.Token);
            report("OK", "Jira (Rovo)", $"connected, {tools.Count} tools");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            report("FAIL", "Jira (Rovo)", ex.Message);
        }
    }

    private static async Task CheckAgentAsync(
        Action<string, string, string> report, AgentKind agent, CancellationToken cancellationToken)
    {
        var label = agent == AgentKind.Claude ? "Claude Code" : "Copilot CLI";
        var executable = AgentProcess.Find(agent.ToString().ToLowerInvariant());
        if (executable is null)
        {
            report("WARN", label, "not found on PATH");
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Timeout);
            var version = await AgentProcess.CaptureAsync(
                executable, ["--version"], Path.GetTempPath(), cancellationToken: timeout.Token);
            var firstLine = version.Output.Trim().Split('\n')[0].Trim();
            report(version.ExitCode == 0 ? "OK" : "FAIL", label, $"{firstLine} (sign-in is checked on first question)");
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            report("FAIL", label, ex.Message);
        }

        if (agent == AgentKind.Claude && ApiKeyGuard.Present() is { Count: > 0 } keys)
        {
            report("WARN", "API key", ApiKeyGuard.VariablesToRemove(agent).Count > 0
                ? $"{string.Join(", ", keys)} is set; sashimi hides it so your subscription is used"
                : $"{string.Join(", ", keys)} is set and allowed: Claude will bill the API");
        }
    }
}
