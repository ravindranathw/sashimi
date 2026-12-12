using System.ComponentModel;
using ModelContextProtocol.Server;
using Sashimi.Core.Composition;
using Sashimi.Core.Domain;
using Sashimi.Core.Export;
using Sashimi.Core.Workflow;

namespace Sashimi.Mcp.Tools;

/// <summary>Export tool: render the finished plan to a document (v1 replacement for Jira write-back).</summary>
[McpServerToolType]
public static class ExportTools
{
    [McpServerTool(Name = "sashimi_export")]
    [Description("Export the plan to a document. format: 'md', 'txt', 'docx', or 'xlsx'. If no path is " +
                 "given, writes under the epic's state folder. v1 does not write back to Jira.")]
    public static async Task<object> ExportAsync(
        ReportExportService exporter,
        IWorkflowEngine engine,
        ServerOptions options,
        string issueKey,
        [Description("'md', 'txt', 'docx', or 'xlsx'.")] string format,
        [Description("Optional output path, relative to the state root; defaults to epics/KEY/exports/plan.<ext>. " +
                     "Must be under epics/KEY/exports/ and end with the format's extension.")] string? path = null,
        CancellationToken cancellationToken = default)
    {
        var state = await engine.ResumeAsync(IssueKey.Parse(issueKey), cancellationToken).ConfigureAwait(false);
        var reportFormat = ParseFormat(format);
        var target = exporter.ResolveConfinedPath(options.StateRoot, path, state, reportFormat);
        var written = await exporter.ExportToFileAsync(state, reportFormat, target, cancellationToken)
            .ConfigureAwait(false);
        return new { path = written, format = reportFormat.ToString() };
    }

    private static ReportFormat ParseFormat(string format) => format.ToLowerInvariant() switch
    {
        "md" or "markdown" => ReportFormat.Markdown,
        "txt" or "text" or "plaintext" => ReportFormat.PlainText,
        "docx" or "word" => ReportFormat.Word,
        "xlsx" or "excel" => ReportFormat.Excel,
        _ => throw new ArgumentException($"Unknown format '{format}'. Use md, txt, docx, or xlsx."),
    };
}
