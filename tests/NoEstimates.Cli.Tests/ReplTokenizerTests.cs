using NoEstimates.Cli;

namespace NoEstimates.Cli.Tests;

public class ReplTokenizerTests
{
    [Fact]
    public void Splits_on_whitespace() =>
        Assert.Equal(["status", "PROJ-123"], ReplTokenizer.Tokenize("status PROJ-123"));

    [Fact]
    public void Collapses_repeated_whitespace() =>
        Assert.Equal(["status", "PROJ-123"], ReplTokenizer.Tokenize("  status   PROJ-123  "));

    [Fact]
    public void Keeps_a_quoted_segment_as_one_token() =>
        Assert.Equal(
            ["export", "PROJ-1", "--format", "md", "--out", "C:\\My Reports\\plan.md"],
            ReplTokenizer.Tokenize("export PROJ-1 --format md --out \"C:\\My Reports\\plan.md\""));

    [Fact]
    public void Empty_line_yields_no_tokens() =>
        Assert.Empty(ReplTokenizer.Tokenize("   "));
}
