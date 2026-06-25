using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Persistence;

/// <summary>Thrown when an epic's advisory lock is already held by another live process.</summary>
public sealed class WorkStateLockedException : Exception
{
    public WorkStateLockedException(IssueKey key, string holder)
        : base($"Planning state for {key.Value} is locked by {holder}. Another run may be in progress.")
    {
        Key = key;
        Holder = holder;
    }

    public IssueKey Key { get; }

    public string Holder { get; }
}
