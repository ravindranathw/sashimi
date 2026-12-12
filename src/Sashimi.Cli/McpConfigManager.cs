using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sashimi.Core.Auth;

namespace Sashimi.Cli;

/// <summary>
/// Edits the `sashimi` server entry in the VS Code USER mcp.json (the file install.ps1 writes) and
/// can bounce its process. This is deliberately outside Sashimi.Core: it isn't slicing-and-forecasting domain
/// logic, it's plumbing specific to the VS Code MCP host. The mcp.json path is injectable so tests don't
/// touch the real user profile.
/// </summary>
public sealed class McpConfigManager
{
    /// <summary>Every environment variable <see cref="Composition.ServerOptions.FromEnvironment"/> reads —
    /// the only keys 'sashimi config' will touch, so a typo'd key can't sit silently unused in the env block.</summary>
    public static readonly IReadOnlyList<string> KnownConfigKeys =
    [
        "SASHIMI_STATE_ROOT",
        "SASHIMI_TICKET_SOURCE",
        "SASHIMI_BACKLOG_FILE",
        "SASHIMI_DRAFT_PREFIX",
        "SASHIMI_AUTHORED_BACKLOG",
        "ROVO_AUTH_MODE",
        "ROVO_TRANSPORT",
        "ROVO_ENDPOINT",
        "ROVO_CLOUD_ID",
        "ATLASSIAN_API_TOKEN",
        "ATLASSIAN_USER_EMAIL",
    ];

    /// <summary>Keys whose value is a credential. Never stored in mcp.json and never echoed back in
    /// 'list'/'get' output — 'config set' routes these into <see cref="SecretStoreFactory"/> instead
    /// (Windows DPAPI, current-user scope), so the plaintext never sits in the MCP host's config file.</summary>
    private static readonly HashSet<string> SecretConfigKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "ATLASSIAN_API_TOKEN",
    };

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
            // A file already in the data folder (e.g. one 'pull' wrote) cannot be copied onto itself.
            if (!string.Equals(Path.GetFullPath(backlogFile), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(backlogFile, dest, overwrite: true);
            }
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
        // Keep this process in step, so later questions in the same prompt use the new backlog.
        Environment.SetEnvironmentVariable("SASHIMI_BACKLOG_FILE", Path.GetFullPath(dest));
        Environment.SetEnvironmentVariable("SASHIMI_TICKET_SOURCE", "excel");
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

    /// <summary>The registered server executable, or null when nothing is registered.</summary>
    public string? TryReadRegisteredCommand()
    {
        if (!File.Exists(_mcpConfigPath))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(_mcpConfigPath))?["servers"]?["sashimi"]?["command"]?.GetValue<string>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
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

    /// <summary>Prints every known config key and its current value ('(not set)'/'(set)' for secrets —
    /// the secret's plaintext is never read back, only whether one is stored).</summary>
    public int ConfigList(TextWriter output, TextWriter error)
    {
        if (!TryLoadServer(error, out _, out var server))
        {
            return 1;
        }

        var env = server["env"]?.AsObject();
        foreach (var key in KnownConfigKeys)
        {
            output.WriteLine($"{key,-24} {DisplayValue(key, env)}");
        }

        return 0;
    }

    public int ConfigGet(string key, TextWriter output, TextWriter error)
    {
        if (!ValidateKnownKey(key, error) || !TryLoadServer(error, out _, out var server))
        {
            return 1;
        }

        output.WriteLine(DisplayValue(key, server["env"]?.AsObject()));
        return 0;
    }

    /// <summary>Sets one config key. A secret key (<see cref="SecretConfigKeys"/>) is written to the
    /// at-rest secret store instead of mcp.json's plaintext env block, and any legacy plaintext value
    /// already sitting there is scrubbed. Either way the running process is bounced afterward — a stdio
    /// MCP server only reads its environment once, at launch.</summary>
    public async Task<int> ConfigSetAsync(string key, string value, TextWriter output, TextWriter error)
    {
        if (!ValidateKnownKey(key, error) || !TryLoadServer(error, out var json, out var server))
        {
            return 1;
        }

        var env = server["env"]?.AsObject();

        if (SecretConfigKeys.Contains(key))
        {
            var stateRoot = TryGetStateRoot(env);
            if (stateRoot is null)
            {
                error.WriteLine(
                    $"error: SASHIMI_STATE_ROOT is not registered in {_mcpConfigPath} yet — run install.ps1 " +
                    "first, or 'sashimi config set SASHIMI_STATE_ROOT <path>', before storing a secret " +
                    "(it needs somewhere to encrypt the value at rest).");
                return 1;
            }

            await SecretStoreFactory.Create(stateRoot).StoreAsync(key, value);

            // Defense in depth: scrub a legacy plaintext value (e.g. hand-edited per the older README
            // instructions) now that the real value lives in the secret store instead.
            if (env is not null && env.Remove(key))
            {
                await SaveAsync(json);
            }

            output.WriteLine(
                $"Stored {key} securely under {SecretStoreFactory.SecretsDirectory(stateRoot)} " +
                "(DPAPI-encrypted, current-user scope) — it is never written to mcp.json.");
            RestartServerProcess(server["command"]?.GetValue<string>(), output);
            return 0;
        }

        if (env is null)
        {
            env = new JsonObject();
            server["env"] = env;
        }

        env[key] = value;
        await SaveAsync(json);

        output.WriteLine($"Set {key} in {_mcpConfigPath}.");
        RestartServerProcess(server["command"]?.GetValue<string>(), output);
        return 0;
    }

    public async Task<int> ConfigUnsetAsync(string key, TextWriter output, TextWriter error)
    {
        if (!ValidateKnownKey(key, error) || !TryLoadServer(error, out var json, out var server))
        {
            return 1;
        }

        var env = server["env"]?.AsObject();
        var removedFromEnv = env is not null && env.Remove(key);

        var removedFromSecretStore = false;
        if (SecretConfigKeys.Contains(key) && TryGetStateRoot(env) is { } stateRoot)
        {
            var store = SecretStoreFactory.Create(stateRoot);
            if (await store.RetrieveAsync(key) is not null)
            {
                await store.DeleteAsync(key);
                removedFromSecretStore = true;
            }
        }

        if (!removedFromEnv && !removedFromSecretStore)
        {
            output.WriteLine($"{key} was not set.");
            return 0;
        }

        if (removedFromEnv)
        {
            await SaveAsync(json);
        }

        output.WriteLine($"Removed {key} from {_mcpConfigPath}.");
        RestartServerProcess(server["command"]?.GetValue<string>(), output);
        return 0;
    }

    private static bool ValidateKnownKey(string key, TextWriter error)
    {
        if (KnownConfigKeys.Contains(key, StringComparer.Ordinal))
        {
            return true;
        }

        error.WriteLine($"error: unknown config key '{key}'. Known keys: {string.Join(", ", KnownConfigKeys)}");
        return false;
    }

    private static string? TryGetStateRoot(JsonObject? env) =>
        env?["SASHIMI_STATE_ROOT"]?.GetValue<string>() is { Length: > 0 } s ? s : null;

    /// <summary>Never returns a secret's plaintext — only whether one is present, checking both the
    /// secure store and (for backward compatibility with hand-edited configs) a legacy plaintext entry.</summary>
    private static string DisplayValue(string key, JsonObject? env)
    {
        var raw = env?[key]?.GetValue<string>();
        if (!SecretConfigKeys.Contains(key))
        {
            return raw ?? "(not set)";
        }

        var storedSecurely = TryGetStateRoot(env) is { } stateRoot
            && SecretStoreFactory.Create(stateRoot).RetrieveAsync(key).GetAwaiter().GetResult() is not null;

        return storedSecurely || raw is not null ? "(set)" : "(not set)";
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
