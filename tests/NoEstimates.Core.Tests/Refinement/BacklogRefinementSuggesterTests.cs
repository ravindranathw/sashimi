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

    [Fact]
    public async Task Grounding_prefers_completed_siblings_under_the_known_parent_epic()
    {
        var epicKey = IssueKey.Parse("XD-1");
        var provider = new FakePastWorkProvider(criteria => criteria.ParentKey == epicKey
            ? [Sample("XD-10", "Sibling story under the epic", 0.4)]
            : [Sample("XD-99", "Unrelated backlog match", 0.9)]);
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Origin = RefinementOrigin.Existing,
            Key = IssueKey.Parse("XD-996"),
            Title = "Export monthly report",
            ParentKey = epicKey,
        };

        var grounding = await suggester.FindGroundingAsync(draft);

        Assert.True(grounding.FromSibling);
        var only = Assert.Single(grounding.Samples);
        Assert.Equal("XD-10", only.Key.Value);
    }

    [Fact]
    public async Task Grounding_falls_back_to_whole_backlog_when_the_epic_has_no_resolved_siblings_yet()
    {
        var epicKey = IssueKey.Parse("XD-1");
        var provider = new FakePastWorkProvider(criteria => criteria.ParentKey == epicKey
            ? [] // no completed siblings under this epic yet
            : [Sample("XD-99", "Whole-backlog match", 0.6)]);
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Origin = RefinementOrigin.Existing,
            Key = IssueKey.Parse("XD-996"),
            Title = "Export monthly report",
            ParentKey = epicKey,
        };

        var grounding = await suggester.FindGroundingAsync(draft);

        Assert.False(grounding.FromSibling);
        var only = Assert.Single(grounding.Samples);
        Assert.Equal("XD-99", only.Key.Value);
        // Both the sibling-scoped probe and the whole-backlog fallback ran.
        Assert.Equal(2, provider.Calls.Count);
    }

    [Fact]
    public async Task Grounding_goes_straight_to_the_whole_backlog_when_no_parent_epic_is_known()
    {
        var provider = new FakePastWorkProvider(Sample("XD-99", "Whole-backlog match", 0.6));
        var suggester = new BacklogRefinementSuggester(provider);
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Origin = RefinementOrigin.Existing,
            Key = IssueKey.Parse("XD-996"),
            Title = "Export monthly report",
        };

        var grounding = await suggester.FindGroundingAsync(draft);

        Assert.False(grounding.FromSibling);
        Assert.Single(grounding.Samples);
        // No sibling scope known, so exactly one query ran — no wasted lookup.
        Assert.Single(provider.Calls);
    }
}
