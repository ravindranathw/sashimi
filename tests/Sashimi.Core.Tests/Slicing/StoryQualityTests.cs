using Sashimi.Core.Slicing;

namespace Sashimi.Core.Tests.Slicing;

/// <summary>
/// The one shared definition of a well-formed story. Both the authoring path (refine) and the slicing
/// path call this, so these cases pin down behaviour that used to be decided twice, differently.
/// </summary>
public class StoryQualityTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_or_blank_intent_lacks_value(string? intent) =>
        Assert.True(StoryQuality.LacksValueStatement("Add receipt email", intent));

    [Fact]
    public void A_real_benefit_passes() =>
        Assert.False(StoryQuality.LacksValueStatement(
            "Add receipt email", "so that shoppers have proof of purchase"));

    [Theory]
    [InlineData("Add receipt email")]
    [InlineData("  add receipt EMAIL  ")]
    // The prefixed form is the one the slicer stores, and it slipped through before this was shared:
    // comparing the raw strings, "so that add receipt email" never matched the title.
    [InlineData("so that add receipt email")]
    [InlineData("So That Add Receipt Email")]
    public void Echoing_the_title_back_is_not_a_benefit(string intent) =>
        Assert.True(StoryQuality.LacksValueStatement("Add receipt email", intent));

    [Fact]
    public void Criterion_ids_are_one_based_and_owner_scoped()
    {
        Assert.Equal("S1-AC1", StoryQuality.CriterionId("S1", 1));
        Assert.Equal("PROJ-42-AC3", StoryQuality.CriterionId("PROJ-42", 3));
    }
}
