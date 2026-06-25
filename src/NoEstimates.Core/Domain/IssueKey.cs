using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace NoEstimates.Core.Domain;

/// <summary>
/// A ticket identifier such as <c>PROJ-123</c>. Tracker-agnostic: a Jira issue key,
/// an Azure DevOps work-item reference, or a GitHub issue can all be expressed this way.
/// Value is normalized to an uppercase project prefix.
/// </summary>
public readonly partial struct IssueKey : IEquatable<IssueKey>
{
    private static readonly Regex Pattern = BuildPattern();

    public string ProjectKey { get; }

    public int Number { get; }

    public string Value => $"{ProjectKey}-{Number}";

    private IssueKey(string projectKey, int number)
    {
        ProjectKey = projectKey;
        Number = number;
    }

    public static IssueKey Parse(string input)
    {
        if (!TryParse(input, out var key))
        {
            throw new FormatException(
                $"'{input}' is not a valid issue key. Expected a project prefix and a positive number, e.g. 'PROJ-123'.");
        }

        return key;
    }

    public static bool TryParse([NotNullWhen(true)] string? input, out IssueKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var match = Pattern.Match(input.Trim());
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups["num"].Value, out var number) || number < 1)
        {
            return false;
        }

        key = new IssueKey(match.Groups["proj"].Value.ToUpperInvariant(), number);
        return true;
    }

    public bool Equals(IssueKey other) =>
        string.Equals(ProjectKey, other.ProjectKey, StringComparison.Ordinal) && Number == other.Number;

    public override bool Equals(object? obj) => obj is IssueKey other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(ProjectKey, Number);

    public override string ToString() => ProjectKey is null ? string.Empty : Value;

    public static bool operator ==(IssueKey left, IssueKey right) => left.Equals(right);

    public static bool operator !=(IssueKey left, IssueKey right) => !left.Equals(right);

    [GeneratedRegex(@"^(?<proj>[A-Za-z][A-Za-z0-9_]+)-(?<num>\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex BuildPattern();
}
