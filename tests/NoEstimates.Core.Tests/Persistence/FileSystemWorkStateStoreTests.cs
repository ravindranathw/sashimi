using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Tests.TestDoubles;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Tests.Persistence;

public class FileSystemWorkStateStoreTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public FileSystemWorkStateStoreTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private FileSystemWorkStateStore NewStore(TimeSpan? lockStaleAfter = null) =>
        new(_root, _clock, lockStaleAfter);

    private EpicState State(string key, Phase phase = Phase.IssueFetched) => new()
    {
        EpicKey = IssueKey.Parse(key),
        Phase = phase,
        Ticket = FakeIssueTracker.SampleTicket(key, $"Epic {key}"),
        CreatedAt = _clock.UtcNow,
        UpdatedAt = _clock.UtcNow,
        NextAction = WorkflowTransitions.NextAction(phase),
    };

    [Fact]
    public async Task Save_then_load_round_trips()
    {
        var store = NewStore();
        var state = State("PROJ-1", Phase.StoriesProposed);

        await store.SaveAsync(state);
        var loaded = await store.LoadAsync(IssueKey.Parse("PROJ-1"));

        Assert.NotNull(loaded);
        // Record equality compares list members by reference, so compare the canonical JSON instead.
        Assert.Equal(
            System.Text.Json.JsonSerializer.Serialize(state, StateSerialization.Options),
            System.Text.Json.JsonSerializer.Serialize(loaded, StateSerialization.Options));
    }

    [Fact]
    public async Task Load_missing_returns_null() =>
        Assert.Null(await NewStore().LoadAsync(IssueKey.Parse("NONE-1")));

    [Fact]
    public async Task Save_writes_canonical_json_phase_and_markdown_mirrors()
    {
        var store = NewStore();
        await store.SaveAsync(State("PROJ-2"));

        var dir = Path.Combine(_root, "epics", "PROJ-2");
        Assert.True(File.Exists(Path.Combine(dir, "epic.json")));
        Assert.True(File.Exists(Path.Combine(dir, "phase.json")));
        Assert.True(File.Exists(Path.Combine(dir, "epic.md")));
        Assert.Contains("Epic PROJ-2", await File.ReadAllTextAsync(Path.Combine(dir, "epic.md")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_leaves_no_temp_files_behind()
    {
        var store = NewStore();
        await store.SaveAsync(State("PROJ-3"));

        var leftovers = Directory.EnumerateFiles(_root, "*.tmp", SearchOption.AllDirectories);
        Assert.Empty(leftovers);
    }

    [Fact]
    public async Task Exists_reflects_saved_state()
    {
        var store = NewStore();
        var key = IssueKey.Parse("PROJ-4");

        Assert.False(await store.ExistsAsync(key));
        await store.SaveAsync(State("PROJ-4"));
        Assert.True(await store.ExistsAsync(key));
    }

    [Fact]
    public async Task List_returns_all_epics_newest_first()
    {
        var store = NewStore();
        await store.SaveAsync(State("PROJ-1"));
        _clock.Advance(TimeSpan.FromHours(1));
        await store.SaveAsync(State("PROJ-2") with { UpdatedAt = _clock.UtcNow });

        var list = await store.ListAsync();

        Assert.Equal(2, list.Count);
        Assert.Equal("PROJ-2", list[0].Key.Value);
        Assert.Equal("PROJ-1", list[1].Key.Value);
    }

    [Fact]
    public async Task List_on_empty_root_returns_empty() =>
        Assert.Empty(await NewStore().ListAsync());

    [Fact]
    public async Task Lock_blocks_a_second_acquire_then_releases_on_dispose()
    {
        var store = NewStore();
        var key = IssueKey.Parse("PROJ-5");

        var handle = await store.AcquireLockAsync(key);
        await Assert.ThrowsAsync<WorkStateLockedException>(() => store.AcquireLockAsync(key));

        await handle.DisposeAsync();

        // Now it can be re-acquired.
        await using var again = await store.AcquireLockAsync(key);
        Assert.NotNull(again);
    }

    [Fact]
    public async Task Stale_lock_is_reclaimed()
    {
        var store = NewStore(lockStaleAfter: TimeSpan.FromMinutes(5));
        var key = IssueKey.Parse("PROJ-6");

        _ = await store.AcquireLockAsync(key); // never disposed → simulates a crashed run

        _clock.Advance(TimeSpan.FromMinutes(10)); // lock is now stale

        await using var reclaimed = await store.AcquireLockAsync(key);
        Assert.NotNull(reclaimed);
    }
}
