namespace NoEstimates.Core.Ticketing.Excel;

/// <summary>
/// Thrown when a backlog export file cannot be read or used: it is missing, has no recognizable
/// columns, or the requested issue is not present in it. Carries a user-facing message.
/// </summary>
public sealed class BacklogException : Exception
{
    public BacklogException(string message) : base(message)
    {
    }

    public BacklogException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
