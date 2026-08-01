using System.ComponentModel;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Tools;

/// <summary>Read-only inspection surface: thin passthroughs onto the agent's RPCs, using snapshotId/nodeId.</summary>
[McpServerToolType]
public sealed class InspectionTools
{
    private readonly AgentSession _session;

    /// <summary>Binds the tool to the given session.</summary>
    public InspectionTools(AgentSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>Walks the visual or logical tree, minting a new snapshot.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="TreeResult"/>.</returns>
    /// <exception cref="McpException">No app attached, bad snapshotId/nodeId pair, or a rejected request.</exception>
    [McpServerTool(Name = "tree")]
    [Description(
        "Walks the visual or logical tree from the given root (every app root if none), " +
        "minting a new snapshot. Exact refs remain usable across the current and previous three " +
        "snapshots while their node remains live - re-query on stale-snapshot/stale-node.")]
    public Task<string> Tree(
        [Description("Root target: exact {snapshotId,nodeId} or locator; omit to walk every app root.")] TargetDto? target = null,
        [Description("\"visual\" or \"logical\".")] string scope = "visual",
        [Description("Levels below each root to include; defaults to and cannot exceed 24.")] int? depth = TreeRequest.MaximumDepth,
        [Description("Cap on emitted nodes across the whole walk.")] int maxNodes = 500,
        CancellationToken cancellationToken = default)
    {
        var request = new TreeRequest
        {
            Scope = scope,
            Target = target is null ? null : ToolCall.ValidateTarget(target),
            Depth = depth,
            MaxNodes = maxNodes,
        };
        return ToolCall.CallAsync(_session, ProtocolMethods.GetTree, request, cancellationToken);
    }

    /// <summary>Searches the current tree by type/name/class/text, minting a new snapshot.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="SearchResult"/>.</returns>
    /// <exception cref="McpException">No app is attached, or the agent rejected the request.</exception>
    [McpServerTool(Name = "search")]
    [Description(
        "Searches the tree by type/name/style class/pseudo-class/text, minting a new snapshot. " +
        "Give at least one criterion; criteria AND-combine. Exact refs remain usable across the " +
        "current and previous three snapshots while their node remains live.")]
    public Task<string> Search(
        [Description("Automation id to match exactly.")] string? automationId = null,
        [Description("Type name to match per typeMatch; case-insensitive either way.")] string? type = null,
        [Description("\"exact\" or \"substring\" (default) matching for type.")] string typeMatch = "substring",
        [Description("Name to match exactly (ordinal) against the node's Name.")] string? name = null,
        [Description("A non-pseudo Classes entry (one not starting with ':'), matched exactly (ordinal).")] string? styleClass = null,
        [Description("A pseudo-class Classes entry; a leading ':' is added if missing.")] string? pseudoClass = null,
        [Description("Case-insensitive substring match against the node's extracted text.")] string? text = null,
        [Description("Cap on returned matches (the page); does not limit the total match count.")] int maxResults = 50,
        [Description("Number of matches to skip before the returned page.")] int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var request = new SearchRequest
        {
            AutomationId = automationId,
            Type = type,
            TypeMatch = typeMatch,
            Name = name,
            StyleClass = styleClass,
            PseudoClass = pseudoClass,
            Text = text,
            MaxResults = maxResults,
            Offset = offset,
        };
        return ToolCall.CallAsync(_session, ProtocolMethods.Search, request, cancellationToken);
    }

    /// <summary>Returns the visual-parent chain of one node, nearest ancestor first.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="AncestorsResult"/>.</returns>
    /// <exception cref="McpException">No app is attached, or the ref is stale.</exception>
    [McpServerTool(Name = "ancestors")]
    [Description(
        "Returns a node's visual-parent chain, nearest ancestor first, up to the top-level " +
        "root. Re-query tree/search on stale-snapshot/stale-node.")]
    public Task<string> Ancestors(
        [Description("Exact node reference or locator.")] TargetDto target,
        CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, ProtocolMethods.GetAncestors, new TargetRequest { Target = ToolCall.ValidateTarget(target) }, cancellationToken);

    /// <summary>Enumerates a node's properties, automation patterns, and command slots.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="PropsResult"/>.</returns>
    /// <exception cref="McpException">No app is attached, or the ref is stale.</exception>
    [McpServerTool(Name = "props")]
    [Description(
        "Enumerates a node's properties (owner type, name, value, priority, read-only) plus its " +
        "automation patterns and command slots - call before action to see what a node supports. " +
        "Re-query tree/search on stale-snapshot/stale-node.")]
    public Task<string> Props(
        [Description("Exact node reference or locator.")] TargetDto target,
        [Description("Case-insensitive substring match against each property's name; omit for every property.")] string? filter = null,
        CancellationToken cancellationToken = default)
    {
        var request = new PropsRequest { Target = ToolCall.ValidateTarget(target), Filter = filter };
        return ToolCall.CallAsync(_session, ProtocolMethods.GetProps, request, cancellationToken);
    }

    /// <summary>Returns the resolved style frames applied to a node.</summary>
    /// <returns><c>InspectorJson</c>-serialized styles result.</returns>
    /// <exception cref="McpException">No app attached, stale ref, or styles unavailable for this app.</exception>
    [McpServerTool(Name = "styles")]
    [Description(
        "Returns the resolved style frames applied to a node. Capability-gated - check the " +
        "styles flag from attach. Re-query tree/search on stale-snapshot/stale-node.")]
    public Task<string> Styles(
        [Description("Exact node reference or locator.")] TargetDto target,
        CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, ProtocolMethods.GetStyles, new TargetRequest { Target = ToolCall.ValidateTarget(target) }, cancellationToken);

    /// <summary>Explains the bindings, data context, and templates active on one node.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="BindingsResult"/>.</returns>
    /// <exception cref="McpException">No app attached, stale ref, or binding diagnostics unavailable for this app.</exception>
    [McpServerTool(Name = "bindings")]
    [Description(
        "Explains every inspectable binding on a node, including its source, path, current value, " +
        "status, errors, data-context origin, templated parent, and template slots. Capability-gated; " +
        "unsupported fields are returned as explicit gaps.")]
    public Task<string> Bindings(
        [Description("Exact node reference or locator.")] TargetDto target,
        CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, ProtocolMethods.GetBindings, new TargetRequest { Target = ToolCall.ValidateTarget(target) }, cancellationToken);

    /// <summary>Enumerates resources visible to a node (or the whole app if no node is given).</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="ResourcesResult"/>.</returns>
    /// <exception cref="McpException">No app attached, mismatched snapshotId/nodeId, or a stale ref.</exception>
    [McpServerTool(Name = "resources")]
    [Description(
        "Enumerates resources visible to a node (nearest framework resource scopes, then " +
        "application resources), or application resources only if no node is given.")]
    public Task<string> Resources(
        [Description("Exact node reference or locator; omit for application resources only.")] TargetDto? target = null,
        [Description("Cap on emitted resource rows.")] int maxResources = 500,
        CancellationToken cancellationToken = default)
    {
        var request = new ResourcesRequest
        {
            Target = target is null ? null : ToolCall.ValidateTarget(target),
            MaxResources = maxResources,
        };
        return ToolCall.CallAsync(_session, ProtocolMethods.GetResources, request, cancellationToken);
    }

    /// <summary>Lists the opaque asset identifiers discoverable through the attached agent.</summary>
    /// <returns><c>InspectorJson</c>-serialized assets result.</returns>
    /// <exception cref="McpException">No app is attached.</exception>
    [McpServerTool(Name = "assets")]
    [Description("Lists opaque asset identifiers issued by the attached agent; pass one unchanged to open-asset.")]
    public Task<string> Assets(CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, ProtocolMethods.GetAssets, null, cancellationToken);

    /// <summary>Renders a node (or the first app root) to PNG.</summary>
    /// <returns>An image content block (PNG) plus a text block with format, pixel size, and scaling.</returns>
    /// <exception cref="McpException">No app attached, bad ref pair, oversized render, or malformed result.</exception>
    [McpServerTool(Name = "screenshot")]
    [Description(
        "Renders a node to PNG, or the first app root if no node is given. The render is " +
        "local-origin (a snapshot of the visual, not a screen crop) through a software path: " +
        "GPU/native-interop content is not captured, and popups/overlays are separate roots - " +
        "capture them by ref. Set background on a transparent capture (text renders poorly " +
        "without one).")]
    public async Task<IEnumerable<ContentBlock>> Screenshot(
        [Description("Exact node reference or locator; omit to capture the first app root.")] TargetDto? target = null,
        [Description("Background fill as framework color text (e.g. \"#FFFF0000\"); omit for a transparent background.")] string? background = null,
        [Description("Cap on the encoded PNG byte length; exceeding it reports too-large instead of an oversized response.")] int maxBytes = 2 * 1024 * 1024,
        CancellationToken cancellationToken = default)
    {
        var request = new ScreenshotRequest
        {
            Target = target is null ? null : ToolCall.ValidateTarget(target),
            Background = background,
            MaxBytes = maxBytes,
        };
        var element = await ToolCall.CallElementAsync(_session, ProtocolMethods.Screenshot, request, cancellationToken)
            .ConfigureAwait(false);
        var result = ToolCall.DeserializeResult<ScreenshotResult>(
            element, nameof(ScreenshotResult), static r => r.Data is not null);

        return new ContentBlock[]
        {
            ImageContentBlock.FromBytes(result.Data, "image/png"),
            new TextContentBlock
            {
                Text = JsonSerializer.Serialize(
                    new { result.Format, result.PixelWidth, result.PixelHeight, result.Scaling },
                    InspectorJson.Options),
            },
        };
    }

    /// <summary>Reads one asset by the opaque identifier returned from assets.</summary>
    /// <returns>Image, text, or base64 block by content type, with uri/contentType/length metadata.</returns>
    /// <exception cref="McpException">No app attached, unresolved URI, oversized asset, or bad result.</exception>
    [McpServerTool(Name = "open-asset")]
    [Description(
        "Reads one asset by its opaque identifier from assets. Returns an image block for " +
        "image/*, decoded UTF-8 text for text/JSON/XML types (including XAML), and base64 text " +
        "otherwise.")]
    public async Task<IEnumerable<ContentBlock>> OpenAsset(
        [Description("The opaque asset identifier returned by assets, passed unchanged.")] string uri,
        [Description("Client-requested cap on bytes read; the server ceiling still applies.")] int maxBytes = 2 * 1024 * 1024,
        CancellationToken cancellationToken = default)
    {
        var request = new OpenAssetRequest { Uri = uri, MaxBytes = maxBytes };
        var element = await ToolCall.CallElementAsync(_session, ProtocolMethods.OpenAsset, request, cancellationToken)
            .ConfigureAwait(false);
        // ContentType isn't required here despite being non-nullable in the DTO: a null means a
        // noncompliant agent, degraded to the base64 fallback instead of rejected (unlike Data below).
        var result = ToolCall.DeserializeResult<OpenAssetResult>(
            element, nameof(OpenAssetResult), static r => r.Data is not null);

        return BuildOpenAssetBlocks(result);
    }

    /// <summary>Maps a content type to an image block, decoded UTF-8 text, or a base64 fallback.</summary>
    private static IEnumerable<ContentBlock> BuildOpenAssetBlocks(OpenAssetResult result)
    {
        var mediaType = ParseMediaType(result.ContentType);

        TextContentBlock MetadataBlock() => new()
        {
            Text = JsonSerializer.Serialize(
                new { result.Uri, result.ContentType, result.Length }, InspectorJson.Options),
        };

        if (mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return new ContentBlock[]
            {
                ImageContentBlock.FromBytes(result.Data, result.ContentType),
                MetadataBlock(),
            };
        }

        if (IsTextMediaType(mediaType))
        {
            return new ContentBlock[]
            {
                new TextContentBlock { Text = Encoding.UTF8.GetString(result.Data) },
                MetadataBlock(),
            };
        }

        return new ContentBlock[]
        {
            new TextContentBlock
            {
                Text = JsonSerializer.Serialize(
                    new
                    {
                        result.Uri,
                        result.ContentType,
                        result.Length,
                        encoding = "base64",
                        data = Convert.ToBase64String(result.Data),
                    },
                    InspectorJson.Options),
            },
        };
    }

    /// <summary>Strips ;-parameters and returns the bare media type; blank input returns empty, not a throw.</summary>
    private static string ParseMediaType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return string.Empty;
        }

        var semicolon = contentType.IndexOf(';');
        return (semicolon >= 0 ? contentType[..semicolon] : contentType).Trim();
    }

    /// <summary>text/*, application/json, application/xml, and any +xml/+json suffix decode as text.</summary>
    private static bool IsTextMediaType(string mediaType)
        => mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
}
