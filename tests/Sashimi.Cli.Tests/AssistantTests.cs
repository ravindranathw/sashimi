using Sashimi.Cli;
using Sashimi.Cli.Agents;
using Sashimi.Core.Composition;
using Sashimi.Core.Domain;

namespace Sashimi.Cli.Tests;

public class AssistantTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "sashimi-assistant-tests", Guid.NewGuid().ToString("N"));

    public AssistantTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("/dashboard", ReplAction.Command, "dashboard")]
    [InlineData("/health", ReplAction.Command, "health")]
    [InlineData("status PROJ-1", ReplAction.Command, "status PROJ-1")]
    [InlineData("list", ReplAction.Command, "list")]
    [InlineData("slice PROJ-1 --repo C:\\code", ReplAction.Command, "slice PROJ-1 --repo C:\\code")]
    [InlineData("list the stories that are too big", ReplAction.Question, "list the stories that are too big")]
    [InlineData("status of PROJ-1?", ReplAction.Question, "status of PROJ-1?")]
    [InlineData("help me understand the forecast", ReplAction.Question, "help me understand the forecast")]
    [InlineData("what's left in PROJ-1?", ReplAction.Question, "what's left in PROJ-1?")]
    [InlineData("ask what's left?", ReplAction.Question, "what's left?")]
    [InlineData("statsu", ReplAction.Command, "statsu")]
    public void Repl_tells_commands_from_questions(string line, ReplAction action, string text) =>
        Assert.Equal((action, text), ReplRouter.Route(line));

    [Theory]
    [InlineData("teach me how to use you")]
    [InlineData("how do you estimate")]
    [InlineData("how does your estimation workflow work")]
    public void Repl_sends_questions_about_sashimi_to_the_agent(string line) =>
        Assert.Equal((ReplAction.Question, line), ReplRouter.Route(line));

    [Fact]
    public void Guide_names_every_prompt_command()
    {
        foreach (var command in new[] { "dashboard", "health", "slice", "forecast", "export", "pull", "agent", "status" })
        {
            Assert.Contains(command, SashimiGuide.Text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("exit", ReplAction.Exit)]
    [InlineData("/quit", ReplAction.Exit)]
    [InlineData("/new", ReplAction.NewConversation)]
    [InlineData("   ", ReplAction.Nothing)]
    [InlineData("/", ReplAction.Nothing)]
    public void Repl_handles_session_words(string line, ReplAction action) =>
        Assert.Equal(action, ReplRouter.Route(line).Action);

    [Fact]
    public void Claude_chat_has_no_builtin_tools_and_allows_only_reading_tools()
    {
        var args = AgentCommandLine.ClaudeChat("mcp.json", resumeSessionId: "abc").ToList();

        Assert.Equal("", args[args.IndexOf("--tools") + 1]);
        Assert.Contains("--strict-mcp-config", args);
        Assert.Equal("abc", args[args.IndexOf("--resume") + 1]);
        var allowed = args[args.IndexOf("--allowedTools") + 1].Split(',');
        Assert.Equal(ReadOnlyTools.Names.Select(n => "mcp__sashimi__" + n), allowed);
    }

    [Fact]
    public void Copilot_chat_limits_tools_and_switches_off_other_servers()
    {
        var args = AgentCommandLine.CopilotChat("why?", "mcp.json", "id-1", firstTurn: false, ["azure", "sashimi"]).ToList();

        Assert.Equal("why?", args[args.IndexOf("-p") + 1]);
        var available = Assert.Single(args, a => a.StartsWith("--available-tools=", StringComparison.Ordinal));
        Assert.DoesNotContain("propose", available, StringComparison.Ordinal);
        Assert.DoesNotContain("--allow-all-tools", args);
        Assert.Equal("azure", args[args.IndexOf("--disable-mcp-server") + 1]);
        Assert.Single(args, a => a == "--disable-mcp-server");
    }

    [Fact]
    public void Interactive_claude_puts_the_prompt_before_multi_value_options()
    {
        var args = AgentCommandLine.Interactive(AgentKind.Claude, "slice it", "mcp.json", ["C:\\code"]);

        Assert.Equal("slice it", args[0]);
        Assert.Equal(["--add-dir", "C:\\code"], args.TakeLast(2));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Persona_is_added_to_chat_only_when_on(bool inCharacter)
    {
        var args = AgentCommandLine.ClaudeChat("mcp.json", null, inCharacter).ToList();
        var instructions = args[args.IndexOf("--append-system-prompt") + 1];

        Assert.Equal(inCharacter, instructions.Contains(Persona.Samurai, StringComparison.Ordinal));
    }

    [Fact]
    public void Slicing_gets_the_voice_only_in_character_and_told_to_keep_stories_plain()
    {
        var sources = new SliceSources([], [], [], []);
        var plain = Path.Combine(_root, "plain");
        SliceSession.Write(plain, IssueKey.Parse("PROJ-1"), sources, "rules");

        Assert.False(File.Exists(Path.Combine(plain, "voice.md")));
        Assert.DoesNotContain("voice.md", SliceSession.Prompt(IssueKey.Parse("PROJ-1"), "f", false), StringComparison.Ordinal);
        Assert.Contains(
            "keep all story and tool text plain",
            SliceSession.Prompt(IssueKey.Parse("PROJ-1"), "f", false, inCharacter: true),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Thinking_line_comes_from_the_list_only_in_character()
    {
        Assert.Contains(Persona.ThinkingLine(true, new Random(1)), Persona.ThinkingLines);
        Assert.Equal("Thinking...", Persona.ThinkingLine(false));
        Assert.DoesNotContain(Persona.ThinkingLines, l => l.Contains("claude", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(AgentKind.Claude)]
    [InlineData(AgentKind.Copilot)]
    public void Agents_never_inherit_the_tracker_token(AgentKind agent) =>
        Assert.Contains("ATLASSIAN_API_TOKEN", ApiKeyGuard.VariablesToRemove(agent));

    [Fact]
    public void Slicing_gets_no_shell_and_no_other_servers()
    {
        var claude = AgentCommandLine.Interactive(AgentKind.Claude, "p", "mcp.json", []).ToList();
        Assert.Equal("Read,Grep,Glob,WebFetch,AskUserQuestion", claude[claude.IndexOf("--tools") + 1]);

        var copilot = AgentCommandLine.Interactive(AgentKind.Copilot, "p", "mcp.json", [], ["other", "sashimi"]);
        Assert.Contains("--deny-tool=shell", copilot);
        Assert.Contains("--deny-tool=write", copilot);
        Assert.Equal("other", copilot[^1]);
    }

    [Fact]
    public void Claude_reply_is_parsed()
    {
        var reply = AgentCommandLine.ParseClaudeReply("""{"result":"hi","session_id":"s1","is_error":false}""");

        Assert.Equal(("hi", "s1", false), reply);
    }

    [Fact]
    public void Npm_shim_resolves_to_the_program_behind_it()
    {
        Directory.CreateDirectory(Path.Combine(_root, "node_modules", "pkg"));
        File.WriteAllText(Path.Combine(_root, "node_modules", "pkg", "loader.js"), "");
        var shim = Path.Combine(_root, "tool.cmd");
        File.WriteAllText(shim, """
            IF EXIST "%dp0%\node.exe" (SET "_prog=%dp0%\node.exe")
            "%_prog%"  "%dp0%\node_modules\pkg\loader.js" %*
            """);

        var executable = AgentProcess.FromShim(shim);

        Assert.NotNull(executable);
        Assert.Equal("node", executable.FileName);
        Assert.EndsWith("loader.js", Assert.Single(executable.PrefixArgs), StringComparison.Ordinal);
    }

    [Fact]
    public void Slice_folder_lists_the_sources_and_copies_documents()
    {
        var spec = Path.Combine(_root, "spec.md");
        File.WriteAllText(spec, "# Spec");
        var sources = new SliceSources([_root], [spec], ["https://example.com/design"], ["mobile only"]);
        var folder = Path.Combine(_root, "session");

        SliceSession.Validate(sources);
        SliceSession.Write(folder, IssueKey.Parse("PROJ-1"), sources, "the rules");

        var text = File.ReadAllText(Path.Combine(folder, "sources.md"));
        Assert.Contains(_root, text, StringComparison.Ordinal);
        Assert.Contains("documents/1-spec.md", text, StringComparison.Ordinal);
        Assert.Contains("https://example.com/design", text, StringComparison.Ordinal);
        Assert.Contains("mobile only", text, StringComparison.Ordinal);
        Assert.Equal("# Spec", File.ReadAllText(Path.Combine(folder, "documents", "1-spec.md")));
    }

    [Theory]
    [InlineData("missing-repo", null, null)]
    [InlineData(null, "missing.md", null)]
    [InlineData(null, null, "file:///etc/passwd")]
    public void Slice_rejects_bad_sources(string? repo, string? document, string? url)
    {
        var sources = new SliceSources(
            repo is null ? [] : [Path.Combine(_root, repo)],
            document is null ? [] : [Path.Combine(_root, document)],
            url is null ? [] : [url],
            []);

        Assert.Throws<ArgumentException>(() => SliceSession.Validate(sources));
    }
}
