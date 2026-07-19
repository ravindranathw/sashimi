using NoEstimates.Core.Domain;
using NoEstimates.Core.Refinement;
using NoEstimates.Core.Tests.TestDoubles;

namespace NoEstimates.Core.Tests.Refinement;

public class BacklogRefinementSuggesterTests
{
    private static FlowSample Sample(string key, string summary, double score) => new()
    {
        Key = IssueKey.Parse(key),
        Summary = summary,
        SimilarityScore = score,
    };

    [Fact]
    public async Task Turns_similar_backlog_work_into_grounded_suggestions()
    {
        var provider = new FakePastWorkProvider(
            Sample("XD-1", "\"Stop a running job over REST\"", 0.75),
            Sample("XD-2", "\"Launch a job with parameters\"", 0.5));
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch job operations",
            Goal = "Operate batch jobs",
            Scope = ["stop jobs", "launch jobs"],
        };

        var suggestions = await suggester.SuggestAsync(draft);

        Assert.Equal(2, suggestions.Count);
        Assert.Equal("Stop a running job over REST", suggestions[0].Text); // quotes stripped
        Assert.Equal("XD-1", suggestions[0].SourceKey);
        Assert.Equal(0.75, suggestions[0].Relevance);
    }

    [Fact]
    public async Task New_drafts_search_the_whole_backlog_not_the_draft_project()
    {
        var provider = new FakePastWorkProvider();
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Origin = RefinementOrigin.New,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch jobs",
        };

        await suggester.SuggestAsync(draft);

        Assert.NotNull(provider.LastCriteria);
        Assert.Null(provider.LastCriteria!.ProjectKey);
    }

    [Fact]
    public async Task Existing_drafts_stay_scoped_to_their_real_project()
    {
        var provider = new FakePastWorkProvider();
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Origin = RefinementOrigin.Existing,
            Key = IssueKey.Parse("XD-996"),
            Title = "Batch jobs",
        };

        await suggester.SuggestAsync(draft);

        Assert.Equal("XD", provider.LastCriteria!.ProjectKey);
    }

    [Fact]
    public async Task Excludes_the_draft_itself_from_suggestions()
    {
        var provider = new FakePastWorkProvider(
            Sample("XD-996", "\"The epic itself\"", 1.0),
            Sample("XD-2", "\"A real neighbour\"", 0.5));
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Origin = RefinementOrigin.Existing,
            Key = IssueKey.Parse("XD-996"),
            Title = "Batch jobs",
        };

        var suggestions = await suggester.SuggestAsync(draft);

        Assert.Single(suggestions);
        Assert.Equal("XD-2", suggestions[0].SourceKey);
    }
}
