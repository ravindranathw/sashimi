using Sashimi.Core.Domain;
using Sashimi.Core.Rovo;

namespace Sashimi.Core.Ticketing.Jira;

/// <summary>
/// Centralizes Jira-over-Rovo access: lazily discovers the tool map, builds tool arguments, invokes
/// read tools, and parses responses. The <see cref="IIssueTracker"/> / <see cref="IPastWorkProvider"/>
/// implementations are thin wrappers over this so the parsing/argument logic is tested in one place.
/// </summary>
public sealed class JiraRovoGateway
{
    private readonly IRovoClient _client;
    private readonly RovoConnectionOptions _options;
    private readonly SemaphoreSlim _mapLock = new(1, 1);
    private RovoToolMap? _map;

    public JiraRovoGateway(IRovoClient client, RovoConnectionOptions options)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<Ticket> GetIssueAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var map = await ResolveMapAsync(cancellationToken).ConfigureAwait(false);
        var args = NewArgs();
        args["issueIdOrKey"] = key.Value;
        args["expand"] = "changelog";

        var result = await _client.CallToolAsync(map.GetIssue, args, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, $"read issue {key}");

        try
        {
            return JiraIssueJsonParser.ParseIssue(result.Text);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException)
        {
            throw new RovoException($"Could not parse the Rovo response for issue {key}.", ex);
        }
    }

    public async Task<IReadOnlyList<Ticket>> SearchAsync(string jql, int maxResults, CancellationToken cancellationToken = default)
    {
        var map = await ResolveMapAsync(cancellationToken).ConfigureAwait(false);
        var args = NewArgs();
        args["jql"] = jql;
        args["maxResults"] = maxResults;

        var result = await _client.CallToolAsync(map.SearchIssues, args, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "search issues");

        try
        {
            return JiraIssueJsonParser.ParseSearch(result.Text);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException)
        {
            throw new RovoException("Could not parse the Rovo search response.", ex);
        }
    }

    /// <summary>One page of a search, with the token for the next one (null on the last page).</summary>
    public async Task<(IReadOnlyList<Ticket> Tickets, string? NextPageToken)> SearchPageAsync(
        string jql, int pageSize, string? pageToken, CancellationToken cancellationToken = default)
    {
        var map = await ResolveMapAsync(cancellationToken).ConfigureAwait(false);
        var args = NewArgs();
        args["jql"] = jql;
        args["maxResults"] = pageSize;
        args["fields"] = new[]
        {
            "summary", "description", "issuetype", "status", "labels", "components", "assignee",
            "reporter", "created", "resolutiondate", "parent", "subtasks",
        };
        if (pageToken is not null)
        {
            args["nextPageToken"] = pageToken;
        }

        var result = await _client.CallToolAsync(map.SearchIssues, args, cancellationToken).ConfigureAwait(false);
        EnsureSuccess(result, "search issues");

        try
        {
            return (JiraIssueJsonParser.ParseSearch(result.Text), JiraIssueJsonParser.ParseNextPageToken(result.Text));
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException)
        {
            throw new RovoException("Could not parse the Rovo search response.", ex);
        }
    }

    private Dictionary<string, object?> NewArgs()
    {
        var args = new Dictionary<string, object?>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(_options.CloudId))
        {
            args["cloudId"] = _options.CloudId;
        }

        return args;
    }

    private static void EnsureSuccess(RovoToolResult result, string action)
    {
        if (result.IsError)
        {
            throw new RovoException($"Rovo returned an error while trying to {action}: {result.Text}");
        }
    }

    private async Task<RovoToolMap> ResolveMapAsync(CancellationToken cancellationToken)
    {
        if (_map is not null)
        {
            return _map;
        }

        await _mapLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _map ??= RovoToolMap.FromTools(await _client.ListToolsAsync(cancellationToken).ConfigureAwait(false));
            return _map;
        }
        finally
        {
            _mapLock.Release();
        }
    }
}
