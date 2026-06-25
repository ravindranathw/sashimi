using ClosedXML.Excel;

namespace NoEstimates.Core.Export;

/// <summary>Renders the plan as an Excel <c>.xlsx</c> workbook using ClosedXML, one sheet per section.</summary>
public sealed class ExcelExporter : IReportExporter
{
    public ReportFormat Format => ReportFormat.Excel;

    public string FileExtension => "xlsx";

    public Task ExportAsync(ReportModel model, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(destination);

        using var workbook = new XLWorkbook();
        WriteOverview(workbook, model);
        WriteStories(workbook, model);
        WriteCriteria(workbook, model);
        WriteForecast(workbook, model);
        WriteQuestions(workbook, model);

        workbook.SaveAs(destination);
        return Task.CompletedTask;
    }

    private static void WriteOverview(XLWorkbook wb, ReportModel model)
    {
        var ws = wb.AddWorksheet("Overview");
        var rows = new (string Key, string Value)[]
        {
            ("Epic", model.EpicKey),
            ("Title", model.Title),
            ("Phase", model.Phase),
            ("Estimates mode", model.EstimatesMode ? "on" : "off"),
            ("Complexity", model.Complexity ?? ""),
            ("Similar past items", model.SimilarWorkCount.ToString()),
            ("Generated", model.GeneratedAt.ToString("yyyy-MM-dd")),
        };

        var row = 1;
        foreach (var (key, value) in rows)
        {
            ws.Cell(row, 1).Value = key;
            ws.Cell(row, 2).Value = value;
            row++;
        }

        ws.Column(1).Style.Font.Bold = true;
        ws.Columns().AdjustToContents();
    }

    private static void WriteStories(XLWorkbook wb, ReportModel model)
    {
        var ws = wb.AddWorksheet("Stories");
        Header(ws, "ID", "Title", "Intent", "Size", "Points", "Accepted", "Suggested splits");
        var row = 2;
        foreach (var s in model.Stories)
        {
            ws.Cell(row, 1).Value = s.Id;
            ws.Cell(row, 2).Value = s.Title;
            ws.Cell(row, 3).Value = s.Intent ?? "";
            ws.Cell(row, 4).Value = s.SizeFlag;
            ws.Cell(row, 5).Value = s.Points.HasValue ? s.Points.Value : Blank.Value;
            ws.Cell(row, 6).Value = s.Accepted;
            ws.Cell(row, 7).Value = string.Join("; ", s.SplitSuggestions);
            row++;
        }

        ws.Columns().AdjustToContents();
    }

    private static void WriteCriteria(XLWorkbook wb, ReportModel model)
    {
        var ws = wb.AddWorksheet("Acceptance Criteria");
        Header(ws, "Story", "Criterion ID", "Text", "Status", "Verified by");
        var row = 2;
        foreach (var s in model.Stories)
        {
            foreach (var ac in s.AcceptanceCriteria)
            {
                ws.Cell(row, 1).Value = s.Id;
                ws.Cell(row, 2).Value = ac.Id;
                ws.Cell(row, 3).Value = ac.Text;
                ws.Cell(row, 4).Value = ac.Status;
                ws.Cell(row, 5).Value = ac.VerifiedBy ?? "";
                row++;
            }
        }

        ws.Columns().AdjustToContents();
    }

    private static void WriteForecast(XLWorkbook wb, ReportModel model)
    {
        var ws = wb.AddWorksheet("Forecast");
        if (model.Forecast is not { } f)
        {
            ws.Cell(1, 1).Value = "No forecast produced yet.";
            return;
        }

        ws.Cell(1, 1).Value = "Mode";
        ws.Cell(1, 2).Value = f.Mode;
        ws.Cell(2, 1).Value = "Remaining stories";
        ws.Cell(2, 2).Value = f.RemainingStories;
        ws.Cell(3, 1).Value = "Throughput/week";
        ws.Cell(3, 2).Value = f.ThroughputPerWeek.HasValue ? f.ThroughputPerWeek.Value : Blank.Value;
        ws.Cell(4, 1).Value = "Sample size";
        ws.Cell(4, 2).Value = f.SampleSize;
        ws.Cell(5, 1).Value = "Low confidence";
        ws.Cell(5, 2).Value = f.LowConfidence;

        var row = 7;
        Header(ws, row, "Percentile", "Working days", "Date", "Story count");
        row++;
        foreach (var p in f.Percentiles)
        {
            ws.Cell(row, 1).Value = $"P{p.Level}";
            ws.Cell(row, 2).Value = p.WorkingDays.HasValue ? p.WorkingDays.Value : Blank.Value;
            ws.Cell(row, 3).Value = p.Date ?? "";
            ws.Cell(row, 4).Value = p.StoryCount.HasValue ? p.StoryCount.Value : Blank.Value;
            row++;
        }

        foreach (var caveat in f.Caveats)
        {
            ws.Cell(row, 1).Value = "Caveat";
            ws.Cell(row, 2).Value = caveat;
            row++;
        }

        ws.Columns().AdjustToContents();
    }

    private static void WriteQuestions(XLWorkbook wb, ReportModel model)
    {
        var ws = wb.AddWorksheet("Open Questions");
        Header(ws, "ID", "Question", "Resolved", "Answer", "Candidate experts");
        var row = 2;
        foreach (var q in model.Questions)
        {
            ws.Cell(row, 1).Value = q.Id;
            ws.Cell(row, 2).Value = q.Question;
            ws.Cell(row, 3).Value = q.Resolved;
            ws.Cell(row, 4).Value = q.Answer ?? "";
            ws.Cell(row, 5).Value = string.Join(", ", q.CandidateExperts);
            row++;
        }

        ws.Columns().AdjustToContents();
    }

    private static void Header(IXLWorksheet ws, params string[] headers) => Header(ws, 1, headers);

    private static void Header(IXLWorksheet ws, int row, params string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(row, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
        }
    }
}
