using Spectre.Console;

namespace Sashimi.Cli;

/// <summary>
/// The startup banner shown in interactive terminals. Kept out of <see cref="CliRunner"/> — that class
/// is designed to be console-free and unit-testable against plain TextWriters; this talks to the real
/// console directly and is only ever called from <c>Program.cs</c>.
/// </summary>
internal static class Banner
{
    private const int SideBySideMinWidth = 70;

    private const string Slices =
        "\n[#F0795F]▐████████████▌[/]\n\n   [#E8654F]▐████████████▌[/]\n\n[#F6B5A6]▐████████████▌[/]";

    // The half-block glyphs need a UTF-8 console; on a legacy code page they'd print as '?'.
    private static bool TryUseUtf8()
    {
        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static void PrintIfInteractive()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        var title = new FigletText("sashimi")
            .LeftJustified()
            .Color(Color.Salmon1);

        // The staggered salmon slices from the deck cover, drawn with half blocks for rounded ends. Side by
        // side with the title only when the terminal is wide enough; otherwise the title stands alone.
        if (AnsiConsole.Profile.Width >= SideBySideMinWidth && TryUseUtf8())
        {
            var grid = new Grid().AddColumn().AddColumn();
            grid.AddRow(title, new Markup(Slices));
            AnsiConsole.Write(grid);
        }
        else
        {
            AnsiConsole.Write(title);
        }

        AnsiConsole.MarkupLine("[grey]Thin vertical slices, empirical forecasts, never hours.[/]");
        AnsiConsole.WriteLine();
    }
}
