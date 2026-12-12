using Sashimi.Core.Domain;
using Sashimi.Core.Experts;
using Sashimi.Core.Persistence;
using Sashimi.Core.Slicing;
using Sashimi.Core.Ticketing;
using Sashimi.Core.Workflow;

namespace Sashimi.Core.Planning;

/// <inheritdoc />
public sealed class PlanningService : IPlanningService
{
    private readonly IWorkflowEngine _engine;
    private readonly IPastWorkProvider _pastWork;
    private readonly IExpertFinder _experts;

    public PlanningService(IWorkflowEngine engine, IPastWorkProvider pastWork, IExpertFinder experts)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _pastWork = pastWork ?? throw new ArgumentNullException(nameof(pastWork));
        _experts = experts ?? throw new ArgumentNullException(nameof(experts));
    }

    public Task<EpicState> AssessComplexityAsync(
        IssueKey key, string complexity, string? rationale, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(complexity);
        return _engine.AdvanceAsync(
            key,
            Phase.ComplexityAssessed,
            s => s with { Complexity = complexity, ComplexityRationale = rationale },
            cancellationToken);
    }

    public async Task<EpicState> FindSimilarWorkAsync(
        IssueKey key, FindSimilarWorkRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var state = await _engine.ResumeAsync(key, cancellationToken).ConfigureAwait(false);
        var ticket = state.Ticket
            ?? throw new InvalidOperationException($"Ticket for {key.Value} has not been fetched.");

        var criteria = SimilarityCriteriaFactory.FromTicket(
            ticket, request.ExtraTerms, request.Labels, request.Components, Math.Clamp(request.MaxResults, 1, 200));
        var samples = await _pastWork.FindSimilarWorkAsync(criteria, cancellationToken).ConfigureAwait(false);

        return await _engine.AdvanceAsync(
            key,
            Phase.SimilarWorkGathered,
            s => s with { SimilarWork = samples, SimilarWorkCriteria = criteria },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Id of the placeholder question <see cref="ProposeStoriesAsync"/> raises when slicing proceeds
    /// without any repos recorded, so it can be found again and resolved once repos do arrive.</summary>
    private const string MissingReposQuestionId = "Q-repos";

    /// <summary>Prefix for the per-story "what's the user value?" questions <see cref="ProposeStoriesAsync"/>
    /// raises. Suffixed with the story id, so it never collides with the sequential <c>Q{n}</c> ids
    /// <see cref="RecordOpenQuestionAsync"/> allocates.</summary>
    private const string ValueQuestionIdPrefix = "Q-value-";

    public Task<EpicState> RecordReposAsync(
        IssueKey key, IReadOnlyList<Repo> repos, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repos);

        // AdvanceToAtLeastAsync (not AdvanceAsync): repos may be recorded late, after slicing already
        // skipped straight past this phase — recording them shouldn't require rewinding the epic.
        return _engine.AdvanceToAtLeastAsync(
            key,
            Phase.ReposRecorded,
            // Backfill onto any already-sliced stories too: repos are often recorded after slicing (the
            // user didn't know them yet), and a story that kept an empty Repos list would send a coding
            // agent looking in the wrong place.
            s => s with
            {
                Repos = repos.ToList(),
                Stories = s.Stories.Select(story => story with { Repos = repos.ToList() }).ToList(),
                Questions = ResolveMissingReposQuestion(s.Questions),
            },
            cancellationToken);
    }

    public Task<EpicState> ProposeStoriesAsync(
        IssueKey key, IReadOnlyList<StoryDraft> stories, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stories);

        return _engine.AdvanceAsync(
            key,
            Phase.StoriesProposed,
            s =>
            {
                var built = new List<Story>(stories.Count);
                var index = 1;
                foreach (var draft in stories)
                {
                    var (flag, splits) = StoryHeuristics.Evaluate(draft.Title, draft.Intent, s.SimilarWork);
                    var (looksLayerOnly, layer) = StoryHeuristics.EvaluateShape(draft.Title, draft.Intent);
                    built.Add(new Story
                    {
                        Id = $"S{index++}",
                        Title = draft.Title,
                        Intent = draft.Intent,
                        SizeFlag = flag,
                        GroundedIn = draft.GroundedIn,
                        SplitSuggestions = splits,
                        LooksLayerOnly = looksLayerOnly,
                        Layer = layer,
                        // Carry the epic's repos onto every slice: Story.Repos is what a downstream coding
                        // agent reads to know where the work lives, and it was previously only ever
                        // populated on the refine path, leaving sliced stories with nowhere to look.
                        Repos = s.Repos,
                    });
                }

                return s with { Stories = built, Questions = WithSlicingQuestions(s, built) };
            },
            cancellationToken);
    }

    private static IReadOnlyList<OpenQuestion> WithSlicingQuestions(EpicState state, IReadOnlyList<Story> stories)
    {
        // Slicing can be re-run. Story ids are reassigned from scratch each time, so drop the previous
        // pass's value questions first — a stale one would block a story it no longer describes.
        var questions = state.Questions
            .Where(q => !q.Id.StartsWith(ValueQuestionIdPrefix, StringComparison.Ordinal))
            .ToList();

        AddMissingReposQuestion(state, questions);
        AddMissingValueQuestions(stories, questions);
        return questions;
    }

    // Repos aren't mandatory before slicing — the user may not know them yet. When slicing proceeds
    // without any, note it as a non-blocking open question (epic-level, not tied to a story, so it never
    // blocks AcceptStoryAsync) so a human/coding agent is asked for repos later instead of the tool just
    // assuming there are none.
    private static void AddMissingReposQuestion(EpicState state, List<OpenQuestion> questions)
    {
        if (state.Repos.Count > 0 ||
            questions.Any(q => string.Equals(q.Id, MissingReposQuestionId, StringComparison.Ordinal)))
        {
            return;
        }

        questions.Add(new OpenQuestion
        {
            Id = MissingReposQuestionId,
            // Not scope-affecting: knowing where the code lives matters for hand-off, but it can't change
            // how many slices the epic needs, so it must not drag the forecast's confidence down.
            AffectsScope = false,
            Question = "Which repository/repositories does this epic touch? Not recorded before slicing " +
                "— ask the human, then record with sashimi_record_repos so the coding agent can " +
                "search the code when it plans implementation.",
        });
    }

    // The 'V' in INVEST, checked deterministically rather than left to the host model's judgement: a slice
    // with no stated benefit is a task, not a story. Unlike the repos question these ARE story-scoped, so
    // AcceptStoryAsync blocks until the human says who the slice is for and why it matters.
    private static void AddMissingValueQuestions(IReadOnlyList<Story> stories, List<OpenQuestion> questions)
    {
        foreach (var story in stories.Where(LacksValueStatement))
        {
            questions.Add(new OpenQuestion
            {
                Id = ValueQuestionIdPrefix + story.Id,
                StoryId = story.Id,
                Question = $"{story.Id} \"{story.Title}\" has no user value stated. Ask the human: who is " +
                    "this slice for, and what can they do afterwards that they couldn't before? Record the " +
                    $"answer with sashimi_refine_story(storyId:'{story.Id}', intent:'so that ...').",
            });
        }
    }

    private static bool LacksValueStatement(Story story) =>
        StoryQuality.LacksValueStatement(story.Title, story.Intent);

    private static IReadOnlyList<OpenQuestion> ResolveValueQuestion(
        IReadOnlyList<OpenQuestion> questions, Story story)
    {
        if (LacksValueStatement(story))
        {
            return questions;
        }

        var id = ValueQuestionIdPrefix + story.Id;
        return questions
            .Select(q => string.Equals(q.Id, id, StringComparison.Ordinal) && !q.Resolved
                ? q with { Resolved = true, Answer = story.Intent }
                : q)
            .ToList();
    }

    private static IReadOnlyList<OpenQuestion> ResolveMissingReposQuestion(IReadOnlyList<OpenQuestion> questions) =>
        questions.Any(q => string.Equals(q.Id, MissingReposQuestionId, StringComparison.Ordinal))
            ? questions
                .Select(q => string.Equals(q.Id, MissingReposQuestionId, StringComparison.Ordinal)
                    ? q with { Resolved = true, Answer = "Repositories recorded." }
                    : q)
                .ToList()
            : questions;

    public Task<EpicState> SetAcceptanceCriteriaAsync(
        IssueKey key, string storyId, IReadOnlyList<string> criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        return _engine.AdvanceToAtLeastAsync(
            key,
            Phase.AcceptanceCriteriaDrafted,
            s =>
            {
                var story = FindStory(s, storyId);
                var acs = criteria
                    .Select((text, i) => new AcceptanceCriterion { Id = StoryQuality.CriterionId(storyId, i + 1), Text = text })
                    .ToList();
                return ReplaceStory(s, story with { AcceptanceCriteria = acs });
            },
            cancellationToken);
    }

    public Task<EpicState> VerifyCriterionAsync(
        IssueKey key, string storyId, string criterionId, AcceptanceStatus status, string? verifiedBy,
        CancellationToken cancellationToken = default)
    {
        return _engine.AdvanceToAtLeastAsync(
            key,
            Phase.InThreeAmigosReview,
            s =>
            {
                var story = FindStory(s, storyId);
                var found = false;
                var acs = story.AcceptanceCriteria
                    .Select(ac =>
                    {
                        if (!string.Equals(ac.Id, criterionId, StringComparison.Ordinal))
                        {
                            return ac;
                        }

                        found = true;
                        return ac with { Status = status, VerifiedBy = verifiedBy };
                    })
                    .ToList();

                if (!found)
                {
                    throw new CriterionNotFoundException(criterionId);
                }

                return ReplaceStory(s, story with { AcceptanceCriteria = acs });
            },
            cancellationToken);
    }

    public Task<EpicState> RefineStoryAsync(
        IssueKey key, string storyId, StoryChange change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);

        return _engine.AdvanceToAtLeastAsync(
            key,
            Phase.InThreeAmigosReview,
            s =>
            {
                var story = FindStory(s, storyId);
                var title = change.Title ?? story.Title;
                var intent = change.Intent ?? story.Intent;
                var (flag, splits) = StoryHeuristics.Evaluate(title, intent, s.SimilarWork);
                var (looksLayerOnly, layer) = StoryHeuristics.EvaluateShape(title, intent);

                // The text actually changed → its flags deserve a fresh human judgment, not a dismissal
                // that was granted to different wording. Unchanged text keeps whatever was acknowledged.
                var textChanged = !string.Equals(title, story.Title, StringComparison.Ordinal) ||
                                   !string.Equals(intent, story.Intent, StringComparison.Ordinal);

                var acs = change.AcceptanceCriteria is { } texts
                    ? texts.Select((t, i) => new AcceptanceCriterion { Id = StoryQuality.CriterionId(storyId, i + 1), Text = t }).ToList()
                    : story.AcceptanceCriteria;

                var refined = story with
                {
                    Title = title,
                    Intent = intent,
                    SizeFlag = flag,
                    SplitSuggestions = splits,
                    LooksLayerOnly = looksLayerOnly,
                    Layer = layer,
                    AcceptanceCriteria = acs,
                    Accepted = false, // a refined story must be re-accepted
                    SizeFlagAcknowledged = textChanged ? false : story.SizeFlagAcknowledged,
                    LayerOnlyAcknowledged = textChanged ? false : story.LayerOnlyAcknowledged,
                };

                // Supplying the missing intent here IS the answer to the value question slicing raised,
                // so close it out — otherwise the story could never be accepted despite being fixed.
                return ReplaceStory(s, refined) with { Questions = ResolveValueQuestion(s.Questions, refined) };
            },
            cancellationToken);
    }

    public async Task<EpicState> RecordOpenQuestionAsync(
        IssueKey key, string? storyId, string question, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);

        var state = await _engine.ResumeAsync(key, cancellationToken).ConfigureAwait(false);

        // Answer-then-ask: surface candidate experts only as a fallback for human relay.
        var experts = await _experts.FindExpertsAsync(
            new ExpertQuery { Repos = state.Repos, SimilarWork = state.SimilarWork },
            cancellationToken).ConfigureAwait(false);

        var id = NextQuestionId(state.Questions);
        var relay = experts.Count > 0 ? $"Ask {experts[0].Name}: {question}" : null;
        var openQuestion = new OpenQuestion
        {
            Id = id,
            Question = question,
            StoryId = storyId,
            CandidateExperts = experts,
            RelayMessage = relay,
        };

        return await _engine.UpdateAsync(
            key, s => s with { Questions = [.. s.Questions, openQuestion] }, cancellationToken).ConfigureAwait(false);
    }

    public Task<EpicState> RecommendAnswerAsync(
        IssueKey key, string questionId, AnswerSource foundIn, string? answer, IReadOnlyList<string>? sources,
        CancellationToken cancellationToken = default)
    {
        return _engine.UpdateAsync(
            key,
            s =>
            {
                var question = FindQuestion(s, questionId);
                var resolved = foundIn != AnswerSource.None && !string.IsNullOrWhiteSpace(answer);
                var updated = question with
                {
                    AnswerSource = foundIn,
                    Answer = answer,
                    Sources = sources ?? [],
                    Resolved = resolved,
                };
                return ReplaceQuestion(s, updated);
            },
            cancellationToken);
    }

    public async Task<EpicState> AcceptStoryAsync(
        IssueKey key, string storyId, bool force, CancellationToken cancellationToken = default)
    {
        var state = await _engine.ResumeAsync(key, cancellationToken).ConfigureAwait(false);
        var story = FindStory(state, storyId);

        if (!force)
        {
            if (story.AcceptanceCriteria.Count == 0 ||
                story.AcceptanceCriteria.Any(ac => ac.Status != AcceptanceStatus.Verified))
            {
                throw new StoryNotReadyException(storyId, "it has missing or unverified acceptance criteria.");
            }

            if (state.Questions.Any(q => q.StoryId == storyId && !q.Resolved))
            {
                throw new StoryNotReadyException(storyId, "it has unresolved open questions.");
            }
        }

        // Acceptance happens during review; make sure we're in the review phase first.
        if (state.Phase == Phase.AcceptanceCriteriaDrafted)
        {
            await _engine.AdvanceAsync(key, Phase.InThreeAmigosReview, s => s, cancellationToken).ConfigureAwait(false);
        }

        var afterAccept = await _engine.UpdateAsync(
            key,
            s => ReplaceStory(s, FindStory(s, storyId) with { Accepted = true }),
            cancellationToken).ConfigureAwait(false);

        // When every story is accepted, the epic is ready to forecast.
        if (afterAccept.Stories.Count > 0 && afterAccept.Stories.All(st => st.Accepted))
        {
            return await _engine.AdvanceAsync(key, Phase.StoriesAccepted, s => s, cancellationToken)
                .ConfigureAwait(false);
        }

        return afterAccept;
    }

    public Task<EpicState> AcknowledgeStoryAsync(
        IssueKey key, string storyId, bool sizeFlag, bool layerOnly, CancellationToken cancellationToken = default)
    {
        if (!sizeFlag && !layerOnly)
        {
            throw new ArgumentException("At least one of sizeFlag/layerOnly must be true.", nameof(sizeFlag));
        }

        return _engine.UpdateAsync(
            key,
            s =>
            {
                var story = FindStory(s, storyId);
                var acknowledged = story with
                {
                    SizeFlagAcknowledged = story.SizeFlagAcknowledged || sizeFlag,
                    LayerOnlyAcknowledged = story.LayerOnlyAcknowledged || layerOnly,
                };
                return ReplaceStory(s, acknowledged);
            },
            cancellationToken);
    }

    /// <summary>Allocates the next free <c>Q{n}</c> id. Not simply <c>Count + 1</c>: re-slicing drops the
    /// previous pass's value questions, so the count can fall and that would reissue a live id.</summary>
    private static string NextQuestionId(IReadOnlyList<OpenQuestion> questions)
    {
        var taken = questions.Select(q => q.Id).ToHashSet(StringComparer.Ordinal);
        var n = questions.Count + 1;
        while (taken.Contains($"Q{n}"))
        {
            n++;
        }

        return $"Q{n}";
    }

    private static Story FindStory(EpicState state, string storyId) =>
        state.Stories.FirstOrDefault(s => string.Equals(s.Id, storyId, StringComparison.Ordinal))
        ?? throw new StoryNotFoundException(storyId);

    private static OpenQuestion FindQuestion(EpicState state, string questionId) =>
        state.Questions.FirstOrDefault(q => string.Equals(q.Id, questionId, StringComparison.Ordinal))
        ?? throw new QuestionNotFoundException(questionId);

    private static EpicState ReplaceStory(EpicState state, Story updated) => state with
    {
        Stories = state.Stories
            .Select(s => string.Equals(s.Id, updated.Id, StringComparison.Ordinal) ? updated : s)
            .ToList(),
    };

    private static EpicState ReplaceQuestion(EpicState state, OpenQuestion updated) => state with
    {
        Questions = state.Questions
            .Select(q => string.Equals(q.Id, updated.Id, StringComparison.Ordinal) ? updated : q)
            .ToList(),
    };
}
