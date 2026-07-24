using System.Text.Json;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public sealed class JsonRpcParamsTests
{
    [Fact]
    public void Deserialize_Should_Return_Default_Instance_When_Params_Are_Omitted()
    {
        var request = new JsonRpcRequest { Method = "getTree" };

        var result = JsonRpcParams.Deserialize<TreeRequest>(request);

        Assert.Equal(new TreeRequest(), result);
    }

    [Fact]
    public void Deserialize_Should_Populate_The_Dto_From_Well_Formed_Params()
    {
        var request = new JsonRpcRequest
        {
            Method = "getTree",
            Params = JsonSerializer.SerializeToElement(
                new TreeRequest { Scope = "logical", MaxNodes = 42 }, InspectorJson.Options),
        };

        var result = JsonRpcParams.Deserialize<TreeRequest>(request);

        Assert.Equal("logical", result.Scope);
        Assert.Equal(42, result.MaxNodes);
    }

    [Fact]
    public void Deserialize_Should_Throw_InvalidQuery_When_Params_Are_Malformed_Json()
    {
        var request = new JsonRpcRequest
        {
            Method = "getTree",
            Params = JsonSerializer.SerializeToElement("not-an-object"),
        };

        var exception = Assert.Throws<InspectorRpcException>(
            () => JsonRpcParams.Deserialize<TreeRequest>(request));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Contains("getTree", exception.Message);
    }

    [Fact]
    public void Deserialize_Should_Throw_InvalidQuery_When_Stj_Throws_NotSupportedException()
    {
        // A property typed as a plain interface has no STJ converter; deserializing a
        // non-null value into it throws System.NotSupportedException directly (verified
        // empirically against System.Text.Json) - not wrapped in JsonException.
        var request = new JsonRpcRequest
        {
            Method = "probe",
            Params = JsonDocument.Parse("{\"value\":{}}").RootElement,
        };

        var exception = Assert.Throws<InspectorRpcException>(
            () => JsonRpcParams.Deserialize<NotSupportedProbeDto>(request));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Contains("probe", exception.Message);
    }

    private interface IProbe;

    private sealed class NotSupportedProbeDto
    {
        public IProbe? Value { get; set; }
    }
}
