using NoEstimates.Core.Domain;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Tests.Ticketing;

public class SimilarityScorerTests
{
    private static Ticket Candidate(string summary, string? description = null, string[]? labels = null, string[]? components = null) =>
        new()
        {
            Key = IssueKey.Parse("PROJ-1"),
            Summary = summary,
            Description = description,
            Labels = labels ?? [],
            Components = components ?? [],
        };

    [Fact]
    public void All_terms_present_and_no_other_dimensions_scores_one()
    {
        var criteria = new SimilarityCriteria { Terms = ["login", "oauth"] };
        var score = SimilarityScorer.Score(Candidate("Login flow", "uses OAuth2"), criteria);

        Assert.Equal(1.0, score, precision: 4);
    }

    [Fact]
    public void No_overlap_scores_zero()
    {
        var criteria = new SimilarityCriteria { Terms = ["payments"], Labels = ["billing"] };
        var score = SimilarityScorer.Score(Candidate("Login flow", labels: ["auth"]), criteria);

        Assert.Equal(0.0, score, precision: 4);
    }

    [Fact]
    public void Half_the_terms_present_scores_half()
    {
        var criteria = new SimilarityCriteria { Terms = ["login", "sms"] };
        var score = SimilarityScorer.Score(Candidate("Login flow"), criteria);

        Assert.Equal(0.5, score, precision: 4);
    }

    [Fact]
    public void Weights_terms_labels_and_components_and_renormalizes_over_present_dimensions()
    {
        // terms 0.5 (weight .5), labels 1.0 (weight .3) => (.5*.5 + .3*1.0)/(.5+.3) = 0.6875
        var criteria = new SimilarityCriteria { Terms = ["login", "sms"], Labels = ["backend"] };
        var score = SimilarityScorer.Score(Candidate("Login flow", labels: ["backend", "ui"]), criteria);

        Assert.Equal(0.6875, score, precision: 4);
    }

    [Fact]
    public void Empty_criteria_scores_zero()
    {
        Assert.Equal(0.0, SimilarityScorer.Score(Candidate("anything"), new SimilarityCriteria()), precision: 4);
    }

    [Fact]
    public void Term_matching_is_case_insensitive()
    {
        var criteria = new SimilarityCriteria { Terms = ["LOGIN"] };
        Assert.Equal(1.0, SimilarityScorer.Score(Candidate("the login page"), criteria), precision: 4);
    }
}
