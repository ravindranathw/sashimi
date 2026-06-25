using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing.Jira;

namespace NoEstimates.Core.Tests.Ticketing;

public class CycleTimeCalculatorTests
{
    private static Ticket With(DateTimeOffset? created, DateTimeOffset? started, DateTimeOffset? resolved) =>
        new()
        {
            Key = IssueKey.Parse("PROJ-1"),
            Summary = "x",
            Created = created,
            Started = started,
            Resolved = resolved,
        };

    private static readonly DateTimeOffset Day0 = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Unresolved_returns_null()
    {
        Assert.Null(CycleTimeCalculator.Compute(With(Day0, Day0, null)));
    }

    [Fact]
    public void Uses_started_to_resolved_when_started_known()
    {
        var cycle = CycleTimeCalculator.Compute(With(Day0, Day0.AddDays(1), Day0.AddDays(4)));

        Assert.Equal(TimeSpan.FromDays(3), cycle);
    }

    [Fact]
    public void Falls_back_to_created_when_started_unknown()
    {
        var cycle = CycleTimeCalculator.Compute(With(Day0, null, Day0.AddDays(2)));

        Assert.Equal(TimeSpan.FromDays(2), cycle);
    }

    [Fact]
    public void Returns_null_when_no_start_anchor()
    {
        Assert.Null(CycleTimeCalculator.Compute(With(null, null, Day0.AddDays(2))));
    }

    [Fact]
    public void Negative_interval_returns_null()
    {
        var cycle = CycleTimeCalculator.Compute(With(Day0.AddDays(5), null, Day0));

        Assert.Null(cycle);
    }
}
