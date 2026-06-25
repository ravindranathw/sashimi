using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Tests.Domain;

public class IssueKeyTests
{
    [Theory]
    [InlineData("PROJ-123", "PROJ", 123)]
    [InlineData("AB-1", "AB", 1)]
    [InlineData("PLATFORM2-4567", "PLATFORM2", 4567)]
    public void Parse_valid_key_extracts_project_and_number(string input, string project, int number)
    {
        var key = IssueKey.Parse(input);

        Assert.Equal(project, key.ProjectKey);
        Assert.Equal(number, key.Number);
        Assert.Equal(input, key.Value);
    }

    [Theory]
    [InlineData("proj-123", "PROJ-123")]
    [InlineData("  PROJ-123  ", "PROJ-123")]
    public void Parse_normalizes_case_and_trims(string input, string expected)
    {
        Assert.Equal(expected, IssueKey.Parse(input).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("PROJ")]
    [InlineData("123-PROJ")]
    [InlineData("PROJ-0")]
    [InlineData("PROJ--1")]
    [InlineData("PROJ-1.2")]
    [InlineData("1PROJ-1")]
    public void Parse_invalid_key_throws(string? input)
    {
        Assert.Throws<FormatException>(() => IssueKey.Parse(input!));
    }

    [Fact]
    public void TryParse_returns_false_for_invalid()
    {
        Assert.False(IssueKey.TryParse("nope", out var key));
        Assert.Equal(default, key);
    }

    [Fact]
    public void TryParse_returns_true_for_valid()
    {
        Assert.True(IssueKey.TryParse("PROJ-7", out var key));
        Assert.Equal("PROJ-7", key.Value);
    }

    [Fact]
    public void Equality_is_case_insensitive_on_input()
    {
        Assert.Equal(IssueKey.Parse("PROJ-1"), IssueKey.Parse("proj-1"));
        Assert.Equal(IssueKey.Parse("PROJ-1").GetHashCode(), IssueKey.Parse("proj-1").GetHashCode());
    }

    [Fact]
    public void ToString_returns_value()
    {
        Assert.Equal("PROJ-42", IssueKey.Parse("PROJ-42").ToString());
    }
}
