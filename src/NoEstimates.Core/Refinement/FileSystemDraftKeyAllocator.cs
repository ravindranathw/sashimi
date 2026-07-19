using NoEstimates.Core.Domain;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Allocates sequential <c>{prefix}-N</c> keys from a small counter file under the state root, guarded by
/// a <see cref="FileMutex"/> so concurrent allocations never collide. The counter starts past any keys
/// already present under <c>refine/</c>, so it stays consistent even if the counter file is lost.
/// </summary>
public sealed class FileSystemDraftKeyAllocator : IDraftKeyAllocator
{
    private readonly string _root;
    private readonly string _prefix;
    private readonly IClock _clock;

    public FileSystemDraftKeyAllocator(string stateRoot, string prefix = "DRAFT", IClock? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        _root = stateRoot;
        _prefix = prefix.ToUpperInvariant();
        _clock = clock ?? SystemClock.Instance;
    }

    private string RefineRoot => Path.Combine(_root, "refine");

    private string CounterPath => Path.Combine(RefineRoot, ".counter");

    public async Task<IssueKey> AllocateAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(RefineRoot);
        await using var _ = await FileMutex
            .AcquireAsync(CounterPath + ".lock", _clock, TimeSpan.FromMinutes(1), cancellationToken)
            .ConfigureAwait(false);

        var next = Math.Max(ReadCounter(), HighestExistingKey()) + 1;
        var temp = CounterPath + ".tmp";
        await File.WriteAllTextAsync(temp, next.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken)
            .ConfigureAwait(false);
        File.Move(temp, CounterPath, overwrite: true);

        return IssueKey.Parse($"{_prefix}-{next}");
    }

    private int ReadCounter()
    {
        if (!File.Exists(CounterPath))
        {
            return 0;
        }

        var text = File.ReadAllText(CounterPath).Trim();
        return int.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0;
    }

    private int HighestExistingKey()
    {
        if (!Directory.Exists(RefineRoot))
        {
            return 0;
        }

        var highest = 0;
        foreach (var dir in Directory.EnumerateDirectories(RefineRoot))
        {
            var name = Path.GetFileName(dir);
            if (IssueKey.TryParse(name, out var key) &&
                string.Equals(key.ProjectKey, _prefix, StringComparison.Ordinal))
            {
                highest = Math.Max(highest, key.Number);
            }
        }

        return highest;
    }
}
