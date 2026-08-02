using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Slicing;
using NoEstimates.Core.Ticketing;

namespace NoEstimates.Core.Workflow;

/// <summary>
/// Default <see cref="IWorkflowEngine"/>: coordinates the issue tracker, the durable state store, and
/// the phase machine. Mutations run under the per-epic advisory lock and are persisted atomically.
/// </summary>
public sealed class WorkflowEngine : IWorkflowEngine
{
    private readonly IWorkStateStore _store;
    private readonly IIssueTracker _tracker;
    private readonly IClock _clock;

    public WorkflowEngine(IWorkStateStore store, IIssueTracker tracker, IClock? clock = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
        _clock = clock ?? SystemClock.Instance;
    }

    public async Task<BeginResult> BeginAsync(
        IssueKey key,
        bool estimatesMode = false,
        CancellationToken cancellationToken = default)
    {
        var existing = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return new BeginResult(existing, Resumed: true);
        }

        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);

        // Re-check under the lock in case a concurrent begin won the race.
        existing = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return new BeginResult(existing, Resumed: true);
        }

        var ticket = await _tracker.GetTicketAsync(key, cancellationToken).ConfigureAwait(false);
        var (contextQuality, contextGaps) = TicketContextHeuristics.Evaluate(ticket);
        var now = _clock.UtcNow;
        var state = new EpicState
        {
            EpicKey = key,
            Phase = Phase.IssueFetched,
            EstimatesMode = estimatesMode,
            Ticket = ticket,
            ContextQuality = contextQuality,
            ContextGaps = contextGaps,
            CreatedAt = now,
            UpdatedAt = now,
            NextAction = WorkflowTransitions.NextAction(Phase.IssueFetched, estimatesMode, contextQuality, openQuestionCount: 0),
        };

        await _store.SaveAsync(state, cancellationToken).ConfigureAwait(false);
        return new BeginResult(state, Resumed: false);
    }

    public async Task<BeginResult> BeginFromTicketAsync(
        Ticket ticket,
        bool estimatesMode = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        var key = ticket.Key;

        var existing = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return new BeginResult(existing, Resumed: true);
        }

        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);

        // Re-check under the lock in case a concurrent begin won the race.
        existing = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return new BeginResult(existing, Resumed: true);
        }

        var (contextQuality, contextGaps) = TicketContextHeuristics.Evaluate(ticket);
        var now = _clock.UtcNow;
        var state = new EpicState
        {
            EpicKey = key,
            Phase = Phase.IssueFetched,
            EstimatesMode = estimatesMode,
            Ticket = ticket,
            ContextQuality = contextQuality,
            ContextGaps = contextGaps,
            CreatedAt = now,
            UpdatedAt = now,
            NextAction = WorkflowTransitions.NextAction(Phase.IssueFetched, estimatesMode, contextQuality, openQuestionCount: 0),
        };

        await _store.SaveAsync(state, cancellationToken).ConfigureAwait(false);
        return new BeginResult(state, Resumed: false);
    }

    public Task<EpicState?> StatusAsync(IssueKey key, CancellationToken cancellationToken = default) =>
        _store.LoadAsync(key, cancellationToken);

    public async Task<EpicState> ResumeAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var state = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        return state ?? throw new EpicNotFoundException(key);
    }

    public Task<IReadOnlyList<EpicSummary>> ListAsync(CancellationToken cancellationToken = default) =>
        _store.ListAsync(cancellationToken);

    public async Task<EpicState> AdvanceAsync(
        IssueKey key,
        Phase target,
        Func<EpicState, EpicState> mutate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);

        var current = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false)
            ?? throw new EpicNotFoundException(key);

        if (!WorkflowTransitions.CanTransition(current.Phase, target))
        {
            throw new InvalidPhaseTransitionException(key, current.Phase, target);
        }

        var mutated = mutate(current) with
        {
            EpicKey = current.EpicKey,
            Phase = target,
            UpdatedAt = _clock.UtcNow,
        };
        mutated = mutated with
        {
            NextAction = WorkflowTransitions.NextAction(target, mutated.EstimatesMode, mutated.ContextQuality, mutated.Questions.Count, mutated.Stories),
        };

        await _store.SaveAsync(mutated, cancellationToken).ConfigureAwait(false);
        return mutated;
    }

    public async Task<EpicState> UpdateAsync(
        IssueKey key,
        Func<EpicState, EpicState> mutate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);

        var current = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false)
            ?? throw new EpicNotFoundException(key);

        var mutated = mutate(current) with
        {
            EpicKey = current.EpicKey,
            Phase = current.Phase,
            UpdatedAt = _clock.UtcNow,
        };
        mutated = mutated with
        {
            NextAction = WorkflowTransitions.NextAction(current.Phase, mutated.EstimatesMode, mutated.ContextQuality, mutated.Questions.Count, mutated.Stories),
        };

        await _store.SaveAsync(mutated, cancellationToken).ConfigureAwait(false);
        return mutated;
    }

    public async Task<EpicState> AdvanceToAtLeastAsync(
        IssueKey key,
        Phase target,
        Func<EpicState, EpicState> mutate,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);

        var current = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false)
            ?? throw new EpicNotFoundException(key);

        // Already at or past the target → keep the phase; otherwise take the single legal step.
        var alreadyThere = current.Phase >= target;
        if (!alreadyThere && !WorkflowTransitions.CanTransition(current.Phase, target))
        {
            throw new InvalidPhaseTransitionException(key, current.Phase, target);
        }

        var newPhase = alreadyThere ? current.Phase : target;
        var mutated = mutate(current) with
        {
            EpicKey = current.EpicKey,
            Phase = newPhase,
            UpdatedAt = _clock.UtcNow,
        };
        mutated = mutated with
        {
            NextAction = WorkflowTransitions.NextAction(newPhase, mutated.EstimatesMode, mutated.ContextQuality, mutated.Questions.Count, mutated.Stories),
        };

        await _store.SaveAsync(mutated, cancellationToken).ConfigureAwait(false);
        return mutated;
    }
}
