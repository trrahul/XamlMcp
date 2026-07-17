# M4 — Properties, styles, resources: Implementation Plan
> Historical record - written before the M5.5 rename to XamlMcp; names herein are pre-rename.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `getProps`/`setProp` with owner-typed identity, source/priority reporting, the §7.1
`ValueDto` codecs and `unset`; `getStyles` via the M2 shim with the explicit degradation path;
`getResources` — all headless-tested for read/write/clear round-trips per value kind, with
styles degradation asserted under a force-disabled shim.

**Architecture:** A `ValueCodec` (Agent-side, §7.1) turns arbitrary Avalonia values into bounded
depth-1 `ValueDto`s and converts `text` back for mutation. Three node-scoped services —
`PropertyService`, `StyleService`, `ResourceService` — sit beside `TreeService`, all resolved
through `NodeRegistry` and dispatched via `UiDispatcher`. `InspectorService`'s constructor
changes once (Task 2) to `(AvaloniaCompat, NodeRegistry, IRootsProvider, UiDispatcher)` and
composes every service internally.

**Tech Stack:** Everything Tier P, verified identical on both lines (see facts below). M1
Protocol already has `ValueDto`/`ValueKind`/`PropertyInfoDto`/`SetPropResult`.

**Execution mode (roadmap M4 = subagent):** Tasks 1–5 `[subagent]`, Task 6 gates `[inline]`.

## Global Constraints

- Agent compiles against Avalonia `11.3.18`; nothing compile-time may differ between lines.
- Matrix gate before any commit: `dotnet test` AND `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- Typed errors only via `InspectorRpcException`. Staleness first on every node-scoped call.
- All UI-object access inside `UiDispatcher.RunAsync` / `HeadlessFixture.Dispatch`.
- TDD: failing-test commit → implementation commit. Conventional commits; no AI trailers.
- Bounded responses (§4/§7.1): `ValueDto.Text` capped at 256 chars with `Truncated` flag;
  collection summaries carry count + first 3 items; resources responses capped.

## Verified API facts (from `_reference/`, both lines, all public)

- `AvaloniaPropertyRegistry.Instance.GetRegistered(AvaloniaObject)` and
  `GetRegisteredAttached(Type)` → `IReadOnlyList<AvaloniaProperty>`; **both walk base types
  internally and cache** — call each once, then union+dedupe.
- `Avalonia.Diagnostics.AvaloniaObjectExtensions.GetDiagnostic(this AvaloniaObject, AvaloniaProperty)`
  → `AvaloniaPropertyValue { Property, Value, Priority (BindingPriority), Diagnostic (always
  null in practice), IsOverriddenCurrentValue }`. `Value` is the **resolved** value — an active
  binding never surfaces as a binding object through this path (kind=binding matters for style
  setters/resources, not normal reads).
- `ClearValue(AvaloniaProperty)`, `SetValue(AvaloniaProperty, object?, BindingPriority = LocalValue)`,
  `AvaloniaProperty.IsReadOnly`, `.PropertyType`, `.OwnerType` — all public.
- Parsers: `Color.Parse`, `Brush.Parse` (returns `IBrush`), `Thickness.Parse`, `Point.Parse`,
  `CornerRadius.Parse`, `Rect.Parse` — public statics, both lines.
- Templates: `Avalonia.Styling.ITemplate` covers `ITemplate<TControl>`/`IControlTemplate`/
  `FuncTemplate` but **not** the 2-arg `ITemplate<TParam,TControl>` family (`IDataTemplate`) —
  a template type-check needs both `Avalonia.Styling.ITemplate` and
  `Avalonia.Controls.Templates.IDataTemplate`.
- **Amended during Task 1:** `Avalonia.Data.IBinding` does not exist on the 12.x line, and
  `BindingBase` relocated from `Avalonia.Markup` (11.x) to `Avalonia.Base` (12.x) — a compiled
  reference to either would `TypeLoadException` on the other line's runtime. Binding
  classification in `ValueCodec` therefore walks `Type.FullName` strings
  (`_reference/Avalonia-11/src/Avalonia.Base/Data/IBinding.cs` vs. no such file on master;
  `BindingBase.cs` paths differ per line). Any future compiled use of binding types must go
  through the same name-based route or the Compat shim.
- Resources: `StyledElement.Resources` / `Application.Resources` (`IResourceDictionary` =
  `IDictionary<object, object?>` + `MergedDictionaries` + `ThemeDictionaries`);
  `ResourceNodeExtensions.TryFindResource(this IResourceHost, object key, ThemeVariant?, out object?)`;
  `StyledElement.ActualThemeVariant`.

---

### Task 1: ValueCodec — §7.1 encode + mutation codec `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Values/ValueCodec.cs`
- Test: `tests/AvaloniaAiInspector.Tests/Values/ValueCodecTests.cs`

**Interfaces (produces):**

```csharp
namespace AvaloniaAiInspector.Agent.Values;

/// <summary>§7.1: bounded depth-1 encoding + the set-prop mutation codec.</summary>
public static class ValueCodec
{
    public const int MaxTextLength = 256;

    /// <summary>Encodes any value as a bounded ValueDto; never throws for exotic values.</summary>
    public static ValueDto Encode(object? value);

    /// <summary>
    /// Converts the wire text to an instance of <paramref name="targetType"/> for set-prop.
    /// Throws NotSettable for codec-less kinds (binding/template/control-ref/complex);
    /// InvalidQuery when the text cannot convert.
    /// </summary>
    public static object? ConvertForSet(ValueDto value, Type targetType);
}
```

Encode classification order (first match wins), `Text` invariant-culture, truncated at
`MaxTextLength` with the flag; `TypeName` = runtime type short name; `Summary` per kind:
1. `null` → `Null`.
2. `bool` → `Boolean`.
3. numeric primitives + `decimal` → `Number`.
4. `string` → `String`.
5. enum → `Enum` (Text = member name).
6. `Color` → `Color` (Text = ToString hex form).
7. `IBrush` → `Brush` (Summary: for `ISolidColorBrush` its `Color` + `Opacity`; else type name).
8. `Thickness` / `Rect` / `Point` → their kinds (Text = invariant ToString).
9. `Avalonia.Data.IBinding` → `Binding` (Summary = type name).
10. `Avalonia.Styling.ITemplate` or `Avalonia.Controls.Templates.IDataTemplate` → `Template`
    (fact: the two families do not share a base — check both).
11. `Control` → `ControlRef` (Summary = `TypeName#Name` or type name alone; resolve via search).
12. non-string `IEnumerable` → `Collection` (Summary = `count: N; first: a, b, c` — count only
    when `ICollection`; first 3 items via their own short text, never recursion into Encode).
13. else → `Complex` (Summary = type name; Text = invariant ToString, capped).

ConvertForSet: kinds `Binding`/`Template`/`ControlRef`/`Complex` →
`InspectorRpcException(NotSettable, "kind '<kind>' has no mutation codec")`. `Unset` is the
caller's job (never reaches ConvertForSet — assert with exception). Otherwise convert `Text` by
target type: `string`→ text; enums → `Enum.Parse(targetType, text, ignoreCase: true)`;
numerics → `Convert.ChangeType(text, targetType, InvariantCulture)`; `bool.Parse`;
`Color/Thickness/Point/CornerRadius/Rect.Parse`; `IBrush`/`Brush`-assignable → `Brush.Parse`
(returns `IBrush`, fact above); `Nullable<T>` unwraps (null/empty text → null); anything else →
`TypeDescriptor.GetConverter(targetType).ConvertFromInvariantString(text)`; conversion/parse
failure → `InspectorRpcException(InvalidQuery, "cannot convert '<text>' to <type>: <reason>")`.

**Steps:**
- [ ] Failing tests: one encode fact per kind (13 total; control/collection tests build
  Avalonia objects inside `HeadlessFixture.Dispatch`); text truncation at 256 + flag; convert
  round-trips for bool/int/double/string/enum/Color/Thickness/Point/Brush(IBrush)/CornerRadius;
  `Nullable<double>` with empty text → null; NotSettable for binding kind; InvalidQuery for
  `"potato"` → `double`.
- [ ] Commit `test(agent): failing tests for the §7.1 value codec`.
- [ ] Implement; green; matrix gate; commit `feat(agent): ValueCodec - §7.1 encode + set-prop mutation codec`.

### Task 2: PropertyService + `getProps` (+ InspectorService recomposition) `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Values/PropertyService.cs`
- Modify: `src/AvaloniaAiInspector.Protocol/PropertyDtos.cs` (add `PropsRequest`, `PropsResult`)
- Modify: `src/AvaloniaAiInspector.Agent/InspectorService.cs` (ctor + method table)
- Modify: `src/AvaloniaAiInspector.Agent/AttachExtensions.cs`,
  `tests/AvaloniaAiInspector.Tests/Hosting/InspectorServerTests.cs`,
  `tests/AvaloniaAiInspector.Tests/InspectorServiceTests.cs` (ctor call sites)
- Test: `tests/AvaloniaAiInspector.Tests/Values/PropertyServiceTests.cs`

**Interfaces:**

```csharp
// Protocol (wire):
public sealed record PropsRequest
{
    public NodeRef Ref { get; init; }
    public string? Filter { get; init; }   // case-insensitive substring on property name
}
public sealed record PropsResult(IReadOnlyList<PropertyInfoDto> Properties);

// Agent:
public sealed class PropertyService(NodeRegistry nodes)
{
    public PropsResult GetProps(PropsRequest request);      // UI thread only
    public SetPropResult SetProp(SetPropRequest request);   // Task 3
}

// InspectorService NEW ctor (one-time change; composes TreeService/PropertyService/
// StyleService/ResourceService internally — Style/Resource stubs arrive in Tasks 4/5,
// so in THIS task compose only Tree + Property):
public InspectorService(AvaloniaCompat compat, NodeRegistry nodes, IRootsProvider roots, UiDispatcher dispatcher);
```

GetProps: resolve (staleness first); enumerate
`AvaloniaPropertyRegistry.Instance.GetRegistered(obj)` ∪ `GetRegisteredAttached(obj.GetType())`
(each called once — both walk base types internally, fact above), dedupe by reference; row per
property: `OwnerType = property.OwnerType.Name`, `Name`, `PropertyType = PropertyType.Name`,
`Value = ValueCodec.Encode(obj.GetValue(property))`, `Priority = GetDiagnostic(property).Priority.ToString()`
(wrap in try/catch — an unset property may throw or report `Unset`; report `"Unset"`),
`IsReadOnly`. `Filter` = case-insensitive substring on `Name`. Rows sorted by `OwnerType` then
`Name` for stable output. Wire `"getProps"` through the dispatcher. Capabilities `Tools` gains
`["props"] = true`.

**Steps:**
- [ ] Failing tests: a shown `Button` reports `Content` (owner `ContentControl`) and the
  attached `Grid.Row` (owner `Grid`) in one response; a locally-set `Tag` reports priority
  `LocalValue` while an unstyled property reports `Unset`; filter narrows; stale ref →
  `StaleSnapshot`; `getCapabilities` now includes `props`.
- [ ] Commit `test(agent): failing tests for getProps`.
- [ ] Implement incl. ctor recomposition; green; matrix gate; commit
  `feat(agent): getProps - registry union, source/priority, owner-typed identity`.

### Task 3: `setProp` — write, convert, clear `[subagent]`

**Files:**
- Modify: `src/AvaloniaAiInspector.Agent/Values/PropertyService.cs`
- Modify: `src/AvaloniaAiInspector.Protocol/PropertyDtos.cs` (add `SetPropRequest`)
- Modify: `src/AvaloniaAiInspector.Agent/InspectorService.cs` (method table)
- Test: `tests/AvaloniaAiInspector.Tests/Values/SetPropTests.cs`

**Interfaces:**

```csharp
// Protocol:
public sealed record SetPropRequest
{
    public NodeRef Ref { get; init; }
    public string? Owner { get; init; }   // owner type short name; required when ambiguous
    public string Name { get; init; } = "";
    public ValueDto Value { get; init; } = new(ValueKind.Null, null, null, null, false);
}
```

SetProp: resolve (staleness first); find the property among the Task 2 enumeration by `Name`
(ordinal) and, when given, `OwnerType.Name == Owner`; none → `InvalidQuery("no property '<name>'…")`;
several without `Owner` → `InvalidQuery` naming the candidate owners; `IsReadOnly` →
`NotSettable`. `Value.Kind == Unset` → `ClearValue(property)` (restores style/inherited
precedence, §7.1). Otherwise `SetValue(property, ValueCodec.ConvertForSet(Value, property.PropertyType))`.
Result: `SetPropResult(ValueCodec.Encode(obj.GetValue(property)), GetDiagnostic(property).Priority.ToString())`.
Wire `"setProp"`; capabilities gains `["set-prop"] = true`.

**Steps:**
- [ ] Failing tests (all through a shown window): write `Width` "125.5" → effective 125.5,
  priority `LocalValue`; write enum (`HorizontalAlignment` on `Button.HorizontalContentAlignment`
  or similar) by name; write `Background` "#FF112233" → solid brush; **clear round-trip:** a
  style-provided value overridden locally, then `kind: unset` restores the styled value and
  priority leaves `LocalValue`; ambiguous name without owner → `InvalidQuery`; read-only
  property → `NotSettable`; bad text → `InvalidQuery`; binding kind → `NotSettable`.
- [ ] Commit `test(agent): failing tests for setProp round-trips per value kind`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): setProp - typed conversion, owner disambiguation, unset/ClearValue`.

### Task 4: StyleService + `getStyles` with degradation `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Values/StyleService.cs`
- Create: `src/AvaloniaAiInspector.Protocol/StyleDtos.cs`
- Modify: `src/AvaloniaAiInspector.Agent/InspectorService.cs` (compose + method table)
- Test: `tests/AvaloniaAiInspector.Tests/Values/StyleServiceTests.cs`

**Interfaces:**

```csharp
// Protocol:
public sealed record StyleSetterDto(string Property, string? ValueText);
public sealed record StyleFrameDto(
    string FrameType, string? Selector, bool IsActive, string Priority,
    IReadOnlyList<StyleSetterDto> Setters);
public sealed record StylesResult(
    IReadOnlyList<StyleFrameDto> Frames, bool Degraded, string? DegradationReason);

// Agent — takes the shim MEMBER (not the whole compat) so tests can force-disable it:
public sealed class StyleService(
    NodeRegistry nodes,
    CompatMember<Func<AvaloniaObject, IReadOnlyList<StyleFrameInfo>>> appliedStyleFrames)
{
    public StylesResult GetStyles(NodeRef nodeRef);   // UI thread only
}
```

Primary path: `appliedStyleFrames.IsResolved` → map M2's `StyleFrameInfo`/`StyleSetterInfo`
1:1 onto the DTOs, `Degraded = false`. Degradation path (§8.2, shim unresolved): walk
`node.Styles` + logical ancestors' `Styles` + `Application.Current?.Styles` collecting public
`Style` instances (recurse one level into `Styles` children collections); one frame per style —
`FrameType = "Style"`, `Selector = style.Selector?.ToString()`, `IsActive = false` (unknowable
without the shim — that is the point of the degradation), `Priority = "Unknown"`, setters from
`Setter.Property.Name`/`Setter.Value` text; `Degraded = true`,
`DegradationReason = appliedStyleFrames.FailureReason`. Wire `"getStyles"`; capabilities
`styles` flag stays the shim flag (already reported since M3).

**Steps:**
- [ ] Failing tests: shim path — a themed shown `Button` yields a `Theme`/`Style` frame with
  setters (mirrors the M2 shim test but through the RPC service surface); degradation —
  construct `StyleService` with `CompatMember<…>.Failed("appliedStyleFrames", "forced off for test")`,
  a window whose `Styles` holds a `Style` targeting `Button` with one setter → result has that
  frame, `Degraded == true`, reason string surfaced (roadmap exit criterion); stale ref throws.
- [ ] Commit `test(agent): failing tests for getStyles shim + degradation paths`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): getStyles - shim frames with explicit degradation fallback`.

### Task 5: ResourceService + `getResources` `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Values/ResourceService.cs`
- Create: `src/AvaloniaAiInspector.Protocol/ResourceDtos.cs`
- Modify: `src/AvaloniaAiInspector.Agent/InspectorService.cs` (compose + method table)
- Test: `tests/AvaloniaAiInspector.Tests/Values/ResourceServiceTests.cs`

**Interfaces:**

```csharp
// Protocol:
public sealed record ResourcesRequest
{
    public NodeRef? Ref { get; init; }        // null = application scope only
    public int MaxResources { get; init; } = 500;
}
public sealed record ResourceInfoDto(string Key, string DefinedIn, ValueDto Value);
public sealed record ResourcesResult(IReadOnlyList<ResourceInfoDto> Resources, bool Truncated);

// Agent:
public sealed class ResourceService(NodeRegistry nodes)
{
    public ResourcesResult GetResources(ResourcesRequest request);  // UI thread only
}
```

Key enumeration: for node scope, walk the node then its **logical** ancestors; per
`StyledElement`, take `Resources` keys, then recursively keys of `MergedDictionaries`
(`IResourceProvider`s that are `IResourceDictionary`s), then
`ThemeDictionaries[element.ActualThemeVariant]` keys when that variant is present; finally
`Application.Current?.Resources` the same way (`DefinedIn = "Application"`, otherwise the
declaring element's type name; first definition wins — nearest scope shadows). Values resolve
via `TryFindResource(nearestHost, key, actualThemeVariant, out var value)` →
`ValueCodec.Encode(value)` (nearestHost = the node for node scope, `Application.Current` for app
scope). `MaxResources <= 0` → `InvalidQuery`; cap enforced with `Truncated = true` (bounded
responses, §4). Keys stringify via invariant `ToString` (resource keys may be non-strings).
Wire `"getResources"`; capabilities gains `["resources"] = true`.

**Steps:**
- [ ] Failing tests: window `Resources` defines `"accent": SolidColorBrush` and app... (app
  resources are process-global in the shared headless session — use window+control scoping
  only to stay isolation-safe): a control inside the window sees `accent` with
  `DefinedIn == "Window"`; the control's own `Resources` shadows the window's same-key entry
  (`DefinedIn == control type`, nearest wins); `MergedDictionaries` keys appear; cap at
  `MaxResources` sets `Truncated`; `MaxResources <= 0` → `InvalidQuery`; stale ref throws;
  null `Ref` returns without throwing (app scope; content depends on shared session state —
  assert shape, not exact contents).
- [ ] Commit `test(agent): failing tests for getResources scoping and shadowing`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): getResources - scoped enumeration, nearest-wins shadowing, bounded output`.

### Task 6: Gates + closeout `[inline]`

- [x] Full suite green on both legs (193/193 after review fixes); `dotnet pack` Agent + Protocol.
- [x] Verify gate: `LiveAttachTests` extended with a real over-the-pipe mutation — `setProp`
  on `counterText.Text` then `getProps` read-back asserting value and `LocalValue` priority.
- [x] `/code-review` (opus whole-branch + per-task reviews) + `/codex-review` on `m3..HEAD`;
  triage below.
- [x] Roadmap M4 → `done`; tag `m4`.
- [x] Extra: root-caused the recurring 12.1.0-leg flake (Avalonia static-init race under
  parallel xunit collections) — collections serialized in `AssemblyInfo.cs`, verified 3×
  consecutive green on the formerly flaky leg.

## Review triage (m3..HEAD)

Whole-branch (opus): READY, no Critical/Important; independently confirmed no further
IBinding-style compile-vs-runtime relocation hazards (`BindingPriority` verified safe on both
lines). Codex: FAIL — 2 HIGH / 3 MEDIUM / 1 NIT, all fixed in `79c55f3` + `b89432f`:

**Fixed:**

1. **`ValueKind.Null` silently wrote `""` to string properties** (codex HIGH — overturning the
   whole-branch "by-design" call): `ConvertForSet` now returns null for reference/nullable
   targets and rejects non-nullable value types with `invalid-query`.
2. **`getResources` enumeration missed style-owned resources and the `ThemeVariant.Default`
   fallback** (codex HIGH): hosts now also enumerate `Styles`-owned `Resources` dictionaries
   and the Default theme dictionary; custom inherited-variant chains remain documented
   best-effort.
3. **`SetValue`/`ClearValue` exceptions escaped as internal errors** (codex MEDIUM): mutation
   failures (post-conversion Avalonia validation, e.g. negative `Width`) now map to typed
   `invalid-query`.
4. **Brush encode→convert round-trip was broken** (codex MEDIUM): `ISolidColorBrush` encodes a
   parseable color hex `Text`; parse-based kinds with no text now fail with a typed message
   instead of `Parse("")`.
5. **`Encode` exotic-value gaps** (codex MEDIUM): enumerator `Dispose` and `ICollection.Count`
   are now guarded like the rest of the codec.
6. **11.x custom `IBinding` implementors classified `Complex`** (codex NIT): classification also
   walks implemented-interface FullNames (still name-based — the interface does not exist on
   12.x; tested via a source-local same-FullName fake, which is exactly what a name-based
   classifier sees).

**Deferred (whole-branch triage, reasons recorded):** ValueCodec's 13-arm dispatch-table switch
(cosmetic); StyleService duplicate-Style dedup on the best-effort degradation path;
ResourceService fixed-vantage resolution (matches `TryFindResource` semantics); merged-dictionary
key-discovery order (inert while `DefinedIn` is host-level — add a `LATENT` marker if
per-dictionary attribution is ever scheduled); `SetPropTests` process-wide attached-property
registration (disclosed; safe under serialized collections); slow-getter reads reporting
`outcome-indeterminate` (inherent to §4's serialized dispatch, not M4-specific);
interface-typed brush properties other than `IBrush` falling to `TypeDescriptor` (no real-world
occurrence).

## Self-review notes

- Roadmap M4 exit = "headless tests for read/write/clear round-trips per value kind; styles
  degradation asserted with the shim force-disabled" → Tasks 1+3 (round-trips per kind),
  Task 4 (forced-off shim via injected `CompatMember.Failed`).
- `observe` parameters (design §8.5) are deliberately absent from `setProp` — the digest
  engine is M7; DTOs gain the field there.
- Binding values never appear in `getProps` reads (GetDiagnostic returns resolved values —
  verified fact); the `Binding` kind still matters for style setter values and future digest
  work, so the codec handles it.
- App-scope resources tests assert shape only: `Application.Current` is shared across the
  whole headless test session and cross-test isolation cannot be guaranteed.
- Task 2's ctor recomposition is the one cross-cutting change; Tasks 4/5 only append to the
  composition, so later tasks cannot break earlier call sites.
