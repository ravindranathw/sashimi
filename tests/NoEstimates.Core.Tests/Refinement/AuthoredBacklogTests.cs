using NoEstimates.Core.Domain;
using NoEstimates.Core.Refinement;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Ticketing;
using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Refinement;

public class AuthoredBacklogTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public AuthoredBacklogTests() =>
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    private string Path_ => Path.Combine(_root, "authored-backlog.csv");

    private static AuthoredItem Item(string key, string type, string summary) => new()
    {
        Key = IssueKey.Parse(key),
        Summary = summary,
        IssueType = type,
    };

    [Fact]
    public async Task Writes_header_once_then_appends_rows()
    {
        var writer = new CsvAuthoredBacklogWriter(Path_, _clock);

        await writer.AppendAsync(Item("DRAFT-1", "Epic", "Batch jobs"));
        await writer.AppendAsync(Item("DRAFT-2", "Story", "Stop a job"));

        var lines = await File.ReadAllLinesAsync(Path_);
        Assert.StartsWith("Key,Summary,Description", lines[0]);
        Assert.Single(lines, l => l.StartsWith("DRAFT-1", StringComparison.Ordinal));
        Assert.Single(lines, l => l.StartsWith("DRAFT-2", StringComparison.Ordinal));
        Assert.Equal(1, lines.Count(l => l.StartsWith("Key,", StringComparison.Ordinal))); // header only once
    }

    [Fact]
    public async Task Quotes_fields_that_contain_commas_so_the_reader_round_trips()
    {
        var writer = new CsvAuthoredBacklogWriter(Path_, _clock);
        await writer.AppendAsync(Item("DRAFT-1", "Epic", "Run, monitor, and control jobs"));

        // The backlog CSV reader must parse the escaped summary back to one field.
        var table = new CsvBacklogTableReader().Read(Path_);
        var row = table.Rows.Single();
        Assert.Equal("Run, monitor, and control jobs", row.Value("Summary"));
    }

    [Fact]
    public async Task Composite_provider_unions_sources_and_tolerates_a_missing_authored_file()
    {
        var primary = new FakePastWorkProvider(new FlowSample
        {
            Key = IssueKey.Parse("XD-1"),
            Summary = "primary work",
            SimilarityScore = 0.5,
        });
        // Point the authored provider at a file that doesn't exist yet — it must not break the query.
        var authored = new ExcelBacklogPastWorkProvider(
            new ExcelBacklog(Path_, new CsvBacklogTableReader()), _clock);
        var composite = new CompositePastWorkProvider(primary, authored);

        var result = await composite.FindSimilarWorkAsync(new SimilarityCriteria { MaxResults = 10 });

        Assert.Single(result);
        Assert.Equal("XD-1", result[0].Key.Value);
    }
}
