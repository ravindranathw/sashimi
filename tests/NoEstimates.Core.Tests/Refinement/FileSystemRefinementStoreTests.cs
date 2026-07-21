using NoEstimates.Core.Domain;
using NoEstimates.Core.Refinement;
using NoEstimates.Core.Tests.TestDoubles;

namespace NoEstimates.Core.Tests.Refinement;

public class FileSystemRefinementStoreTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public FileSystemRefinementStoreTests() =>
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    private FileSystemRefinementStore NewStore() => new(_root, _clock);

    private static RefinementSession Session(string key, RefinementKind kind = RefinementKind.Epic) => new()
    {
        Draft = new RefinementDraft { Kind = kind, Key = IssueKey.Parse(key), Title = "A thing" },
        CreatedAt = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
    };

    [Fact]
    public async Task Save_then_load_round_trips_the_session()
    {
        var store = NewStore();
        var session = Session("DRAFT-1") with
        {
            Draft = new RefinementDraft
            {
                Kind = RefinementKind.Epic,
                Key = IssueKey.Parse("DRAFT-1"),
                Title = "Batch jobs",
                Goal = "Operate batch jobs",
                Scope = ["List jobs", "Stop a job"],
                Repos = [new Repo { Name = "batch-svc", Path = "D:/repos/batch-svc" }],
                OpenQuestions = ["Which queue backs the scheduler?"],
            },
        };

        await store.SaveAsync(session);
        var loaded = await store.LoadAsync(IssueKey.Parse("DRAFT-1"));

        Assert.NotNull(loaded);
        Assert.Equal("Batch jobs", loaded!.Draft.Title);
        Assert.Equal(["List jobs", "Stop a job"], loaded.Draft.Scope);
        Assert.Single(loaded.Draft.Repos);
        Assert.Equal("batch-svc", loaded.Draft.Repos[0].Name);
        Assert.Equal(["Which queue backs the scheduler?"], loaded.Draft.OpenQuestions);
    }

    [Fact]
    public async Task Load_returns_null_for_unknown_key()
    {
        var store = NewStore();
        Assert.Null(await store.LoadAsync(IssueKey.Parse("DRAFT-99")));
    }

    [Fact]
    public async Task Save_writes_a_markdown_mirror()
    {
        var store = NewStore();
        await store.SaveAsync(Session("DRAFT-1"));

        var md = Path.Combine(_root, "refine", "DRAFT-1", "session.md");
        Assert.True(File.Exists(md));
        Assert.Contains("DRAFT-1", await File.ReadAllTextAsync(md));
    }

    [Fact]
    public async Task List_returns_sessions_newest_first()
    {
        var store = NewStore();
        await store.SaveAsync(Session("DRAFT-1") with { UpdatedAt = _clock.UtcNow });
        _clock.Advance(TimeSpan.FromMinutes(5));
        await store.SaveAsync(Session("DRAFT-2") with { UpdatedAt = _clock.UtcNow });

        var list = await store.ListAsync();

        Assert.Equal(2, list.Count);
        Assert.Equal("DRAFT-2", list[0].Key.Value);
    }

    [Fact]
    public async Task Lock_is_exclusive_until_released()
    {
        var store = NewStore();
        var key = IssueKey.Parse("DRAFT-1");

        var first = await store.AcquireLockAsync(key);
        await Assert.ThrowsAsync<IOException>(() => store.AcquireLockAsync(key));

        await first.DisposeAsync();
        var second = await store.AcquireLockAsync(key); // now free
        await second.DisposeAsync();
    }
}
