using Spectre.Console;

namespace Sashimi.Cli;

/// <summary>
/// The startup banner shown in interactive terminals. Kept out of <see cref="CliRunner"/> — that class
/// is designed to be console-free and unit-testable against plain TextWriters; this talks to the real
/// console directly and is only ever called from <c>Program.cs</c>.
/// </summary>
internal static class Banner
{
    // Pre-rendered rather than drawn live with Spectre's FigletText: the stock Figlet font outlines its
    // letters with / \ and |, which reads as hollow. These are the letterforms of the standard Figlet
    // "Banner3" font with its '#' ink replaced by '@'. Baked in as strings because the wordmark never
    // changes — that keeps a .flf font file, its licence, and a load-at-startup failure mode out of the
    // picture entirely. All rows are 58 characters; keep it that way or the wordmark shears.
    private static readonly string[] Wordmark =
    [
        " @@@@@@     @@@     @@@@@@  @@     @@ @@@@ @@     @@ @@@@ ",
        "@@    @@   @@ @@   @@    @@ @@     @@  @@  @@@   @@@  @@  ",
        "@@        @@   @@  @@       @@     @@  @@  @@@@ @@@@  @@  ",
        " @@@@@@  @@     @@  @@@@@@  @@@@@@@@@  @@  @@ @@@ @@  @@  ",
        "      @@ @@@@@@@@@       @@ @@     @@  @@  @@     @@  @@  ",
        "@@    @@ @@     @@ @@    @@ @@     @@  @@  @@     @@  @@  ",
        " @@@@@@  @@     @@  @@@@@@  @@     @@ @@@@ @@     @@ @@@@ ",
    ];

    // Salmon over the old spring green — the colour of the fish the tool is named for. Strongly-typed
    // rather than "[salmon1]" markup so a bad colour name fails the build, not the CLI's first line.
    private static readonly Style Fish = new(Color.Salmon1);
    private static readonly Style Tagline = new(Color.Grey);

    public static void PrintIfInteractive()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        foreach (var row in Wordmark)
        {
            AnsiConsole.Write(new Text(row, Fish));
            AnsiConsole.WriteLine();
        }

        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Text("thin vertical slices, empirical forecasts, never hours.", Tagline));
        AnsiConsole.WriteLine();
        AnsiConsole.WriteLine();
    }
}
