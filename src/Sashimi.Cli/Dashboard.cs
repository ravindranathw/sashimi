using Sashimi.Core.Domain;
using Sashimi.Core.Persistence;
using Sashimi.Core.Settings;
using Sashimi.Core.Workflow;

namespace Sashimi.Cli;

/// <summary>Counts across every planning run, read straight from disk (no agent, no quota).</summary>
public static class Dashboard
{
    public static async Task<int> PrintAsync(IWorkflowEngine engine, string stateRoot, TextWriter output)
    {
        var states = new List<EpicState>();
        foreach (var summary in await engine.ListAsync())
        {
            if (await engine.StatusAsync(summary.Key) is { } state)
            {
                states.Add(state);
            }
        }

        var storiesFolder = Path.Combine(stateRoot, "stories");
        var standalone = Directory.Exists(storiesFolder) ? Directory.GetDirectories(storiesFolder).Length : 0;
        var stories = states.SelectMany(s => s.Stories).ToList();

        output.WriteLine($"Forecasting          {(new FileSashimiSettings(stateRoot).ForecastingEnabled ? "on" : "off (slicing only; ask the agent or run: sashimi config set FORECASTING on)")}");
        output.WriteLine($"Epics planned        {states.Count}");
        output.WriteLine($"  sliced             {states.Count(s => s.Stories.Count > 0)}");
        output.WriteLine($"  forecast           {states.Count(s => s.Forecast is not null)}");
        output.WriteLine($"Stories sliced       {stories.Count}");
        output.WriteLine($"  accepted           {stories.Count(s => s.Accepted)}");
        output.WriteLine($"  too big            {stories.Count(s => s.SizeFlag == SizeFlag.TooBig)}");
        output.WriteLine($"  size unknown       {stories.Count(s => s.SizeFlag == SizeFlag.Unknown)}");
        output.WriteLine($"Open questions       {states.Sum(s => s.Questions.Count(q => !q.Resolved))}");
        output.WriteLine($"Standalone stories   {standalone}");

        if (states.Count == 0)
        {
            return 0;
        }

        output.WriteLine();
        output.WriteLine($"{"Epic",-12} {"Phase",-24} {"Stories",7} {"Accepted",8} {"Open Q",6}  Summary");
        foreach (var s in states)
        {
            output.WriteLine(
                $"{s.EpicKey.Value,-12} {s.Phase,-24} {s.Stories.Count,7} {s.Stories.Count(x => x.Accepted),8} " +
                $"{s.Questions.Count(q => !q.Resolved),6}  {s.Ticket?.Summary}");
        }

        return 0;
    }
}
