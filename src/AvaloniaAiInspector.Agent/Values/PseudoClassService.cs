using Avalonia;
using Avalonia.Controls;
using AvaloniaAiInspector.Agent.Nodes;
using AvaloniaAiInspector.Protocol;
using AvaloniaAiInspector.Protocol.JsonRpc;

namespace AvaloniaAiInspector.Agent.Values;

/// <summary>§8.2: pseudo-class toggling for one node via the public, guard-free
/// <c>IPseudoClasses</c> route (the same one F12 uses).</summary>
public sealed class PseudoClassService(NodeRegistry nodes)
{
    /// <summary>Executes one pseudoClass toggle. UI thread only. Not sticky: a pseudo-class the
    /// control also manages internally (e.g. <c>:pointerover</c> from real pointer movement) can
    /// be overwritten by subsequent input — last write wins, matching F12's behavior.</summary>
    /// <exception cref="InspectorRpcException">
    /// Staleness codes from <see cref="NodeRegistry.Resolve"/> if <c>request.Ref</c> targets a
    /// snapshot/node that is no longer current; <see cref="InspectorErrorCode.InvalidQuery"/> if
    /// the resolved node is not a <see cref="StyledElement"/>, or <c>request.Name</c> is empty.
    /// </exception>
    public PseudoClassResult Set(PseudoClassRequest request)
    {
        var node = nodes.Resolve(request.Ref);

        if (node is not StyledElement element)
        {
            throw new InspectorRpcException(
                InspectorErrorCode.InvalidQuery, $"node {node.GetType().Name} is not a StyledElement");
        }

        if (string.IsNullOrEmpty(request.Name))
        {
            throw new InspectorRpcException(InspectorErrorCode.InvalidQuery, "pseudo-class name must not be empty");
        }

        var name = request.Name[0] == ':' ? request.Name : $":{request.Name}";

        // Classes implements IPseudoClasses over the same underlying list as the style-class
        // entries (M3-verified fact). Deliberately NOT PseudoClassesExtensions.Set(classes, name,
        // on) - that extension method's holder class is spelled "PseudolassesExtensions" (typo,
        // missing 'C') on the 11.x line but "PseudoClassesExtensions" (fixed) on 12.x
        // (_reference/Avalonia{-11,}/src/Avalonia.Base/Controls/PseudoClassesExtensions.cs). A
        // call written as extension-method syntax embeds a reference to whichever name the
        // compile-time (11.3.18) assembly resolved, which throws TypeLoadException the first time
        // it JITs against the 12.x runtime lib - same class of hazard as the BindingBase relocation
        // in ValueCodec.EncodeBinding, corrects the task brief's "no version fork comment needed"
        // call. IPseudoClasses.Add/Remove themselves are unchanged across lines (verified,
        // identical file content both lines), so this reimplements Set's one-line body against the
        // interface directly instead.
        var pseudoClasses = (IPseudoClasses)element.Classes;
        if (request.On)
        {
            pseudoClasses.Add(name);
        }
        else
        {
            pseudoClasses.Remove(name);
        }

        return new PseudoClassResult(element.Classes.ToList());
    }
}
