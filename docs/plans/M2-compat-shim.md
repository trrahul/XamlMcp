# M2 — Compat shim + capability flags: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Tier-S reflection-delegate layer (design §5.3) — input root per version fork, raw-event constructor factories, `ITopLevelImpl.Input` invoker, `GetValueStoreDiagnostic` style-frame reader — where every member resolves to a working delegate or a cleared capability flag, verified against **both** Avalonia 11.3.18 and 12.1.0.

**Architecture:** `Compat/` inside the Agent project. A `CompatMember<T>` holds either a resolved delegate or a failure reason; `AvaloniaCompat.Create()` probes the **loaded** Avalonia (assembly version of `AvaloniaObject`), resolves every member once, and exposes a `CompatCapabilities` snapshot for `GetCapabilities` (M3). Tests run under `HeadlessUnitTestSession` (framework-agnostic, works on both lines — deliberately NOT `Avalonia.Headless.XUnit`, whose test-framework dependency differs between 11.x/xunit2 and 12.x/xunit3), with the Avalonia version pivoted by an MSBuild property.

**Tech Stack:** Avalonia 11.3.18 (Agent's compile floor, open version range) / 12.1.0 (matrix); `Avalonia.Headless` + `Avalonia.Themes.Simple` in tests; reflection via cached `ConstructorInfo`/`PropertyInfo` (no expression-tree compilation — call rates are per-tool-call, not hot).

**Execution mode (roadmap M2 = inline):** all tasks inline.

## Global Constraints

- Agent compiles against the **lowest supported Avalonia** (`11.3.18`); at runtime the consumer app unifies upward (11.3.x or 12.x). Nothing in the Agent may require compile-time members that differ between the lines — differences live behind reflection in `Compat/`.
- Every Tier-S/U usage carries a comment naming the version fork it handles (coding-guidelines).
- A shim member that fails to resolve must produce a **flag + reason**, never a throw at resolution time; consumers get `InvalidOperationException` with the reason only if they call an unresolved member.
- Matrix gate: `dotnet test` (11.3.18) AND `dotnet test -p:AvaloniaTestVersion=12.1.0` both green before any commit that touches `Compat/`.
- All M1 constraints (style, TDD, commit hygiene) still apply.

---

### Task 1: Avalonia wiring + headless test session + version matrix `[inline]`

**Files:**
- Modify: `src/AvaloniaAiInspector.Agent/AvaloniaAiInspector.Agent.csproj` (add `<PackageReference Include="Avalonia" Version="11.3.18" />`)
- Modify: `tests/AvaloniaAiInspector.Tests/AvaloniaAiInspector.Tests.csproj` (pivot property + Headless/Themes packages + Agent project reference)
- Create: `tests/AvaloniaAiInspector.Tests/Compat/HeadlessFixture.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Compat/HeadlessSessionTests.cs`

**Interfaces:**
- Produces: `HeadlessFixture.Dispatch<T>(Func<T>)` — runs a func on the headless UI thread of a lazily-started shared `HeadlessUnitTestSession`; `HeadlessFixture.LoadedAvaloniaVersion` — `Version` of the loaded `Avalonia.Base`. Every later Compat test uses these.

Test csproj additions:

```xml
<PropertyGroup>
  <AvaloniaTestVersion Condition="'$(AvaloniaTestVersion)' == ''">11.3.18</AvaloniaTestVersion>
</PropertyGroup>
<ItemGroup>
  <PackageReference Include="Avalonia.Headless" Version="$(AvaloniaTestVersion)" />
  <PackageReference Include="Avalonia.Themes.Simple" Version="$(AvaloniaTestVersion)" />
  <ProjectReference Include="..\..\src\AvaloniaAiInspector.Agent\AvaloniaAiInspector.Agent.csproj" />
</ItemGroup>
```

`HeadlessFixture` (session shared per test run; `TestApp` uses `UseHeadless` + Simple theme so styled controls have applied frames):

```csharp
using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Simple;

namespace AvaloniaAiInspector.Tests.Compat;

public sealed class TestApp : Application
{
    public override void Initialize()
    {
        Styles.Add(new SimpleTheme());
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public static class HeadlessFixture
{
    private static readonly Lazy<HeadlessUnitTestSession> s_session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(TestApp)));

    public static Version LoadedAvaloniaVersion
        => typeof(AvaloniaObject).Assembly.GetName().Version!;

    public static Task<T> Dispatch<T>(Func<T> func)
        => s_session.Value.Dispatch(func, CancellationToken.None);
}
```

Steps: failing smoke test (`Dispatching_To_The_Headless_Session_Should_Run_On_A_UI_Thread` asserting a `Window` can be created+shown and `LoadedAvaloniaVersion.Major` matches the pivot) → wire csproj/fixture → green on `dotnet test` → green on `dotnet test -p:AvaloniaTestVersion=12.1.0` → commit `feat(agent): Avalonia dependency, headless test session, version matrix`.

### Task 2: Compat core — `CompatMember<T>`, `AvaloniaCompat`, `CompatCapabilities` `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Compat/CompatMember.cs`
- Create: `src/AvaloniaAiInspector.Agent/Compat/AvaloniaCompat.cs`
- Create: `src/AvaloniaAiInspector.Agent/Compat/CompatCapabilities.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Compat/CompatCoreTests.cs`

**Interfaces (produced):**

```csharp
public sealed class CompatMember<T> where T : class   // T is a delegate type
{
    public string Name { get; }
    public bool IsResolved { get; }
    public string? FailureReason { get; }
    public T Require();           // the delegate, or InvalidOperationException naming FailureReason
    public T? OrNull();
    public static CompatMember<T> Resolved(string name, T value);
    public static CompatMember<T> Failed(string name, string reason);
    public static CompatMember<T> Probe(string name, Func<T> factory); // catches, captures reason
}

public sealed class AvaloniaCompat        // created once per attach
{
    public static AvaloniaCompat Create();
    public Version AvaloniaVersion { get; }
    // members added by Tasks 3-4
    public CompatCapabilities Capabilities { get; }   // snapshot of all member flags + reasons
}

public sealed record CompatCapabilities(
    string AvaloniaVersion,
    bool RawInput,                 // all of Task 3 resolved
    bool StyleDiagnostics,         // all of Task 4 resolved
    IReadOnlyList<string> Failures); // human-readable per-member reasons, empty when all good
```

Tests: `Probe` captures exceptions into `FailureReason`; `Require` on a failed member throws with the reason and member name; `Create()` reports the loaded version on both matrix legs.

### Task 3: Input shims — root accessor, raw-event factories, input invoker `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Compat/InputCompat.cs` (members surfaced on `AvaloniaCompat`)
- Test: `tests/AvaloniaAiInspector.Tests/Compat/InputCompatTests.cs`

**Members:**

- `CompatMember<Func<TopLevel, IInputRoot>> GetInputRoot`
  - 11.x: `TopLevel` implements `IInputRoot` publicly → direct cast. (Tier P on 11.x.)
  - 12.x: internal `TopLevel.InputRoot` property returns the internal `PresentationSource`; reflection read, cast to public `IInputRoot`. (True-internal on 12.x — the one genuinely fragile point; comment the fork.)
  - Resolution probes the cast first, falls back to the property, fails with both reasons.
- `CompatMember<Func<RawEventFactoryArgs, RawInputEventArgs>>` factories for **pointer**, **key**, and **text** raw events: resolve the `[PrivateApi]`-hidden public constructors of `RawPointerEventArgs` / `RawKeyEventArgs` / `RawTextInputEventArgs` from `lib/` via `ConstructorInfo`, matching parameters by type so 11↔12 signature drift (added optional params, reordering) is absorbed; construct with `Invoke`. Canonical inputs: device, timestamp, root, event type/key/text, position, modifiers.
- `CompatMember<Action<TopLevel, RawInputEventArgs>> SendRawInput` — `topLevel.PlatformImpl` (public property) → `ITopLevelImpl.Input` (member of an `*Impl` interface, ref-hidden) via cached `PropertyInfo` → invoke the returned `Action<RawInputEventArgs>`.

**Tests** (all through `HeadlessFixture.Dispatch`):
- Every member `IsResolved` on the running line (both matrix legs).
- `GetInputRoot` returns non-null for a shown headless `Window`.
- End-to-end mechanism-B probe: focused `TextBox` in a shown window, build a text raw event via the factory, `SendRawInput` — assert `TextBox.Text` changed. (Headless `PlatformImpl` wires `Input` like a real window; this validates the whole chain early. If a line-specific quirk blocks it, keep the resolution asserts and mark the dispatch test line-conditional with the reason.)

### Task 4: Style-diagnostics shim `[inline]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Compat/StyleDiagnosticsCompat.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Compat/StyleDiagnosticsCompatTests.cs`

**Members / types (produced):**

```csharp
public sealed record StyleFrameInfo(
    string FrameType,            // Local | Theme | Style | Template | Unknown (from IValueFrameDiagnostic.FrameType)
    string? SelectorText,        // Style.Selector.ToString() / "Theme <TargetType>" — public members once frame.Source is in hand
    bool IsActive,
    string Priority,             // BindingPriority name
    IReadOnlyList<StyleSetterInfo> Setters);

public sealed record StyleSetterInfo(string Property, string? ValueText);

// on AvaloniaCompat:
CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>> GetAppliedStyleFrames
```

Reflection chain (all `[PrivateApi]`-hidden, public in lib): static `Avalonia.Diagnostics.AvaloniaObjectExtensions.GetValueStoreDiagnostic(AvaloniaObject)` → `ValueStoreDiagnostic.AppliedFrames` → per frame `Type`/`IsActive`/`Priority`/`Source`/`Values` → `ValueEntryDiagnostic.Property/Value`. Normalization to `StyleFrameInfo` happens inside the shim so nothing reflection-shaped leaks out; `Source` is downcast to public `Style`/`ControlTheme` for selector text.

**Tests:** shown headless `Button` (Simple theme) → frames non-empty, at least one `Theme`/`Style` frame with a non-empty setter list; a locally-set property produces a `Local` frame; member resolves on both matrix legs.

### Task 5: Gates + closeout `[inline]`

- [ ] Full suite green on both legs: `dotnet test` and `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- [ ] `dotnet pack` Agent (Release) still succeeds (now with the Avalonia dependency).
- [ ] `/code-review` + `/codex-review` on `m1..HEAD`; triage in this file.
- [ ] Verify gate: end-to-end proof outside unit tests — the Task 3 dispatch test doubles as this only if it runs against BOTH lines; otherwise drive a headless app + shim from a scratch harness on each line.
- [ ] Update `CLAUDE.md` commands with the matrix invocation; roadmap M2 → `done`; tag `m2`.

## Self-review notes

- Roadmap M2 exit = "shim-resolution tests green against 11.3.x and 12.x; GetCapabilities reports accurate flags on both" → Tasks 1 (matrix), 2 (flags), 3–4 (members), 5 (gates). `GetCapabilities` the RPC method is M3; M2 delivers the `CompatCapabilities` object it will serialize.
- Known risk, planned around: `HeadlessUnitTestSession` API drift between lines (both expose `StartNew(Type)` + `Dispatch(Func<T>, CancellationToken)`); raw-event ctor signature drift absorbed by by-type parameter matching; if 12.x `PresentationSource` reflection fails, the member flags off and the failure reason is the test assertion — the design's degradation path, not a test failure, unless the *resolution contract* itself is broken.
