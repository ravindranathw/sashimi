using System.Text;

namespace NoEstimates.Cli;

/// <summary>
/// Splits one REPL input line into argv-style tokens, honoring double-quoted segments so a path with
/// spaces (e.g. <c>--out "C:\My Reports\plan.md"</c>) survives as a single token.
/// </summary>
public static class ReplTokenizer
{
    public static string[] Tokenize(string line)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        foreach (var c in line)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Clear();
                }
                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        return [.. tokens];
    }
}
