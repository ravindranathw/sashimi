using System.Text.Json;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Persistence;

public class StateSerializationTests
{
    private static EpicState Sample() => new()
    {
        EpicKey = IssueKey.Parse("PROJ-42"),
        Phase = Phase.StoriesProposed,
        EstimatesMode = true,
        Complexity = "needs_research",
        Ticket = new Ticket
        {
            Key = IssueKey.Parse("PROJ-42"),
            Summary = "Big epic",
            Description = "Do the work",
            IssueType = "Epic",
            Status = "In Progress",
            StatusCategory = "In Progress",
            Labels = ["backend", "api"],
            Components = ["payments"],
            Assignee = new Person("Alice", "a-1"),
            Created = new DateTimeOffset(2024, 1, 1, 9, 0, 0, TimeSpan.Zero),
        },
        CreatedAt = new DateTimeOffset(2024, 1, 1, 9, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2024, 1, 2, 9, 0, 0, TimeSpan.Zero),
        NextAction = "Draft acceptance criteria.",
    };

    [Fact]
    public void Round_trips_through_json()
    {
        var json = JsonSerializer.Serialize(Sample(), StateSerialization.Options);
        var back = JsonSerializer.Deserialize<EpicState>(json, StateSerialization.Options);

        Assert.NotNull(back);
        // Record equality compares list members by reference, so compare the canonical JSON instead.
        Assert.Equal(json, JsonSerializer.Serialize(back, StateSerialization.Options));
    }

    [Fact]
    public void Issue_key_serializes_as_canonical_string()
    {
        var json = JsonSerializer.Serialize(Sample(), StateSerialization.Options);

        Assert.Contains("\"PROJ-42\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Phase_serializes_as_name_not_number()
    {
        var json = JsonSerializer.Serialize(Sample(), StateSerialization.Options);

        Assert.Contains("StoriesProposed", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"phase\": 5", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Issue_key_converter_reads_back_value()
    {
        var key = IssueKey.Parse("ABC-7");
        var json = JsonSerializer.Serialize(key, StateSerialization.Options);
        var back = JsonSerializer.Deserialize<IssueKey>(json, StateSerialization.Options);

        Assert.Equal(key, back);
    }
}
