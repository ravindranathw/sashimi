using NoEstimates.Core.Auth;

namespace NoEstimates.Core.Tests.Auth;

public class SecretStoreTests
{
    public static IEnumerable<object[]> Stores()
    {
        yield return [new InMemorySecretStore()];
        yield return [new FileSecretStore(NewTempDir())];
        if (OperatingSystem.IsWindows())
        {
            yield return [new DpapiSecretStore(NewTempDir())];
        }
    }

    private static string NewTempDir() =>
        Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task Stores_and_retrieves_a_secret(ISecretStore store)
    {
        await store.StoreAsync("rovo-token", "super-secret-value");

        Assert.Equal("super-secret-value", await store.RetrieveAsync("rovo-token"));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task Retrieve_missing_returns_null(ISecretStore store)
    {
        Assert.Null(await store.RetrieveAsync("does-not-exist"));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task Delete_removes_the_secret(ISecretStore store)
    {
        await store.StoreAsync("k", "v");
        await store.DeleteAsync("k");

        Assert.Null(await store.RetrieveAsync("k"));
    }

    [Theory]
    [MemberData(nameof(Stores))]
    public async Task Store_overwrites_existing(ISecretStore store)
    {
        await store.StoreAsync("k", "first");
        await store.StoreAsync("k", "second");

        Assert.Equal("second", await store.RetrieveAsync("k"));
    }

    [Fact]
    public async Task FileSecretStore_does_not_persist_plaintext_token_verbatim_on_windows()
    {
        // On Windows the file store protects via DPAPI, so the raw secret must not appear on disk.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var dir = NewTempDir();
        var store = new DpapiSecretStore(dir);
        await store.StoreAsync("k", "PLAINTEXT-SECRET");

        var onDisk = string.Join("\n", Directory.EnumerateFiles(dir).Select(File.ReadAllText));
        Assert.DoesNotContain("PLAINTEXT-SECRET", onDisk, StringComparison.Ordinal);
    }
}
