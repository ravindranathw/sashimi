using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class CsvBacklogTableReaderTests : IDisposable
{
    private readonly string _path = Path.Combine(
        Path.GetTempPath(), "noestimates-csv-tests", Guid.NewGuid().ToString("N") + ".csv");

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
        Write(
            "Issue key,Summary,Labels,Labels",
            "PROJ-1,Epic,backend,auth",
            "PROJ-2,Story,ui,");

        var table = new CsvBacklogTableReader().Read(_path);

        Assert.Equal(["Issue key", "Summary", "Labels", "Labels"], table.Headers);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal("PROJ-1", table.Rows[0].Value("Issue key"));
        Assert.Equal(["backend", "auth"], table.Rows[0].Values("Labels"));
    }

    [Fact]
    public void Honours_quoted_fields_with_commas_quotes_and_newlines()
    {
        Write(
            "Issue key,Summary",
            "PROJ-1,\"Build checkout, fast\"",
            "PROJ-2,\"He said \"\"go\"\"\"",
            "PROJ-3,\"line one\nline two\"");

        var table = new CsvBacklogTableReader().Read(_path);

        Assert.Equal(3, table.Rows.Count);
        Assert.Equal("Build checkout, fast", table.Rows[0].Value("Summary"));
        Assert.Equal("He said \"go\"", table.Rows[1].Value("Summary"));
        Assert.Equal("line one\nline two", table.Rows[2].Value("Summary"));
    }

    [Fact]
    public void Skips_blank_padding_rows()
    {
        Write(
            "Issue key,Summary",
            "PROJ-1,Real",
            ",",
            "");

        var table = new CsvBacklogTableReader().Read(_path);

        Assert.Single(table.Rows);
    }

    [Fact]
    public void End_to_end_parse_yields_a_usable_ticket()
    {
        Write(
            "Issue key,Summary,Issue Type,Status Category",
            "PROJ-1,Build checkout,Epic,Done");

        var backlog = new ExcelBacklog(_path, new CsvBacklogTableReader());
        var ticket = backlog.GetTicket(IssueKey.Parse("PROJ-1"));

        Assert.Equal("Build checkout", ticket.Summary);
        Assert.True(ticket.IsResolved);
    }

    [Fact]
    public void Missing_file_throws_backlog_exception()
    {
        var reader = new CsvBacklogTableReader();

        var ex = Assert.Throws<BacklogException>(() => reader.Read(_path));
        Assert.Contains("not found", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    private void Write(params string[] lines)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, string.Join("\n", lines));
    }
}
