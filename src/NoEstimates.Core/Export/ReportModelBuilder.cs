using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;

namespace NoEstimates.Core.Export;

/// <summary>Projects canonical <see cref="EpicState"/> into a presentation-ready <see cref="ReportModel"/>.</summary>
public static class ReportModelBuilder
{
    public static ReportModel FromState(EpicState state)
    {
        ArgumentNullException.ThrowIfNull(state);

        return new ReportModel
        {
            EpicKey = state.EpicKey.Value,
            Title = state.Ticket?.Summary ?? state.EpicKey.Value,
            Phase = state.Phase.ToString(),
            EstimatesMode = state.EstimatesMode,
            Complexity = state.Complexity,
            TicketDescription = state.Ticket?.Description,
            SimilarWorkCount = state.SimilarWork.Count,
            Stories = state.Stories.Select(ToStory).ToList(),
            Questions = state.Questions.Select(ToQuestion).ToList(),
            Forecast = state.Forecast is { } f ? ToForecast(f) : null,
            GeneratedAt = state.UpdatedAt,
        };
    }

    private static ReportStory ToStory(Story story) => new()
    {
        Id = story.Id,
        Title = story.Title,
        Intent = story.Intent,
        SizeFlag = story.SizeFlag.ToString(),
        GroundedIn = story.GroundedIn == StoryGrounding.Unspecified ? null : story.GroundedIn.ToString(),
        Points = story.Points,
        Accepted = story.Accepted,
        SplitSuggestions = story.SplitSuggestions,
        AcceptanceCriteria = story.AcceptanceCriteria.Select(ac => new ReportCriterion
        {
            Id = ac.Id,
            Text = ac.Text,
            Status = ac.Status.ToString(),
            VerifiedBy = ac.VerifiedBy,
        }).ToList(),
    };

    private static ReportQuestion ToQuestion(OpenQuestion q) => new()
    {
        Id = q.Id,
        Question = q.Question,
        Resolved = q.Resolved,
        Answer = q.Answer,
        RelayMessage = q.RelayMessage,
        CandidateExperts = q.CandidateExperts.Select(e => e.Name).ToList(),
    };

    private static ReportForecast ToForecast(Forecast f) => new()
    {
        Mode = f.Mode.ToString(),
        RemainingStories = f.RemainingStoryCount,
        ThroughputPerWeek = f.ThroughputPerWeek,
        SampleSize = f.SampleSize,
        LowConfidence = f.LowConfidence,
        Caveats = f.Caveats,
        Percentiles = f.Percentiles.Select(p => new ReportPercentile
        {
            Level = p.Level,
            WorkingDays = p.WorkingDays,
            Date = p.Date?.ToString("yyyy-MM-dd"),
            StoryCount = p.StoryCount,
        }).ToList(),
    };
}
