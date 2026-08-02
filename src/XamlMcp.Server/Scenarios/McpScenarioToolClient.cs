using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Scenarios;

internal sealed class McpScenarioToolClient(McpClient client) : IScenarioToolClient
{
    public async Task<ScenarioToolResult> CallAsync(
        string tool,
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        var values = arguments.ValueKind == JsonValueKind.Object
            ? arguments.Deserialize<Dictionary<string, object?>>(InspectorJson.Options)
                ?? new Dictionary<string, object?>()
            : throw new ArgumentException($"Scenario arguments for '{tool}' must be an object.");
        var result = await client.CallToolAsync(tool, values, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var text = string.Join(
            Environment.NewLine,
            result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        var images = result.Content.OfType<ImageContentBlock>()
            .Select(block => new ScenarioImage(block.MimeType, block.DecodedData.ToArray()))
            .ToArray();
        return new ScenarioToolResult(result.IsError == true, text, images);
    }
}
