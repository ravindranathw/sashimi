using Sashimi.Core.Domain;
using Sashimi.Core.Forecasting;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Ticketing.Excel;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Refinement;

/// <summary>
/// Orchestrates a refinement conversation over durable sessions. The host agent runs the actual Q&amp;A
/// with the user; this service records answers, grounds the draft in backlog history, judges readiness,
/// and (later milestones) hands a ready epic to the slicing pipeline or finalizes a story.
/// </summary>
public sealed class RefinementService
{
    private readonly IRefinementStore _store;
    private readonly IRefinementSuggester _suggester;
    private readonly IDraftKeyAllocator _allocator;
    private readonly IIssueTracker _tracker;
    private readonly IWorkflowEngine _engine;
    private readonly IAuthoredBacklogWriter? _authored;
    private readonly IClock _clock;
    private readonly IStoryStore? _stories;
    private readonly CycleTimePointEstimator? _points;

    public RefinementService(
        IRefinementStore store,
        IRefinementSuggester suggester,
        IDraftKeyAllocator allocator,
        IIssueTracker tracker,
        IWorkflowEngine engine,
        IAuthoredBacklogWriter? authoredBacklog = null,
        IClock? clock = null,
        IStoryStore? stories = null,
        CycleTimePointEstimator? points = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _suggester = suggester ?? throw new ArgumentNullException(nameof(suggester));
        _allocator = allocator ?? throw new ArgumentNullException(nameof(allocator));
        _tracker = tracker ?? throw new ArgumentNullException(nameof(tracker));
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _authored = authoredBacklog;
        _clock = clock ?? SystemClock.Instance;
        _stories = stories;
        _points = points;
    }

    /// <summary>
    /// Begins (or resumes) a refinement session. If <paramref name="target"/> parses as an issue key it is
    /// treated as an existing item — resumed if a session already exists, else fetched from the tracker.
    /// Otherwise it is a brand-new item authored from the given name, allocated a DRAFT key.
    /// </summary>
    public async Task<RefinementView> StartAsync(
        string target, RefinementKind kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        if (IssueKey.TryParse(target, out var existingKey))
        {
            var existing = await _store.LoadAsync(existingKey, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                return View(existing, resumed: true);
            }

            var ticket = await _tracker.GetTicketAsync(existingKey, cancellationToken).ConfigureAwait(false);
            return await CreateSessionAsync(DraftFromTicket(ticket, ResolveKind(ticket, kind)), cancellationToken)
                .ConfigureAwait(false);
        }

        var key = await _allocator.AllocateAsync(cancellationToken).ConfigureAwait(false);
        var draft = new RefinementDraft
        {
            Kind = kind,
            Origin = RefinementOrigin.New,
            Key = key,
            Title = target.Trim(),
        };
        return await CreateSessionAsync(draft, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Refreshes backlog-grounded suggestions for a session and snapshots them.</summary>
    public async Task<RefinementView> SuggestAsync(
        IssueKey key, string? focus = null, CancellationToken cancellationToken = default)
    {
        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);
        var session = await LoadOrThrowAsync(key, cancellationToken).ConfigureAwait(false);

        var suggestions = await SafeSuggestAsync(session.Draft, focus, cancellationToken).ConfigureAwait(false);
        var updated = session with { LatestSuggestions = suggestions, UpdatedAt = _clock.UtcNow };
        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return View(updated, resumed: false);
    }

    /// <summary>Records the user's interview answers into the draft and re-judges readiness.</summary>
    public async Task<RefinementView> ApplyAsync(
        IssueKey key, DraftPatch patch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(patch);

        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);
        var session = await LoadOrThrowAsync(key, cancellationToken).ConfigureAwait(false);

        var updated = session with { Draft = patch.ApplyTo(session.Draft), UpdatedAt = _clock.UtcNow };
        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return View(updated, resumed: false);
    }

    /// <summary>Returns the current session view, or null if none exists.</summary>
    public async Task<RefinementView?> StatusAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var session = await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false);
        return session is null ? null : View(session, resumed: false);
    }

    /// <summary>
    /// Completes refinement. An <b>epic</b> (once it has cleared the thin-context gate) is materialized into
    /// an enriched ticket and handed to the slicing pipeline at <c>IssueFetched</c> — the host then continues
    /// with the normal <c>sashimi_*</c> tools. A <b>story</b> is finalized into a well-formed user story
    /// and the session is marked Ready; there is no pipeline. Blocks with
    /// <see cref="RefinementNotReadyException"/> unless <paramref name="force"/> overrides.
    /// </summary>
    public async Task<FinalizeResult> FinalizeAsync(
        IssueKey key, bool estimatesMode = false, bool force = false, CancellationToken cancellationToken = default)
    {
        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);
        var session = await LoadOrThrowAsync(key, cancellationToken).ConfigureAwait(false);
        var draft = session.Draft;

        var readiness = RefinementReadiness.Evaluate(draft, _clock.UtcNow);
        if (!readiness.Ready && !force)
        {
            throw new RefinementNotReadyException(key, readiness.Gaps);
        }

        var ready = session with { Draft = draft with { Status = RefinementStatus.Ready }, UpdatedAt = _clock.UtcNow };
        await _store.SaveAsync(ready, cancellationToken).ConfigureAwait(false);

        if (draft.Kind == RefinementKind.Epic)
        {
            var ticket = RefinementMaterializer.ToEpicTicket(draft, _clock.UtcNow);
            var begin = await _engine.BeginFromTicketAsync(ticket, estimatesMode, cancellationToken).ConfigureAwait(false);
            await AppendAuthoredAsync(new AuthoredItem
            {
                Key = key,
                Summary = ticket.Summary,
                Description = ticket.Description,
                IssueType = "Epic",
                Created = _clock.UtcNow,
                Labels = draft.Labels,
                Components = draft.Components,
            }, cancellationToken).ConfigureAwait(false);

            return new FinalizeResult
            {
                Key = key,
                Kind = RefinementKind.Epic,
                HandedToPipeline = true,
                NextAction = $"Epic refined and handed to the pipeline. {begin.State.NextAction}",
            };
        }

        var storyDocument = RefinementMaterializer.ComposeStoryDocument(draft);
        var story = RefinementMaterializer.ToStory(draft);

        if (estimatesMode && _points is not null)
        {
            var grounding = await SafeGroundingAsync(draft, cancellationToken).ConfigureAwait(false);
            if (grounding.Samples.Count > 0)
            {
                // A completed sibling under the same epic is the strongest possible signal — use its own
                // cycle time directly rather than blending it into a median with less-relevant matches.
                var points = grounding.FromSibling && grounding.Samples[0].CycleTime is { } cycleTime
                    ? _points.PointsFromDays(cycleTime.TotalDays)
                    : _points.EstimateStoryPoints(story, grounding.Samples);
                story = story with { Points = points, GroundedIn = StoryGrounding.SimilarWork };
            }
        }

        // The refine session's own story.md is the interview scratch-space mirror. The story is also
        // promoted to its own canonical stories/<key>/ location — the standalone-story counterpart to how
        // a finalized epic gets promoted into epics/<key>/epic.json — so it never has to share a folder
        // with, or be confused with, an actual epic pipeline run.
        await _store.WriteArtifactAsync(key, "story.md", storyDocument, cancellationToken).ConfigureAwait(false);
        if (_stories is not null)
        {
            await _stories.SaveAsync(story, storyDocument, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        }

        await AppendAuthoredAsync(new AuthoredItem
        {
            Key = key,
            Summary = string.IsNullOrWhiteSpace(draft.Title) ? RefinementMaterializer.ComposeStoryNarrative(draft) : draft.Title,
            Description = RefinementMaterializer.ComposeStoryNarrative(draft),
            IssueType = "Story",
            Created = _clock.UtcNow,
            Labels = draft.Labels,
            Components = draft.Components,
            Parent = draft.ParentKey,
        }, cancellationToken).ConfigureAwait(false);

        return new FinalizeResult
        {
            Key = key,
            Kind = RefinementKind.Story,
            HandedToPipeline = false,
            Story = story,
            Narrative = RefinementMaterializer.ComposeStoryNarrative(draft),
            NextAction = "Story is refined and complete. No forecast is produced for a single story.",
        };
    }

    /// <summary>
    /// Promotes a story-kind draft to an epic. A ticket's own tracker type otherwise locks a session into
    /// <see cref="RefinementKind.Story"/> for its whole life (see <see cref="ResolveKind"/>), which left no
    /// way forward when the interview revealed a "story" was really epic-sized: finalize would only ever
    /// complete it as one oversized story with no forecast, slicing, or estimates. This carries over what
    /// was already captured (title, description, repos, open questions, QA log) and seeds the epic-specific
    /// fields from the story shape — the benefit becomes the goal, and the acceptance criteria (or the
    /// capability, if none yet) seed scope — so the interview doesn't restart from zero. A no-op if the
    /// draft is already an epic.
    /// </summary>
    public async Task<RefinementView> ConvertToEpicAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        await using var _ = await _store.AcquireLockAsync(key, cancellationToken).ConfigureAwait(false);
        var session = await LoadOrThrowAsync(key, cancellationToken).ConfigureAwait(false);
        var draft = session.Draft;

        if (draft.Kind == RefinementKind.Epic)
        {
            return View(session, resumed: false);
        }

        var seededScope = draft.AcceptanceCriteria.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        if (seededScope.Count == 0 && !string.IsNullOrWhiteSpace(draft.IWant))
        {
            seededScope.Add(draft.IWant!.Trim());
        }

        var converted = draft with
        {
            Kind = RefinementKind.Epic,
            Goal = string.IsNullOrWhiteSpace(draft.Goal) ? draft.SoThat : draft.Goal,
            Scope = draft.Scope.Count > 0 ? draft.Scope : seededScope,
            Description = string.IsNullOrWhiteSpace(draft.Description)
                ? RefinementMaterializer.ComposeStoryNarrative(draft)
                : draft.Description,
        };

        var updated = session with { Draft = converted, UpdatedAt = _clock.UtcNow };
        await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return View(updated, resumed: false);
    }

    public Task<IReadOnlyList<RefinementSummary>> ListAsync(CancellationToken cancellationToken = default) =>
        _store.ListAsync(cancellationToken);

    private async Task<RefinementView> CreateSessionAsync(RefinementDraft draft, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var suggestions = await SafeSuggestAsync(draft, focus: null, cancellationToken).ConfigureAwait(false);
        var session = new RefinementSession
        {
            Draft = draft,
            LatestSuggestions = suggestions,
            CreatedAt = now,
            UpdatedAt = now,
        };
        await _store.SaveAsync(session, cancellationToken).ConfigureAwait(false);
        return View(session, resumed: false);
    }

    /// <summary>
    /// For an existing ticket, its own issue type is authoritative — a caller-supplied (or defaulted)
    /// 'epic' kind must never route an actual Story ticket into the epic pipeline on finalize, which would
    /// leave it materialized under epics/&lt;key&gt;/epic.json instead of as a finalized story.
    /// </summary>
    private static RefinementKind ResolveKind(Ticket ticket, RefinementKind requested) =>
        ticket.IssueType?.Trim().ToLowerInvariant() switch
        {
            "epic" => RefinementKind.Epic,
            { Length: > 0 } => RefinementKind.Story,
            _ => requested,
        };

    private static RefinementDraft DraftFromTicket(Ticket ticket, RefinementKind kind) => new()
    {
        Kind = kind,
        Origin = RefinementOrigin.Existing,
        Key = ticket.Key,
        Title = ticket.Summary,
        Description = ticket.Description,
        Labels = ticket.Labels.ToList(),
        Components = ticket.Components.ToList(),
        ParentKey = ticket.ParentKey,
    };

    private async Task AppendAuthoredAsync(AuthoredItem item, CancellationToken cancellationToken)
    {
        if (_authored is not null)
        {
            await _authored.AppendAsync(item, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<RefinementSession> LoadOrThrowAsync(IssueKey key, CancellationToken cancellationToken) =>
        await _store.LoadAsync(key, cancellationToken).ConfigureAwait(false)
        ?? throw new RefinementNotFoundException(key);

    /// <summary>Suggestions are additive: if no backlog/token is available, degrade to none, don't fail.</summary>
    private async Task<IReadOnlyList<RefinementSuggestion>> SafeSuggestAsync(
        RefinementDraft draft, string? focus, CancellationToken cancellationToken)
    {
        try
        {
            return await _suggester.SuggestAsync(draft, focus, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (BacklogException)
        {
            return []; // no backlog file configured/readable
        }
        catch (InvalidOperationException)
        {
            return []; // e.g. Rovo mode with no token
        }
        catch (HttpRequestException)
        {
            return []; // Rovo unreachable
        }
    }

    /// <summary>Grounding is additive, same as <see cref="SafeSuggestAsync"/>: degrade to "no history",
    /// never fail the finalize over a missing backlog/token.</summary>
    private async Task<GroundingResult> SafeGroundingAsync(RefinementDraft draft, CancellationToken cancellationToken)
    {
        try
        {
            return await _suggester.FindGroundingAsync(draft, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (BacklogException)
        {
            return new GroundingResult { Samples = [], FromSibling = false };
        }
        catch (InvalidOperationException)
        {
            return new GroundingResult { Samples = [], FromSibling = false };
        }
        catch (HttpRequestException)
        {
            return new GroundingResult { Samples = [], FromSibling = false };
        }
    }

    private RefinementView View(RefinementSession session, bool resumed) => new()
    {
        Session = session,
        Readiness = RefinementReadiness.Evaluate(session.Draft, _clock.UtcNow),
        Resumed = resumed,
    };
}
