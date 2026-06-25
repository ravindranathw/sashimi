using NoEstimates.Core.Auth;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Rovo;
using NoEstimates.Core.Ticketing.Jira;

namespace NoEstimates.Integration.Tests;

/// <summary>
/// Live Rovo connectivity tests. Opt-in: they no-op unless the required environment variables are set,
/// so CI without Atlassian credentials stays green. To run for real:
///   NOESTIMATES_IT=1
///   ATLASSIAN_API_TOKEN=&lt;token&gt;   ROVO_CLOUD_ID=&lt;cloud id&gt;   NOESTIMATES_IT_ISSUE=&lt;PROJ-123&gt;
/// </summary>
public class RovoConnectivityTests
{
    private static bool Enabled => Environment.GetEnvironmentVariable("NOESTIMATES_IT") == "1";

    private static RovoConnectionOptions Options() => new()
    {
        AuthMode = RovoAuthMode.ApiToken,
        Transport = RovoTransport.Http,
        CloudId = Environment.GetEnvironmentVariable("ROVO_CLOUD_ID"),
    };

    [Fact]
    public async Task Lists_tools_and_resolves_jira_tool_map()
    {
        if (!Enabled)
        {
            return;
        }

        var token = Environment.GetEnvironmentVariable("ATLASSIAN_API_TOKEN")!;
        await using var client = new RovoMcpClient(Options(), new ApiTokenProvider(token));

        var tools = await client.ListToolsAsync();
        Assert.NotEmpty(tools);

        // Should not throw — Rovo advertises read tools we can map.
        _ = RovoToolMap.FromTools(tools);
    }

    [Fact]
    public async Task Reads_a_real_issue()
    {
        if (!Enabled)
        {
            return;
        }

        var token = Environment.GetEnvironmentVariable("ATLASSIAN_API_TOKEN")!;
        var issue = Environment.GetEnvironmentVariable("NOESTIMATES_IT_ISSUE")!;
        await using var client = new RovoMcpClient(Options(), new ApiTokenProvider(token));
        var tracker = new JiraRovoIssueTracker(new JiraRovoGateway(client, Options()));

        var ticket = await tracker.GetTicketAsync(IssueKey.Parse(issue));

        Assert.Equal(issue, ticket.Key.Value);
        Assert.False(string.IsNullOrWhiteSpace(ticket.Summary));
    }
}
