# M26 Binding Diagnostics Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add one capability-aware `bindings` tool that reports active bindings, DataContext origin, templated parent, and template identity on WPF and Avalonia, with typed gaps elsewhere.

**Architecture:** Add framework-neutral DTOs and `getBindings` to the protocol, then implement one diagnostics service per enabled framework. WPF uses public binding APIs. Avalonia discovers expressions through Tier P APIs and normalizes Tier S public-at-runtime members behind Compat; WinUI and MAUI register a disabled route.

**Tech Stack:** C# 13, .NET 8/10, Avalonia 11.3.x/12.x, modern .NET WPF, MCP C# SDK 1.4.1, xUnit 2.9.3.

## Global Constraints

- Keep binding, DataContext, and template diagnostics in one `bindings` tool.
- Run every framework inspection on its UI thread and mutate no application state.
- Use no private or internal framework members through reflection.
- Keep reflection-shaped values inside `XamlMcp.Avalonia.Compat`.
- Use framework `ValueCodec` implementations for bounded value projection.
- Preserve M24 exact-reference and locator targeting through `TargetRequest`.
- Advertise `bindings: false` and return `UnsupportedCapability` on WinUI and MAUI.
- Preserve unrelated worktree changes in `TargetResolver.cs`, `TargetResolverTests.cs`, and the M24 review plan.

---

### Task 1: Protocol contract and stable JSON vocabulary

**Files:**
- Create: `src/XamlMcp.Protocol/BindingDtos.cs`
- Modify: `src/XamlMcp.Protocol/ProtocolMethods.cs`
- Modify: `tests/XamlMcp.Tests/Protocol/DtoSerializationTests.cs`
- Create: `tests/XamlMcp.Tests/Protocol/BindingDtoTests.cs`

**Interfaces:**
- Consumes: `TargetRequest`, `NodeRef`, and `ValueDto` from `XamlMcp.Protocol`.
- Produces: `ProtocolMethods.GetBindings`, `BindingsResult`, `BindingDiagnosticDto`, `BindingErrorDto`, `DataContextDiagnosticDto`, `TemplateDiagnosticDto`, `TemplateSlotDto`, `TemplateIdentityDto`, and `DiagnosticGapDto`.

- [ ] **Step 1: Write the failing DTO property-name and round-trip tests**

Add every new record to `Protocol_V2_RPC_Envelope_Property_Names_Should_Remain_Stable` and add focused assertions:

```csharp
[Fact]
public void BindingsResult_Should_Round_Trip_Known_Absence_Separately_From_A_Gap()
{
    var original = new BindingsResult(
        [],
        new DataContextDiagnosticDto("unset", null, null),
        new TemplateDiagnosticDto(null, []),
        Degraded: true,
        [new DiagnosticGapDto("bindings.mode", "Avalonia does not expose binding mode.")]);

    var json = JsonSerializer.Serialize(original, InspectorJson.Options);
    var actual = JsonSerializer.Deserialize<BindingsResult>(json, InspectorJson.Options);

    Assert.NotNull(actual);
    Assert.Empty(actual.Template.Slots);
    Assert.Equal("bindings.mode", Assert.Single(actual.Gaps).Field);
}

[Theory]
[InlineData("active")]
[InlineData("path-error")]
[InlineData("update-target-error")]
[InlineData("validation-error")]
public void Binding_Status_Vocabulary_Should_Round_Trip(string status)
{
    var dto = new BindingDiagnosticDto(
        "binding", "Text", "Name", "Name", null, null, null, null,
        new ValueDto(ValueKind.Unset, null, null, null, false),
        status, [], [], []);
    var json = JsonSerializer.Serialize(dto, InspectorJson.Options);
    Assert.Contains($"\"status\":\"{status}\"", json, StringComparison.Ordinal);
}
```

- [ ] **Step 2: Run the focused protocol tests and verify RED**

Run:

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~DtoSerializationTests|FullyQualifiedName~BindingDtoTests"
```

Expected: compile failures for the missing DTOs and `ProtocolMethods.GetBindings`.

- [ ] **Step 3: Add the protocol records and method constant**

Create `BindingDtos.cs` with the exact records from the design:

```csharp
namespace XamlMcp.Protocol;

public sealed record BindingsResult(
    IReadOnlyList<BindingDiagnosticDto> Bindings,
    DataContextDiagnosticDto DataContext,
    TemplateDiagnosticDto Template,
    bool Degraded,
    IReadOnlyList<DiagnosticGapDto> Gaps);

public sealed record BindingDiagnosticDto(
    string Kind,
    string TargetProperty,
    string? Path,
    string? FrameworkDescription,
    ValueDto? Source,
    string? SourceType,
    string? Mode,
    string? ConverterType,
    ValueDto CurrentValue,
    string Status,
    IReadOnlyList<BindingErrorDto> Errors,
    IReadOnlyList<DiagnosticGapDto> Gaps,
    IReadOnlyList<BindingDiagnosticDto> Children);

public sealed record BindingErrorDto(string Category, string Message);
public sealed record DataContextDiagnosticDto(string Origin, string? Type, NodeRef? InheritedFrom);
public sealed record TemplateDiagnosticDto(
    NodeRef? TemplatedParent,
    IReadOnlyList<TemplateSlotDto> Slots);
public sealed record TemplateSlotDto(string Slot, TemplateIdentityDto Template);
public sealed record TemplateIdentityDto(string Kind, string Type, string? Summary);
public sealed record DiagnosticGapDto(string Field, string Reason);
```

Add:

```csharp
public const string GetBindings = "getBindings";
```

- [ ] **Step 4: Run the focused protocol tests and verify GREEN**

Run the command from Step 2. Expected: PASS.

- [ ] **Step 5: Commit the protocol slice**

```powershell
git add src/XamlMcp.Protocol/BindingDtos.cs src/XamlMcp.Protocol/ProtocolMethods.cs tests/XamlMcp.Tests/Protocol/DtoSerializationTests.cs tests/XamlMcp.Tests/Protocol/BindingDtoTests.cs
git commit -m "feat: add binding diagnostics protocol"
```

### Task 2: MCP `bindings` tool passthrough

**Files:**
- Modify: `src/XamlMcp.Server/Tools/InspectionTools.cs`
- Modify: `tests/XamlMcp.Tests/Hosting/InspectorServerTests.cs`

**Interfaces:**
- Consumes: `ProtocolMethods.GetBindings`, `TargetDto`, and `TargetRequest`.
- Produces: `InspectionTools.Bindings(TargetDto, CancellationToken)` exposed as MCP tool `bindings`.

- [ ] **Step 1: Write a failing server tool test**

Use the existing recording endpoint/session fixture to invoke the MCP tool and assert method and target forwarding:

```csharp
[Fact]
public async Task Bindings_Tool_Should_Forward_The_Validated_Target()
{
    var endpoint = new RecordingEndpoint(new BindingsResult(
        [], new("unset", null, null), new(null, []), false, []));
    await using var fixture = await ServerFixture.AttachAsync(endpoint, ("bindings", true));

    var result = await fixture.CallToolAsync("bindings", new
    {
        target = new { snapshotId = 7, nodeId = 9 },
    });

    Assert.Equal(ProtocolMethods.GetBindings, endpoint.LastMethod);
    Assert.Equal(7, endpoint.LastParams.GetProperty("target").GetProperty("snapshotId").GetInt32());
    Assert.Contains("\"bindings\":[]", result, StringComparison.Ordinal);
}
```

Adapt the fixture names to the existing `InspectorServerTests` helpers, preserving the assertions.

- [ ] **Step 2: Run the focused test and verify RED**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~InspectorServerTests&Name~Bindings"
```

Expected: MCP reports that `bindings` is not a registered tool.

- [ ] **Step 3: Add the tool method**

Add beside `Styles`:

```csharp
[McpServerTool(Name = "bindings")]
[Description(
    "Explains every active binding on a node together with DataContext origin, templated parent, " +
    "and control/data template identity. Read-only and capability-gated; unavailable facts are " +
    "returned as explicit diagnostic gaps.")]
public Task<string> Bindings(
    [Description("Exact node reference or locator.")] TargetDto target,
    CancellationToken cancellationToken = default)
    => ToolCall.CallAsync(
        _session,
        ProtocolMethods.GetBindings,
        new TargetRequest { Target = ToolCall.ValidateTarget(target) },
        cancellationToken);
```

- [ ] **Step 4: Run the focused test and verify GREEN**

Run the command from Step 2. Expected: PASS.

- [ ] **Step 5: Commit the server slice**

```powershell
git add src/XamlMcp.Server/Tools/InspectionTools.cs tests/XamlMcp.Tests/Hosting/InspectorServerTests.cs
git commit -m "feat: expose bindings MCP tool"
```

### Task 3: Avalonia Tier-S expression adapter

**Files:**
- Create: `src/XamlMcp.Avalonia/Compat/BindingDiagnosticsCompat.cs`
- Modify: `src/XamlMcp.Avalonia/Compat/AvaloniaCompat.cs`
- Modify: `src/XamlMcp.Avalonia/Compat/CompatCapabilities.cs`
- Create: `tests/XamlMcp.Tests/Compat/BindingDiagnosticsCompatTests.cs`

**Interfaces:**
- Consumes: Tier P `BindingOperations.GetBindingExpressionBase`, an active `BindingExpressionBase`, and `AvaloniaObject`.
- Produces: `CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>> GetBindingInfo` and `CompatCapabilities.BindingDiagnostics`.

- [ ] **Step 1: Write failing Compat tests against real bindings**

Create a view model, converter, and bound `TextBlock`, then assert normalized runtime facts:

```csharp
[Fact]
public async Task Compat_Should_Normalize_Public_Runtime_Binding_Members()
{
    await HeadlessFixture.Dispatch(() =>
    {
        var target = new TextBlock { DataContext = new Person("Ada") };
        target.Bind(TextBlock.TextProperty, new Binding("Name") { Converter = UpperConverter.Instance });
        var expression = Assert.NotNull(
            BindingOperations.GetBindingExpressionBase(target, TextBlock.TextProperty));

        var member = BindingDiagnosticsCompat.ResolveGetBindingInfo();
        var info = member.Require()(expression);

        Assert.Equal("Name", info.Path);
        Assert.Equal(typeof(Person).FullName, info.SourceType);
        Assert.Equal(typeof(UpperConverter).FullName, info.ConverterType);
        Assert.Equal("ADA", info.CurrentValue);
        Assert.True(info.IsRunning);
        Assert.Equal("None", info.ErrorType);
    });
}
```

Add separate tests proving a missing source has `LeafSourceState == "null"`, a wrong path has a present leaf source plus unset leaf value, and a throwing converter has a present leaf value plus unset expression value. Add a reflection guard test that scans `BindingDiagnosticsCompat.cs` calls and rejects `BindingFlags.NonPublic` and field lookup.

- [ ] **Step 2: Run on Avalonia 11.3.18 and verify RED**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore -p:AvaloniaTestVersion=11.3.18 --filter "FullyQualifiedName~BindingDiagnosticsCompatTests"
```

Expected: compile failures for `BindingDiagnosticsCompat` and `AvaloniaBindingInfo`.

- [ ] **Step 3: Implement the one-time public-member probe**

Define the normalized record:

```csharp
public sealed record AvaloniaBindingInfo(
    string Kind,
    string TargetProperty,
    string? Path,
    string? FrameworkDescription,
    object? Source,
    string? SourceType,
    string? ConverterType,
    object? CurrentValue,
    bool CurrentValueIsUnset,
    bool IsRunning,
    string Priority,
    string ErrorType,
    string LeafSourceState,
    bool LeafValueIsUnset);
```

`ResolveGetBindingInfo()` must use public instance properties only. Require the Tier-S base properties `Description`, `ErrorType`, `IsRunning`, `Priority`, `TargetProperty`, and `GetValue`; treat concrete `Converter`, `LeafNode`, `SourceType`, leaf `Source`, and leaf `Value` as optional public properties. Normalize `AvaloniaProperty.UnsetValue` to the boolean flags. Use `SafeGet` so a throwing runtime getter yields a missing field rather than aborting the whole call.

Wire the member into `AvaloniaCompat`, include it in `Failures`, and set `BindingDiagnostics` true when all required members resolve. Optional concrete members create field gaps later and do not disable expression discovery.

- [ ] **Step 4: Run the Compat tests on both supported lines and verify GREEN**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore -p:AvaloniaTestVersion=11.3.18 --filter "FullyQualifiedName~BindingDiagnosticsCompatTests"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~BindingDiagnosticsCompatTests"
```

Expected: PASS on both lines.

- [ ] **Step 5: Commit the Avalonia Compat slice**

```powershell
git add src/XamlMcp.Avalonia/Compat/BindingDiagnosticsCompat.cs src/XamlMcp.Avalonia/Compat/AvaloniaCompat.cs src/XamlMcp.Avalonia/Compat/CompatCapabilities.cs tests/XamlMcp.Tests/Compat/BindingDiagnosticsCompatTests.cs
git commit -m "feat: inspect Avalonia binding expressions"
```

### Task 4: Avalonia combined diagnostics service and endpoint

**Files:**
- Create: `src/XamlMcp.Avalonia/Values/BindingDiagnosticsService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs`
- Create: `tests/XamlMcp.Tests/Values/BindingDiagnosticsServiceTests.cs`
- Modify: `tests/XamlMcp.Tests/InspectorServiceTests.cs`

**Interfaces:**
- Consumes: `NodeRegistry`, `AvaloniaCompat.GetBindingInfo`, `AvaloniaPropertyCollection.CollectAll`, and `NodeRef`.
- Produces: `BindingDiagnosticsService.GetBindings(NodeRef) : BindingsResult` and enabled `getBindings` endpoint routing when the Compat probe succeeds.

- [ ] **Step 1: Write failing service tests for the full answer**

Build real rooted controls and snapshot references. Write one test per behavior:

```csharp
[Fact]
public async Task GetBindings_Should_Classify_Path_Source_And_Converter_Failures_Distinctly()
{
    var result = await BindingFixture.RunAsync(root =>
    {
        root.Children.Add(BoundText("Wrong", new Binding("Missing")));
        root.Children.Add(BoundText("Source", new Binding("Name") { Source = null }));
        root.Children.Add(BoundText("Converter", new Binding("Name") { Converter = ThrowingConverter.Instance }));
    });

    Assert.Equal("path-error", Assert.Single(result["Wrong"].Bindings).Errors.Single().Category);
    Assert.Equal("missing-source", Assert.Single(result["Source"].Bindings).Errors.Single().Category);
    Assert.Equal("converter-error", Assert.Single(result["Converter"].Bindings).Errors.Single().Category);
}
```

Add independent tests for:

- healthy binding path/source/converter/current value/status;
- binding-level `mode` and raw-error gaps;
- local, inherited, and unset DataContext origins with a resolvable `InheritedFrom` node;
- templated parent reference;
- named `control`, `content`, `item`, and `header` template slots;
- a `ToString()` implementation that throws;
- no application mutation, checked with the existing fingerprint/change-digest helper.

- [ ] **Step 2: Run the service tests and verify RED**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~BindingDiagnosticsServiceTests"
```

Expected: compile failure for the missing service.

- [ ] **Step 3: Implement the Avalonia service**

Use this public entry point:

```csharp
public sealed class BindingDiagnosticsService(
    NodeRegistry nodes,
    CompatMember<Func<BindingExpressionBase, AvaloniaBindingInfo>> bindingInfo)
{
    public BindingsResult GetBindings(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);
        var bindings = AvaloniaPropertyCollection.CollectAll(node)
            .Select(property => (property, expression: BindingOperations.GetBindingExpressionBase(node, property)))
            .Where(pair => pair.expression is not null)
            .Select(pair => ToDto(node, pair.property, bindingInfo.Require()(pair.expression!)))
            .OrderBy(binding => binding.TargetProperty, StringComparer.Ordinal)
            .ToArray();

        var dataContext = GetDataContext(node);
        var template = GetTemplate(node);
        var gaps = bindings.SelectMany(binding => binding.Gaps).Distinct().ToArray();
        return new(bindings, dataContext, template, gaps.Length > 0, gaps);
    }
}
```

Encode `Source` and `CurrentValue` with `ValueCodec.Encode`. Register DataContext origin and templated-parent nodes with the existing registry. Map the derived error states exactly as documented in the design. Template summaries use a guarded helper that returns `<TypeName in ToString()>` on failure.

- [ ] **Step 4: Run service tests and verify GREEN**

Run the command from Step 2. Expected: PASS.

- [ ] **Step 5: Write failing endpoint routing and capability tests**

Extend `InspectorServiceTests` method/capability dictionaries with `getBindings`/`bindings`, assert target locators are resolved, and force `BindingDiagnostics` false through the existing Compat test helper to assert `UnsupportedCapability`.

- [ ] **Step 6: Run endpoint tests and verify RED**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~InspectorServiceTests"
```

Expected: the endpoint lacks the route/capability.

- [ ] **Step 7: Add the endpoint route and capability**

Construct `_bindings = new BindingDiagnosticsService(nodes, _compat.GetBindingInfo)` and add:

```csharp
[ProtocolMethods.GetBindings] = compatCapabilities.BindingDiagnostics
    ? new("bindings", true, (request, ct) => RunOnUiThread<object?>(
        () => _bindings.GetBindings(
            _tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)), ct))
    : Disabled("bindings"),
```

- [ ] **Step 8: Run endpoint tests and both Avalonia matrices**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~InspectorServiceTests|FullyQualifiedName~BindingDiagnosticsServiceTests"
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0 --filter "FullyQualifiedName~InspectorServiceTests|FullyQualifiedName~BindingDiagnosticsServiceTests"
```

Expected: PASS.

- [ ] **Step 9: Commit the Avalonia service slice**

```powershell
git add src/XamlMcp.Avalonia/Values/BindingDiagnosticsService.cs src/XamlMcp.Avalonia/InspectorService.cs tests/XamlMcp.Tests/Values/BindingDiagnosticsServiceTests.cs tests/XamlMcp.Tests/InspectorServiceTests.cs
git commit -m "feat: add Avalonia binding diagnostics"
```

### Task 5: WPF complete diagnostics service and endpoint

**Files:**
- Create: `src/XamlMcp.Wpf/Values/WpfBindingDiagnosticsService.cs`
- Modify: `src/XamlMcp.Wpf/WpfInspectorEndpoint.cs`
- Create: `tests/XamlMcp.Wpf.Tests/Values/WpfBindingDiagnosticsServiceTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs`

**Interfaces:**
- Consumes: `WpfNodeRegistry`, `WpfPropertyCatalog.Collect`, `BindingOperations.GetBindingExpressionBase`, and `NodeRef`.
- Produces: `WpfBindingDiagnosticsService.GetBindings(NodeRef) : BindingsResult` and enabled WPF `getBindings` routing.

- [ ] **Step 1: Write failing WPF service tests**

Use `WpfStaFixture` and real dependency properties. Cover healthy `Binding`, `PathError`, missing `DataContext`, throwing converter, validation errors, local/inherited DataContext, templated parent, control template, content template, and item template.

Pin the core mapping:

```csharp
[Theory]
[InlineData(BindingStatus.PathError, "path-error")]
[InlineData(BindingStatus.UpdateTargetError, "update-target-error")]
[InlineData(BindingStatus.UpdateSourceError, "update-source-error")]
[InlineData(BindingStatus.AsyncRequestPending, "pending")]
[InlineData(BindingStatus.Detached, "detached")]
public void Status_Should_Map_To_Stable_Wire_Value(BindingStatus input, string expected)
    => Assert.Equal(expected, WpfBindingDiagnosticsService.StatusText(input));
```

Add `MultiBinding` and `PriorityBinding` tests that retain parent status/current value and return recursive child nodes with their individual path/mode/converter declarations.

- [ ] **Step 2: Run the WPF service tests and verify RED**

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --no-restore --filter "FullyQualifiedName~WpfBindingDiagnosticsServiceTests"
```

Expected: compile failure for the missing service.

- [ ] **Step 3: Implement the WPF service**

Use this public entry point:

```csharp
public sealed class WpfBindingDiagnosticsService(WpfNodeRegistry nodes)
{
    public BindingsResult GetBindings(NodeRef nodeRef)
    {
        var node = nodes.Resolve(nodeRef);
        var bindings = WpfPropertyCatalog.Collect(node)
            .Select(entry => (entry, expression: BindingOperations.GetBindingExpressionBase(node, entry.Property)))
            .Where(pair => pair.expression is not null)
            .Select(pair => ToDto(node, pair.entry, pair.expression!))
            .OrderBy(binding => binding.TargetProperty, StringComparer.Ordinal)
            .ToArray();
        return new(bindings, GetDataContext(node), GetTemplate(node),
            bindings.Any(binding => binding.Gaps.Count > 0),
            bindings.SelectMany(binding => binding.Gaps).Distinct().ToArray());
    }

    internal static string StatusText(BindingStatus status) => status switch
    {
        BindingStatus.Active => "active",
        BindingStatus.Inactive or BindingStatus.Unattached => "inactive",
        BindingStatus.PathError => "path-error",
        BindingStatus.UpdateTargetError => "update-target-error",
        BindingStatus.UpdateSourceError => "update-source-error",
        BindingStatus.AsyncRequestPending => "pending",
        BindingStatus.Detached => "detached",
        _ => "unknown",
    };
}
```

For simple `BindingExpression`, read `ParentBinding.Path.Path`, `Mode`, `Converter`, `DataItem`, `ResolvedSource`, `Status`, `ValidationErrors`, and `node.GetValue(property)`. Classify `PathError` with null/disconnected data as `missing-source`; otherwise use `path-error`. Classify an `UpdateTargetError` with a converter as `converter-error`. Encode WPF values with `WpfValueCodec.Encode`. For `MultiBindingExpression` and `PriorityBindingExpression`, create a composite parent and recursively project each public child binding declaration.

Use `DependencyPropertyHelper.GetValueSource(node, FrameworkElement.DataContextProperty).BaseValueSource` plus the logical-parent chain to locate an inherited origin. Use public template properties and register returned nodes.

- [ ] **Step 4: Run WPF service tests and verify GREEN**

Run the command from Step 2. Expected: PASS.

- [ ] **Step 5: Write failing endpoint tests, then add the route**

Add `bindings` to the exact capability key assertion and call `getBindings` through a tree-issued ref. Add `_bindings = new WpfBindingDiagnosticsService(nodes)` and:

```csharp
[ProtocolMethods.GetBindings] = Enabled("bindings", (request, cancellationToken) =>
    _dispatcher.RunAsync<object?>(
        () => _bindings.GetBindings(
            _tree.Resolve(JsonRpcParams.Deserialize<TargetRequest>(request).Target)),
        cancellationToken: cancellationToken)),
```

Run:

```powershell
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --no-restore --filter "FullyQualifiedName~WpfInspectorEndpointTests|FullyQualifiedName~WpfBindingDiagnosticsServiceTests"
```

Expected after implementation: PASS.

- [ ] **Step 6: Commit the WPF slice**

```powershell
git add src/XamlMcp.Wpf/Values/WpfBindingDiagnosticsService.cs src/XamlMcp.Wpf/WpfInspectorEndpoint.cs tests/XamlMcp.Wpf.Tests/Values/WpfBindingDiagnosticsServiceTests.cs tests/XamlMcp.Wpf.Tests/Endpoint/WpfInspectorEndpointTests.cs
git commit -m "feat: add WPF binding diagnostics"
```

### Task 6: Explicit WinUI and MAUI capability gaps

**Files:**
- Modify: `src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs`
- Modify: `src/XamlMcp.Maui/MauiInspectorEndpoint.cs`
- Modify: `tests/XamlMcp.WinUI.Tests/Values/WinUiPropertyServiceTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs`

**Interfaces:**
- Consumes: `ProtocolMethods.GetBindings`.
- Produces: known disabled `bindings` routes with capability value false and typed `UnsupportedCapability` calls.

- [ ] **Step 1: Write failing disabled-route tests**

For each endpoint:

```csharp
Assert.False(endpoint.BuildCapabilities().Tools["bindings"]);
var error = await Assert.ThrowsAsync<InspectorRpcException>(() => endpoint.HandleAsync(
    new JsonRpcRequest { Method = ProtocolMethods.GetBindings }, CancellationToken.None));
Assert.Equal(InspectorErrorCode.UnsupportedCapability, error.Code);
Assert.Contains("bindings", error.Message, StringComparison.Ordinal);
```

- [ ] **Step 2: Run both focused suites and verify RED**

```powershell
dotnet test tests/XamlMcp.WinUI.Tests/XamlMcp.WinUI.Tests.csproj --no-restore --filter "Name~Bindings"
dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj --no-restore --filter "Name~Bindings"
```

Expected: capability key missing or method-not-found.

- [ ] **Step 3: Register disabled routes**

Add to WinUI's method dictionary:

```csharp
[ProtocolMethods.GetBindings] = Disabled("bindings"),
```

Add to MAUI's descriptor list:

```csharp
DisabledRoute("bindings", ProtocolMethods.GetBindings),
```

- [ ] **Step 4: Run both focused suites and verify GREEN**

Run the commands from Step 2. Expected: PASS.

- [ ] **Step 5: Commit the capability-gap slice**

```powershell
git add src/XamlMcp.WinUI/WinUiInspectorEndpoint.cs src/XamlMcp.Maui/MauiInspectorEndpoint.cs tests/XamlMcp.WinUI.Tests/Values/WinUiPropertyServiceTests.cs tests/XamlMcp.Maui.Tests/Endpoint/MauiInspectorEndpointTests.cs
git commit -m "feat: report binding diagnostic capability gaps"
```

### Task 7: Real MCP coverage, documentation, and milestone verification

**Files:**
- Modify: `samples/SampleApp/MainWindow.axaml.cs`
- Modify: `samples/WpfSampleApp/MainWindow.xaml.cs`
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs`
- Modify: `tests/XamlMcp.Wpf.Tests/Live/LiveWpfMcpTests.cs`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/roadmap.md`

**Interfaces:**
- Consumes: the `bindings` MCP tool and sample controls with deterministic binding failures.
- Produces: live evidence for healthy, missing-source, wrong-path, and converter-failure answers on Avalonia and WPF; verified documentation.

- [ ] **Step 1: Add failing live MCP tests before sample controls**

Add one test per framework that searches stable automation IDs, calls `bindings`, and asserts distinct categories:

```csharp
var wrongPath = await fixture.CallToolAsync("bindings", new
{
    target = new { automationId = "binding-wrong-path" },
});
var missingSource = await fixture.CallToolAsync("bindings", new
{
    target = new { automationId = "binding-missing-source" },
});
var converter = await fixture.CallToolAsync("bindings", new
{
    target = new { automationId = "binding-converter-error" },
});

Assert.Contains("path-error", wrongPath, StringComparison.Ordinal);
Assert.Contains("missing-source", missingSource, StringComparison.Ordinal);
Assert.Contains("converter-error", converter, StringComparison.Ordinal);
```

- [ ] **Step 2: Run live tests and verify RED**

```powershell
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj --no-restore --filter "FullyQualifiedName~LiveMcpTests&Name~Bindings"
dotnet test tests/XamlMcp.Wpf.Tests/XamlMcp.Wpf.Tests.csproj --no-restore --filter "FullyQualifiedName~LiveWpfMcpTests&Name~Bindings"
```

Expected: search cannot find the new sample controls.

- [ ] **Step 3: Add deterministic sample binding diagnostics**

Add four named/automation-id controls to each sample: healthy `Name`, wrong `MissingProperty`, an explicit null source, and a throwing converter. Keep the controls read-only and visually unobtrusive. Define the converter as a private nested type whose `Convert` throws `InvalidOperationException("sample converter failure")` and whose reverse conversion returns the framework's do-nothing sentinel.

- [ ] **Step 4: Run live tests and verify GREEN**

Run the commands from Step 2. Expected: PASS.

- [ ] **Step 5: Update the feature matrix and roadmap**

Add a `bindings` row:

```markdown
| `bindings` | Limited: mode and raw exception text unavailable | Supported | Unsupported | Unsupported |
```

Add Avalonia and WPF constraint bullets explaining the verified behavior. Change M26 status from `not started` to `complete` only after all verification commands pass, and record the implemented gaps in the milestone text without widening scope.

- [ ] **Step 6: Run formatting and the complete relevant matrix**

```powershell
dotnet format XamlMcp.slnx --no-restore --verify-no-changes
dotnet test XamlMcp.slnx --no-restore
dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -p:AvaloniaTestVersion=12.1.0
git diff --check
```

Expected: all tests pass, formatting reports no changes, and `git diff --check` is silent.

- [ ] **Step 7: Audit every M26 exit criterion**

Confirm with direct evidence:

- MCP tool listing and forwarding tests prove `bindings` is visible and accepts M24 targets.
- Avalonia and WPF service/live tests prove healthy, wrong-path, missing-source, and converter-failure results.
- both Avalonia version runs prove compatibility;
- service tests prove DataContext and template facts;
- WinUI/MAUI endpoint tests prove typed gaps;
- capability dictionaries and feature matrix agree;
- `git status --short` shows only intended M26 files plus the preserved unrelated M24 changes.

- [ ] **Step 8: Commit the integration and docs slice**

```powershell
git add samples/SampleApp/MainWindow.axaml.cs samples/WpfSampleApp/MainWindow.xaml.cs tests/XamlMcp.Tests/EndToEnd/LiveMcpTests.cs tests/XamlMcp.Wpf.Tests/Live/LiveWpfMcpTests.cs docs/framework-feature-matrix.md docs/roadmap.md
git commit -m "feat: complete M26 binding diagnostics"
```
