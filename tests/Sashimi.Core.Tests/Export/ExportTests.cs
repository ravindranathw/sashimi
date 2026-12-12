using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Sashimi.Core.Domain;
using Sashimi.Core.Export;
using Sashimi.Core.Persistence;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Export;

public class ExportTests
{
    private static EpicState RichState() => new()
    {
        EpicKey = IssueKey.Parse("PROJ-1"),
        Phase = Phase.PointsEstimated,
        EstimatesMode = true,
        Complexity = "needs_research",
        Ticket = new Ticket
        {
            Key = IssueKey.Parse("PROJ-1"),
            Summary = "Build checkout flow",
            Description = "Customers can pay for their cart.",
        },
        SimilarWork =
        [
            new FlowSample { Key = IssueKey.Parse("PROJ-100"), Summary = "old", Resolved = DateTimeOffset.UnixEpoch },
        ],
        Stories =
        [
            new Story
            {
                Id = "S1", Title = "Add cart page", Intent = "see items", SizeFlag = SizeFlag.Ok,
                Points = 2, Accepted = true,
                AcceptanceCriteria =
                [
                    new AcceptanceCriterion { Id = "S1-AC1", Text = "Cart lists items", Status = AcceptanceStatus.Verified, VerifiedBy = "PO" },
                ],
            },
            new Story
            {
                Id = "S2", Title = "Add payment and refund", SizeFlag = SizeFlag.TooBig, Points = 3,
                SplitSuggestions = ["Add payment", "refund"],
            },
        ],
        Questions =
        [
            new OpenQuestion { Id = "Q1", Question = "Which gateway?", Resolved = false, CandidateExperts = [new Expert { Name = "Alice", Reason = "git" }] },
        ],
        Forecast = new Forecast
        {
            Mode = ForecastMode.When,
            RemainingStoryCount = 2,
            SampleSize = 12,
            ThroughputPerWeek = 1.0,
            Percentiles = [new ForecastPercentile { Level = 85, WorkingDays = 10, Date = DateTimeOffset.UnixEpoch }],
            Caveats = ["small sample"],
        },
        UpdatedAt = new DateTimeOffset(2024, 6, 1, 0, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public void Builder_projects_state_into_report_model()
    {
        var model = ReportModelBuilder.FromState(RichState());

        Assert.Equal("PROJ-1", model.EpicKey);
        Assert.Equal("Build checkout flow", model.Title);
        Assert.Equal(2, model.Stories.Count);
        Assert.Equal(2, model.Stories[0].Points);
        Assert.NotNull(model.Forecast);
        Assert.Single(model.Questions);
    }

    [Theory]
    [InlineData(ReportFormat.Markdown)]
    [InlineData(ReportFormat.PlainText)]
    public async Task Text_exporters_include_key_content(ReportFormat format)
    {
        var text = await RenderTextAsync(format);

        Assert.Contains("Build checkout flow", text, StringComparison.Ordinal);
        Assert.Contains("S1", text, StringComparison.Ordinal);
        Assert.Contains("Add payment and refund", text, StringComparison.Ordinal);
        Assert.Contains("P85", text, StringComparison.Ordinal);
        Assert.Contains("Which gateway?", text, StringComparison.Ordinal);
        // The whole point: never hours.
        Assert.DoesNotContain("hour", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Markdown_uses_markdown_headings()
    {
        var text = await RenderTextAsync(ReportFormat.Markdown);

        Assert.Contains("# PROJ-1", text, StringComparison.Ordinal);
        Assert.Contains("## Stories", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Word_exporter_produces_readable_docx_with_content()
    {
        using var stream = new MemoryStream();
        await new WordExporter().ExportAsync(ReportModelBuilder.FromState(RichState()), stream);
        stream.Position = 0;

        using var doc = WordprocessingDocument.Open(stream, isEditable: false);
        var text = doc.MainDocumentPart!.Document.Body!.InnerText;

        Assert.Contains("Build checkout flow", text, StringComparison.Ordinal);
        Assert.Contains("Add cart page", text, StringComparison.Ordinal);
        Assert.Contains("P85", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Excel_exporter_produces_workbook_with_sheets_and_rows()
    {
        using var stream = new MemoryStream();
        await new ExcelExporter().ExportAsync(ReportModelBuilder.FromState(RichState()), stream);
        stream.Position = 0;

        using var wb = new XLWorkbook(stream);
        Assert.True(wb.TryGetWorksheet("Stories", out var stories));
        Assert.Equal("S1", stories.Cell(2, 1).GetString());
        Assert.Equal("Add cart page", stories.Cell(2, 2).GetString());

        Assert.True(wb.TryGetWorksheet("Forecast", out var forecast));
        Assert.Contains("When", forecast.Cell(1, 2).GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Service_writes_file_at_chosen_path()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var service = ReportExportService.CreateDefault();
            var path = Path.Combine(dir, "exports", "plan.md");

            var written = await service.ExportToFileAsync(RichState(), ReportFormat.Markdown, path);

            Assert.Equal(path, written);
            Assert.True(File.Exists(path));
            Assert.Contains("Build checkout flow", await File.ReadAllTextAsync(path), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void ResolveConfinedPath_defaults_when_no_path_given()
    {
        var service = ReportExportService.CreateDefault();
        var root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));

        var resolved = service.ResolveConfinedPath(root, path: null, RichState(), ReportFormat.Markdown);

        Assert.Equal(service.DefaultPath(root, RichState(), ReportFormat.Markdown), resolved);
    }

    [Fact]
    public void ResolveConfinedPath_allows_relative_path_within_root()
    {
        var service = ReportExportService.CreateDefault();
        var root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));

        var state = RichState();
        var path = $"epics/{state.EpicKey.Value}/exports/review.md";
        var resolved = service.ResolveConfinedPath(root, path, state, ReportFormat.Markdown);

        Assert.Equal(Path.GetFullPath(Path.Combine(root, path)), resolved);
    }

    [Theory]
    [InlineData("cli.json")]
    [InlineData("authored-backlog.csv")]
    [InlineData("epics/{0}/epic.json")]
    [InlineData("epics/{0}/exports/plan.json")]
    [InlineData("epics/{0}/exports/../epic.md")]
    public void ResolveConfinedPath_will_not_overwrite_other_state_files(string path)
    {
        var service = ReportExportService.CreateDefault();
        var root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
        var state = RichState();

        Assert.Throws<ArgumentException>(() => service.ResolveConfinedPath(
            root, string.Format(path, state.EpicKey.Value), state, ReportFormat.Markdown));
    }

    [Theory]
    [InlineData("../../../windows/win.ini")]
    [InlineData("..\\..\\escape.md")]
    public void ResolveConfinedPath_rejects_traversal_outside_root(string maliciousPath)
    {
        var service = ReportExportService.CreateDefault();
        var root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));

        Assert.Throws<ArgumentException>(
            () => service.ResolveConfinedPath(root, maliciousPath, RichState(), ReportFormat.Markdown));
    }

    [Fact]
    public void ResolveConfinedPath_rejects_absolute_path_outside_root()
    {
        var service = ReportExportService.CreateDefault();
        var root = Path.Combine(Path.GetTempPath(), "sashimi-tests", Guid.NewGuid().ToString("N"));
        var outsideAbsolutePath = Path.Combine(Path.GetTempPath(), "sashimi-tests-outside", "plan.md");

        Assert.Throws<ArgumentException>(
            () => service.ResolveConfinedPath(root, outsideAbsolutePath, RichState(), ReportFormat.Markdown));
    }

    private static async Task<string> RenderTextAsync(ReportFormat format)
    {
        var exporter = ReportExportService.CreateDefault().Resolve(format);
        using var stream = new MemoryStream();
        await exporter.ExportAsync(ReportModelBuilder.FromState(RichState()), stream);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
}
