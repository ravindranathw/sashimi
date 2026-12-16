using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sashimi.Core.Settings;

/// <summary>
/// Switches that belong to the person using sashimi, not to one epic. Read on every call, so a change takes
/// effect without restarting the MCP server.
/// </summary>
public interface ISashimiSettings
{
    /// <summary>Whether sashimi may produce forecasts. Off until the user turns it on.</summary>
    bool ForecastingEnabled { get; }

    Task SetForecastingAsync(bool enabled, CancellationToken cancellationToken = default);
}

/// <summary>Thrown when a forecast is requested while forecasting is switched off.</summary>
public sealed class ForecastingDisabledException : InvalidOperationException
{
    public ForecastingDisabledException()
        : base("Forecasting is switched off. Slicing is unaffected. Ask the user: \"Do you want me to " +
               "forecast this too?\" Only if they say yes, call sashimi_set_forecasting(enabled:true) and " +
               "then retry. If they say no, skip the forecast and go on to the export.")
    {
    }
}

/// <summary>Settings kept in <c>settings.json</c> under the state root. Forecasting defaults to off.</summary>
public sealed class FileSashimiSettings : ISashimiSettings
{
    public const string FileName = "settings.json";
    private const string ForecastingKey = "forecasting";

    private readonly string _path;

    public FileSashimiSettings(string stateRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stateRoot);
        _path = Path.Combine(stateRoot, FileName);
    }

    public bool ForecastingEnabled
    {
        get
        {
            try
            {
                return File.Exists(_path)
                    && JsonNode.Parse(File.ReadAllText(_path)) is JsonObject json
                    && json[ForecastingKey] is JsonValue value
                    && value.TryGetValue<bool>(out var on)
                    && on;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                // An unreadable settings file must never turn forecasting on by accident.
                return false;
            }
        }
    }

    public async Task SetForecastingAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        JsonObject json;
        try
        {
            json = File.Exists(_path) && JsonNode.Parse(await File.ReadAllTextAsync(_path, cancellationToken).ConfigureAwait(false)) is JsonObject existing
                ? existing
                : new JsonObject();
        }
        catch (JsonException)
        {
            json = new JsonObject();
        }

        json[ForecastingKey] = enabled;
        await File.WriteAllTextAsync(
            _path, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Parses on/off/true/false/yes/no/1/0 as typed by a person.</summary>
    public static bool TryParseSwitch(string text, out bool value)
    {
        switch (text.Trim().ToLowerInvariant())
        {
            case "on" or "true" or "yes" or "1":
                value = true;
                return true;
            case "off" or "false" or "no" or "0":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }
}
