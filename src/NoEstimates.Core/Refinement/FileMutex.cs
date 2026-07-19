using System.Text;
using System.Text.Json;
using NoEstimates.Core.Persistence;
using NoEstimates.Core.Workflow;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// A minimal cross-process advisory file lock, modelled on the one inside
/// <see cref="FileSystemWorkStateStore"/> but reusable across the refinement store and key allocator.
/// Acquisition is atomic (<see cref="FileMode.CreateNew"/>); a lock older than the stale window is
/// reclaimed once before giving up.
/// </summary>
public static class FileMutex
{
    public static async Task<IAsyncDisposable> AcquireAsync(
        string lockPath,
        IClock clock,
        TimeSpan staleAfter,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lockPath);
        ArgumentNullException.ThrowIfNull(clock);

        var dir = Path.GetDirectoryName(lockPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var payload = JsonSerializer.Serialize(
            new LockRecord($"pid:{Environment.ProcessId}", clock.UtcNow), StateSerialization.Options);

        for (var attempt = 0; attempt < 2; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var stream = new FileStream(lockPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                var bytes = Encoding.UTF8.GetBytes(payload);
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                return new Handle(lockPath);
            }
            catch (IOException) when (attempt == 0 && TryReclaimStale(lockPath, clock, staleAfter))
            {
                // Stale lock removed; retry once.
            }
        }

        throw new IOException($"Could not acquire lock '{lockPath}' — it is held by another operation.");
    }

    private static bool TryReclaimStale(string lockPath, IClock clock, TimeSpan staleAfter)
    {
        try
        {
            var json = File.ReadAllText(lockPath);
            var record = JsonSerializer.Deserialize<LockRecord>(json, StateSerialization.Options);
            if (record is null || clock.UtcNow - record.AcquiredAt > staleAfter)
            {
                File.Delete(lockPath);
                return true;
            }
        }
        catch (IOException)
        {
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

    private sealed record LockRecord(string Holder, DateTimeOffset AcquiredAt);

    private sealed class Handle : IAsyncDisposable
    {
        private readonly string _lockPath;
        private bool _released;

        public Handle(string lockPath) => _lockPath = lockPath;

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
                    // Best-effort; a stale lock is reclaimed on next acquire.
                }
            }

            return ValueTask.CompletedTask;
        }
    }
}
