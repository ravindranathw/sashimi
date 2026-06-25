using System.ComponentModel;
using ModelContextProtocol.Server;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Mcp.Tools;

/// <summary>Lifecycle tools: start, inspect, resume, and list epic planning runs.</summary>
[McpServerToolType]
public static class LifecycleTools
{
    [McpServerTool(Name = "noestimates_begin")]
    [Description("Start (or resume) #NoEstimates planning for a Jira epic/story. Fetches the ticket via " +
                 "Rovo on first call and snapshots it. estimatesMode=true opts into 1-3 points per story.")]
    public static async Task<object> BeginAsync(
        IWorkflowEngine engine,
        [Description("The issue key, e.g. PROJ-123.")] string issueKey,
        [Description("Opt into 1-3 point estimates per story (never hours).")] bool estimatesMode = false,
        CancellationToken cancellationToken = default)
    {
        var result = await engine.BeginAsync(IssueKey.Parse(issueKey), estimatesMode, cancellationToken)
            .ConfigureAwait(false);
        return new { resumed = result.Resumed, state = StateView.FromState(result.State) };
    }

    [McpServerTool(Name = "noestimates_status")]
    [Description("Return the current planning state for an epic, or null if no run exists.")]
    public static async Task<StateView?> StatusAsync(
        IWorkflowEngine engine,
        string issueKey,
        CancellationToken cancellationToken = default)
    {
        var state = await engine.StatusAsync(IssueKey.Parse(issueKey), cancellationToken).ConfigureAwait(false);
        return state is null ? null : StateView.FromState(state);
    }

    [McpServerTool(Name = "noestimates_resume")]
    [Description("Load an existing planning run and report the exact phase and next action to continue.")]
    public static async Task<StateView> ResumeAsync(
        IWorkflowEngine engine,
        string issueKey,
        CancellationToken cancellationToken = default)
    {
        var state = await engine.ResumeAsync(IssueKey.Parse(issueKey), cancellationToken).ConfigureAwait(false);
        return StateView.FromState(state);
    }

    [McpServerTool(Name = "noestimates_list")]
    [Description("List all known epic planning runs with their phase, newest first.")]
    public static async Task<object> ListAsync(
        IWorkflowEngine engine,
        CancellationToken cancellationToken = default)
    {
        var list = await engine.ListAsync(cancellationToken).ConfigureAwait(false);
        return list.Select(s => new
        {
            epicKey = s.Key.Value,
            phase = s.Phase.ToString(),
            summary = s.Summary,
            estimatesMode = s.EstimatesMode,
            updatedAt = s.UpdatedAt,
        }).ToList();
    }
}
