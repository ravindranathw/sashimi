using System.Text.Json;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Refinement;

namespace NoEstimates.Core.Tests.Refinement;

public class FileSystemStoryStoreTests : IDisposable
{
    private readonly string _root;

    public FileSystemStoryStoreTests() =>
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
    public async Task Save_writes_story_json_story_md_and_phase_json_under_a_stories_folder()
    {
        var store = new FileSystemStoryStore(_root);
        var story = new Story
        {
            Id = "XD-500",
            Title = "export the monthly report",
            AcceptanceCriteria = [new AcceptanceCriterion { Id = "XD-500-AC1", Text = "A CSV download is offered" }],
        };
        var updatedAt = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);

        await store.SaveAsync(story, "# export the monthly report", updatedAt);

        var dir = Path.Combine(_root, "stories", "XD-500");
        Assert.True(File.Exists(Path.Combine(dir, "story.json")));
        Assert.True(File.Exists(Path.Combine(dir, "story.md")));
        Assert.True(File.Exists(Path.Combine(dir, "phase.json")));

        var md = await File.ReadAllTextAsync(Path.Combine(dir, "story.md"));
        Assert.Contains("export the monthly report", md);

        var storyJson = await File.ReadAllTextAsync(Path.Combine(dir, "story.json"));
        using var doc = JsonDocument.Parse(storyJson);
        Assert.Equal("XD-500", doc.RootElement.GetProperty("id").GetString());

        var phaseJson = await File.ReadAllTextAsync(Path.Combine(dir, "phase.json"));
        Assert.Contains("Ready", phaseJson);
    }

    [Fact]
    public async Task Save_does_not_write_anything_under_epics()
    {
        var store = new FileSystemStoryStore(_root);
        var story = new Story { Id = "XD-501", Title = "a story" };

        await store.SaveAsync(story, "# a story", DateTimeOffset.UtcNow);

        Assert.False(Directory.Exists(Path.Combine(_root, "epics")));
    }
}
