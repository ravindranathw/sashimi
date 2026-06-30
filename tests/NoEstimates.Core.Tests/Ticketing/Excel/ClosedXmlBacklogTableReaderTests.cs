using ClosedXML.Excel;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class ClosedXmlBacklogTableReaderTests : IDisposable
{
    private readonly string _path = Path.Combine(
        Path.GetTempPath(), "noestimates-xlsx-tests", Guid.NewGuid().ToString("N") + ".xlsx");

    public void Dispose()
    {
        if (File.Exists(_path))
        {
            File.Delete(_path);
        }
    }

    [Fact]
    public void Reads_headers_and_rows_including_repeated_columns()
    {
        WriteWorkbook(
            ["Issue key", "Summary", "Labels", "Labels"],
            ["PROJ-1", "Epic", "backend", "auth"],
            ["PROJ-2", "Story", "ui", ""]);

        var table = new ClosedXmlBacklogTableReader().Read(_path);

        Assert.Equal(["Issue key", "Summary", "Labels", "Labels"], table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("PROJ-1", table.Rows[0].Value("Issue key"));
        Assert.Equal(["backend", "auth"], table.Rows[0].Values("Labels"));
    }

    [Fact]
    public void Skips_blank_padding_rows()
    {
        WriteWorkbook(
            ["Issue key", "Summary"],
            ["PROJ-1", "Real"],
            ["", ""]);

        var table = new ClosedXmlBacklogTableReader().Read(_path);

        Assert.Single(table.Rows);
    }

    [Fact]
    public void End_to_end_parse_yields_a_usable_ticket()
    {
        WriteWorkbook(
            ["Issue key", "Summary", "Issue Type", "Status Category"],
            ["PROJ-1", "Build checkout", "Epic", "Done"]);

        var backlog = new ExcelBacklog(_path, new ClosedXmlBacklogTableReader());
        var ticket = backlog.GetTicket(IssueKey.Parse("PROJ-1"));

        Assert.Equal("Build checkout", ticket.Summary);
        Assert.True(ticket.IsResolved);
    }

    [Fact]
    public void Missing_file_throws_backlog_exception()
    {
        var reader = new ClosedXmlBacklogTableReader();

        var ex = Assert.Throws<BacklogException>(() => reader.Read(_path));
        Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private void WriteWorkbook(string[] headers, params string[][] rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Backlog");
        for (var c = 0; c < headers.Length; c++)
        {
            ws.Cell(1, c + 1).Value = headers[c];
        }

        for (var r = 0; r < rows.Length; r++)
        {
            for (var c = 0; c < rows[r].Length; c++)
            {
                ws.Cell(r + 2, c + 1).Value = rows[r][c];
            }
        }

        wb.SaveAs(_path);
    }
}
