using System.Security.Cryptography;
using System.Text;

namespace NoEstimates.Core.Auth;

/// <summary>
/// Cross-platform file-backed secret store (one file per key). Used as the fallback where DPAPI is
/// unavailable. Values are base64-encoded, not encrypted — on Windows prefer <see cref="DpapiSecretStore"/>.
/// </summary>
public class FileSecretStore : ISecretStore
{
    private readonly string _directory;

    public FileSecretStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _directory = directory;
    }

    public virtual Task StoreAsync(string key, string secret, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_directory);
        var bytes = Encoding.UTF8.GetBytes(secret);
        return WriteAsync(key, Protect(bytes), cancellationToken);
    }

    public virtual async Task<string?> RetrieveAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);
        if (!File.Exists(path))
        {
            return null;
        }

        var stored = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(Unprotect(stored));
    }

    public Task DeleteAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = PathFor(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    /// <summary>Hook for subclasses to encrypt; base implementation stores bytes as-is.</summary>
    protected virtual byte[] Protect(byte[] plaintext) => plaintext;

    protected virtual byte[] Unprotect(byte[] stored) => stored;

    private async Task WriteAsync(string key, byte[] bytes, CancellationToken cancellationToken)
    {
        var path = PathFor(key);
        var temp = path + ".tmp";
        await File.WriteAllBytesAsync(temp, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(temp, path, overwrite: true);
    }

    private string PathFor(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var safe = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_directory, safe + ".secret");
    }
}
