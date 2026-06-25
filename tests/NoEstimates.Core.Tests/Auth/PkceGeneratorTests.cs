using NoEstimates.Core.Auth;

namespace NoEstimates.Core.Tests.Auth;

public class PkceGeneratorTests
{
    [Fact]
    public void ComputeChallenge_matches_rfc7636_test_vector()
    {
        // RFC 7636 Appendix B
        const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        const string expected = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

        Assert.Equal(expected, PkceGenerator.ComputeChallenge(verifier));
    }

    [Fact]
    public void Create_produces_consistent_verifier_and_challenge()
    {
        var codes = PkceGenerator.Create();

        Assert.Equal(codes.Challenge, PkceGenerator.ComputeChallenge(codes.Verifier));
        Assert.Equal("S256", codes.Method);
    }

    [Fact]
    public void Create_verifier_is_url_safe_and_well_sized()
    {
        var codes = PkceGenerator.Create();

        Assert.InRange(codes.Verifier.Length, 43, 128);
        Assert.DoesNotContain('+', codes.Verifier);
        Assert.DoesNotContain('/', codes.Verifier);
        Assert.DoesNotContain('=', codes.Verifier);
    }

    [Fact]
    public void Create_produces_distinct_verifiers()
    {
        Assert.NotEqual(PkceGenerator.Create().Verifier, PkceGenerator.Create().Verifier);
    }
}
