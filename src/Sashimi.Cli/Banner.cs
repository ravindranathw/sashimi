using System.Text;
using System.Text.RegularExpressions;
using Spectre.Console;

namespace Sashimi.Cli;

/// <summary>
/// The startup banner shown in interactive terminals. Kept out of <see cref="CliRunner"/> — that class
/// is designed to be console-free and unit-testable against plain TextWriters; this talks to the real
/// console directly and is only ever called from <c>Program.cs</c>.
/// </summary>
internal static partial class Banner
{
    private const int Width = 84;
    private const int LeftWidth = 50;

    private const string Pink = "f8b4a6";
    private const string Muted = "b9b5ab";
    private const string Coral = "f47c62";

    private const string Reset = "\x1b[0m";

    // The figlet "Big" rendering of "Sashimi", baked in so no font file has to ship.
    private static readonly string[] Title =
    [
        @"  _____           _     _           _ ",
        @" / ____|         | |   (_)         (_)",
        @"| (___   __ _ ___| |__  _ _ __ ___  _ ",
        @" \___ \ / _` / __| '_ \| | '_ ` _ \| |",
        @" ____) | (_| \__ \ | | | | | | | | | |",
        @"|_____/ \__,_|___/_| |_|_|_| |_| |_|_|",
    ];

    // Three rounded salmon slices, two rows each, staggered; the top row leans one column right of the bottom.
    private static readonly (string Color, int Offset, int Len)[] Bars =
    [
        ("f47c62", 0, 22),
        ("ea6650", 3, 22),
        ("f8b4a6", 0, 22),
    ];

    public static void PrintIfInteractive()
    {
        if (Console.IsOutputRedirected)
        {
            return;
        }

        if (AnsiConsole.Profile.Capabilities.Ansi && AnsiConsole.Profile.Width >= Width && TryUseUtf8())
        {
            Console.Out.Write(Render());
            return;
        }

        AnsiConsole.Write(
            new FigletText("sashimi")
                .LeftJustified()
                .Color(Color.Salmon1));
        AnsiConsole.MarkupLine("[grey]Thin vertical slices, empirical forecasts, never hours.[/]");
        AnsiConsole.WriteLine();
    }

    // The half-block glyphs need a UTF-8 console; on a legacy code page they'd print as '?'.
    private static bool TryUseUtf8()
    {
        try
        {
            Console.OutputEncoding = Encoding.UTF8;
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static string Render()
    {
        var left = new List<string> { "", Fg(Coral) + "FORECASTING AGENT · MCP CLIENT · CLI", "" };
        left.AddRange(Title.Select(l => Fg(Pink) + l));
        left.Add("");
        left.Add(Fg(Muted) + "Slice thin. Forecast from flow.");
        left.Add("");

        var right = new List<string>();
        for (var i = 0; i < Bars.Length; i++)
        {
            var (color, offset, len) = Bars[i];
            var body = new string('█', len - 4);
            right.Add(new string(' ', offset + 1) + Fg(color) + "▗▟" + body + "▙▖");
            right.Add(new string(' ', offset) + Fg(color) + "▝▜" + body + "▛▘");
            if (i < Bars.Length - 1)
            {
                right.Add("");
            }
        }

        var rows = Math.Max(left.Count, right.Count + 2);
        var sb = new StringBuilder("\n");
        for (var i = 0; i < rows; i++)
        {
            var l = i < left.Count ? left[i] : "";
            var r = i >= 2 && i - 2 < right.Count ? right[i - 2] : "";
            var gap = new string(' ', Math.Max(0, LeftWidth - VisibleLength(l)));
            sb.Append("  ").Append(l).Append(gap).Append(r).Append(Reset).Append('\n');
        }

        return sb.Append('\n').ToString();
    }

    private static string Fg(string hex) => $"\x1b[38;2;{Rgb(hex)}m";

    private static string Rgb(string hex) =>
        string.Join(';', new[] { 0, 2, 4 }.Select(i => Convert.ToInt32(hex.Substring(i, 2), 16)));

    private static int VisibleLength(string s) => AnsiSequence().Replace(s, "").Length;

    [GeneratedRegex("\x1b\\[[0-9;]*m")]
    private static partial Regex AnsiSequence();
}
