# M1 — Scaffold, Protocol, JSON-RPC framing: Implementation Plan
> Historical record - written before the M5.5 rename to XamlMcp; names herein are pre-rename.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Solution scaffold, the `Protocol` library (core DTOs + serialization defaults), and the hardened LSP-style JSON-RPC framing layer with loopback + malformed-frame tests, ending with three packable package skeletons.

**Architecture:** `Protocol` (net8.0, zero dependencies) holds DTOs, the STJ serialization profile, `Content-Length` framing, and a minimal JSON-RPC connection with pre-auth gating hooks. `Agent` (net8.0) and `Mcp` (net10.0 exe) are compilable, packable skeletons that later milestones fill. Tests (net10.0, xunit) cover DTO round-trips, framing limits, and a full loopback request/response cycle.

**Tech Stack:** .NET SDK 10.0.301 (installed), C# `latest`, System.Text.Json (inbox), xunit + Microsoft.NET.Test.Sdk.

**Execution mode (roadmap M1 = mixed):** Task 1–2 `[subagent]`, Task 3–6 `[inline]`.

## Global Constraints

- TFMs: `Protocol`/`Agent` = `net8.0`; `Mcp` = `net10.0`; tests = `net10.0`. (Design §5.2/§5.4.)
- `Protocol` and `Agent` have **zero third-party package dependencies** (design §3); the test project may use xunit.
- Style: [docs/coding-guidelines.md](../coding-guidelines.md) — `_camelCase` fields, Allman braces, `var`, no `#region`, XML docs on all public members, sentence-style test names (`Reading_A_Frame_Should_Return_Body_Bytes`).
- Build settings (guidelines): `Nullable=enable`, `LangVersion=latest`, `TreatWarningsAsErrors` in Release, `GenerateDocumentationFile=true` for `src/` projects.
- Framing limits (design §4): pre-auth frame cap **8192 bytes**, post-auth cap **1 MiB**, header section cap **1024 bytes**. Oversized declared length must fail **before** body allocation/read.
- Typed error codes (design §7/§4) live in `InspectorErrorCode` with fixed integer values; JSON-RPC reserved codes (−32700, −32600, −32601) are used only for protocol-level failures.
- Commits: conventional prefixes, no AI attribution of any kind, each commit compiles and its tests pass.

---

### Task 1: Solution scaffold `[subagent]`

**Files:**
- Create: `AvaloniaAiInspector.sln` (via `dotnet new sln` + `dotnet sln add`)
- Create: `Directory.Build.props`
- Create: `src/AvaloniaAiInspector.Protocol/AvaloniaAiInspector.Protocol.csproj`
- Create: `src/AvaloniaAiInspector.Agent/AvaloniaAiInspector.Agent.csproj`
- Create: `src/AvaloniaAiInspector.Mcp/AvaloniaAiInspector.Mcp.csproj`
- Create: `src/AvaloniaAiInspector.Mcp/Program.cs`
- Create: `tests/AvaloniaAiInspector.Tests/AvaloniaAiInspector.Tests.csproj`
- Create: `tests/AvaloniaAiInspector.Tests/SmokeTests.cs`

**Interfaces:**
- Consumes: nothing (first task).
- Produces: the solution + project layout every later task compiles into; `Directory.Build.props` settings all later code inherits.

- [x] **Step 1: Create solution and Directory.Build.props**

`Directory.Build.props` (repo root):

```xml
<Project>
  <PropertyGroup>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <TreatWarningsAsErrors Condition="'$(Configuration)' == 'Release'">true</TreatWarningsAsErrors>
    <Authors>Rahul TR</Authors>
    <Product>AvaloniaAiInspector</Product>
    <RepositoryType>git</RepositoryType>
    <Version>0.1.0-dev</Version>
  </PropertyGroup>
</Project>
```

Run:
```powershell
dotnet new sln -n AvaloniaAiInspector
```

- [x] **Step 2: Create the three src projects**

`src/AvaloniaAiInspector.Protocol/AvaloniaAiInspector.Protocol.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <IsPackable>true</IsPackable>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <Description>Shared JSON-RPC contract (DTOs, framing) for AvaloniaAiInspector. No Avalonia dependency.</Description>
  </PropertyGroup>
</Project>
```

`src/AvaloniaAiInspector.Agent/AvaloniaAiInspector.Agent.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <IsPackable>true</IsPackable>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <Description>In-process inspection agent for Avalonia apps. Add and call AttachAiInspector().</Description>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\AvaloniaAiInspector.Protocol\AvaloniaAiInspector.Protocol.csproj" />
  </ItemGroup>
</Project>
```

`src/AvaloniaAiInspector.Mcp/AvaloniaAiInspector.Mcp.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <IsPackable>true</IsPackable>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
    <Description>Stdio MCP server exposing AvaloniaAiInspector agents to AI clients.</Description>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\AvaloniaAiInspector.Protocol\AvaloniaAiInspector.Protocol.csproj" />
  </ItemGroup>
</Project>
```

`src/AvaloniaAiInspector.Mcp/Program.cs`:

```csharp
// Placeholder host; the real MCP server arrives in M8 (docs/roadmap.md).
Console.Error.WriteLine("AvaloniaAiInspector.Mcp skeleton - MCP host lands in milestone M8.");
return 1;
```

- [x] **Step 3: Create the test project with one smoke test**

`tests/AvaloniaAiInspector.Tests/AvaloniaAiInspector.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <IsPackable>false</IsPackable>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.13.0" />
    <PackageReference Include="xunit" Version="2.9.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="3.0.2" PrivateAssets="all" />
  </ItemGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\AvaloniaAiInspector.Protocol\AvaloniaAiInspector.Protocol.csproj" />
  </ItemGroup>
</Project>
```

`tests/AvaloniaAiInspector.Tests/SmokeTests.cs`:

```csharp
using Xunit;

namespace AvaloniaAiInspector.Tests;

public class SmokeTests
{
    [Fact]
    public void Test_Project_Should_Build_And_Run()
    {
        Assert.True(true);
    }
}
```

Add all projects to the solution:
```powershell
dotnet sln add src/AvaloniaAiInspector.Protocol src/AvaloniaAiInspector.Agent src/AvaloniaAiInspector.Mcp tests/AvaloniaAiInspector.Tests
```

- [x] **Step 4: Verify build, tests, pack**

Run:
```powershell
dotnet build
dotnet test
dotnet pack src/AvaloniaAiInspector.Protocol src/AvaloniaAiInspector.Agent src/AvaloniaAiInspector.Mcp -c Release
```
Expected: build succeeds; 1 test passes; three `.nupkg` files under `src/*/bin/Release/`.

- [x] **Step 5: Commit**

```powershell
git add -A
git commit -m "feat: solution scaffold - Protocol/Agent/Mcp skeletons + test project"
```

---

### Task 2: Protocol DTOs + serialization profile `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Protocol/NodeRef.cs`
- Create: `src/AvaloniaAiInspector.Protocol/ValueDto.cs`
- Create: `src/AvaloniaAiInspector.Protocol/TreeDtos.cs`
- Create: `src/AvaloniaAiInspector.Protocol/PropertyDtos.cs`
- Create: `src/AvaloniaAiInspector.Protocol/CapabilitiesDto.cs`
- Create: `src/AvaloniaAiInspector.Protocol/InspectorErrorCode.cs`
- Create: `src/AvaloniaAiInspector.Protocol/InspectorJson.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Protocol/DtoSerializationTests.cs`

**Interfaces:**
- Consumes: Task 1 project layout.
- Produces: `NodeRef(long SnapshotId, int NodeId)`; `ValueDto(ValueKind Kind, string? Text, string? TypeName, string? Summary, bool Truncated)`; `TreeNodeDto`, `TreeResult`, `SearchResult`; `PropertyInfoDto`, `SetPropResult`; `CapabilitiesDto`; `AuthenticateRequest/AuthenticateResult`; `InspectorErrorCode` (fixed ints) + `InspectorErrorCodeNames.Name(code)`; `InspectorJson.Options` — the single `JsonSerializerOptions` every later task serializes with.

- [x] **Step 1: Write failing serialization tests**

`tests/AvaloniaAiInspector.Tests/Protocol/DtoSerializationTests.cs`:

```csharp
using System.Text.Json;
using AvaloniaAiInspector.Protocol;
using Xunit;

namespace AvaloniaAiInspector.Tests.Protocol;

public class DtoSerializationTests
{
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
```

- [x] **Step 2: Run tests to verify they fail**

Run: `dotnet test --filter "FullyQualifiedName~DtoSerializationTests"`
Expected: FAIL — compilation errors (types not defined).

- [x] **Step 3: Implement the DTOs**

`src/AvaloniaAiInspector.Protocol/NodeRef.cs`:

```csharp
namespace AvaloniaAiInspector.Protocol;

/// <summary>
/// Reference to a tree node: the snapshot it was issued in plus its id.
/// Every node-scoped RPC takes one; a mismatched snapshot is rejected as stale (design §6).
/// </summary>
public readonly record struct NodeRef(long SnapshotId, int NodeId);
```

`src/AvaloniaAiInspector.Protocol/ValueDto.cs`:

```csharp
namespace AvaloniaAiInspector.Protocol;

/// <summary>Kind discriminator for <see cref="ValueDto"/> (design §7.1).</summary>
public enum ValueKind
{
    /// <summary>The value is null.</summary>
    Null,
    /// <summary>A boolean.</summary>
    Boolean,
    /// <summary>Any numeric type.</summary>
    Number,
    /// <summary>A string.</summary>
    String,
    /// <summary>An enum value; <see cref="ValueDto.Text"/> is the member name.</summary>
    Enum,
    /// <summary>A color; text is the hex form.</summary>
    Color,
    /// <summary>A brush; summary describes color/opacity.</summary>
    Brush,
    /// <summary>An Avalonia Thickness.</summary>
    Thickness,
    /// <summary>An Avalonia Rect.</summary>
    Rect,
    /// <summary>An Avalonia Point.</summary>
    Point,
    /// <summary>A binding expression (read-only on the wire).</summary>
    Binding,
    /// <summary>A template (read-only on the wire).</summary>
    Template,
    /// <summary>A reference to another control; resolve via search.</summary>
    ControlRef,
    /// <summary>A collection; summary carries count and first items.</summary>
    Collection,
    /// <summary>Any other object; summary only.</summary>
    Complex,
    /// <summary>Marker for set-prop: clear the local value (ClearValue).</summary>
    Unset,
}

/// <summary>
/// Bounded, depth-1 wire representation of an Avalonia value (design §7.1).
/// Nested objects become summaries, never graphs.
/// </summary>
public sealed record ValueDto(
    ValueKind Kind,
    string? Text,
    string? TypeName,
    string? Summary,
    bool Truncated);
```

`src/AvaloniaAiInspector.Protocol/TreeDtos.cs`:

```csharp
namespace AvaloniaAiInspector.Protocol;

/// <summary>One node in a tree or search response (design §7/§8.1).</summary>
public sealed record TreeNodeDto(
    int NodeId,
    string Type,
    string? Name,
    int ChildCount,
    IReadOnlyDictionary<string, string>? KeyProps,
    IReadOnlyList<TreeNodeDto>? Children);

/// <summary>Result of the tree RPC; ids are valid for <paramref name="SnapshotId"/> only.</summary>
public sealed record TreeResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Roots,
    bool Truncated,
    int TotalNodes);

/// <summary>Result of the search RPC with paging metadata (design §8.1).</summary>
public sealed record SearchResult(
    long SnapshotId,
    IReadOnlyList<TreeNodeDto> Matches,
    int TotalMatches,
    int Offset,
    bool Truncated);
```

`src/AvaloniaAiInspector.Protocol/PropertyDtos.cs`:

```csharp
namespace AvaloniaAiInspector.Protocol;

/// <summary>One property row in a props response (design §7.1: identity is owner type + name).</summary>
public sealed record PropertyInfoDto(
    string OwnerType,
    string Name,
    string PropertyType,
    ValueDto Value,
    string Priority,
    bool IsReadOnly);

/// <summary>Result of set-prop: the effective value after the write and its new priority.</summary>
public sealed record SetPropResult(ValueDto EffectiveValue, string NewPriority);
```

`src/AvaloniaAiInspector.Protocol/CapabilitiesDto.cs`:

```csharp
namespace AvaloniaAiInspector.Protocol;

/// <summary>Agent self-description with per-tool capability flags (design §5.3).</summary>
public sealed record CapabilitiesDto(
    string Product,
    string ProductVersion,
    string AvaloniaVersion,
    IReadOnlyDictionary<string, bool> Tools);

/// <summary>First call on every connection (design §9): the per-launch token from the discovery file.</summary>
public sealed record AuthenticateRequest(string Token);

/// <summary>Successful authentication response.</summary>
public sealed record AuthenticateResult(CapabilitiesDto Capabilities);
```

`src/AvaloniaAiInspector.Protocol/InspectorErrorCode.cs`:

```csharp
namespace AvaloniaAiInspector.Protocol;

/// <summary>
/// Application-level JSON-RPC error codes (design §4/§6/§7.1).
/// Values are wire contract - never renumber.
/// </summary>
public enum InspectorErrorCode
{
    /// <summary>Request's snapshotId is not the current snapshot - re-query.</summary>
    StaleSnapshot = 1001,
    /// <summary>Node was collected or detached - re-query.</summary>
    StaleNode = 1002,
    /// <summary>UI thread did not accept the operation in time; nothing mutated.</summary>
    AppUnresponsive = 1003,
    /// <summary>Operation timed out after it started; the mutation may still apply.</summary>
    OutcomeIndeterminate = 1004,
    /// <summary>Response would exceed the transport cap.</summary>
    TooLarge = 1005,
    /// <summary>Value kind has no mutation codec.</summary>
    NotSettable = 1006,
    /// <summary>Command's CanExecute returned false.</summary>
    CannotExecute = 1007,
    /// <summary>Node has several command slots; the request must select one.</summary>
    AmbiguousCommand = 1008,
    /// <summary>Connection has not authenticated; it will be closed.</summary>
    Unauthenticated = 1009,
    /// <summary>Search query is outside the supported subset.</summary>
    InvalidQuery = 1010,
}

/// <summary>Canonical kebab-case names for <see cref="InspectorErrorCode"/> values.</summary>
public static class InspectorErrorCodeNames
{
    /// <summary>Returns the kebab-case wire name for <paramref name="code"/>.</summary>
    public static string Name(InspectorErrorCode code) => code switch
    {
        InspectorErrorCode.StaleSnapshot => "stale-snapshot",
        InspectorErrorCode.StaleNode => "stale-node",
        InspectorErrorCode.AppUnresponsive => "app-unresponsive",
        InspectorErrorCode.OutcomeIndeterminate => "outcome-indeterminate",
        InspectorErrorCode.TooLarge => "too-large",
        InspectorErrorCode.NotSettable => "not-settable",
        InspectorErrorCode.CannotExecute => "cannot-execute",
        InspectorErrorCode.AmbiguousCommand => "ambiguous-command",
        InspectorErrorCode.Unauthenticated => "unauthenticated",
        InspectorErrorCode.InvalidQuery => "invalid-query",
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, null),
    };
}
```

`src/AvaloniaAiInspector.Protocol/InspectorJson.cs`:

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AvaloniaAiInspector.Protocol;

/// <summary>The single serialization profile for the wire (camelCase, string enums, nulls omitted).</summary>
public static class InspectorJson
{
    /// <summary>Shared, immutable options; use for every protocol (de)serialization.</summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
```

- [x] **Step 4: Run tests to verify they pass**

Run: `dotnet test --filter "FullyQualifiedName~DtoSerializationTests"`
Expected: 5 tests PASS.

- [x] **Step 5: Commit**

```powershell
git add src/AvaloniaAiInspector.Protocol tests
git commit -m "feat(protocol): core DTOs, typed error codes, serialization profile"
```

---

### Task 3: Frame writer + reader happy path `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Protocol/Framing/FramingException.cs`
- Create: `src/AvaloniaAiInspector.Protocol/Framing/FrameWriter.cs`
- Create: `src/AvaloniaAiInspector.Protocol/Framing/FrameReader.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Framing/FrameRoundTripTests.cs`

**Interfaces:**
- Consumes: Task 1 layout.
- Produces: `FrameWriter(Stream)` with `Task WriteFrameAsync(ReadOnlyMemory<byte>, CancellationToken)`; `FrameReader(Stream, Func<int> maxFrameBytes)` with `Task<byte[]?> ReadFrameAsync(CancellationToken)` (null at clean EOF); `FramingException` hierarchy (`MalformedFrameException`, `FrameTooLargeException`). Task 4 extends the reader's failure paths; Task 5 builds the connection on both.

Wire format: `Content-Length: <int>\r\n\r\n<body bytes>` — exactly one header, ASCII, matching the design §4 framing.

- [x] **Step 1: Write failing round-trip tests** — `FrameRoundTripTests` with cases: single frame round-trips via `MemoryStream`; two frames back-to-back read in order; empty stream returns `null`; body is the exact bytes written (UTF-8 JSON sample).
- [x] **Step 2: Run to verify failure** — `dotnet test --filter "FullyQualifiedName~FrameRoundTripTests"` fails to compile.
- [x] **Step 3: Implement `FrameWriter`/`FrameReader`** — writer emits header + body with a single `WriteAsync` each; reader reads the header section byte-wise into a bounded buffer (cap 1024), parses `Content-Length`, reads exactly N body bytes.
- [x] **Step 4: Run to verify pass.**
- [x] **Step 5: Commit** — `feat(protocol): Content-Length frame writer/reader`.

### Task 4: Framing limits + malformed-frame handling `[inline]`

**Files:**
- Modify: `src/AvaloniaAiInspector.Protocol/Framing/FrameReader.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Framing/MalformedFrameTests.cs`

**Interfaces:**
- Consumes: Task 3 reader.
- Produces: the §11 malformed-frame guarantees — `FrameTooLargeException` thrown from the declared length alone (before any body read/allocation, asserted with a stream that throws if body bytes are requested); `MalformedFrameException` for non-numeric/negative/missing `Content-Length`, header section > 1024 bytes without terminator, and EOF mid-body; `ReadFrameAsync` honors its `CancellationToken` while blocked (read deadline).

Steps follow the same TDD cycle as Task 3 (failing tests → implement → green → commit `test(protocol): malformed-frame suite` + `feat(protocol): framing limits`).

### Task 5: JSON-RPC envelopes + connection with pre-auth gating `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Protocol/JsonRpc/JsonRpcMessages.cs` (request/response/error envelopes)
- Create: `src/AvaloniaAiInspector.Protocol/JsonRpc/InspectorRpcException.cs`
- Create: `src/AvaloniaAiInspector.Protocol/JsonRpc/JsonRpcConnection.cs`
- Test: `tests/AvaloniaAiInspector.Tests/JsonRpc/LoopbackTests.cs`

**Interfaces:**
- Consumes: Tasks 2–4 (`InspectorJson.Options`, frame reader/writer, error codes).
- Produces: `JsonRpcRequest/JsonRpcResponse/JsonRpcError` records; `InspectorRpcException(InspectorErrorCode, string)`; `JsonRpcConnection(Stream, Func<JsonRpcRequest, CancellationToken, Task<object?>> handler)` with `RunAsync(CancellationToken)`, `bool IsAuthenticated { get; set; }`, `PreAuthMaxFrameBytes = 8192`, `MaxFrameBytes = 1_048_576`. Behavior: unauthenticated connections accept only method `"authenticate"`; any other method gets error 1009 and the connection closes (design §9). Handler exceptions of type `InspectorRpcException` map to their code; JSON parse failures map to −32700 and close; unknown method NotImplemented is the handler's concern (M3).

Loopback tests over a paired in-memory duplex stream (anonymous pipe pair): echo round-trip; pre-auth non-authenticate call → 1009 + closed; after `IsAuthenticated = true` the same call succeeds; frame larger than 8 KiB pre-auth is rejected, same frame accepted post-auth.

Same TDD cycle; commit `feat(protocol): JSON-RPC connection with pre-auth gating`.

### Task 6: Milestone gates + closeout `[inline]`

- [x] Full suite: `dotnet test` — all green (26/26).
- [x] `dotnet pack` all three src projects (Release) — three `.nupkg` produced.
- [x] `/code-review` + `/codex-review` on the milestone diff (`8dec073..HEAD`); triaged above.
- [x] Update `CLAUDE.md`: build/test/pack commands, single-test filter syntax.
- [x] Update `docs/roadmap.md` status: M1 → `done (2026-07-16)`.
- [x] Tag: `git tag m1`.

## Review-gate triage (T6)

`/code-review` (8-angle, high effort) on `8dec073..HEAD`. **Fixed** (tests in `78e5d2e`, fixes in `010e9de`):

- Handler exceptions other than `InspectorRpcException` faulted `RunAsync` with no error frame (found independently by 3 angles) → catch-all now answers `-32603` and keeps serving; write failures close gracefully.
- `WhenWritingNull` dropped `result:null` and `id:null` from responses, violating JSON-RPC 2.0 → dedicated write-side envelopes with `JsonIgnoreCondition.Never`.
- `IsAuthenticated` was an unsynchronized bool read across threads → volatile backing field.
- Design §4's pre-auth read deadline was unimplemented → `PreAuthReadTimeout` (default 10 s).
- `RunAsync` disposed a stream it doesn't own → `leaveOpen` constructor option.
- Non-ASCII header bytes silently became `?` → typed `MalformedFrameException`.
- Per-frame 1 KiB header allocation → reused instance buffer; two writes per frame → single pooled write.
- Hand-rolled kebab-case switch → inbox `JsonNamingPolicy.KebabCaseLower`.
- `TreeResult` round-trip test didn't assert `KeyProps`/`Truncated`/`TotalNodes` → assertions added.

`/codex-review` on the same range returned FAIL with 1 HIGH + 5 MEDIUM. **Fixed** (tests `8ed90d1`, fixes `226dc12`): read-side `IOException`/`ObjectDisposedException` now close gracefully (HIGH); notifications (absent `id`) no longer receive responses; `jsonrpc != "2.0"` → `-32600`; a pre-auth frame that doesn't authenticate closes the connection (no unlimited token retries); pre-auth handler exceptions return a generic message; `JsonRpcResponse` documented as read-side-only. **Partially accepted:** exception details still cross the wire on *authenticated* sessions by design — they are the developer's own diagnostics on a token-authenticated, current-user-only channel, and the assistant needs them; full JSON-RPC request schema validation (id type checking, params shape) deferred — single consumer, revisit if a foreign client ever connects.

**Verify gate:** end-to-end run over a **real `NamedPipeServerStream`/`NamedPipeClientStream`** (not test doubles): authenticate handshake with `CapabilitiesDto`, multibyte echo, typed error with kebab `data.code`, clean server completion on client disconnect, wrong-token rejection + connection close — 6/6 PASS.

**Deferred with reasons:**

- Byte-at-a-time header reads (~29 awaited reads/frame): real cost over pipes but sub-2ms per frame vs. multi-second AI tool calls; fix belongs in M3 with the actual pipe host where it can be measured. Recorded as M3 note.
- Hardcoded `"authenticate"` pre-auth allowlist: single consumer (our agent), YAGNI until a second pre-auth method exists.
- `SerializeToElement` double conversion in error path: micro, cold path.
- Duplicated test-stream boilerplate across test files: cosmetic; consolidate when a fifth fake stream appears.
- `FrameReader._single` scratch-buffer concurrency: single-reader contract documented in XML docs instead (JsonRpcConnection serializes reads by construction).

## Self-review notes

- Spec coverage: roadmap M1 = scaffold ✔ (T1), Directory.Build.props ✔ (T1), Protocol DTO set per parenthetical (tree nodes, ValueDto, typed errors, refs) ✔ (T2), framing with §4 limits ✔ (T3–4), loopback + malformed suite ✔ (T4–5), three package skeletons ✔ (T1, T6). Input/screenshot/digest DTOs are deliberately deferred to their milestones (change-control: plans fold in what exists).
- The pre-auth *token validation* is M3; M1 ships the mechanism (`IsAuthenticated` gate + method allowlist + frame-size switch) that M3 plugs the token into.
