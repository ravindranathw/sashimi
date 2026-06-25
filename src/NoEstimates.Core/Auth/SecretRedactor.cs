using System.Text.RegularExpressions;

namespace NoEstimates.Core.Auth;

/// <summary>
/// Scrubs secret values from text before it is logged or surfaced in errors. Redacts both known
/// values (tokens we hold) and any <c>Bearer &lt;token&gt;</c> patterns we may not have a copy of.
/// </summary>
public sealed partial class SecretRedactor
{
    private const string Mask = "***";
    private readonly IReadOnlyList<string> _secrets;

    public SecretRedactor(IEnumerable<string> secrets)
    {
        ArgumentNullException.ThrowIfNull(secrets);

        // Redact longer secrets first so a shorter secret that is a substring of a longer one
        // doesn't partially mask it.
        _secrets = secrets
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(s => s.Length)
            .ToList();
    }

    public string Redact(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return input;
        }

        var result = input;
        foreach (var secret in _secrets)
        {
            result = result.Replace(secret, Mask, StringComparison.Ordinal);
        }

        return BearerToken().Replace(result, $"$1{Mask}");
    }

    [GeneratedRegex(@"(Bearer\s+)[A-Za-z0-9\-._~+/]+=*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerToken();
}
