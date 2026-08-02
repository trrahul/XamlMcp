using System.Reflection;
using ModelContextProtocol.Server;
using XamlMcp.Server.Tools;

namespace XamlMcp.Tests.Shared;

/// <summary>Server declarations that live MCP discovery must expose.</summary>
internal static class McpToolSurface
{
    public static IReadOnlyList<string> Names { get; } =
        new[] { typeof(AppTools), typeof(InspectionTools), typeof(InteractionTools) }
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
            .Where(attribute => attribute is not null)
            .Select(attribute => attribute!.Name!)
            .ToArray();
}
