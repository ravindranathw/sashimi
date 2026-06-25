using System.Text;

namespace NoEstimates.Core.Export;

/// <summary>Renders the plan as Markdown.</summary>
public sealed class MarkdownExporter : IReportExporter
{
    public ReportFormat Format => ReportFormat.Markdown;

    public string FileExtension => "md";

    public async Task ExportAsync(ReportModel model, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(destination);

        var text = TextReportRenderer.Render(model, markdown: true);
        var bytes = Encoding.UTF8.GetBytes(text);
        await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Renders the plan as plain text.</summary>
public sealed class PlainTextExporter : IReportExporter
{
    public ReportFormat Format => ReportFormat.PlainText;

    public string FileExtension => "txt";

    public async Task ExportAsync(ReportModel model, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(destination);

        var text = TextReportRenderer.Render(model, markdown: false);
        var bytes = Encoding.UTF8.GetBytes(text);
        await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }
}
