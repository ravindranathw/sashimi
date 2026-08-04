using Spectre.Console;

namespace Sashimi.Cli;

/// <summary>
/// The startup banner shown in interactive terminals. Kept out of <see cref="CliRunner"/> — that class
/// is designed to be console-free and unit-testable against plain TextWriters; this talks to the real
/// console directly and is only ever called from <c>Program.cs</c>.
/// </summary>
internal static class Banner
{
    // Three separate pieces, not one continuous block: the gaps are the point — each slice stands alone.
    private const string SliceTop = "╭──╮╭──╮╭──╮";
    private const string SliceMiddle = "│≋≋││≋≋││≋≋│";
    private const string SliceBottom = "╰──╯╰──╯╰──╯";

    // Strongly-typed styles rather than "[salmon1]" markup so a bad colour name is a compile error
    // instead of an exception thrown at CLI startup, where it would be worst.
    private static readonly Style Fish = new(Color.Salmon1);
    private static readonly Style Wordmark = new(Color.SpringGreen1, null, Decoration.Bold);
    private static readonly Style Tagline = new(Color.Grey);

    public static void PrintIfInteractive()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        AnsiConsole.Write(new Text($"  {SliceTop}   ", Fish));
        AnsiConsole.Write(new Text("sashimi", Wordmark));
        AnsiConsole.WriteLine();

        AnsiConsole.Write(new Text($"  {SliceMiddle}", Fish));
        AnsiConsole.WriteLine();

        AnsiConsole.Write(new Text($"  {SliceBottom}   ", Fish));
        AnsiConsole.Write(new Text("thin vertical slices, empirical forecasts, never hours.", Tagline));
        AnsiConsole.WriteLine();
        AnsiConsole.WriteLine();
    }
}
