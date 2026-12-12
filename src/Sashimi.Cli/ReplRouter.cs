using Sashimi.Core.Domain;

namespace Sashimi.Cli;

public enum ReplAction
{
    Nothing,
    Exit,
    NewConversation,
    Command,
    Question,
}

/// <summary>
/// Decides whether a typed line is a command or a question for the agent. "/…" is always a command. A
/// bare command word counts only when the rest looks like its arguments, so "list the stories that are
/// too big" is asked, not run.
/// </summary>
public static class ReplRouter
{
    private static readonly HashSet<string> Commands = new(StringComparer.OrdinalIgnoreCase)
    {
        "help", "begin", "status", "resume", "list", "forecast", "export", "switch-backlog", "config",
        "restart", "stop", "dashboard", "health", "agent", "persona", "ask", "slice", "pull",
    };

    public static (ReplAction Action, string Text) Route(string line)
    {
        var text = line.Trim();
        var slashed = text.StartsWith('/');
        if (slashed)
        {
            text = text[1..].Trim();
        }

        if (text.Length == 0)
        {
            return (ReplAction.Nothing, "");
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var first = words[0].ToLowerInvariant();

        if (words.Length == 1 && first is "exit" or "quit")
        {
            return (ReplAction.Exit, "");
        }

        if (words.Length == 1 && first is "new" or "clear")
        {
            return (ReplAction.NewConversation, "");
        }

        // "ask what's left" is a question: keeping it whole stops the tokenizer eating its quotes.
        if (first == "ask" && words.Length > 1 && !text.Contains("--agent", StringComparison.OrdinalIgnoreCase))
        {
            return (ReplAction.Question, text[(text.IndexOf(' ') + 1)..].Trim());
        }

        // A lone unknown word is more likely a typo than a question worth spending quota on.
        var isCommand = slashed || words.Length == 1 || (Commands.Contains(first) && LooksLikeArguments(first, words));
        return (isCommand ? ReplAction.Command : ReplAction.Question, text);
    }

    private static bool LooksLikeArguments(string command, string[] words)
    {
        var next = words[1];
        if (next.StartsWith('-'))
        {
            return true;
        }

        return command switch
        {
            "begin" or "status" or "resume" or "forecast" or "export" or "slice" => IssueKey.TryParse(next, out _),
            "config" => next.ToLowerInvariant() is "list" or "get" or "set" or "unset",
            "agent" => words.Length == 2 && next.ToLowerInvariant() is "claude" or "copilot",
            "persona" => words.Length == 2 && next.ToLowerInvariant() is "samurai" or "plain",
            "switch-backlog" => next.Contains('.'),
            "pull" => words.Length == 2 || words[2].StartsWith('-'),
            "ask" => true,
            _ => false,
        };
    }
}
