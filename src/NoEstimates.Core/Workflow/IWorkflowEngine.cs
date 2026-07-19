using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;

namespace NoEstimates.Core.Workflow;

/// <summary>
/// Drives an epic through the #NoEstimates planning lifecycle over durable state. All mutating
/// operations are idempotent and crash-resumable; each returns the current state so the host agent
/// can read <see cref="EpicState.Phase"/> and <see cref="EpicState.NextAction"/> and self-drive.
/// </summary>
public interface IWorkflowEngine
{
    /// <summary>
    /// Starts (or resumes) planning for an epic: fetches and snapshots the ticket on first call,
    /// or returns the existing run unchanged on subsequent calls.
    /// </summary>
    Task<BeginResult> BeginAsync(
        IssueKey key,
        bool estimatesMode = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Seeds a planning run from an already-materialized ticket instead of fetching one from the tracker —
    /// used to hand a refinement-authored epic (which may have no tracker entry, e.g. a DRAFT key) into the
    /// pipeline at <see cref="Phase.IssueFetched"/>. Resumes unchanged if a run already exists for the key.
    /// </summary>
    Task<BeginResult> BeginFromTicketAsync(
        Ticket ticket,
        bool estimatesMode = false,
        CancellationToken cancellationToken = default);

    /// <summary>Returns current state, or null if no run exists.</summary>
    Task<EpicState?> StatusAsync(IssueKey key, CancellationToken cancellationToken = default);

    /// <summary>Loads the run for resumption; throws <see cref="EpicNotFoundException"/> if absent.</summary>
    Task<EpicState> ResumeAsync(IssueKey key, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EpicSummary>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a guarded transition: loads under lock, verifies the move is legal, applies
    /// <paramref name="mutate"/>, stamps the new phase/time/next-action, and saves atomically.
    /// Later milestones build their tools on top of this primitive.
    /// </summary>
    Task<EpicState> AdvanceAsync(
        IssueKey key,
        Phase target,
        Func<EpicState, EpicState> mutate,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a mutation without changing the phase (loads under lock, mutates, stamps the time, and
    /// saves). For in-place updates such as recording a question or verifying a criterion mid-review.
    /// </summary>
    Task<EpicState> UpdateAsync(
        IssueKey key,
        Func<EpicState, EpicState> mutate,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Advances to <paramref name="target"/> if the epic is behind it (one legal step), or applies the
    /// mutation in place if it is already at or past it. Lets a repeatable step (e.g. drafting criteria
    /// per story) run even after the workflow has moved into a later phase, without going backwards.
    /// </summary>
    Task<EpicState> AdvanceToAtLeastAsync(
        IssueKey key,
        Phase target,
        Func<EpicState, EpicState> mutate,
        CancellationToken cancellationToken = default);
}

/// <summary>Outcome of <see cref="IWorkflowEngine.BeginAsync"/>.</summary>
public sealed record BeginResult(EpicState State, bool Resumed);
