using System.Text;
using System.Text.Json;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Persistence;

/// <summary>
/// Filesystem-backed <see cref="IWorkStateStore"/>. Layout under the state root:
/// <code>
/// &lt;root&gt;/epics/PROJ-123/epic.json   canonical state (source of truth)
///                          epic.md     regenerated human mirror
///                          phase.json  {phase, nextAction, updatedAt} for fast resume/list
///                          .lock       advisory lock (pid + acquiredAt)
/// &lt;root&gt;/index.json                  rebuildable list of epics
/// </code>
/// All writes go through a temp file + atomic move so a crash never leaves a half-written state.
/// </summary>
public sealed class FileSystemWorkStateStore : IWorkStateStore
{
    private const string EpicFile = "epic.json";
    private const string PhaseFile = "phase.json";
    private const string MarkdownFile = "epic.md";
    private const string LockFile = ".lock";
    private const string IndexFile = "index.json";

    private readonly string _root;
    private readonly IClock _clock;
    private readonly TimeSpan _lockStaleAfter;

    public FileSystemWorkStateStore(string stateRoot, IClock? clock = null, TimeSpan? lockStaleAfter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _root = stateRoot;
        _clock = clock ?? SystemClock.Instance;
        _lockStaleAfter = lockStaleAfter ?? TimeSpan.FromMinutes(15);
    }

    private string EpicsRoot => Path.Combine(_root, "epics");

    private string EpicDir(IssueKey key) => Path.Combine(EpicsRoot, key.Value);

    public async Task SaveAsync(EpicState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        var dir = EpicDir(state.EpicKey);
        Directory.CreateDirectory(dir);

        var epicJson = JsonSerializer.Serialize(state, StateSerialization.Options);
        await WriteAtomicAsync(Path.Combine(dir, EpicFile), epicJson, cancellationToken).ConfigureAwait(false);

        var phase = new PhaseRecord(state.Phase, state.NextAction, state.UpdatedAt);
        var phaseJson = JsonSerializer.Serialize(phase, StateSerialization.Options);
        await WriteAtomicAsync(Path.Combine(dir, PhaseFile), phaseJson, cancellationToken).ConfigureAwait(false);

        await WriteAtomicAsync(Path.Combine(dir, MarkdownFile), EpicMarkdownRenderer.Render(state), cancellationToken)
            .ConfigureAwait(false);

        await RebuildIndexAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<EpicState?> LoadAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(EpicDir(key), EpicFile);
        if (!File.Exists(path))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<EpicState>(json, StateSerialization.Options);
    }

    public Task<bool> ExistsAsync(IssueKey key, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(Path.Combine(EpicDir(key), EpicFile)));

    public async Task<IReadOnlyList<EpicSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(EpicsRoot))
        {
            return [];
        }

        var summaries = new List<EpicSummary>();
        foreach (var dir in Directory.EnumerateDirectories(EpicsRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(dir, EpicFile);
            if (!File.Exists(path))
            {
                continue;
            }

            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            var state = JsonSerializer.Deserialize<EpicState>(json, StateSerialization.Options);
            if (state is not null)
            {
                summaries.Add(ToSummary(state));
            }
        }

        return summaries
            .OrderByDescending(s => s.UpdatedAt)
            .ToList();
    }

    public async Task<IAsyncDisposable> AcquireLockAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var dir = EpicDir(key);
        Directory.CreateDirectory(dir);
        var lockPath = Path.Combine(dir, LockFile);
        var holder = $"pid:{Environment.ProcessId}";
        var payload = JsonSerializer.Serialize(new LockRecord(holder, _clock.UtcNow), StateSerialization.Options);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // CreateNew fails atomically if a lock already exists — no read/write race.
                await using var stream = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                var bytes = Encoding.UTF8.GetBytes(payload);
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                return new FileLockHandle(lockPath);
            }
            catch (IOException) when (attempt == 0 && TryReclaimStaleLock(lockPath))
            {
                // Stale lock removed; retry once.
            }
            catch (IOException)
            {
                throw new WorkStateLockedException(key, ReadHolder(lockPath));
            }
        }

        throw new WorkStateLockedException(key, ReadHolder(lockPath));
    }

    private bool TryReclaimStaleLock(string lockPath)
    {
        try
        {
            var json = File.ReadAllText(lockPath);
            var record = JsonSerializer.Deserialize<LockRecord>(json, StateSerialization.Options);
            if (record is null || _clock.UtcNow - record.AcquiredAt > _lockStaleAfter)
            {
                File.Delete(lockPath);
                return true;
            }
        }
        catch (IOException)
        {
            // Could not read it; treat as reclaimable.
            try
            {
                File.Delete(lockPath);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }

        return false;
    }

    private static string ReadHolder(string lockPath)
    {
        try
        {
            var json = File.ReadAllText(lockPath);
            return JsonSerializer.Deserialize<LockRecord>(json, StateSerialization.Options)?.Holder ?? "another process";
        }
        catch (IOException)
        {
            return "another process";
        }
    }

    private async Task RebuildIndexAsync(CancellationToken cancellationToken)
    {
        var summaries = await ListAsync(cancellationToken).ConfigureAwait(false);
        var json = JsonSerializer.Serialize(summaries, StateSerialization.Options);
        await WriteAtomicAsync(Path.Combine(_root, IndexFile), json, cancellationToken).ConfigureAwait(false);
    }

    private static EpicSummary ToSummary(EpicState state) => new()
    {
        Key = state.EpicKey,
        Phase = state.Phase,
        Summary = state.Ticket?.Summary,
        EstimatesMode = state.EstimatesMode,
        UpdatedAt = state.UpdatedAt,
    };

    private static async Task WriteAtomicAsync(string path, string content, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, content, cancellationToken).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    private sealed record PhaseRecord(Phase Phase, string NextAction, DateTimeOffset UpdatedAt);

    private sealed record LockRecord(string Holder, DateTimeOffset AcquiredAt);

    private sealed class FileLockHandle : IAsyncDisposable
    {
        private readonly string _lockPath;
        private bool _released;

        public FileLockHandle(string lockPath) => _lockPath = lockPath;

        public ValueTask DisposeAsync()
        {
            if (!_released)
            {
                _released = true;
                try
                {
                    File.Delete(_lockPath);
                }
                catch (IOException)
                {
                    // Best-effort release; a stale lock will be reclaimed on next acquire.
                }
            }

            return ValueTask.CompletedTask;
        }
    }
}
