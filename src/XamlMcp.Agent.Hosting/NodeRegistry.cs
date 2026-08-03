using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;

namespace XamlMcp.Agent.Hosting;

/// <summary>
/// Stable weak per-object ids with bounded snapshot resolution, shared by every framework agent.
/// All members are UI-thread-confined; callers must serialize access through their agent dispatcher.
/// </summary>
public class NodeRegistry<TNode> where TNode : class
{
    private const int RetainedSnapshotCount = 4;
    private const long JavaScriptMaximumSafeInteger = 9_007_199_254_740_991;
    private const long MaximumInitialSnapshotId = JavaScriptMaximumSafeInteger - int.MaxValue;

    private readonly ConditionalWeakTable<TNode, NodeIdBox> _ids = new();
    private readonly Dictionary<long, Dictionary<int, NodeEntry>> _snapshots = new();
    private readonly Queue<long> _snapshotOrder = new();
    private Dictionary<int, NodeEntry>? _currentSnapshot;
    private int _nextNodeId;

    /// <summary>Creates a registry in a cryptographically independent snapshot namespace.</summary>
    public NodeRegistry()
        : this(CreateInitialSnapshotId())
    {
    }

    /// <summary>Creates a registry with a deterministic namespace for tests.</summary>
    internal NodeRegistry(long initialSnapshotId)
    {
        if (initialSnapshotId is < 0 or > MaximumInitialSnapshotId)
        {
            throw new ArgumentOutOfRangeException(nameof(initialSnapshotId));
        }

        CurrentSnapshotId = initialSnapshotId;
    }

    /// <summary>The current process-scoped snapshot id.</summary>
    public long CurrentSnapshotId { get; private set; }

    internal bool HasCurrentSnapshot => _currentSnapshot is not null;

    /// <summary>Starts a new snapshot while preserving object-to-id stability.</summary>
    public long BeginSnapshot()
    {
        VerifyAccess();
        CurrentSnapshotId++;
        _currentSnapshot = new Dictionary<int, NodeEntry>();
        _snapshots.Add(CurrentSnapshotId, _currentSnapshot);
        _snapshotOrder.Enqueue(CurrentSnapshotId);

        while (_snapshotOrder.Count > RetainedSnapshotCount)
        {
            _snapshots.Remove(_snapshotOrder.Dequeue());
        }

        return CurrentSnapshotId;
    }

    /// <summary>Records a node in the current snapshot and returns its stable id.</summary>
    public int Record(TNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        VerifyAccess();
        if (_currentSnapshot is null)
        {
            throw new InvalidOperationException(
                $"{nameof(Record)} requires {nameof(BeginSnapshot)} first.");
        }

        var box = _ids.GetValue(node, static _ => new NodeIdBox());
        if (box.Id == 0)
        {
            box.Id = ++_nextNodeId;
        }

        _currentSnapshot[box.Id] = new NodeEntry(
            new WeakReference<TNode>(node),
            CaptureMetadata(node));
        return box.Id;
    }

    /// <summary>Resolves a node against the current or one of the previous three snapshots.</summary>
    public TNode Resolve(NodeRef nodeRef)
    {
        VerifyAccess();
        if (!_snapshots.TryGetValue(nodeRef.SnapshotId, out var snapshot))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleSnapshot,
                $"Snapshot {nodeRef.SnapshotId} is not retained; re-query.");
        }

        if (!snapshot.TryGetValue(nodeRef.NodeId, out var entry)
            || !entry.Node.TryGetTarget(out var node)
            || !IsValid(node, entry.Metadata))
        {
            throw new InspectorRpcException(
                InspectorErrorCode.StaleNode,
                $"Node {nodeRef.NodeId} is unavailable in snapshot {nodeRef.SnapshotId}; re-query.");
        }

        return node;
    }

    /// <summary>Resolves a node and verifies its expected derived type.</summary>
    public TDerived Resolve<TDerived>(NodeRef nodeRef) where TDerived : class, TNode
        => Resolve(nodeRef) is TDerived typed
            ? typed
            : throw new InspectorRpcException(
                InspectorErrorCode.StaleNode,
                $"Node {nodeRef.NodeId} is no longer a {typeof(TDerived).Name}; re-query.");

    /// <summary>Verifies that the caller may access framework-owned node state.</summary>
    protected virtual void VerifyAccess()
    {
    }

    /// <summary>Captures framework-specific weak validation state when a node is recorded.</summary>
    protected virtual object? CaptureMetadata(TNode node) => null;

    /// <summary>Returns whether a live node still matches its recorded framework metadata.</summary>
    protected virtual bool IsValid(TNode node, object? metadata) => true;

    private static long CreateInitialSnapshotId()
    {
        Span<byte> bytes = stackalloc byte[sizeof(long)];
        RandomNumberGenerator.Fill(bytes);
        var value = BinaryPrimitives.ReadInt64LittleEndian(bytes) & long.MaxValue;
        return 1 + value % MaximumInitialSnapshotId;
    }

    private sealed record NodeEntry(WeakReference<TNode> Node, object? Metadata);

    private sealed class NodeIdBox
    {
        public int Id;
    }
}
