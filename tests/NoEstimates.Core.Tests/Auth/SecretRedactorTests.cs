using NoEstimates.Core.Auth;

namespace NoEstimates.Core.Tests.Auth;

public class SecretRedactorTests
{
    [Fact]
    public void Redacts_known_secret_values()
    {
        var redactor = new SecretRedactor(["s3cr3t-token", "another"]);

        Assert.Equal("auth=*** and ***", redactor.Redact("auth=s3cr3t-token and another"));
    }

    [Fact]
    public void Redacts_bearer_tokens_even_if_value_unknown()
    {
        var redactor = new SecretRedactor([]);

        Assert.Equal("Authorization: Bearer ***", redactor.Redact("Authorization: Bearer abc.DEF-123_xyz="));
    }

    [Fact]
    public void Longer_secrets_redacted_before_shorter_substrings()
    {
        var redactor = new SecretRedactor(["abc", "abcdef"]);

        Assert.Equal("***", redactor.Redact("abcdef"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Handles_null_and_empty(string? input)
    {
        var redactor = new SecretRedactor(["x"]);

        Assert.Equal(input, redactor.Redact(input!));
    }

    [Fact]
    public void Ignores_empty_secret_entries()
    {
        var redactor = new SecretRedactor(["", "  "]);

        Assert.Equal("unchanged", redactor.Redact("unchanged"));
    }
}
