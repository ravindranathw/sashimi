using NoEstimates.Core.Refinement;
using NoEstimates.Core.Tests.TestDoubles;

namespace NoEstimates.Core.Tests.Refinement;

public class FileSystemDraftKeyAllocatorTests : IDisposable
{
    private readonly string _root;
    private readonly MutableClock _clock = new(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public FileSystemDraftKeyAllocatorTests() =>
        _root = Path.Combine(Path.GetTempPath(), "noestimates-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Allocates_sequential_keys_with_the_default_prefix()
    {
        var allocator = new FileSystemDraftKeyAllocator(_root, "DRAFT", _clock);

        var a = await allocator.AllocateAsync();
        var b = await allocator.AllocateAsync();

        Assert.Equal("DRAFT-1", a.Value);
        Assert.Equal("DRAFT-2", b.Value);
    }

    [Fact]
    public async Task Respects_a_custom_prefix()
    {
        var allocator = new FileSystemDraftKeyAllocator(_root, "acme", _clock);

        var key = await allocator.AllocateAsync();

        Assert.Equal("ACME-1", key.Value);
    }

    [Fact]
    public async Task Does_not_collide_with_existing_draft_session_folders()
    {
        // A leftover session folder should push the counter past it even if the counter file is gone.
        Directory.CreateDirectory(Path.Combine(_root, "refine", "DRAFT-7"));
        var allocator = new FileSystemDraftKeyAllocator(_root, "DRAFT", _clock);

        var key = await allocator.AllocateAsync();

        Assert.Equal("DRAFT-8", key.Value);
    }
}
