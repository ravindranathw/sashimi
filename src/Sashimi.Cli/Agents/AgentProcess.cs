using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Sashimi.Cli.Agents;

/// <summary>A program to start plus the arguments that must precede ours (e.g. the script for node).</summary>
public sealed record Executable(string FileName, IReadOnlyList<string> PrefixArgs);

public sealed record ProcessResult(int ExitCode, string Output, string Error);

/// <summary>
/// Finds and runs the agent CLIs. npm installs them as <c>.cmd</c> shims; running those would hand user
/// text to cmd.exe, which re-interprets characters like <c>&amp;</c> and <c>%</c>. So the shim is read and
/// the real program behind it is started directly, with every argument passed as-is.
/// </summary>
public static partial class AgentProcess
{
    public static Executable? Find(string name)
    {
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        foreach (var directory in directories)
        {
            var candidate = Path.Combine(directory, name);
            if (!OperatingSystem.IsWindows())
            {
                if (File.Exists(candidate))
                {
                    return new Executable(candidate, []);
                }

                continue;
            }

            if (File.Exists(candidate + ".exe"))
            {
                return new Executable(candidate + ".exe", []);
            }

            if (File.Exists(candidate + ".cmd") && FromShim(candidate + ".cmd") is { } resolved)
            {
                return resolved;
            }
        }

        return null;
    }

    /// <summary>The program an npm <c>.cmd</c> shim launches, or null if the shim has an unknown shape.</summary>
    public static Executable? FromShim(string shimPath)
    {
        var directory = Path.GetDirectoryName(shimPath)!;
        var target = ShimTarget().Matches(File.ReadAllText(shimPath))
            .Select(m => m.Groups[1].Value)
            .LastOrDefault(t => !t.Equals("node.exe", StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            return null;
        }

        var path = Path.Combine(directory, target.Replace('\\', Path.DirectorySeparatorChar));
        if (!File.Exists(path))
        {
            return null;
        }

        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            return new Executable(path, []);
        }

        var bundledNode = Path.Combine(directory, "node.exe");
        return new Executable(File.Exists(bundledNode) ? bundledNode : "node", [path]);
    }

    /// <summary>Runs a program to completion, capturing its output. Kills it if cancelled.</summary>
    public static async Task<ProcessResult> CaptureAsync(
        Executable executable,
        IReadOnlyList<string> args,
        string workingDirectory,
        string? standardInput = null,
        IReadOnlyList<string>? removeEnvironment = null,
        CancellationToken cancellationToken = default)
    {
        var start = StartInfo(executable, args, workingDirectory, removeEnvironment);
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;

        using var process = Start(start);
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            if (standardInput is not null)
            {
                await process.StandardInput.WriteAsync(standardInput.AsMemory(), cancellationToken).ConfigureAwait(false);
            }

            process.StandardInput.Close();
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, await output.ConfigureAwait(false), await error.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    /// <summary>Hands the terminal over to a program until it exits.</summary>
    public static async Task<int> RunInteractiveAsync(
        Executable executable,
        IReadOnlyList<string> args,
        string workingDirectory,
        IReadOnlyList<string>? removeEnvironment = null)
    {
        using var process = Start(StartInfo(executable, args, workingDirectory, removeEnvironment));
        await process.WaitForExitAsync().ConfigureAwait(false);
        return process.ExitCode;
    }

    private static ProcessStartInfo StartInfo(
        Executable executable, IReadOnlyList<string> args, string workingDirectory, IReadOnlyList<string>? removeEnvironment)
    {
        var start = new ProcessStartInfo(executable.FileName)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
        };
        foreach (var arg in executable.PrefixArgs.Concat(args))
        {
            start.ArgumentList.Add(arg);
        }

        foreach (var variable in removeEnvironment ?? [])
        {
            start.Environment.Remove(variable);
        }

        return start;
    }

    private static Process Start(ProcessStartInfo start)
    {
        try
        {
            return Process.Start(start) ?? throw new IOException($"could not start '{start.FileName}'.");
        }
        catch (Win32Exception ex)
        {
            throw new IOException($"could not start '{start.FileName}': {ex.Message}", ex);
        }
    }

    [GeneratedRegex("\"%(?:dp0|~dp0)%?\\\\([^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex ShimTarget();
}
