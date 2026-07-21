using System.Text.Json;
using NoEstimates.Core.Domain;
using NoEstimates.Core.Persistence;

namespace NoEstimates.Core.Refinement;

/// <summary>
/// Filesystem-backed <see cref="IStoryStore"/>. Layout under the state root, parallel to
/// <c>FileSystemWorkStateStore</c>'s <c>epics/</c> layout:
/// <code>
/// &lt;root&gt;/stories/PROJ-123/story.json   canonical state (source of truth)
///                            story.md     regenerated human mirror (same content as refine's story.md)
///                            phase.json   {status, updatedAt} for fast resume/list
/// </code>
/// Writes go through a temp file + atomic move, mirroring <see cref="FileSystemWorkStateStore"/>.
/// </summary>
public sealed class FileSystemStoryStore : IStoryStore
{
    private const string StoryFile = "story.json";
    private const string MarkdownFile = "story.md";
    private const string PhaseFile = "phase.json";

    private readonly string _root;

    public FileSystemStoryStore(string stateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _root = stateRoot;
    }

    private string StoriesRoot => Path.Combine(_root, "stories");

    private string StoryDir(IssueKey key) => Path.Combine(StoriesRoot, key.Value);

    public async Task SaveAsync(
        Story story, string markdown, DateTimeOffset updatedAt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(story);

        var dir = StoryDir(IssueKey.Parse(story.Id));
        Directory.CreateDirectory(dir);

        var storyJson = JsonSerializer.Serialize(story, StateSerialization.Options);
        await WriteAtomicAsync(Path.Combine(dir, StoryFile), storyJson, cancellationToken).ConfigureAwait(false);

        var phase = new PhaseRecord("Ready", updatedAt);
        var phaseJson = JsonSerializer.Serialize(phase, StateSerialization.Options);
        await WriteAtomicAsync(Path.Combine(dir, PhaseFile), phaseJson, cancellationToken).ConfigureAwait(false);

        await WriteAtomicAsync(Path.Combine(dir, MarkdownFile), markdown ?? "", cancellationToken).ConfigureAwait(false);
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

    private sealed record PhaseRecord(string Status, DateTimeOffset UpdatedAt);
}
