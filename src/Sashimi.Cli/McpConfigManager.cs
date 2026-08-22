using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sashimi.Cli;

/// <summary>
/// Edits the `sashimi` server entry in the VS Code USER mcp.json (the file install.ps1 writes) and
/// can bounce its process. This is deliberately outside Sashimi.Core: it isn't slicing-and-forecasting domain
/// logic, it's plumbing specific to the VS Code MCP host. The mcp.json path is injectable so tests don't
/// touch the real user profile.
/// </summary>
public sealed class McpConfigManager
{
    private readonly string _mcpConfigPath;

    public McpConfigManager(string? mcpConfigPath = null)
    {
        _mcpConfigPath = mcpConfigPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Code", "User", "mcp.json");
    }

    public async Task<int> SwitchBacklogAsync(string backlogFile, TextWriter output, TextWriter error)
    {
        if (!File.Exists(backlogFile))
        {
            error.WriteLine($"error: backlog file not found: '{backlogFile}'.");
            return 1;
        }

        if (!TryLoadServer(error, out var json, out var server))
        {
            return 1;
        }

        var env = server["env"]?.AsObject();
        if (env is null)
        {
            env = new JsonObject();
            server["env"] = env;
        }

        var stateRoot = env["SASHIMI_STATE_ROOT"]?.GetValue<string>();
        var dataDir = stateRoot is { Length: > 0 }
            ? Path.GetDirectoryName(stateRoot.TrimEnd('\\', '/')) ?? Path.GetDirectoryName(Path.GetFullPath(backlogFile))!
            : Path.GetDirectoryName(Path.GetFullPath(backlogFile))!;
        Directory.CreateDirectory(dataDir);

        var dest = Path.Combine(dataDir, Path.GetFileName(backlogFile));

        // Stop the running server BEFORE copying: it may still hold the old backlog file open (it was
        // loaded into this same dest path), and overwriting a file a live process has open fails with a
        // sharing-violation IOException. Stopping first and waiting for exit releases that handle.
        RestartServerProcess(server["command"]?.GetValue<string>(), output);

        try
        {
            File.Copy(backlogFile, dest, overwrite: true);
        }
        catch (IOException ex)
        {
            error.WriteLine($"error: could not copy backlog to '{dest}': {ex.Message}");
            error.WriteLine("Close the file if it's open in Excel or another program, then try again.");
            return 1;
        }

        output.WriteLine($"Copied backlog to {dest}");

        env["SASHIMI_BACKLOG_FILE"] = dest;
        env["SASHIMI_TICKET_SOURCE"] = "excel";

        await SaveAsync(json);
        output.WriteLine($"Updated SASHIMI_BACKLOG_FILE in {_mcpConfigPath}");
        return 0;
    }

    /// <summary>
    /// Reads the env block of the registered 'sashimi' server, if one exists — used by Program.cs to
    /// default a standalone CLI invocation (run outside VS Code, so it has no SASHIMI_STATE_ROOT of its
    /// own) to whatever install.ps1/install-lite.ps1 last registered, so 'sashimi list'/'status'/etc. see
    /// the same data the host agent does. Returns null rather than throwing when there's no config yet
    /// (e.g. a fresh checkout being run via 'dotnet run', which should keep its own ./.sashimi default).
    /// </summary>
    public IReadOnlyDictionary<string, string>? TryReadRegisteredEnv()
    {
        if (!File.Exists(_mcpConfigPath))
        {
            return null;
        }

        try
        {
            var json = JsonNode.Parse(File.ReadAllText(_mcpConfigPath))?.AsObject();
            var env = json?["servers"]?["sashimi"]?["env"]?.AsObject();
            if (env is null)
            {
                return null;
            }

            return env
                .Where(kv => kv.Value is not null)
                .ToDictionary(kv => kv.Key, kv => kv.Value!.GetValue<string>(), StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public int Restart(TextWriter output, TextWriter error)
    {
        if (!TryLoadServer(error, out _, out var server))
        {
            return 1;
        }

        RestartServerProcess(server["command"]?.GetValue<string>(), output);
        return 0;
    }

    private bool TryLoadServer(
        TextWriter error,
        [NotNullWhen(true)] out JsonObject? json,
        [NotNullWhen(true)] out JsonObject? server)
    {
        json = null;
        server = null;

        if (!File.Exists(_mcpConfigPath))
        {
            error.WriteLine($"error: no mcp.json found at '{_mcpConfigPath}'. Run install.ps1 first.");
            return false;
        }

        json = JsonNode.Parse(File.ReadAllText(_mcpConfigPath))!.AsObject();
        server = json["servers"]?["sashimi"]?.AsObject();
        if (server is null)
        {
            error.WriteLine($"error: no 'sashimi' server entry in '{_mcpConfigPath}'. Run install.ps1 first.");
            return false;
        }

        return true;
    }

    private async Task SaveAsync(JsonObject json)
    {
        var text = json.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_mcpConfigPath, text);
    }

    private static void RestartServerProcess(string? toolExe, TextWriter output)
    {
        var stopped = false;
        if (!string.IsNullOrEmpty(toolExe))
        {
            var procName = Path.GetFileNameWithoutExtension(toolExe);
            foreach (var proc in Process.GetProcessesByName(procName))
            {
                try
                {
                    if (string.Equals(proc.MainModule?.FileName, toolExe, StringComparison.OrdinalIgnoreCase))
                    {
                        proc.Kill();
                        // Wait for the OS to actually release its handles (e.g. an open backlog file)
                        // before the caller proceeds to touch the same files.
                        proc.WaitForExit(5000);
                        stopped = true;
                    }
                }
                catch
                {
                    // Best effort: a process we can't inspect/kill (different user, protected, already
                    // exiting) just gets left alone rather than failing the whole command.
                }
            }
        }

        output.WriteLine(stopped
            ? "Stopped the running server process; your MCP client should relaunch it automatically on the next tool call."
            : "No running server process found. If tools still show stale data, use your client's 'Restart Server' action or reload the window.");
    }
}
