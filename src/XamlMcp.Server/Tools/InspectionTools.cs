using System.ComponentModel;
using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using XamlMcp.Protocol;

namespace XamlMcp.Server.Tools;

/// <summary>
/// The read-only inspection surface (design §7/§8.1): thin passthroughs onto the attached
/// agent's RPCs. Every tool mirrors its request DTO's wire shape 1:1 - same camelCase parameter
/// names, same defaults - and node-scoped tools take <c>snapshotId</c>/<c>nodeId</c> instead of
/// an opaque ref object, since MCP tool schemas are flat.
/// </summary>
/// <remarks>
/// Node ids (from <see cref="Tree"/>/<see cref="Search"/>) are valid only for the
/// <c>snapshotId</c> they were issued in. Any call that mints a new snapshot (<see cref="Tree"/>
/// or <see cref="Search"/> again) invalidates every earlier ref; a node-scoped call against a
/// stale ref fails with <c>stale-snapshot</c>/<c>stale-node</c> - re-query instead of retrying
/// with the same numbers.
/// </remarks>
[McpServerToolType]
public sealed class InspectionTools
{
    private readonly AgentSession _session;

    /// <summary>Creates the tool, bound to the server's single <see cref="AgentSession"/>.</summary>
    public InspectionTools(AgentSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
    }

    /// <summary>Walks the visual or logical tree, minting a new snapshot.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="TreeResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached; <paramref name="snapshotId"/>/<paramref name="nodeId"/> were supplied
    /// one without the other; or the agent rejected the request (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "tree")]
    [Description(
        "Walks the visual or logical tree from the given root (or every app root if none is " +
        "given), minting a new snapshot. Node ids from the result are valid only for the " +
        "returned snapshotId - any later tree/search call invalidates them; re-query if a " +
        "node-scoped tool reports stale-snapshot/stale-node.")]
    public Task<string> Tree(
        [Description("\"visual\" or \"logical\".")] string scope = "visual",
        [Description("Snapshot id of the root to scope the walk to; omit with nodeId to walk every app root.")] long? snapshotId = null,
        [Description("Node id of the root to scope the walk to; omit with snapshotId to walk every app root.")] int? nodeId = null,
        [Description("Levels below each root to include; omit for unlimited.")] int? depth = null,
        [Description("Cap on emitted nodes across the whole walk.")] int maxNodes = 500,
        CancellationToken cancellationToken = default)
    {
        var request = new TreeRequest
        {
            Scope = scope,
            Root = ToolCall.OptionalRef(snapshotId, nodeId),
            Depth = depth,
            MaxNodes = maxNodes,
        };
        return ToolCall.CallAsync(_session, "getTree", request, cancellationToken);
    }

    /// <summary>Searches the current tree by type/name/class/text, minting a new snapshot.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="SearchResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached, or the agent rejected the request (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "search")]
    [Description(
        "Searches the tree by type/name/style class/pseudo-class/text, minting a new snapshot. " +
        "At least one criterion should be given; non-null criteria AND-combine. Node ids from " +
        "the result are valid only for the returned snapshotId, same as tree.")]
    public Task<string> Search(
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
            Type = type,
            TypeMatch = typeMatch,
            Name = name,
            StyleClass = styleClass,
            PseudoClass = pseudoClass,
            Text = text,
            MaxResults = maxResults,
            Offset = offset,
        };
        return ToolCall.CallAsync(_session, "search", request, cancellationToken);
    }

    /// <summary>Returns the visual-parent chain of one node, nearest ancestor first.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="AncestorsResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached, or the ref is stale (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "ancestors")]
    [Description(
        "Returns the visual-parent chain of one node (from tree/search), nearest ancestor " +
        "first, up to and including the root TopLevel. Fails with stale-snapshot/stale-node if " +
        "a later tree/search call has invalidated the ref - re-query in that case.")]
    public Task<string> Ancestors(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, "getAncestors", new NodeRef(snapshotId, nodeId), cancellationToken);

    /// <summary>Enumerates a node's properties, automation patterns, and command slots.</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="PropsResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached, or the ref is stale (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "props")]
    [Description(
        "Enumerates a node's (from tree/search) properties - owner type, name, value, priority, " +
        "read-only - plus its discoverable automation patterns and command slots. Fails with " +
        "stale-snapshot/stale-node on an invalidated ref - re-query in that case.")]
    public Task<string> Props(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        [Description("Case-insensitive substring match against each property's name; omit for every property.")] string? filter = null,
        CancellationToken cancellationToken = default)
    {
        var request = new PropsRequest { Ref = new NodeRef(snapshotId, nodeId), Filter = filter };
        return ToolCall.CallAsync(_session, "getProps", request, cancellationToken);
    }

    /// <summary>Returns the resolved style frames applied to a node.</summary>
    /// <returns><c>InspectorJson</c>-serialized styles result.</returns>
    /// <exception cref="McpException">
    /// No app is attached; the ref is stale; or the attached app's capability flags report
    /// <c>styles</c> unavailable for this framework/version (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "styles")]
    [Description(
        "Returns the resolved style frames applied to a node (from tree/search). May be " +
        "unavailable depending on the attached app's framework/version - check the styles flag " +
        "in attach's capability output before relying on this tool. Fails with " +
        "stale-snapshot/stale-node on an invalidated ref - re-query in that case.")]
    public Task<string> Styles(
        [Description("The node's snapshotId, from tree/search.")] long snapshotId,
        [Description("The node's id, from tree/search.")] int nodeId,
        CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, "getStyles", new NodeRef(snapshotId, nodeId), cancellationToken);

    /// <summary>Enumerates resources visible to a node (or the whole app if no node is given).</summary>
    /// <returns><c>InspectorJson</c>-serialized <see cref="ResourcesResult"/>.</returns>
    /// <exception cref="McpException">
    /// No app is attached; <paramref name="snapshotId"/>/<paramref name="nodeId"/> were supplied
    /// one without the other; or the ref is stale (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "resources")]
    [Description(
        "Enumerates resources visible to a node (from tree/search; nearest first, then logical " +
        "ancestors, then Application.Current) - or Application.Current only if no node is given. " +
        "Fails with stale-snapshot/stale-node if a node ref was given and has been invalidated.")]
    public Task<string> Resources(
        [Description("Snapshot id of the node to scope enumeration to; omit with nodeId to scope to Application.Current only.")] long? snapshotId = null,
        [Description("Node id of the node to scope enumeration to; omit with snapshotId to scope to Application.Current only.")] int? nodeId = null,
        [Description("Cap on emitted resource rows.")] int maxResources = 500,
        CancellationToken cancellationToken = default)
    {
        var request = new ResourcesRequest
        {
            Ref = ToolCall.OptionalRef(snapshotId, nodeId),
            MaxResources = maxResources,
        };
        return ToolCall.CallAsync(_session, "getResources", request, cancellationToken);
    }

    /// <summary>Lists the assets discoverable via the app's <c>avares:</c> asset loader.</summary>
    /// <returns><c>InspectorJson</c>-serialized assets result.</returns>
    /// <exception cref="McpException">No app is attached (see <see cref="ToolCall"/>).</exception>
    [McpServerTool(Name = "assets")]
    [Description("Lists the assets discoverable via the attached app's avares: asset loader.")]
    public Task<string> Assets(CancellationToken cancellationToken = default)
        => ToolCall.CallAsync(_session, "getAssets", null, cancellationToken);

    /// <summary>Renders a node (or the first app root) to PNG.</summary>
    /// <returns>
    /// An image content block (the PNG, <c>image/png</c>) followed by a text content block
    /// carrying <c>{ format, pixelWidth, pixelHeight, scaling }</c>.
    /// </returns>
    /// <exception cref="McpException">
    /// No app is attached; <paramref name="snapshotId"/>/<paramref name="nodeId"/> were supplied
    /// one without the other; the render would exceed <paramref name="maxBytes"/>; or the agent
    /// returned a malformed result (see <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "screenshot")]
    [Description(
        "Renders a node (from tree/search) to PNG, or the first app root if no node is given. " +
        "Renders through a software path (not the compositor), so GPU/native-interop content " +
        "(OpenGL controls, native embeds) is not captured, and popups/overlays - separate " +
        "TopLevels - do not appear in a window render (capture them separately by ref). The " +
        "render is local-origin - a self-contained snapshot of the visual, not a screen-region " +
        "crop. background fills a fully transparent capture (text renders poorly without one).")]
    public async Task<IEnumerable<ContentBlock>> Screenshot(
        [Description("Snapshot id of the node to capture; omit with nodeId to capture the first app root.")] long? snapshotId = null,
        [Description("Node id of the node to capture; omit with snapshotId to capture the first app root.")] int? nodeId = null,
        [Description("Background fill, Color.Parse'able (e.g. \"#FFFF0000\"); omit for a transparent background.")] string? background = null,
        [Description("Cap on the encoded PNG byte length; exceeding it reports too-large instead of an oversized response.")] int maxBytes = 2 * 1024 * 1024,
        CancellationToken cancellationToken = default)
    {
        var request = new ScreenshotRequest
        {
            Ref = ToolCall.OptionalRef(snapshotId, nodeId),
            Background = background,
            MaxBytes = maxBytes,
        };
        var element = await ToolCall.CallElementAsync(_session, "screenshot", request, cancellationToken)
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

    /// <summary>Reads one asset by its <c>avares:</c> URI.</summary>
    /// <returns>
    /// An image content block for <c>image/*</c> content types, decoded UTF-8 text for
    /// <c>text/*</c>/<c>application/json</c>/<c>application/xml</c>/any <c>+xml</c> or
    /// <c>+json</c> suffix (including <c>application/xaml+xml</c>, what <c>.axaml</c>/<c>.xaml</c>
    /// resolve to), or a base64-encoded text block for everything else - each followed by (or
    /// carrying) <c>{ uri, contentType, length }</c> metadata.
    /// </returns>
    /// <exception cref="McpException">
    /// No app is attached; the URI does not resolve; the asset would exceed
    /// <paramref name="maxBytes"/>; or the agent returned a malformed result (see
    /// <see cref="ToolCall"/>).
    /// </exception>
    [McpServerTool(Name = "open-asset")]
    [Description(
        "Reads one asset by its avares: URI (from assets). image/* content types return an " +
        "image block; text/*, application/json, application/xml, and any +xml/+json suffix " +
        "(including application/xaml+xml for .axaml/.xaml) return decoded UTF-8 text; anything " +
        "else returns a base64-encoded text block.")]
    public async Task<IEnumerable<ContentBlock>> OpenAsset(
        [Description("The avares: URI to read, from assets.")] string uri,
        [Description("Client-requested cap on bytes read; the server ceiling still applies.")] int maxBytes = 2 * 1024 * 1024,
        CancellationToken cancellationToken = default)
    {
        var request = new OpenAssetRequest { Uri = uri, MaxBytes = maxBytes };
        var element = await ToolCall.CallElementAsync(_session, "openAsset", request, cancellationToken)
            .ConfigureAwait(false);
        // ContentType is NOT required here, even though it is non-nullable in the DTO and a
        // conforming agent always sends one (AssetService worst-cases to
        // application/octet-stream) - a null here means a noncompliant agent, and
        // BuildOpenAssetBlocks/ParseMediaType degrade that to the base64 fallback rather than
        // reject it. This is a deliberate asymmetry with Data below, which stays a hard
        // malformed-result error: without bytes there is nothing left to degrade TO.
        var result = ToolCall.DeserializeResult<OpenAssetResult>(
            element, nameof(OpenAssetResult), static r => r.Data is not null);

        return BuildOpenAssetBlocks(result);
    }

    /// <summary>
    /// The design §7 content-type switch for <see cref="OpenAsset"/>: <c>image/*</c> becomes an
    /// image block, text-shaped types (including <c>application/xaml+xml</c> - what
    /// <c>AssetService</c> emits for <c>.axaml</c>/<c>.xaml</c>, the single most inspectable
    /// asset kind) decode as UTF-8 text, and everything else falls back to a base64 text block
    /// rather than silently dropping unrecognized binary content.
    /// </summary>
    private static IEnumerable<ContentBlock> BuildOpenAssetBlocks(OpenAssetResult result)
    {
        var mediaType = ParseMediaType(result.ContentType);

        if (mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return new ContentBlock[]
            {
                ImageContentBlock.FromBytes(result.Data, result.ContentType),
                new TextContentBlock
                {
                    Text = JsonSerializer.Serialize(
                        new { result.Uri, result.ContentType, result.Length }, InspectorJson.Options),
                },
            };
        }

        if (IsTextMediaType(mediaType))
        {
            return new ContentBlock[]
            {
                new TextContentBlock { Text = Encoding.UTF8.GetString(result.Data) },
                new TextContentBlock
                {
                    Text = JsonSerializer.Serialize(
                        new { result.Uri, result.ContentType, result.Length }, InspectorJson.Options),
                },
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

    /// <summary>Strips <c>;</c>-parameters (e.g. <c>; charset=utf-8</c>) and returns the bare
    /// media type, case preserved (callers compare case-insensitively). A null or whitespace-only
    /// <paramref name="contentType"/> (the agent has nothing better to report) returns
    /// <see cref="string.Empty"/> rather than throwing - callers match against empty just like
    /// any other unrecognized media type, landing on the base64 fallback branch.</summary>
    private static string ParseMediaType(string? contentType)
    {
        if (string.IsNullOrWhiteSpace(contentType))
        {
            return string.Empty;
        }

        var semicolon = contentType.IndexOf(';');
        return (semicolon >= 0 ? contentType[..semicolon] : contentType).Trim();
    }

    /// <summary><c>text/*</c>, <c>application/json</c>, <c>application/xml</c>, and any
    /// <c>+xml</c>/<c>+json</c> suffix (e.g. <c>application/xaml+xml</c>) decode as text.</summary>
    private static bool IsTextMediaType(string mediaType)
        => mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.Equals("application/xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+xml", StringComparison.OrdinalIgnoreCase)
            || mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
}
