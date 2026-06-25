using NoEstimates.Core.Domain;

namespace NoEstimates.Core.Workflow;

/// <summary>
/// Thrown when a tool call is made out of order — i.e. it would move the epic to a phase that is not
/// reachable from its current phase. Carries the recovery hint so the host agent can self-correct.
/// </summary>
public sealed class InvalidPhaseTransitionException : Exception
{
    public InvalidPhaseTransitionException(IssueKey key, Phase from, Phase to)
        : base($"Cannot move {key.Value} from {from} to {to}. {WorkflowTransitions.NextAction(from)}")
    {
        Key = key;
        From = from;
        To = to;
        NextAction = WorkflowTransitions.NextAction(from);
    }

    public IssueKey Key { get; }

    public Phase From { get; }

    public Phase To { get; }

    public string NextAction { get; }
}

/// <summary>Thrown when an operation targets an epic that has no planning run yet.</summary>
public sealed class EpicNotFoundException : Exception
{
    public EpicNotFoundException(IssueKey key)
        : base($"No planning run found for {key.Value}. Start one with noestimates_begin.") => Key = key;

    public IssueKey Key { get; }
}
