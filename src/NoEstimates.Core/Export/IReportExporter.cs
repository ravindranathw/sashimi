namespace NoEstimates.Core.Export;

public enum ReportFormat
{
    Markdown = 0,
    PlainText = 1,
    Word = 2,
    Excel = 3,
}

/// <summary>Renders a <see cref="ReportModel"/> to a particular document format. The v1 Jira write-back.</summary>
public interface IReportExporter
{
    ReportFormat Format { get; }

    /// <summary>File extension without the dot, e.g. "md", "txt", "docx", "xlsx".</summary>
    string FileExtension { get; }

    Task ExportAsync(ReportModel model, Stream destination, CancellationToken cancellationToken = default);
}
