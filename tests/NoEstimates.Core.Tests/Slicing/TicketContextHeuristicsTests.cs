using NoEstimates.Core.Domain;
using NoEstimates.Core.Slicing;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Tests.Slicing;

public class TicketContextHeuristicsTests
{
    private static Ticket Ticket(string? description, string[]? labels = null, string[]? components = null) => new()
    {
        Key = IssueKey.Parse("PROJ-1"),
        Summary = "Support batch things",
        IssueType = "Epic",
        Status = "Open",
        StatusCategory = "To Do",
        Description = description,
        Labels = labels ?? [],
        Components = components ?? [],
    };

    [Fact]
    public void Missing_description_is_poor_with_gap()
    {
        var (quality, gaps) = TicketContextHeuristics.Evaluate(Ticket(description: null));

        Assert.Equal(ContextQuality.Poor, quality);
        Assert.Contains(gaps, g => g.Contains("no description", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Short_description_is_poor_with_length_gap()
    {
        var (quality, gaps) = TicketContextHeuristics.Evaluate(Ticket("Do the thing."));

        Assert.Equal(ContextQuality.Poor, quality);
        Assert.Contains(gaps, g => g.Contains("too short", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Substantial_description_is_adequate()
    {
        var description = string.Join(" ", Enumerable.Repeat("The batch runtime must execute jobs.", 10));
        var (quality, _) = TicketContextHeuristics.Evaluate(Ticket(description, labels: ["batch"]));

        Assert.Equal(ContextQuality.Adequate, quality);
    }

    [Fact]
    public void Missing_components_and_labels_is_reported_as_gap_but_not_disqualifying()
    {
        var description = string.Join(" ", Enumerable.Repeat("The batch runtime must execute jobs.", 10));
        var (quality, gaps) = TicketContextHeuristics.Evaluate(Ticket(description));

        Assert.Equal(ContextQuality.Adequate, quality);
        Assert.Contains(gaps, g => g.Contains("components or labels", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Whitespace_only_description_counts_as_missing()
    {
        var (quality, gaps) = TicketContextHeuristics.Evaluate(Ticket("   \n\t  "));

        Assert.Equal(ContextQuality.Poor, quality);
        Assert.Contains(gaps, g => g.Contains("no description", StringComparison.OrdinalIgnoreCase));
    }
}
