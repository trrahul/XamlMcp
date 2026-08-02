using BenchmarkDotNet.Attributes;
using XamlMcp.Agent.Hosting;

namespace XamlMcp.Benchmarks;

[MemoryDiagnoser]
public class TreeFingerprintBenchmarks
{
    private BenchNode[] _roots = null!;

    [Params(100, 500, 1_000, 10_000)]
    public int NodeCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var root = new BenchNode("root");
        for (var index = 1; index < NodeCount; index++)
        {
            root.Children.Add(new BenchNode($"node-{index}"));
        }
        _roots = [root];
    }

    [Benchmark(Baseline = true)]
    public int UnoptimizedRecursiveCapture()
    {
        var paths = new Dictionary<BenchNode, string>();
        Capture(_roots[0], "", 0, paths);
        return paths.Count;
    }

    [Benchmark]
    public int SharedBoundedCapture()
        => TreeFingerprint.Capture(
            _roots,
            node => node.Name,
            node => node.Children,
            static (_, path, _, _) => path).Facts.Count;

    private static void Capture(
        BenchNode node,
        string parentPath,
        int siblingIndex,
        Dictionary<BenchNode, string> paths)
    {
        var path = $"{parentPath}/{nameof(BenchNode)}#{node.Name}";
        paths[node] = path;
        for (var index = 0; index < node.Children.Count; index++)
        {
            Capture(node.Children[index], path, index, paths);
        }
    }

    private sealed class BenchNode(string name)
    {
        public string Name { get; } = name;
        public List<BenchNode> Children { get; } = [];
    }
}
