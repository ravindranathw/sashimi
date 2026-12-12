using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Sashimi.Core.Auth;

namespace Sashimi.Core.Rovo;

/// <summary>
/// Live <see cref="IRovoClient"/> over the official MCP C# SDK. Connects to the Rovo Streamable-HTTP
/// endpoint with a bearer token (API-token mode), or spawns the Node <c>npx mcp-remote</c> proxy over
/// stdio (OAuth / fallback mode). The connection is established lazily and reused.
/// </summary>
public sealed class RovoMcpClient : IRovoClient
{
    private readonly RovoConnectionOptions _options;
    private readonly ITokenProvider _tokenProvider;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private McpClient? _client;

    public RovoMcpClient(RovoConnectionOptions options, ITokenProvider tokenProvider, ILoggerFactory? loggerFactory = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _tokenProvider = tokenProvider ?? throw new ArgumentNullException(nameof(tokenProvider));
        _loggerFactory = loggerFactory;
    }

    public async Task<IReadOnlyList<RovoToolInfo>> ListToolsAsync(CancellationToken cancellationToken = default)
    {
        var client = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var tools = await client.ListToolsAsync((RequestOptions?)null, cancellationToken).ConfigureAwait(false);
        return tools.Select(t => new RovoToolInfo(t.Name, t.Description)).ToList();
    }

    public async Task<RovoToolResult> CallToolAsync(
        string toolName,
        IReadOnlyDictionary<string, object?> arguments,
        CancellationToken cancellationToken = default)
    {
        var client = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);

        var result = await client.CallToolAsync(toolName, arguments, cancellationToken: cancellationToken).ConfigureAwait(false);
        return new RovoToolResult(ExtractText(result), result.IsError ?? false);
    }

    private static string ExtractText(CallToolResult result)
    {
        var sb = new StringBuilder();
        foreach (var block in result.Content)
        {
            if (block is TextContentBlock text)
            {
                sb.Append(text.Text);
            }
        }

        if (sb.Length == 0 && result.StructuredContent is not null)
        {
            return JsonSerializer.Serialize(result.StructuredContent);
        }

        return sb.ToString();
    }

    private async Task<McpClient> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (_client is not null)
        {
            return _client;
        }

        await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_client is null)
            {
                var transport = await CreateTransportAsync(cancellationToken).ConfigureAwait(false);
                _client = await McpClient.CreateAsync(transport, null, _loggerFactory, cancellationToken)
                    .ConfigureAwait(false);
            }

            return _client;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <summary>The sign-in proxy, pinned so a later release is never downloaded and run unreviewed.</summary>
    private const string ProxyPackage = "mcp-remote@0.16.8";

    /// <summary>
    /// The endpoint receives the Atlassian token and ticket data, so only HTTPS on an Atlassian host is
    /// accepted. A changed ROVO_ENDPOINT cannot redirect either of them elsewhere.
    /// </summary>
    public static Uri ValidateEndpoint(string endpoint)
    {
        if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.EndsWith(".atlassian.com", StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith(".atlassian.net", StringComparison.OrdinalIgnoreCase)))
        {
            return uri;
        }

        throw new RovoException($"ROVO_ENDPOINT must be an https:// address on atlassian.com or atlassian.net, not '{endpoint}'.");
    }

    private async Task<IClientTransport> CreateTransportAsync(CancellationToken cancellationToken)
    {
        var endpoint = ValidateEndpoint(_options.Endpoint);

        // OAuth (and explicit fallback) go through the Node mcp-remote proxy, which owns the browser
        // OAuth dance; API-token mode connects directly over HTTP with a bearer header.
        if (_options.Transport == RovoTransport.McpRemote || _options.AuthMode == RovoAuthMode.OAuth)
        {
            return new StdioClientTransport(new StdioClientTransportOptions
            {
                Name = "rovo-mcp-remote",
                Command = "npx",
                Arguments = ["-y", ProxyPackage, endpoint.AbsoluteUri],
            });
        }

        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
        return new HttpClientTransport(new HttpClientTransportOptions
        {
            Name = "rovo",
            Endpoint = endpoint,
            AdditionalHeaders = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Authorization"] = $"Bearer {token}",
            },
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_client is not null)
        {
            await _client.DisposeAsync().ConfigureAwait(false);
        }

        _initLock.Dispose();
    }
}
