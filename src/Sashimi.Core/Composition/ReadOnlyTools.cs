namespace Sashimi.Core.Composition;

/// <summary>
/// The MCP tools that only read. A server started with SASHIMI_READ_ONLY=1 offers these and nothing else,
/// so a chat agent connected to it cannot slice or change a plan, whatever it is asked to do. Anything not
/// listed here is treated as writing: a new tool stays hidden from chat until it is added on purpose.
/// </summary>
public static class ReadOnlyTools
{
    public const string EnvironmentVariable = "SASHIMI_READ_ONLY";

    public static readonly IReadOnlyList<string> Names =
    [
        "sashimi_list",
        "sashimi_status",
        "sashimi_resume",
        "sashimi_forecast_explain",
        "sashimi_get_reference_ticket",
    ];
}
