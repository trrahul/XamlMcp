using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using AvaloniaAiInspector.Agent.Compat;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;

namespace AvaloniaAiInspector.Agent.Values;

/// <summary>§8.2: applied-style enumeration for one node, with an explicit degradation path.
/// Takes the shim <em>member</em> (not the whole <see cref="AvaloniaCompat"/>) so tests can
/// force it off with <see cref="CompatMember{T}.Failed"/> and exercise the fallback in
/// isolation.</summary>
public sealed class StyleService(
    NodeRegistry nodes,
    CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>> appliedStyleFrames)
{
    /// <summary>Executes one getStyles read. UI thread only.</summary>
    /// <exception cref="AvaloniaAiInspector.Protocol.JsonRpc.InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/> if <paramref name="nodeRef"/>
    /// targets a snapshot/node that is no longer current. Checked before the shim/fallback
    /// branch so a stale ref is always reported, regardless of shim availability.
    /// </exception>
    public StylesResult GetStyles(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);

        if (appliedStyleFrames.IsResolved)
        {
            var frames = appliedStyleFrames.Require()(node).Select(ToDto).ToList();
            return new StylesResult(frames, Degraded: false, DegradationReason: null);
        }

        var fallback = new List<StyleFrameDto>();
        foreach (var styles in CollectStylesCollections(node))
        {
            CollectFallbackFrames(styles, depth: 0, fallback);
        }

        return new StylesResult(fallback, Degraded: true, DegradationReason: appliedStyleFrames.FailureReason);
    }

    private static StyleFrameDto ToDto(StyleFrameInfo frame)
        => new(
            frame.FrameType,
            frame.SelectorText,
            frame.IsActive,
            frame.Priority,
            frame.Setters.Select(setter => new StyleSetterDto(setter.Property, setter.ValueText)).ToList());

    // Best-effort fallback source (design §8.2): the node's own Styles (if it is a
    // StyledElement), each logical ancestor's Styles, and Application.Current's Styles - none of
    // these require the Tier-S shim, all are Tier P on both Avalonia lines.
    private static IEnumerable<Styles> CollectStylesCollections(AvaloniaObject node)
    {
        if (node is StyledElement styled)
        {
            yield return styled.Styles;

            foreach (var ancestor in ((ILogical)styled).GetLogicalAncestors())
            {
                if (ancestor is StyledElement ancestorStyled)
                {
                    yield return ancestorStyled.Styles;
                }
            }
        }

        if (Application.Current is { } application)
        {
            yield return application.Styles;
        }
    }

    // A Styles collection can nest child Styles collections one level deep (design §8.2); other
    // IStyle entries (e.g. ControlTheme) carry no public activation/selector surface worth
    // reconstructing here and are skipped silently - the fallback is best-effort by design, not
    // a full re-implementation of style resolution.
    private static void CollectFallbackFrames(IEnumerable<IStyle> styles, int depth, List<StyleFrameDto> result)
    {
        foreach (var item in styles)
        {
            switch (item)
            {
                case Style style:
                    result.Add(BuildFallbackFrame(style));
                    break;
                case Styles nested when depth == 0:
                    CollectFallbackFrames(nested, depth + 1, result);
                    break;
            }
        }
    }

    private static StyleFrameDto BuildFallbackFrame(Style style)
    {
        var setters = new List<StyleSetterDto>();
        foreach (var setterBase in style.Setters)
        {
            if (setterBase is Setter setter)
            {
                var encoded = ValueCodec.Encode(setter.Value);
                setters.Add(new StyleSetterDto(setter.Property?.Name ?? "?", encoded.Text ?? encoded.Summary));
            }
        }

        // IsActive is unknowable without the shim - the whole point of the degraded path
        // (design §8.2) - and Priority carries no meaning outside the resolved value store.
        return new StyleFrameDto("Style", style.Selector?.ToString(), IsActive: false, "Unknown", setters);
    }
}
