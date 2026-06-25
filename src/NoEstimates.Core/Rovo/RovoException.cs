namespace NoEstimates.Core.Rovo;

/// <summary>Raised when the Rovo MCP server returns an error result or an unusable response.</summary>
public sealed class RovoException : Exception
{
    public RovoException(string message)
        : base(message)
    {
    }

    public RovoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
