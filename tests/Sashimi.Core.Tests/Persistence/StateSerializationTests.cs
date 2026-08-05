using System.Text.Json;
using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.Persistence;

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

    [Fact]
    public void Question_written_before_affectsScope_existed_reads_back_as_scope_affecting()
    {
        // State on disk predates the field. Defaulting to true is the safe direction: an old epic-level
        // question we know nothing about should make the forecast cautious, not silently pass.
        const string legacy = """{"id":"Q1","question":"Is this one epic or two?","resolved":false}""";

        var question = JsonSerializer.Deserialize<OpenQuestion>(legacy, StateSerialization.Options);

        Assert.True(question!.AffectsScope);
    }
}
