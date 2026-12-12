using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Protocol;
using Sashimi.Cli.Agents;
using Sashimi.Core.Composition;
using Sashimi.Core.Domain;
using Sashimi.Core.Rovo;
using Sashimi.Core.Ticketing.Jira;
using Spectre.Console;

namespace Sashimi.Cli;

/// <summary>The commands that need an agent, the MCP server or live Jira: ask, slice, agent, health, pull.</summary>
public sealed class AssistantCommands
{
    private readonly ServerOptions _options;
    private readonly McpConfigManager _mcpConfig;
    private readonly SashimiServer _server;
    private readonly AgentChat _chat;
    private readonly HealthCheck _health;
    private readonly BacklogPuller _puller;

    public AssistantCommands(ServerOptions options, McpConfigManager mcpConfig, IRovoClient rovo, BacklogPuller puller)
    {
        _options = options;
        _mcpConfig = mcpConfig;
        _server = new SashimiServer(options.StateRoot, mcpConfig);
        _chat = new AgentChat(_server, options.StateRoot);
        _health = new HealthCheck(options, _server, rovo);
        _puller = puller;
    }

    private string SettingsPath => Path.Combine(_options.StateRoot, "cli.json");

    public AgentKind DefaultAgent => ReadSetting("agent") == "copilot" ? AgentKind.Copilot : AgentKind.Claude;

    /// <summary>On unless the user chose 'persona plain'.</summary>
    public bool InCharacter => ReadSetting("persona") != "plain";

    private JsonObject ReadSettings()
    {
        try
        {
            return File.Exists(SettingsPath) && JsonNode.Parse(File.ReadAllText(SettingsPath)) is JsonObject json
                ? json
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private string? ReadSetting(string name) =>
        ReadSettings()[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private void SaveSetting(string name, string value)
    {
        var settings = ReadSettings();
        settings[name] = value;
        Directory.CreateDirectory(_options.StateRoot);
        File.WriteAllText(SettingsPath, settings.ToJsonString());
    }

    public int ChoosePersona(string[] args, TextWriter output)
    {
        if (args.Length < 2)
        {
            output.WriteLine($"Persona is {(InCharacter ? "samurai" : "plain")}. Change with: persona samurai|plain");
            return 0;
        }

        var choice = args[1].ToLowerInvariant();
        if (choice is not ("samurai" or "plain"))
        {
            throw new ArgumentException($"unknown persona '{args[1]}'. Use samurai or plain.");
        }

        SaveSetting("persona", choice);
        // A running conversation keeps the voice it started with, so start a new one.
        NewConversation();
        output.WriteLine($"Persona is now {choice}.");
        return 0;
    }

    public void NewConversation() => _chat.Reset();

    public Task<int> HealthAsync(TextWriter output, CancellationToken cancellationToken) =>
        _health.RunAsync(output, cancellationToken);

    public int Agent(string[] args, TextWriter output)
    {
        if (args.Length < 2)
        {
            output.WriteLine($"Questions are answered by {Name(DefaultAgent)}. Change with: agent claude|copilot");
            return 0;
        }

        var agent = AgentCommandLine.Parse(args[1]);
        SaveSetting("agent", Name(agent));
        output.WriteLine($"Questions are now answered by {Name(agent)}.");
        return 0;
    }

    public async Task<int> AskAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var agent = DefaultAgent;
        var words = new List<string>();
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i].Equals("--agent", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                agent = AgentCommandLine.Parse(args[++i]);
            }
            else if (args[i].Equals("--backlog", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                i++; // already applied at startup
            }
            else
            {
                words.Add(args[i]);
            }
        }

        var question = string.Join(' ', words);
        if (string.IsNullOrWhiteSpace(question))
        {
            throw new ArgumentException("ask needs a question, e.g. sashimi ask \"which stories are too big?\"");
        }

        // Blank lines set the thinking line apart from the question above and the answer below.
        error.WriteLine();
        error.WriteLine($"{Persona.ThinkingLine(InCharacter)} (Ctrl+C to cancel)");
        var answer = await _chat.AskAsync(agent, question, InCharacter, cancellationToken);
        error.WriteLine();
        WriteReply(output, answer);
        return 0;
    }

    private static readonly Color ReplyColor = new(224, 160, 96); // soft orange

    /// <summary>Colours the reply in a terminal. Redirected or captured output stays plain text.</summary>
    private static void WriteReply(TextWriter output, string answer)
    {
        if (Console.IsOutputRedirected || !ReferenceEquals(output, Console.Out))
        {
            output.WriteLine(answer);
            return;
        }

        // Text, not markup: brackets in an answer are printed as written.
        AnsiConsole.Write(new Text(answer, new Style(ReplyColor)));
        AnsiConsole.WriteLine();
    }

    public async Task<int> SliceAsync(string[] args, TextWriter output, CancellationToken cancellationToken)
    {
        var positional = args.Length > 1 && !args[1].StartsWith('-') ? args[1] : null;
        var key = IssueKey.Parse(positional
            ?? throw new ArgumentException("slice needs an issue key first, e.g. sashimi slice PROJ-123."));

        var agent = DefaultAgent;
        var estimates = false;
        var repos = new List<string>();
        var documents = new List<string>();
        var urls = new List<string>();
        var notes = new List<string>();
        for (var i = 2; i < args.Length; i++)
        {
            var flag = args[i].ToLowerInvariant();
            if (flag == "--estimates")
            {
                estimates = true;
                continue;
            }

            if (i + 1 >= args.Length)
            {
                throw new ArgumentException($"'{args[i]}' needs a value.");
            }

            var value = args[++i];
            switch (flag)
            {
                case "--repo": repos.Add(value); break;
                case "--doc": documents.Add(value); break;
                case "--url": urls.Add(value); break;
                case "--note": notes.Add(value); break;
                case "--agent": agent = AgentCommandLine.Parse(value); break;
                case "--backlog": break; // already applied at startup
                default: throw new ArgumentException($"unknown slice option '{flag}'.");
            }
        }

        var sources = new SliceSources(repos, documents, urls, notes);
        SliceSession.Validate(sources);
        var executable = AgentChat.Require(agent);
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            throw new ArgumentException("slice opens an interactive agent, so it needs a real terminal.");
        }

        var root = Path.Combine(Path.GetFullPath(_options.StateRoot), "slice");
        var folderName = $"{key.Value}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var folder = Path.Combine(root, folderName);
        var voice = InCharacter ? Persona.Samurai + "\n\n" + Persona.KeepOutOfStories : null;
        SliceSession.Write(folder, key, sources, await GuideAsync(cancellationToken), voice);

        var config = Path.Combine(folder, "mcp.json");
        await File.WriteAllTextAsync(
            config,
            AgentCommandLine.McpConfigJson(agent, _server.Locate(), _server.ServerEnvironment(readOnly: false)),
            cancellationToken);

        if (Environment.GetEnvironmentVariable(ApiKeyGuard.TrackerToken) is { Length: > 0 })
        {
            output.WriteLine(
                "note: the agent is not given ATLASSIAN_API_TOKEN. To read live Jira while slicing, " +
                "store it once with: config set ATLASSIAN_API_TOKEN");
        }

        output.WriteLine($"Opening {Name(agent)} to slice {key.Value}. Exit it (/exit) to come back.");
        var code = await AgentProcess.RunInteractiveAsync(
            executable,
            AgentCommandLine.Interactive(
                agent, SliceSession.Prompt(key, folderName, estimates, voice is not null), config, repos.Select(Path.GetFullPath).ToList(),
                agent == AgentKind.Copilot ? AgentChat.ConfiguredCopilotServers() : null),
            root,
            ApiKeyGuard.VariablesToRemove(agent));

        NewConversation();
        output.WriteLine($"Back in sashimi. See the result with: status {key.Value}");
        return code == 0 ? 0 : 1;
    }

    public async Task<int> PullAsync(string[] args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var project = args.Length > 1 && !args[1].StartsWith('-') ? args[1] : null;
        var months = Option(args, "--months") is { } m
            ? int.TryParse(m, out var n) && n > 0 ? n : throw new ArgumentException("--months must be a positive number.")
            : (int?)null;
        var request = new BacklogPullRequest(project, months, Option(args, "--jql"));
        output.WriteLine($"Fetching from Jira: {request.ToJql()}");

        try
        {
            var (tickets, truncated) = await _puller.PullAsync(request, cancellationToken: cancellationToken);
            if (tickets.Count == 0)
            {
                error.WriteLine("error: Jira returned no issues; no file written.");
                return 1;
            }

            // ToJql has validated the project key, so it is safe in a file name.
            var label = Option(args, "--jql") is null ? project!.ToUpperInvariant() : "query";
            var path = Path.GetFullPath(Option(args, "--out") ?? Path.Combine(
                Path.GetDirectoryName(Path.GetFullPath(_options.StateRoot))!,
                $"backlog-{label}-{DateTime.Now:yyyyMMdd-HHmmss}.csv"));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, BacklogPuller.ToCsv(tickets), cancellationToken);
            output.WriteLine($"Saved {tickets.Count} issues to {path}");
            if (truncated)
            {
                error.WriteLine($"warning: stopped at {tickets.Count} issues; narrow it with --months or --jql.");
            }

            if (args.Contains("--use", StringComparer.OrdinalIgnoreCase))
            {
                return await _mcpConfig.SwitchBacklogAsync(path, output, error);
            }

            output.WriteLine($"Use it with: switch-backlog \"{path}\"");
            return 0;
        }
        catch (Exception ex) when (ex is RovoException or InvalidOperationException or HttpRequestException)
        {
            error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    /// <summary>The server's own workflow guide, so slicing rules live in one place.</summary>
    private async Task<string> GuideAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var client = await _server.ConnectAsync(readOnly: false, cancellationToken);
            var parts = new List<string>();
            foreach (var name in new[] { "sashimi_workflow_guide", "sashimi_slicing_rubric", "sashimi_answer_then_ask" })
            {
                var prompt = await client.GetPromptAsync(name, cancellationToken: cancellationToken);
                parts.AddRange(prompt.Messages.Select(x => x.Content).OfType<TextContentBlock>().Select(x => x.Text));
            }

            return string.Join("\n\n", parts);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException($"the sashimi MCP server did not start: {ex.Message}", ex);
        }
    }

    private static string Name(AgentKind agent) => agent.ToString().ToLowerInvariant();

    private static string? Option(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }
}
