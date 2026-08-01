using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Workflow;

public class WorkflowTransitionsTests
{
    [Theory]
    [InlineData(Phase.Created, Phase.IssueFetched)]
    [InlineData(Phase.IssueFetched, Phase.ComplexityAssessed)]
    [InlineData(Phase.ComplexityAssessed, Phase.SimilarWorkGathered)]
    [InlineData(Phase.SimilarWorkGathered, Phase.ReposRecorded)]
    [InlineData(Phase.SimilarWorkGathered, Phase.StoriesProposed)] // repos are optional, not mandatory
    [InlineData(Phase.ReposRecorded, Phase.StoriesProposed)]
    [InlineData(Phase.StoriesProposed, Phase.AcceptanceCriteriaDrafted)]
    [InlineData(Phase.AcceptanceCriteriaDrafted, Phase.InThreeAmigosReview)]
    [InlineData(Phase.InThreeAmigosReview, Phase.StoriesAccepted)]
    [InlineData(Phase.StoriesAccepted, Phase.Forecasted)]
    [InlineData(Phase.Forecasted, Phase.PointsEstimated)]
    [InlineData(Phase.Forecasted, Phase.Exported)]
    [InlineData(Phase.PointsEstimated, Phase.Exported)]
    [InlineData(Phase.Exported, Phase.Completed)]
    public void Allows_legal_forward_moves(Phase from, Phase to) =>
        Assert.True(WorkflowTransitions.CanTransition(from, to));

    [Fact]
    public void Allows_idempotent_self_transition_for_every_phase()
    {
        foreach (var phase in Enum.GetValues<Phase>())
        {
            Assert.True(WorkflowTransitions.CanTransition(phase, phase));
        }
    }

    [Fact]
    public void Three_amigos_review_can_loop_on_itself() =>
        Assert.True(WorkflowTransitions.CanTransition(Phase.InThreeAmigosReview, Phase.InThreeAmigosReview));

    [Theory]
    [InlineData(Phase.Created, Phase.StoriesProposed)]
    [InlineData(Phase.IssueFetched, Phase.Forecasted)]
    [InlineData(Phase.StoriesProposed, Phase.Completed)]
    [InlineData(Phase.Forecasted, Phase.StoriesProposed)] // no going backwards
    [InlineData(Phase.Completed, Phase.Forecasted)]
    public void Rejects_out_of_order_moves(Phase from, Phase to) =>
        Assert.False(WorkflowTransitions.CanTransition(from, to));

    [Fact]
    public void Forecasted_can_skip_points_straight_to_completed() =>
        Assert.True(WorkflowTransitions.CanTransition(Phase.Forecasted, Phase.Completed));

    [Fact]
    public void Every_phase_has_next_action_guidance()
    {
        foreach (var phase in Enum.GetValues<Phase>())
        {
            Assert.False(string.IsNullOrWhiteSpace(WorkflowTransitions.NextAction(phase)));
        }
    }

    [Fact]
    public void Forecasted_next_action_tells_the_host_to_estimate_when_mode_is_on()
    {
        var action = WorkflowTransitions.NextAction(Phase.Forecasted, estimatesMode: true);

        Assert.Contains("noestimates_estimate_points", action, StringComparison.Ordinal);
        Assert.DoesNotContain("Optionally", action, StringComparison.Ordinal);
    }

    [Fact]
    public void Forecasted_next_action_tells_the_host_to_skip_estimating_when_mode_is_off()
    {
        var action = WorkflowTransitions.NextAction(Phase.Forecasted, estimatesMode: false);

        Assert.Contains("noestimates_export", action, StringComparison.Ordinal);
        Assert.DoesNotContain("noestimates_estimate_points is required", action, StringComparison.Ordinal);
    }
}
