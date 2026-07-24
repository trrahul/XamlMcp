# M2 — Compat shim + capability flags: Implementation Plan
> Historical record - written before the M5.5 rename to XamlMcp; names herein are pre-rename.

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

- [x] Full suite green on both legs: `dotnet test` and `dotnet test -p:AvaloniaTestVersion=12.1.0` (54/54 each; the pivot assertion now proves the leg actually loaded — see triage).
- [x] `dotnet pack` Agent (Release) still succeeds (now with the Avalonia dependency).
- [x] `/code-review` + `/codex-review` on `m1..HEAD`; triage below.
- [x] Verify gate: the Task 3 raw-text dispatch test plus the review-added raw-pointer/raw-key dispatch tests run end-to-end through the real input pipeline on BOTH lines.
- [x] Update `CLAUDE.md` commands with the matrix invocation; roadmap M2 → `done`; tag `m2`.

## Review triage (m1..HEAD: /code-review 8-angle + adversarial verify, /codex-review)

**Fixed** (test commit + fix commit following this section):

1. **Matrix gate didn't prove the pivot** (codex HIGH): `Loaded_Avalonia_Version_Should_Match_The_Matrix_Pivot` accepted `Major is 11 or 12`, so both legs could load the same major and still pass. Fixed: `$(AvaloniaTestVersion)` flows into the test assembly via `AssemblyMetadata` and the test asserts the loaded major equals the pivot's.
2. **Raw-event construction resolved at call time, not probe time** (codex HIGH + 3 finder angles): ctor matching and `Enum.Parse` ran inside the returned delegates, so a signature/name drift on a future line would throw on first dispatch while `Capabilities.RawInput` reported `true` — violating the resolution contract. Fixed: `ConstructorPlan` (CompatReflection.cs) resolves ctor + arg-slot mapping once at probe (exact-type-first matching so interface-typed args can't steal slots), and `MapKinds` validates every kind-name mapping at probe. Also removes the per-event reflection scan cost.
3. **`SendRawInput` silently dropped events** when `ITopLevelImpl.Input` had no handler (closed/uninitialized window): now throws `InvalidOperationException`, matching the fail-loudly contract; covered by `Sending_Raw_Input_To_A_Closed_Window_Should_Throw_Instead_Of_Dropping_The_Event`.
4. **One process-global synthetic `MouseDevice`** leaked device-local state (click-count rect/time, pointer capture) across windows — adversarially verified against `MouseDevice.cs` on both lines (spurious cross-window double-click confirmed; platform norm is one device per window impl). Fixed: lazily-created device per `IInputRoot` via `ConditionalWeakTable` (12.x `TopLevel.InputRoot => _source` is a stable per-window instance, verified). Devices are deliberately never disposed — `ProcessRawEvent` early-returns on a disposed device, so disposal would silently swallow all subsequent synthetic input.
5. **Setter-value `ToString()` could abort a style-frame read** (app-defined values are a normal failure boundary): wrapped in `SafeValueText` with an exception-naming placeholder; test added.
6. **`CompatMember.Resolved(name, null)` created a half-resolved member** (IsResolved false, no reason): now throws `ArgumentNullException`; test added.
7. **Missing version-fork comments** on the key/text factories (coding-guidelines Tier-S rule); **duplicated `RequireProperty` pattern** (now shared in `CompatReflection`); **hand-enumerated capability aggregation** (now an `ICompatMember[]` registry — adding a member can no longer silently miss the flags/failures list); **undocumented UI-thread affinity** (now on the `AvaloniaCompat` doc; M3's serialized dispatcher owns enforcement); **pointer path untested end-to-end** (pointer press/release dispatch test added — needs the headless render-tick dance, as Avalonia's own `HeadlessWindowExtensions` does, because hit-testing reads the rendered scene).

**Rejected, with reasons:**

- *Dispose the synthetic MouseDevice* (codex MEDIUM): refuted by adversarial verification — `Dispose` only releases a managed capture reference, and a disposed device silently swallows every later `ProcessRawEvent`; per-root devices are collected with their windows.
- *Click-count accumulation when callers pass constant timestamps* (verified real, intra-window): timestamp semantics are the caller's — real devices behave identically under equal timestamps. Documented on `InputCompat`; M6's input tools must pass monotonic timestamps.
- *`OrNull()` has no production caller*: it is part of the planned `CompatMember` surface (Task 2 interface) and the intended consumer is M4's styles degradation path. **Closing note (M23 finding 25):** the anticipated consumer never materialized — M4 shipped `StyleService`/`InputService` on `IsResolved` + `Require()` throughout, and `OrNull()`'s only reference was a test assertion restating `IsResolved == false`. Deleted in M23 (`CompatMember.cs`); the interface sketch above no longer lists it. Reintroduce a try-style accessor only when an actual call site needs non-throwing access.
- *`CompatCapabilities.Failures` is a flat string list*: the wire shape belongs to the design/M3 `GetCapabilities` DTO work; revisit when M3 serializes it.
- *Shared `HeadlessUnitTestSession` never disposed*: process-lifetime by design for the shared fixture; the OS reclaims it at test-process exit.
- *Roadmap/CLAUDE.md/tag not updated* (finder B): observed the mid-closeout working tree; completed in the closing commit per governance.

## Self-review notes

- Roadmap M2 exit = "shim-resolution tests green against 11.3.x and 12.x; GetCapabilities reports accurate flags on both" → Tasks 1 (matrix), 2 (flags), 3–4 (members), 5 (gates). `GetCapabilities` the RPC method is M3; M2 delivers the `CompatCapabilities` object it will serialize.
- Known risk, planned around: `HeadlessUnitTestSession` API drift between lines (both expose `StartNew(Type)` + `Dispatch(Func<T>, CancellationToken)`); raw-event ctor signature drift absorbed by by-type parameter matching; if 12.x `PresentationSource` reflection fails, the member flags off and the failure reason is the test assertion — the design's degradation path, not a test failure, unless the *resolution contract* itself is broken.
