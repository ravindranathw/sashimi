using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sashimi.Cli.Agents;

/// <summary>Credential variables that agent processes must not inherit.</summary>
public static class ApiKeyGuard
{
    public const string AllowVariable = "SASHIMI_ALLOW_API_KEY";

    /// <summary>Never handed to an agent: it could read it. The sashimi server uses the stored secret.</summary>
    public const string TrackerToken = "ATLASSIAN_API_TOKEN";

    // These would make Claude Code bill the API instead of the subscription.
    private static readonly string[] Variables = ["ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN"];

    public static IReadOnlyList<string> VariablesToRemove(AgentKind agent) =>
        agent == AgentKind.Claude && Environment.GetEnvironmentVariable(AllowVariable) != "1"
            ? [.. Variables, TrackerToken]
            : [TrackerToken];

    public static IReadOnlyList<string> Present() =>
        Variables.Where(v => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(v))).ToList();
}

/// <summary>A conversation with one agent; follow-up questions keep its context.</summary>
public sealed class AgentChat(SashimiServer server, string stateRoot)
{
    private string? _sessionId;
    private AgentKind? _sessionAgent;

    public void Reset() => _sessionId = null;

    public async Task<string> AskAsync(
        AgentKind agent, string question, bool inCharacter, CancellationToken cancellationToken)
    {
        if (_sessionAgent != agent)
        {
            Reset();
            _sessionAgent = agent;
        }

        var executable = Require(agent);
        var folder = Path.Combine(Path.GetFullPath(stateRoot), "agent");
        // An empty working directory keeps any project's instructions and MCP servers out of the chat.
        var workspace = Path.Combine(folder, "workspace");
        Directory.CreateDirectory(workspace);

        var config = Path.Combine(folder, $"mcp-chat-{agent.ToString().ToLowerInvariant()}.json");
        await File.WriteAllTextAsync(
            config,
            AgentCommandLine.McpConfigJson(agent, server.Locate(), server.ServerEnvironment(readOnly: true)),
            cancellationToken).ConfigureAwait(false);

        var firstTurn = _sessionId is null;
        var sessionId = _sessionId ?? Guid.NewGuid().ToString();
        var args = agent == AgentKind.Claude
            ? AgentCommandLine.ClaudeChat(config, _sessionId, inCharacter)
            : AgentCommandLine.CopilotChat(question, config, sessionId, firstTurn, ConfiguredCopilotServers(), inCharacter);

        var result = await AgentProcess.CaptureAsync(
            executable, args, workspace,
            standardInput: agent == AgentKind.Claude ? question : null,
            removeEnvironment: ApiKeyGuard.VariablesToRemove(agent),
            cancellationToken).ConfigureAwait(false);

        if (agent == AgentKind.Copilot)
        {
            if (result.ExitCode != 0)
            {
                throw Failure(agent, result);
            }

            _sessionId = sessionId;
            return result.Output.Trim();
        }

        try
        {
            var reply = AgentCommandLine.ParseClaudeReply(result.Output);
            if (reply.IsError || result.ExitCode != 0)
            {
                throw new IOException($"claude: {(reply.Text.Length > 0 ? reply.Text : result.Error.Trim())}");
            }

            _sessionId = reply.SessionId;
            return reply.Text.Trim();
        }
        catch (JsonException)
        {
            throw Failure(agent, result);
        }
    }

    public static Executable Require(AgentKind agent)
    {
        var name = agent.ToString().ToLowerInvariant();
        return AgentProcess.Find(name)
            ?? throw new IOException($"'{name}' was not found on PATH. Install it, or switch with /agent.");
    }

    private static IOException Failure(AgentKind agent, ProcessResult result)
    {
        var detail = result.Error.Trim().Length > 0 ? result.Error.Trim() : result.Output.Trim();
        if (detail.Length > 800)
        {
            detail = detail[..800] + "…";
        }

        return new IOException($"{agent.ToString().ToLowerInvariant()} exited with code {result.ExitCode}. {detail}");
    }

    /// <summary>The user's own Copilot MCP servers, so chat and slice can switch them off.</summary>
    public static IReadOnlyList<string> ConfiguredCopilotServers()
    {
        var home = Environment.GetEnvironmentVariable("COPILOT_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".copilot");
        var path = Path.Combine(home, "mcp-config.json");
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            var servers = JsonNode.Parse(File.ReadAllText(path), documentOptions: options)?["mcpServers"] as JsonObject;
            return servers?.Select(kv => kv.Key).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
