using Sashimi.Core.Rovo;
using Sashimi.Core.Ticketing;

namespace Sashimi.Core.Tests.Security;

public sealed class SecurityTests
{
    [Theory]
    [InlineData("http://mcp.atlassian.com/v1/mcp")]
    [InlineData("https://evil.example/v1/mcp")]
    [InlineData("https://atlassian.com.evil.example/mcp")]
    [InlineData("https://evilatlassian.com/mcp")]
    [InlineData("not a url")]
    public void Token_is_only_sent_to_atlassian_over_https(string endpoint) =>
        Assert.Throws<RovoException>(() => RovoMcpClient.ValidateEndpoint(endpoint));

    [Fact]
    public void Default_endpoint_is_accepted() =>
        Assert.Equal("mcp.atlassian.com", RovoMcpClient.ValidateEndpoint("https://mcp.atlassian.com/v1/mcp").Host);

    [Theory]
    [InlineData("=HYPERLINK(1)")]
    [InlineData("+1")]
    [InlineData("-1")]
    [InlineData("@x")]
    [InlineData("\t=1")]
    public void Csv_cell_cannot_start_a_formula(string value) => Assert.StartsWith("'", CsvCell.Escape(value));
}
