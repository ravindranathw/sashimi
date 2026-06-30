namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// Reads a backlog export file into a <see cref="BacklogTable"/>. The seam keeps the parsing/mapping
/// logic free of any file-format dependency, so it can be unit-tested with an in-memory table and a
/// different format (CSV, Google Sheets export) can drop in later.
/// </summary>
public interface IBacklogTableReader
{
    BacklogTable Read(string filePath);
}
