using System.Text.Json;
using ModelContextProtocol;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Attachment;

internal static class ReplacementErrors
{
    public static McpException InvalidQuery(string message)
        => Create("invalid-query", message, "correct-attach-arguments");

    public static McpException NoAnchor()
        => Create(
            "replacement-no-anchor",
            "Replacement attach requires a prior successful direct attachment in this server session.",
            "list-apps-then-attach");

    private static McpException Create(string code, string message, string recommendedAction)
        => new(JsonSerializer.Serialize(
            new
            {
                code,
                message,
                details = new { recommendedAction },
            },
            InspectorJson.Options));
}
