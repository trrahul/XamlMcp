# M26 Binding Diagnostics Design

**Date:** 2026-08-01  
**Status:** approved for implementation  
**Governing specification:** [Reliable XAML agent feature program](../../specs/2026-08-01-feature-program.md)

## Goal

Add one `bindings` tool that explains why a target node displays the wrong value. The answer combines active binding expressions, DataContext origin, templated-parent identity, and active control or data templates. Each framework reports unavailable facts explicitly.

M26 implements the full result on WPF. Avalonia implements every fact available through Tier P or Tier S members and reports field-level gaps for facts that require private implementation fields. WinUI and MAUI advertise the tool as unavailable because their supported public surfaces cannot satisfy the combined contract.

## Constraints

- Keep binding, DataContext, and template diagnostics in one tool, as FD4 requires.
- Run the inspection on the framework UI thread.
- Keep the operation read-only.
- Use Tier P members directly and isolate Tier S reflection in `XamlMcp.Avalonia.Compat`.
- Never read private or internal framework members through reflection.
- Support the repository's Avalonia 11.3.x and 12.x matrix.
- Preserve typed capability failures on unsupported frameworks.
- Encode app-defined values with each framework's bounded `ValueCodec`; never call arbitrary `ToString()` without a guard.

## Avalonia API classification

The `_reference` sources establish the access boundary:

- `BindingOperations.GetBindingExpressionBase(AvaloniaObject, AvaloniaProperty)` is Tier P and returns the active expression.
- `UntypedBindingExpressionBase` is marked `[PrivateApi]`. Its public runtime members, including `Description`, `ErrorType`, `IsRunning`, `Priority`, `TargetProperty`, `TargetType`, and `GetValue()`, are Tier S.
- The concrete `BindingExpression` and its expression-node types are internal. Their public runtime properties, including `Converter`, `LeafNode`, `SourceType`, `Source`, and `Value`, are accessible only through the Tier S adapter.
- Binding mode lives in the private `_mode` field. The current exception lives behind the internal `BindingError`. M26 reports those facts as unavailable instead of depending on private implementation state.
- `GetValueStoreDiagnostic()` and its frame contracts are Tier S. Its local frame contains effective values, not binding-expression objects, so expression discovery uses `BindingOperations` rather than the frame list.
- `StyledElement.DataContext`, `StyledElement.Parent`, and `StyledElement.TemplatedParent` are Tier P. DataContext origin follows the public logical-parent chain and compares each node's `GetDiagnostic(DataContextProperty).Priority`.
- `TemplatedControl.Template`, `ContentControl.ContentTemplate`, `ContentPresenter.ContentTemplate`, and `ItemsControl.ItemTemplate` are Tier P.

The adapter derives actionable Avalonia errors without private state:

- a null leaf source with `ErrorType != None` is `missing-source`;
- a non-null leaf source with an unset leaf value is `path-error`;
- a resolved leaf value followed by an unset expression value and a converter is `converter-error`;
- any remaining binding error is `binding-error`;
- validation error state is `validation-error`.

These categories carry stable explanatory messages. The raw Avalonia exception text remains unavailable and appears in the result's field gaps.

## Protocol contract

Add `getBindings` to `ProtocolMethods` and expose it as the MCP tool `bindings`. The request reuses `TargetRequest`, so callers may supply a snapshot reference or an M24 locator.

The response uses these protocol records:

```csharp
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

public sealed record DataContextDiagnosticDto(
    string Origin,
    string? Type,
    NodeRef? InheritedFrom);

public sealed record TemplateDiagnosticDto(
    NodeRef? TemplatedParent,
    IReadOnlyList<TemplateSlotDto> Slots);

public sealed record TemplateSlotDto(string Slot, TemplateIdentityDto Template);
public sealed record TemplateIdentityDto(string Kind, string Type, string? Summary);

public sealed record DiagnosticGapDto(string Field, string Reason);
```

`Kind` is `binding`, `multi-binding`, `priority-binding`, `template-binding`, or `unknown`.
Composite bindings retain their child expressions recursively. `FrameworkDescription` preserves the
framework's read-only expression text as supporting evidence; normalized fields remain the stable
contract. `Origin` is `local`, `inherited`, `default`, `unset`, or `unknown`. `Status` uses stable
lowercase values: `active`, `inactive`, `path-error`, `update-target-error`,
`update-source-error`, `validation-error`, `detached`, `pending`, `error`, or `unknown`.
Framework enum names never become the wire contract.

Template slots use stable names: `control`, `content`, `item`, and `header`. A node may return more
than one slot; the result never collapses distinct templates into one ambiguous data-template field.

`Degraded` is true when any requested fact is unavailable. Result-level gaps describe missing sections or framework-wide limits. Binding-level gaps identify unavailable fields such as Avalonia `mode` or raw error text. Null means a known absence; a gap means the framework cannot determine the value.

## Framework adapters

### Shared service boundary

Each enabled agent owns a framework-local `BindingDiagnosticsService`. The endpoint resolves the target through its existing tree service, then calls the diagnostics service on the UI thread. Protocol DTOs remain framework-neutral; no reflection objects or framework types cross the service boundary.

### WPF

The WPF service enumerates dependency properties with locally set or effective values and calls `BindingOperations.GetBindingExpressionBase` for each property. It reads `BindingExpression.ParentBinding`, `DataItem`, `ResolvedSource`, `Status`, validation errors, path, mode, and converter through public APIs. `MultiBindingExpression` and `PriorityBindingExpression` return their public child binding declarations as recursive diagnostic nodes; each child keeps its own path, mode, converter, and source declaration. `DependencyPropertyHelper.GetValueSource` and the logical parent chain locate the DataContext origin. Public `FrameworkElement`, `FrameworkContentElement`, `Control`, `ContentControl`, `ContentPresenter`, `HeaderedContentControl`, and `ItemsControl` APIs supply named template slots.

The service supports simple `Binding` expressions fully. Composite parent nodes report gaps only for facts that have no single value, while their child nodes retain the individual declarations.

### Avalonia

The Avalonia service enumerates registered properties and uses Tier P `BindingOperations.GetBindingExpressionBase`. A new Compat member normalizes each active expression into an `AvaloniaBindingInfo` record. The Compat layer probes every public-at-runtime property by name once, records probe failures in `CompatCapabilities`, and never leaks `PropertyInfo` or expression instances.

The normalized record contains the target property, framework description/path, expression kind,
source and source type when available, converter type, current value, running state, priority, error
type, leaf-source state, and leaf-value state. The service maps that record to protocol DTOs and
error categories. Avalonia composite expressions return the parent expression plus a child-detail
gap where the supported runtime surface does not expose child declarations. The service adds
explicit `mode` and raw-error gaps because Avalonia exposes neither through supported runtime
members.

The service walks `StyledElement.Parent` to find the nearest non-inherited DataContext value. It records the origin node in the existing registry so the returned reference works with `props` and `action`. Public control properties supply named control, content, item, and header template slots.

### WinUI and MAUI

Both endpoints register `getBindings` as disabled and advertise `bindings: false`. Calls return the existing `UnsupportedCapability` error. Their public supported surfaces do not expose enough binding declaration, source, error, DataContext-origin, and template information to satisfy the combined FD4 answer.

## MCP server integration

`InspectionTools` adds `bindings` with the standard app/session selection and target schema. The tool checks the attached agent's `bindings` capability before calling `getBindings`. It returns the normalized DTO unchanged, matching the existing inspection tools.

Tool descriptions state that the call is read-only, returns all active bindings on the node, and may contain explicit diagnostic gaps. The description does not promise raw exception text on Avalonia.

## Error handling

- Invalid or ambiguous targets use the existing M24 resolver errors.
- A disabled framework returns `UnsupportedCapability` before dispatch.
- A failed Avalonia Tier S probe disables the Avalonia `bindings` tool and records the probe reason in Compat failures. Partial member failures that preserve expression discovery return a degraded result with field gaps.
- App-defined getters and converters are never invoked by the diagnostic operation. Current values come from the property system or active expression.
- Value encoding and template summaries catch hostile `ToString()` implementations.

## Tests

Protocol tests pin JSON names, null handling, stable status/category vocabulary, and round trips. Server tests pin tool registration, target forwarding, and capability gating.

WPF tests cover a healthy binding, wrong path, missing source, converter exception, validation error, inherited DataContext origin, local DataContext, templated parent, every named template slot, recursive multi/priority bindings, and endpoint capability/routing. Live MCP tests exercise wrong path, missing source, and converter failure through a real client.

Avalonia tests first prove the Tier classification and normalized Compat contract on both supported version lines. Service tests cover healthy bindings, the three actionable error categories, explicit mode/raw-error gaps, DataContext origin, templated parent, template identity, and endpoint capability/routing. A real MCP test verifies the combined answer through the sample app.

WinUI and MAUI endpoint tests assert `bindings: false` and typed unsupported-capability errors. The framework feature matrix records complete WPF support, degraded Avalonia support with named gaps, and unsupported WinUI/MAUI support.

## Exit criteria

M26 is complete when:

1. `bindings` is visible through MCP and accepts M24 targets.
2. WPF diagnoses healthy, wrong-path, missing-source, and converter-failure bindings with distinct results.
3. Avalonia diagnoses the same failure classes on both supported lines and reports unavailable mode/raw-error fields explicitly.
4. Both enabled frameworks return DataContext origin and template facts through one answer.
5. WinUI and MAUI return typed capability gaps.
6. Protocol, endpoint, framework, live-MCP, and full solution tests pass.
7. The feature matrix and roadmap describe the verified outcome.
