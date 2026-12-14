using System.Text.Json;
using System.Reflection;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public class DtoSerializationTests
{
    [Fact]
    public void Protocol_V2_RPC_Envelope_Property_Names_Should_Remain_Stable()
    {
        Assert.Equal(2, ProtocolInfo.ProtocolVersion);

        var expected = new Dictionary<Type, string[]>
        {
            [typeof(AuthenticateRequest)] = ["token"],
            [typeof(AuthenticateResult)] = ["capabilities"],
            [typeof(TargetDto)] = ["automationId", "name", "nodeId", "nth", "snapshotId", "styleClass", "text", "type", "within"],
            [typeof(TargetRequest)] = ["target"],
            [typeof(TreeRequest)] = ["depth", "maxNodes", "profile", "scope", "target"],
            [typeof(TreeNodeDto)] = ["childCount", "children", "keyProps", "name", "nodeId", "omittedDescendants", "type"],
            [typeof(TreeResult)] = ["omittedNodes", "profile", "roots", "snapshotId", "totalNodes", "truncated"],
            [typeof(SearchRequest)] = ["automationId", "maxResults", "name", "offset", "pseudoClass", "styleClass", "text", "type", "typeMatch"],
            [typeof(SearchResult)] = ["matches", "offset", "snapshotId", "totalMatches", "truncated"],
            [typeof(AncestorsResult)] = ["ancestors", "snapshotId"],
            [typeof(PropsRequest)] = ["filter", "target"],
            [typeof(PropsResult)] = ["commandSlots", "patterns", "properties", "sourceLocation"],
            [typeof(SourceLocationDto)] = ["column", "line", "pathRedacted", "source"],
            [typeof(SetPropRequest)] = ["name", "observe", "owner", "target", "value"],
            [typeof(SetPropResult)] = ["digest", "effectiveValue", "failureCursor", "newPriority", "snapshot"],
            [typeof(PseudoClassRequest)] = ["name", "observe", "on", "target"],
            [typeof(PseudoClassResult)] = ["classes", "digest", "failureCursor", "snapshot"],
            [typeof(PseudoClassDto)] = ["isActive", "isDeclared", "name"],
            [typeof(PseudoClassesResult)] = ["pseudoClasses", "truncated"],
            [typeof(ResourcesRequest)] = ["maxResources", "target"],
            [typeof(ResourcesResult)] = ["resources", "truncated"],
            [typeof(WaitForRequest)] = ["condition", "pollIntervalMs", "property", "target", "timeoutMs"],
            [typeof(WaitPropertyPredicateDto)] = ["name", "operator", "owner", "value"],
            [typeof(WaitForResult)] = ["observed", "reference", "satisfied"],
            [typeof(WaitObservedStateDto)] = ["candidates", "enabled", "exists", "focused", "propertyValue", "reference", "totalMatches", "visible"],
            [typeof(WaitTimeoutDetailsDto)] = ["finalObserved", "pollCount", "timeoutMs"],
            [typeof(HitTestRequest)] = ["root", "x", "y"],
            [typeof(HitTestResult)] = ["entries", "scaling", "snapshotId"],
            [typeof(RectDto)] = ["height", "width", "x", "y"],
            [typeof(VisualMapEntryDto)] = ["bounds", "name", "reference", "type"],
            [typeof(CaptureGapDto)] = ["bounds", "reason", "reference"],
            [typeof(ScreenshotRequest)] = ["background", "includeNodeMap", "maxBytes", "target"],
            [typeof(ScreenshotResult)] = ["data", "format", "gaps", "nodeMap", "pixelHeight", "pixelWidth", "scaling", "snapshotId"],
            [typeof(InputRequest)] = ["button", "clickCount", "deltaX", "deltaY", "direction", "key", "kind", "mechanism", "modifiers", "observe", "target", "text", "x", "y"],
            [typeof(InputResult)] = ["digest", "failureCursor", "kind", "mechanism", "snapshot", "targetName", "targetType"],
            [typeof(ActionRequest)] = ["args", "commandOwner", "commandProperty", "observe", "pattern", "scrollHorizontal", "scrollVertical", "target"],
            [typeof(ActionResult)] = ["digest", "failureCursor", "pattern", "snapshot", "state"],
            [typeof(FailureCursorDto)] = ["scope", "version"],
            [typeof(FailureEntryDto)] = ["category", "kind", "message", "observedAtUtc", "sequence", "sourceType"],
            [typeof(FailuresRequest)] = ["categories", "cursor", "maxEntries"],
            [typeof(FailuresResult)] = ["entries", "nextCursor", "total", "truncated"],
            [typeof(AssetsResult)] = ["assets"],
            [typeof(OpenAssetRequest)] = ["maxBytes", "uri"],
            [typeof(OpenAssetResult)] = ["contentType", "data", "length", "uri"],
            [typeof(BindingsResult)] = ["bindings", "dataContext", "degraded", "gaps", "template"],
            [typeof(BindingDiagnosticDto)] = ["children", "converterType", "currentValue", "errors", "frameworkDescription", "gaps", "kind", "mode", "path", "source", "sourceType", "status", "targetProperty"],
            [typeof(BindingErrorDto)] = ["category", "exception", "message"],
            [typeof(BindingExceptionDto)] = ["data", "innerExceptions", "message", "stackTrace", "truncated", "type"],
            [typeof(BindingExceptionDataDto)] = ["entries", "truncated", "unavailable"],
            [typeof(BindingExceptionDataEntryDto)] = ["key", "value"],
            [typeof(BindingExceptionDataValueDto)] = ["omitted", "type", "value"],
            [typeof(DataContextDiagnosticDto)] = ["inheritedFrom", "origin", "type"],
            [typeof(TemplateDiagnosticDto)] = ["slots", "templatedParent"],
            [typeof(TemplateSlotDto)] = ["slot", "template"],
            [typeof(TemplateIdentityDto)] = ["kind", "summary", "type"],
            [typeof(DiagnosticGapDto)] = ["field", "reason"],
        };

        foreach (var (type, expectedNames) in expected)
        {
            var actualNames = type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>() is null)
                .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();

            Assert.Equal(expectedNames, actualNames);
        }
    }

    [Fact]
    public void PseudoClassesResult_Should_Round_Trip_Declared_And_Active_States()
    {
        var original = new PseudoClassesResult(
            [new(":pressed", false, true), new(":runtime", true, false)], Truncated: true);

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var actual = JsonSerializer.Deserialize<PseudoClassesResult>(json, InspectorJson.Options)!;

        Assert.Equal(original.PseudoClasses, actual.PseudoClasses);
        Assert.True(actual.Truncated);
        Assert.Contains("\"isActive\":false", json, StringComparison.Ordinal);
        Assert.Contains("\"isDeclared\":false", json, StringComparison.Ordinal);
    }

    [Fact]
    public void PropsResult_Should_RoundTrip_An_Optional_SourceLocation()
    {
        var original = new PropsResult(
            [], [], [], new SourceLocationDto("Views/MainView.axaml", 12, 9, false));

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var roundTrip = JsonSerializer.Deserialize<PropsResult>(json, InspectorJson.Options)!;

        Assert.Equal(original.SourceLocation, roundTrip.SourceLocation);
        Assert.Contains("\"sourceLocation\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "sourceLocation",
            JsonSerializer.Serialize(new PropsResult([], [], []), InspectorJson.Options),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Wait_And_Coordinate_Enums_Should_Serialize_As_Camel_Case_Strings()
    {
        var wait = new WaitForRequest
        {
            Target = new TargetDto { Name = "ready" },
            Condition = WaitCondition.Property,
            Property = new WaitPropertyPredicateDto(
                "Control", "Text", WaitPropertyOperator.NotEquals,
                new ValueDto(ValueKind.String, "pending", null, null, false)),
        };

        var json = JsonSerializer.Serialize(wait, InspectorJson.Options);

        Assert.Contains("\"condition\":\"property\"", json);
        Assert.Contains("\"operator\":\"notEquals\"", json);
        Assert.Equal("\"nativeSurface\"", JsonSerializer.Serialize(CaptureGapReason.NativeSurface, InspectorJson.Options));
    }

    [Fact]
    public void OpenAssetRequest_Should_Retain_The_Historical_Uri_Field()
    {
        var json = JsonSerializer.Serialize(
            new OpenAssetRequest { Uri = "agent-issued-id", MaxBytes = 123 },
            InspectorJson.Options);

        Assert.Equal("{\"uri\":\"agent-issued-id\",\"maxBytes\":123}", json);
    }

    [Fact]
    public void ValueDto_Should_Serialize_Kind_As_CamelCase_String()
    {
        var dto = new ValueDto(ValueKind.ControlRef, "Button#loginButton", "Avalonia.Controls.Button", null, false);
        var json = JsonSerializer.Serialize(dto, InspectorJson.Options);
        Assert.Contains("\"kind\":\"controlRef\"", json);
        Assert.Contains("\"text\":\"Button#loginButton\"", json);
    }

    [Fact]
    public void ValueDto_Should_Omit_Null_Members()
    {
        var dto = new ValueDto(ValueKind.Null, null, null, null, false);
        var json = JsonSerializer.Serialize(dto, InspectorJson.Options);
        Assert.DoesNotContain("typeName", json);
        Assert.DoesNotContain("summary", json);
    }

    [Fact]
    public void NodeRef_Should_Round_Trip()
    {
        var original = new NodeRef(3, 42);
        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var back = JsonSerializer.Deserialize<NodeRef>(json, InspectorJson.Options);
        Assert.Equal(original, back);
    }

    [Fact]
    public void TreeResult_Should_Round_Trip_With_Nested_Children()
    {
        var child = new TreeNodeDto(2, "TextBlock", null, 0, null, null);
        var root = new TreeNodeDto(1, "Window", "MainWindow",
            1, new Dictionary<string, string> { ["Title"] = "App" }, new[] { child });
        var original = new TreeResult(7, new[] { root }, Truncated: false, TotalNodes: 2);

        var json = JsonSerializer.Serialize(original, InspectorJson.Options);
        var back = JsonSerializer.Deserialize<TreeResult>(json, InspectorJson.Options)!;

        Assert.Equal(7, back.SnapshotId);
        Assert.Equal("MainWindow", back.Roots[0].Name);
        Assert.Equal("TextBlock", back.Roots[0].Children![0].Type);
        Assert.Equal("App", back.Roots[0].KeyProps!["Title"]);
        Assert.False(back.Truncated);
        Assert.Equal(2, back.TotalNodes);
    }

    [Fact]
    public void Every_Error_Code_Should_Have_A_Kebab_Case_Name()
    {
        foreach (var code in Enum.GetValues<InspectorErrorCode>())
        {
            var name = InspectorErrorCodeNames.Name(code);
            Assert.Matches("^[a-z]+(-[a-z]+)*$", name);
        }
    }
}
