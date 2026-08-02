using System.Text.Json;
using BenchmarkDotNet.Attributes;
using XamlMcp.Protocol;

namespace XamlMcp.Benchmarks;

[MemoryDiagnoser]
public class ProtocolSerializationBenchmarks
{
    private TreeResult _tree = null!;

    [Params(100, 500, 1_000, 10_000)]
    public int NodeCount { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var nodes = Enumerable.Range(0, NodeCount)
            .Select(index => new TreeNodeDto(
                index + 1,
                "Button",
                $"button{index}",
                0,
                new Dictionary<string, string>
                {
                    ["automationId"] = $"button-{index}",
                    ["text"] = "Run",
                },
                null))
            .ToArray();
        _tree = new TreeResult(1, nodes, false, nodes.Length);
    }

    [Benchmark(Baseline = true)]
    public string SerializeToString()
        => JsonSerializer.Serialize(_tree, InspectorJson.Options);

    [Benchmark]
    public byte[] SerializeToUtf8Bytes()
        => JsonSerializer.SerializeToUtf8Bytes(_tree, InspectorJson.Options);
}
