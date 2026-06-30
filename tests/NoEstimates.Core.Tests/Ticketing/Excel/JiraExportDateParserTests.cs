using NoEstimates.Core.Ticketing.Excel;

namespace NoEstimates.Core.Tests.Ticketing.Excel;

public class JiraExportDateParserTests
{
    [Theory]
    [InlineData("30/Jun/26 3:45 PM")]
    [InlineData("30/Jun/2026 3:45 PM")]
    [InlineData("30/Jun/26")]
    [InlineData("2026-06-30 15:45")]
    [InlineData("2026-06-30")]
    [InlineData("2026-06-30T15:45:00.000+0000")]
    public void Parses_common_jira_export_shapes(string text)
    {
        var parsed = JiraExportDateParser.Parse(text);

        Assert.NotNull(parsed);
        Assert.Equal(2026, parsed!.Value.Year);
        Assert.Equal(6, parsed.Value.Month);
        Assert.Equal(30, parsed.Value.Day);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a date")]
    public void Returns_null_for_unparseable_text(string? text)
    {
        Assert.Null(JiraExportDateParser.Parse(text));
    }
}
