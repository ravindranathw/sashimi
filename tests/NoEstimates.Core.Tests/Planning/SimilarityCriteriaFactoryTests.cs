using NoEstimates.Core.Domain;
using NoEstimates.Core.Planning;

namespace NoEstimates.Core.Tests.Planning;

public class SimilarityCriteriaFactoryTests
{
    private static Ticket Ticket(string summary) => new()
    {
        Key = IssueKey.Parse("PROJ-9"),
        Summary = summary,
        Labels = ["backend"],
        Components = ["payments"],
    };

    [Fact]
    public void Extracts_meaningful_terms_and_drops_stopwords_and_short_words()
    {
        var criteria = SimilarityCriteriaFactory.FromTicket(Ticket("Add the new checkout payment flow"));

        Assert.Contains("checkout", criteria.Terms);
        Assert.Contains("payment", criteria.Terms);
        Assert.DoesNotContain("the", criteria.Terms);
        Assert.DoesNotContain("add", criteria.Terms); // stopword
    }

    [Fact]
    public void Carries_project_labels_and_components_from_ticket()
    {
        var criteria = SimilarityCriteriaFactory.FromTicket(Ticket("Improve reporting dashboard"));

        Assert.Equal("PROJ", criteria.ProjectKey);
        Assert.Equal(["backend"], criteria.Labels);
        Assert.Equal(["payments"], criteria.Components);
        Assert.True(criteria.OnlyResolved);
    }

    [Fact]
    public void Merges_extra_terms_and_overrides_labels_components()
    {
        var criteria = SimilarityCriteriaFactory.FromTicket(
            Ticket("Improve reporting dashboard"),
            extraTerms: ["graphql"],
            labels: ["frontend"],
            components: ["ui"],
            maxResults: 5);

        Assert.Contains("graphql", criteria.Terms);
        Assert.Equal(["frontend"], criteria.Labels);
        Assert.Equal(["ui"], criteria.Components);
        Assert.Equal(5, criteria.MaxResults);
    }
}
