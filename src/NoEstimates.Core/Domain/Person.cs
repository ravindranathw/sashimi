namespace NoEstimates.Core.Domain;

/// <summary>A person referenced by a ticket: assignee, reporter, commenter, or git author.</summary>
public sealed record Person(string DisplayName, string? AccountId = null, string? Email = null);
