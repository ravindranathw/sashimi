using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Sashimi.Mcp;

/// <summary>
/// Asks the person at the client, not the model, to confirm an override. An agent steered by text inside a
/// ticket can set force=true, but it cannot answer this.
/// </summary>
public static class HumanConfirmation
{
    public static async Task RequireAsync(McpServer? server, string action, CancellationToken cancellationToken)
    {
        if (server?.ClientCapabilities?.Elicitation is null)
        {
            throw new McpException(
                $"force=true ({action}) needs a person to confirm it, and this client cannot ask. " +
                "Resolve the open items instead.");
        }

        var reply = await server.ElicitAsync(
            new ElicitRequestParams
            {
                Message = $"Override the readiness gate and {action}?",
                RequestedSchema = new ElicitRequestParams.RequestSchema
                {
                    Properties = new Dictionary<string, ElicitRequestParams.PrimitiveSchemaDefinition>
                    {
                        ["confirm"] = new ElicitRequestParams.BooleanSchema { Title = "Yes, override" },
                    },
                },
            },
            cancellationToken).ConfigureAwait(false);

        if (!reply.IsAccepted
            || reply.Content is null
            || !reply.Content.TryGetValue("confirm", out var value)
            || value.ValueKind != JsonValueKind.True)
        {
            throw new McpException("The override was not confirmed; nothing was changed.");
        }
    }

    /// <summary>
    /// Asks the person to switch something on. Returns true only when they said yes. A client that cannot ask
    /// returns <paramref name="modelAskedUser"/>, which is the model's own statement that it asked in chat.
    /// </summary>
    public static async Task<bool> AskYesNoAsync(
        McpServer? server, string question, bool modelAskedUser, CancellationToken cancellationToken)
    {
        if (server?.ClientCapabilities?.Elicitation is null)
        {
            return modelAskedUser;
        }

        var reply = await server.ElicitAsync(
            new ElicitRequestParams
            {
                Message = question,
                RequestedSchema = new ElicitRequestParams.RequestSchema
                {
                    Properties = new Dictionary<string, ElicitRequestParams.PrimitiveSchemaDefinition>
                    {
                        ["confirm"] = new ElicitRequestParams.BooleanSchema { Title = "Yes" },
                    },
                },
            },
            cancellationToken).ConfigureAwait(false);

        return reply.IsAccepted
            && reply.Content is not null
            && reply.Content.TryGetValue("confirm", out var value)
            && value.ValueKind == JsonValueKind.True;
    }
}
