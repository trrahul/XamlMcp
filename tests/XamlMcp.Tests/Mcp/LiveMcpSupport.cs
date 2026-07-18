using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Xunit;

namespace XamlMcp.Tests.Mcp;

/// <summary>Shared helpers for the live MCP end-to-end suites (real server + real host process).</summary>
internal static class LiveMcpSupport
{
    /// <summary>Calls a tool, asserts success, and returns the first text block's content.</summary>
    public static async Task<string> CallText(
        McpClient client, string tool, Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(tool, arguments);
        var text = result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text ?? "";
        Assert.False(result.IsError == true, $"{tool} failed: {text}");
        return text;
    }

    public static int RequireNodeId(JsonElement tree, string name)
        => FindNodeIdByName(tree, name)
           ?? throw new InvalidOperationException($"'{name}' not found in the tree response.");

    public static int? FindNodeIdByName(JsonElement node, string name)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            if (node.TryGetProperty("name", out var nameProp) &&
                nameProp.ValueKind == JsonValueKind.String &&
                nameProp.GetString() == name &&
                node.TryGetProperty("nodeId", out var idProp))
            {
                return idProp.GetInt32();
            }

            foreach (var property in node.EnumerateObject())
            {
                if (FindNodeIdByName(property.Value, name) is { } found)
                {
                    return found;
                }
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in node.EnumerateArray())
            {
                if (FindNodeIdByName(item, name) is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }

    public static async Task PollForFileAsync(string path, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(path))
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"'{path}' did not appear within {timeout}.");
    }

    public static string LocateRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "XamlMcp.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException(
                "Could not locate the repo root (XamlMcp.slnx) above " + AppContext.BaseDirectory);
    }

    public static string BuildOutputPath(string repoRoot, string area, string project, string dll)
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.Combine(repoRoot, area, project, "bin", configuration, "net10.0", dll);
    }
}
