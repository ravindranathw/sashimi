using System.Text.Json;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Filesystem-backed <see cref="IRefinementStore"/>. Layout under the state root:
/// <code>
/// &lt;root&gt;/refine/DRAFT-1/session.json   canonical state (source of truth)
///                          session.md     regenerated human mirror
///                          .lock          advisory lock
/// </code>
/// Writes go through a temp file + atomic move, mirroring <see cref="FileSystemWorkStateStore"/>.
/// </summary>
public sealed class FileSystemRefinementStore : IRefinementStore
{
    private const string SessionFile = "session.json";
    private const string MarkdownFile = "session.md";
    private const string LockFile = ".lock";

    private readonly string _root;
    private readonly IClock _clock;
    private readonly TimeSpan _lockStaleAfter;

    public FileSystemRefinementStore(string stateRoot, IClock? clock = null, TimeSpan? lockStaleAfter = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _root = stateRoot;
        _clock = clock ?? SystemClock.Instance;
        _lockStaleAfter = lockStaleAfter ?? TimeSpan.FromMinutes(15);
    }

    private string RefineRoot => Path.Combine(_root, "refine");

    private string SessionDir(IssueKey key) => Path.Combine(RefineRoot, key.Value);

    public async Task SaveAsync(RefinementSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        var dir = SessionDir(session.Draft.Key);
        Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(session, StateSerialization.Options);
        await WriteAtomicAsync(Path.Combine(dir, SessionFile), json, cancellationToken).ConfigureAwait(false);
        await WriteAtomicAsync(Path.Combine(dir, MarkdownFile), RefinementMarkdownRenderer.Render(session), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<RefinementSession?> LoadAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(SessionDir(key), SessionFile);
        if (!File.Exists(path))
        {
            return null;
        }

        var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize<RefinementSession>(json, StateSerialization.Options);
    }

    public Task<bool> ExistsAsync(IssueKey key, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(Path.Combine(SessionDir(key), SessionFile)));

    public async Task<IReadOnlyList<RefinementSummary>> ListAsync(CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(RefineRoot))
        {
            return [];
        }

        var summaries = new List<RefinementSummary>();
        foreach (var dir in Directory.EnumerateDirectories(RefineRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(dir, SessionFile);
            if (!File.Exists(path))
            {
                continue;
            }

            var json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
            var session = JsonSerializer.Deserialize<RefinementSession>(json, StateSerialization.Options);
            if (session is not null)
            {
                summaries.Add(new RefinementSummary
                {
                    Key = session.Draft.Key,
                    Kind = session.Draft.Kind,
                    Status = session.Draft.Status,
                    Title = session.Draft.Title,
                    UpdatedAt = session.UpdatedAt,
                });
            }
        }

        return summaries.OrderByDescending(s => s.UpdatedAt).ToList();
    }

    public Task WriteArtifactAsync(
        IssueKey key, string fileName, string content, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return WriteAtomicAsync(Path.Combine(SessionDir(key), fileName), content ?? "", cancellationToken);
    }

    public Task<IAsyncDisposable> AcquireLockAsync(IssueKey key, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(SessionDir(key));
        return FileMutex.AcquireAsync(Path.Combine(SessionDir(key), LockFile), _clock, _lockStaleAfter, cancellationToken);
    }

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
}
