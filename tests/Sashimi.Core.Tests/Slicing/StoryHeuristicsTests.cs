using Sashimi.Core.Domain;
using Sashimi.Core.Slicing;

namespace Sashimi.Core.Tests.Slicing;

public class StoryHeuristicsTests
{
    private static FlowSample Sample(double cycleDays, double score = 0.5) => new()
    {
        Key = IssueKey.Parse("PROJ-1"),
        Summary = "past",
        CycleTime = TimeSpan.FromDays(cycleDays),
        SimilarityScore = score,
    };

    [Fact]
    public void Compound_story_with_two_conjunctions_is_too_big_with_splits()
    {
        var (flag, splits) = StoryHeuristics.Evaluate(
            "Build the API and write the docs and add tests", intent: null, similarWork: [Sample(1)]);

        Assert.Equal(SizeFlag.TooBig, flag);
        Assert.Equal(["Build the API", "write the docs", "add tests"], splits);
    }

    [Fact]
    public void Single_conjunction_with_short_history_is_not_too_big()
    {
        var (flag, _) = StoryHeuristics.Evaluate("Add login and logout", intent: null, similarWork: [Sample(1)]);

        Assert.Equal(SizeFlag.Ok, flag);
    }

    [Fact]
    public void Single_conjunction_becomes_too_big_when_past_work_runs_long()
    {
        // Median cycle time > 3 days lowers the bar for "compound" to a single conjunction.
        var (flag, splits) = StoryHeuristics.Evaluate(
            "Add login and logout", intent: null, similarWork: [Sample(5), Sample(6)]);

        Assert.Equal(SizeFlag.TooBig, flag);
        Assert.Equal(["Add login", "logout"], splits);
    }

    [Fact]
    public void Simple_story_with_history_is_ok()
    {
        var (flag, splits) = StoryHeuristics.Evaluate("Add a logout button", intent: null, similarWork: [Sample(1)]);

        Assert.Equal(SizeFlag.Ok, flag);
        Assert.Empty(splits);
    }

    [Fact]
    public void Simple_story_without_history_is_unknown()
    {
        var (flag, _) = StoryHeuristics.Evaluate("Add a logout button", intent: null, similarWork: []);

        Assert.Equal(SizeFlag.Unknown, flag);
    }

    [Theory]
    [InlineData(new double[] { 2 }, 2)]
    [InlineData(new double[] { 1, 3 }, 2)]
    [InlineData(new double[] { 1, 2, 9 }, 2)]
    public void Median_cycle_days_is_correct(double[] days, double expected)
    {
        var samples = days.Select(d => Sample(d)).ToList();

        Assert.Equal(expected, StoryHeuristics.MedianCycleDays(samples));
    }

    [Fact]
    public void Median_is_null_without_cycle_times()
    {
        var noCycle = new FlowSample { Key = IssueKey.Parse("PROJ-1"), Summary = "x" };

        Assert.Null(StoryHeuristics.MedianCycleDays([noCycle]));
    }

    [Theory]
    [InlineData("Build the REST API for job status", null, "API")]
    [InlineData("Add an endpoint for job status", "so that other services can poll it", "API")]
    [InlineData("Rework the UI for the job list", null, "UI")]
    [InlineData("Add a database migration for job history", null, "data")]
    [InlineData("Refactor the repository layer for jobs", null, "service")]
    public void Single_layer_title_looks_layer_only(string title, string? intent, string expectedLayer)
    {
        var (looksLayerOnly, layer) = StoryHeuristics.EvaluateShape(title, intent);

        Assert.True(looksLayerOnly);
        Assert.Equal(expectedLayer, layer);
    }

    [Fact]
    public void Title_spanning_two_layers_is_not_flagged_as_layer_only()
    {
        var (looksLayerOnly, layer) = StoryHeuristics.EvaluateShape(
            "Add the REST API and the UI for launching a job", intent: null);

        Assert.False(looksLayerOnly);
        Assert.Null(layer);
    }

    [Fact]
    public void Title_with_no_layer_language_is_not_flagged_as_layer_only()
    {
        var (looksLayerOnly, layer) = StoryHeuristics.EvaluateShape(
            "Let operators launch a job with parameters", intent: "so that they can start ad-hoc runs");

        Assert.False(looksLayerOnly);
        Assert.Null(layer);
    }
}
