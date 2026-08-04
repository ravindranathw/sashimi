using Sashimi.Core.Auth;

namespace Sashimi.Core.Tests.Auth;

public class ApiTokenProviderTests
{
    [Fact]
    public async Task Returns_configured_token()
    {
        var provider = new ApiTokenProvider("my-token");

        Assert.Equal("my-token", await provider.GetAccessTokenAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Rejects_empty_token(string? token)
    {
        Assert.ThrowsAny<ArgumentException>(() => new ApiTokenProvider(token!));
    }
}
