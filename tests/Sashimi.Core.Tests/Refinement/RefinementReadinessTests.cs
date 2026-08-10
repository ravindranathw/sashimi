using Sashimi.Core.Domain;
using Sashimi.Core.Refinement;
using Sashimi.Core.Slicing;

namespace Sashimi.Core.Tests.Refinement;

public class RefinementReadinessTests
{
    private static readonly DateTimeOffset Now = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Epic_with_only_a_title_is_poor_and_not_ready()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch jobs",
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.False(verdict.Ready);
        Assert.Equal(ContextQuality.Poor, verdict.ContextQuality);
        Assert.NotEmpty(verdict.Gaps);
    }

    [Fact]
    public void Epic_becomes_ready_once_goal_and_scope_give_adequate_context()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch job operations",
            Goal = "Let operators run, monitor, and control batch jobs from the admin surfaces.",
            Scope = ["List deployed jobs with status", "Launch a job with parameters", "Stop a running job"],
            Labels = ["batch"],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Equal(ContextQuality.Adequate, verdict.ContextQuality);
        Assert.Empty(verdict.Gaps);
    }

    [Fact]
    public void Story_missing_pieces_is_not_ready_and_lists_gaps()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export report",
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.False(verdict.Ready);
        Assert.Contains(verdict.Gaps, g => g.Contains("role", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(verdict.Gaps, g => g.Contains("benefit", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(verdict.Gaps, g => g.Contains("acceptance", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Story_is_ready_when_invest_shape_is_complete()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered on the report page", "The CSV includes all visible columns"],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Empty(verdict.Gaps);
    }

    [Fact]
    public void Story_ready_but_no_repos_still_warns_without_blocking()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered on the report page"],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Contains(verdict.Warnings, w => w.Contains("repository", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Story_ready_with_open_questions_warns_but_does_not_block()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered on the report page"],
            Repos = [new Repo { Name = "reporting-service" }],
            OpenQuestions = ["Which auth scheme does the export endpoint use?"],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Contains(verdict.Warnings, w => w.Contains("1 open question", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Story_ready_with_repos_no_open_questions_and_known_parent_has_no_warnings()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered on the report page"],
            Repos = [new Repo { Name = "reporting-service" }],
            ParentKey = IssueKey.Parse("PROJ-100"),
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Empty(verdict.Warnings);
    }

    [Fact]
    public void Story_with_no_parent_key_warns_without_blocking()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered on the report page"],
            Repos = [new Repo { Name = "reporting-service" }],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Contains(verdict.Warnings, w => w.Contains("parent epic", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Story_with_a_compound_capability_warns_too_big_but_still_stays_ready()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "import the file, validate it, and publish the report",
            SoThat = "the monthly cycle is fully automated",
            AcceptanceCriteria = ["The file is imported"],
            Repos = [new Repo { Name = "reporting-service" }],
            ParentKey = IssueKey.Parse("PROJ-100"),
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready); // never blocks — the human decides whether to convert
        Assert.Contains(verdict.Warnings, w => w.Contains("more than one slice", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(verdict.Warnings, w => w.Contains("refine(action:'convert'", StringComparison.Ordinal));
    }

    [Fact]
    public void Story_with_a_simple_capability_never_warns_too_big()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Story,
            Key = IssueKey.Parse("DRAFT-2"),
            Title = "Export monthly report",
            AsA = "finance analyst",
            IWant = "export the monthly report as CSV",
            SoThat = "I can reconcile it in my spreadsheet",
            AcceptanceCriteria = ["A CSV download is offered on the report page"],
            Repos = [new Repo { Name = "reporting-service" }],
            ParentKey = IssueKey.Parse("PROJ-100"),
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.DoesNotContain(verdict.Warnings, w => w.Contains("more than one slice", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Epic_never_warns_about_a_missing_parent_key()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch job operations",
            Goal = "Let operators run, monitor, and control batch jobs from the admin surfaces.",
            Scope = ["List deployed jobs with status"],
            Repos = [new Repo { Name = "batch-service" }],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.DoesNotContain(verdict.Warnings, w => w.Contains("parent epic", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Epic_with_no_repos_warns_without_blocking()
    {
        var draft = new RefinementDraft
        {
            Kind = RefinementKind.Epic,
            Key = IssueKey.Parse("DRAFT-1"),
            Title = "Batch job operations",
            Goal = "Let operators run, monitor, and control batch jobs from the admin surfaces.",
            Scope = ["List deployed jobs with status", "Launch a job with parameters", "Stop a running job"],
            Labels = ["batch"],
        };

        var verdict = RefinementReadiness.Evaluate(draft, Now);

        Assert.True(verdict.Ready);
        Assert.Contains(verdict.Warnings, w => w.Contains("repository", StringComparison.OrdinalIgnoreCase));
    }
}
