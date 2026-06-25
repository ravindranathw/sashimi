namespace NoEstimates.Core.Planning;

/// <summary>Thrown when an operation references a story id that does not exist in the epic.</summary>
public sealed class StoryNotFoundException : Exception
{
    public StoryNotFoundException(string storyId)
        : base($"No story '{storyId}' in this epic.") => StoryId = storyId;

    public string StoryId { get; }
}

/// <summary>Thrown when an operation references a question id that does not exist in the epic.</summary>
public sealed class QuestionNotFoundException : Exception
{
    public QuestionNotFoundException(string questionId)
        : base($"No open question '{questionId}' in this epic.") => QuestionId = questionId;

    public string QuestionId { get; }
}

/// <summary>Thrown when an operation references an acceptance-criterion id that does not exist.</summary>
public sealed class CriterionNotFoundException : Exception
{
    public CriterionNotFoundException(string criterionId)
        : base($"No acceptance criterion '{criterionId}' on this story.") => CriterionId = criterionId;

    public string CriterionId { get; }
}

/// <summary>Thrown when a story is accepted before its acceptance criteria / questions are resolved.</summary>
public sealed class StoryNotReadyException : Exception
{
    public StoryNotReadyException(string storyId, string reason)
        : base($"Story '{storyId}' is not ready to accept: {reason} Pass force to override.")
    {
        StoryId = storyId;
        Reason = reason;
    }

    public string StoryId { get; }

    public string Reason { get; }
}
