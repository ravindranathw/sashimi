using System.Diagnostics;

namespace NoEstimates.Core.Experts;

/// <summary>
/// Live <see cref="IGitLogReader"/> that shells out to <c>git log</c>. Author name/email are emitted on
/// a record-separated header line, followed by the changed file paths. Any failure (git missing, not a
/// repository, no commits, shallow clone) surfaces as <see cref="GitUnavailableException"/> so callers
/// degrade gracefully.
/// </summary>
public sealed class GitCommandLogReader : IGitLogReader
{
    private const char RecordSep = '';
    private const char FieldSep = '';

    public async Task<IReadOnlyList<GitCommit>> ReadCommitsAsync(
        string repoPath,
        IReadOnlyList<string> pathHints,
        int maxCommits,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repoPath);

        var psi = new ProcessStartInfo("git")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = repoPath,
        };
        psi.ArgumentList.Add("-C");
        psi.ArgumentList.Add(repoPath);
        psi.ArgumentList.Add("log");
        psi.ArgumentList.Add($"-n{maxCommits}");
        psi.ArgumentList.Add($"--format={RecordSep}%an{FieldSep}%ae");
        psi.ArgumentList.Add("--name-only");
        if (pathHints.Count > 0)
        {
            psi.ArgumentList.Add("--");
            foreach (var hint in pathHints)
            {
                psi.ArgumentList.Add(hint);
            }
        }

        Process process;
        try
        {
            process = Process.Start(psi) ?? throw new GitUnavailableException("Could not start git.");
        }
        catch (Exception ex) when (ex is not GitUnavailableException)
        {
            throw new GitUnavailableException($"git is not available: {ex.Message}", ex);
        }

        var stdout = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            throw new GitUnavailableException($"git log failed in '{repoPath}' (exit {process.ExitCode}).");
        }

        return Parse(stdout);
    }

    private static List<GitCommit> Parse(string output)
    {
        var commits = new List<GitCommit>();
        string? author = null;
        string? email = null;
        var paths = new List<string>();

        void Flush()
        {
            if (author is not null)
            {
                commits.Add(new GitCommit(author, email, paths.ToList()));
            }
        }

        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length > 0 && line[0] == RecordSep)
            {
                Flush();
                paths = [];
                var header = line[1..].Split(FieldSep, 2);
                author = header[0];
                email = header.Length > 1 && header[1].Length > 0 ? header[1] : null;
            }
            else if (!string.IsNullOrWhiteSpace(line) && author is not null)
            {
                paths.Add(line.Trim());
            }
        }

        Flush();
        return commits;
    }
}
