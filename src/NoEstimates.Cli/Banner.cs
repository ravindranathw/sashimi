using Spectre.Console;

namespace NoEstimates.Cli;

/// <summary>
/// The startup banner shown in interactive terminals. Kept out of <see cref="CliRunner"/> — that class
/// is designed to be console-free and unit-testable against plain TextWriters; this talks to the real
/// console directly and is only ever called from <c>Program.cs</c>.
/// </summary>
internal static class Banner
{
    public static void PrintIfInteractive()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        AnsiConsole.Write(
            new FigletText("#no-estimates")
                .LeftJustified()
                .Color(Color.SpringGreen1));
        AnsiConsole.MarkupLine("[grey]#NoEstimates — right-sized stories, empirical forecasts, never hours.[/]");
        AnsiConsole.WriteLine();
    }
}
