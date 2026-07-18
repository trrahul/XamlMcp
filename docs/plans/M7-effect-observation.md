# M7: Interaction Effect Observation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans — the roadmap
> marks M7 **inline** (the dispatcher-async and settle-window semantics are the milestone's
> real unknowns). Steps use checkbox (`- [x]`) syntax for tracking.

**Goal:** Implement design §8.5 — every mutating tool (`setProp`, `pseudoClass`, `input`,
`invokeAction`) executes as fingerprint → dispatch → settle → fingerprint → diff and returns
a size-capped **change digest** (plus an opt-in scoped snapshot), entirely on the UI thread,
with the settle wait never blocking that thread.

**Architecture:** A new `Observation/` component: `TreeFingerprint` (bounded reference-keyed
walk capturing effect-relevant facts per node), `ChangeDiff` (pure diff → capped digest),
and `ObservationService` (orchestration: fingerprint, run the mutation, await
`AwaitWithPriority(Task.Delay(quiet), DispatcherPriority.Loaded)`, fingerprint, diff, merge
the popup journal, optional pixel hash + scoped snapshot). `UiDispatcher` gains an
async-operation overload preserving the §4 abort taxonomy; `PopupRegistry` gains the journal
its M3 doc comment reserved. Digest/snapshot ride as additive fields on the four existing
result records.

**Tech Stack:** .NET 8 agent (compiles vs Avalonia 11.3.18, runs on 11.3+/12.x), xunit on
net10.0, Avalonia.Headless with real Skia.

## Global Constraints

- **Both Avalonia legs** before every commit touching `src/XamlMcp.Avalonia` or `tests/`:
  `dotnet test` **and** `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- **Namespace shadowing:** inside `namespace XamlMcp.Avalonia.*`, qualified `Avalonia.X` in
  code bodies resolves to `XamlMcp.Avalonia.X` — use `global::Avalonia.*`; `using` directives
  above the file-scoped namespace are safe.
- Services/types are **public** with XML docs (`GenerateDocumentationFile` on; missing docs
  fail Release). `TreatWarningsAsErrors` is on in Release.
- Test naming `Calling_Foo_Should_Increment_Bar`; **no AI signatures/trailers in commits.**
- **ProtocolVersion stays 1** — digest/snapshot/observe are additive fields (ignored-on-read
  is a stated wire guarantee) and no new tool methods are added; capability key `observe`
  is additive.
- Verified API facts (both lines checked in `_reference/`, 2026-07-18):
  - `Dispatcher.UIThread.InvokeAsync<TResult>(Func<TResult>)` returns an abortable
    `DispatcherOperation<TResult>`; the `Func<Task<T>>` overloads return plain `Task` (NOT
    abortable) — so the async UiDispatcher overload must call
    `InvokeAsync<Task<T>>(...)` (explicit type argument selects the `Func<TResult>` overload)
    and `Unwrap()` (`Dispatcher.Invoke.cs:336-383` both lines).
  - ~~`AwaitWithPriority(Task, DispatcherPriority)`~~ **DISCOVERED CROSS-LINE HAZARD
    (Task 5 execution):** the method exists on both lines, but its return type
    `DispatcherPriorityAwaitable` is a **class on 11.x and a struct on master**
    (`_reference/*/src/Avalonia.Base/Threading/DispatcherPriorityAwaitable.cs:7` vs `:16`) —
    an 11.3.18-compiled await throws `TypeLoadException` ("value type mismatch") at 12.x
    runtime. The settle instead uses `await Task.Delay(quiet)` (sync-context resume) +
    `await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Loaded).GetTask()`
    — the same Tier-P members `UiDispatcher` already proves on both legs. Signature-level
    verification is NOT enough for awaited types: the awaitable's ref-vs-value shape is
    baked into the compiled state machine.
  - `DispatcherPriority.Loaded` is public on both lines and documented "processed after
    layout and render but before input" (`DispatcherPriority.cs:77-80`, byte-identical);
    the layout pass itself executes inside the `Render`-priority dispatcher job scheduled
    via `MediaContext` (`LayoutManager.cs:347-354`, `MediaContext.cs:90-106`, both lines) —
    so a `Loaded`-priority continuation is the "completed layout pass" guarantee, and
    `Dispatcher.RunJobs()` pumps layout in headless tests.
  - There is **no public DispatcherTimer fast-forward** (`ForceFire` is internal test infra
    in Avalonia's own repo, both lines) — settle tests therefore use short real settle
    windows (≤50 ms) plus the per-call `settleMs` option; never wall-clock 250 ms in tests.
  - Fingerprint props all public + identical across lines: `Visual.Bounds`/`IsVisible`,
    `InputElement.IsEnabled`, `StyledElement.Classes` (pseudo-classes readable via plain
    enumeration; only externally add/remove-guarded), `TextBlock.Text`, `TextBox.Text`,
    `ContentControl.Content`; `Popup.IsOpenProperty` and `Visual.IsVisibleProperty` (the
    field `WindowBase` overrides the default of) public statics on both lines.

## File structure

- Modify: `src/XamlMcp.Protocol/ObservationDtos.cs` (create), `PropertyDtos.cs`,
  `PseudoClassDtos.cs`, `InputDtos.cs`, `ActionDtos.cs` (additive fields)
- Modify: `src/XamlMcp.Avalonia/Dispatch/UiDispatcher.cs` (async overload)
- Modify: `src/XamlMcp.Avalonia/Nodes/PopupRegistry.cs` (journal + window-visibility
  subscription), `Nodes/TreeService.cs` (scoped-snapshot entry point)
- Create: `src/XamlMcp.Avalonia/Observation/TreeFingerprint.cs`, `Observation/ChangeDiff.cs`,
  `Observation/ObservationService.cs`
- Modify: `src/XamlMcp.Avalonia/InspectorService.cs` (four mutating cases become observed
  async dispatches; `observe` capability key)
- Test: `tests/XamlMcp.Tests/Dispatch/UiDispatcherAsyncTests.cs`,
  `tests/XamlMcp.Tests/Nodes/PopupJournalTests.cs`,
  `tests/XamlMcp.Tests/Observation/FingerprintDiffTests.cs`,
  `tests/XamlMcp.Tests/Observation/ObservationServiceTests.cs`,
  `tests/XamlMcp.Tests/Protocol/ObservationDtoTests.cs`,
  `tests/XamlMcp.Tests/EndToEnd/LiveAttachTests.cs` (extension)

---

### Task 0: Preflight `[inline]`

- [x] `git tag --list m6` shows the tag; `git status` clean except this plan.
- [x] Both legs green at 264/264 (`dotnet test`; `dotnet test -p:AvaloniaTestVersion=12.1.0`).
- [x] Commit plan + roadmap row `plan written`:
  `git commit -m "docs(m7): interaction effect observation implementation plan"`.

---

### Task 1: Protocol DTOs `[inline]`

**Files:**
- Create: `src/XamlMcp.Protocol/ObservationDtos.cs`
- Modify: `src/XamlMcp.Protocol/PropertyDtos.cs`, `PseudoClassDtos.cs`, `InputDtos.cs`,
  `ActionDtos.cs`
- Test: `tests/XamlMcp.Tests/Protocol/ObservationDtoTests.cs`

**Interfaces (produced — later tasks depend on these exact shapes):**

```csharp
// ObservationDtos.cs — namespace XamlMcp.Protocol
/// <summary>Options for the §8.5 observe cycle on mutating tools. Omitted = observe with
/// defaults; Enabled=false skips observation entirely.</summary>
public sealed record ObserveOptionsDto
{
    public bool Enabled { get; init; } = true;
    /// <summary>Quiet period after the mutation before the second fingerprint; clamped
    /// server-side to 0..5000.</summary>
    public int SettleMs { get; init; } = 250;
    /// <summary>none | targetSubtree | window — opt-in scoped snapshot carrying a NEW
    /// snapshotId (§6 rules: it invalidates all prior refs).</summary>
    public string Snapshot { get; init; } = "none";
    /// <summary>Per-window pixel hash via the §8.4 render path; reported as renderChanged.</summary>
    public bool PixelHash { get; init; }
}

/// <summary>A node identified structurally (path + type + name) — never by node id, which
/// would be stale by the time the digest is read (§8.5).</summary>
public sealed record DigestNodeDto(string Path, string Type, string? Name);

/// <summary>One observed property transition on a surviving node.</summary>
public sealed record DigestPropertyChangeDto(
    DigestNodeDto Node, string Property, string? OldValue, string? NewValue);

/// <summary>A top-level lifecycle event (popup-opened | popup-closed | window-shown |
/// window-hidden), journal-sourced so open+close inside one settle window still reports.</summary>
public sealed record DigestTopLevelChangeDto(string Kind, string Type, string? Name);

/// <summary>The §8.5 change digest. Lists are capped (first N per category); *Total counts
/// carry the real magnitudes so virtualized churn cannot flood the response.</summary>
public sealed record ChangeDigestDto(
    IReadOnlyList<DigestNodeDto> NodesAdded, int NodesAddedTotal,
    IReadOnlyList<DigestNodeDto> NodesRemoved, int NodesRemovedTotal,
    IReadOnlyList<DigestPropertyChangeDto> PropertyChanges, int PropertyChangesTotal,
    IReadOnlyList<DigestTopLevelChangeDto> TopLevelChanges, int TopLevelChangesTotal,
    IReadOnlyList<string>? RenderChanged,
    int SettleMs,
    string Attribution);

/// <summary>The opt-in scoped snapshot: a fresh depth-limited tree with a NEW snapshotId.</summary>
public sealed record ObservedSnapshotDto(TreeResult Tree);
```

Result-record additions (each gains two trailing optional params → additive wire fields):

```csharp
public sealed record SetPropResult(ValueDto EffectiveValue, string NewPriority,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);
public sealed record PseudoClassResult(IReadOnlyList<string> Classes,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);
public sealed record InputResult(string Mechanism, string Kind, string? TargetType,
    string? TargetName, ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);
public sealed record ActionResult(string Pattern, ValueDto? State,
    ChangeDigestDto? Digest = null, ObservedSnapshotDto? Snapshot = null);
```

Request-record additions (one per mutating request, `SetPropRequest`/`PseudoClassRequest`/
`InputRequest`/`ActionRequest`):

```csharp
    /// <summary>§8.5 observation options; null means observe with defaults.</summary>
    public ObserveOptionsDto? Observe { get; init; }
```

**Steps:**

- [x] **Step 1: Failing serialization tests** in
  `tests/XamlMcp.Tests/Protocol/ObservationDtoTests.cs`:

```csharp
using System.Text.Json;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Protocol;

public class ObservationDtoTests
{
    [Fact]
    public void Deserializing_Omitted_Observe_Should_Be_Null_And_Defaults_Should_Apply()
    {
        var request = JsonSerializer.Deserialize<SetPropRequest>(
            """{"name":"Width"}""", InspectorJson.Options)!;
        Assert.Null(request.Observe);

        var options = JsonSerializer.Deserialize<ObserveOptionsDto>("{}", InspectorJson.Options)!;
        Assert.True(options.Enabled);
        Assert.Equal(250, options.SettleMs);
        Assert.Equal("none", options.Snapshot);
        Assert.False(options.PixelHash);
    }

    [Fact]
    public void Serializing_A_Result_Without_Digest_Should_Omit_The_Fields()
    {
        var json = JsonSerializer.Serialize(
            new PseudoClassResult(["a"]), InspectorJson.Options);
        Assert.DoesNotContain("digest", json);
        Assert.DoesNotContain("snapshot", json);
    }

    [Fact]
    public void RoundTripping_A_Digest_Should_Preserve_Categories_And_Totals()
    {
        var digest = new ChangeDigestDto(
            [new DigestNodeDto("/Window/StackPanel[0]/Button#go", "Button", "go")], 5,
            [], 0,
            [new DigestPropertyChangeDto(
                new DigestNodeDto("/Window", "Window", null), "isVisible", "true", "false")], 1,
            [new DigestTopLevelChangeDto("popup-opened", "PopupRoot", null)], 1,
            null, 250, "attribution note");
        var back = JsonSerializer.Deserialize<ChangeDigestDto>(
            JsonSerializer.Serialize(digest, InspectorJson.Options), InspectorJson.Options)!;
        Assert.Equal(5, back.NodesAddedTotal);
        Assert.Equal("isVisible", back.PropertyChanges[0].Property);
        Assert.Equal("popup-opened", back.TopLevelChanges[0].Kind);
    }
}
```

- [x] **Step 2: RED** — `dotnet test --filter "FullyQualifiedName~ObservationDtoTests"`
  fails to compile (missing types).
- [x] **Step 3: Implement** the DTO file and the request/result additions exactly as above
  (XML docs per existing DTO style, referencing design §8.5).
- [x] **Step 4: GREEN + both full legs** (existing tests must not break — the new result
  params have defaults, so no call-site edits are expected; fix any that construct results
  positionally with extra args).
- [x] **Step 5: Commit** — `git commit -m "feat(protocol): observe options, change digest, and scoped snapshot DTOs"`.

---

### Task 2: UiDispatcher async-operation overload `[inline]`

**Files:**
- Modify: `src/XamlMcp.Avalonia/Dispatch/UiDispatcher.cs`
- Test: `tests/XamlMcp.Tests/Dispatch/UiDispatcherAsyncTests.cs` (create; mirror the
  existing UiDispatcher test file's conventions if one exists — check
  `tests/XamlMcp.Tests/Dispatch/`)

**Interfaces:**
- Produces: `public Task<T> RunAsync<T>(Func<Task<T>> operation, TimeSpan? timeout = null,
  CancellationToken cancellationToken = default)` — same serialization gate, same error
  taxonomy: abort-succeeded (never started) → `AppUnresponsive`; started-but-unfinished at
  timeout → `OutcomeIndeterminate`.

**Key implementation (complete):**

```csharp
    /// <summary>Runs an async <paramref name="operation"/> on the UI thread (it may await —
    /// e.g. the §8.5 settle window — without blocking that thread) and returns its result.
    /// Same serialization and error taxonomy as the sync overload: once the operation's
    /// synchronous head has started, a timeout is <c>outcome-indeterminate</c> — the
    /// mutation may already be applied.</summary>
    public async Task<T> RunAsync<T>(
        Func<Task<T>> operation, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var effectiveTimeout = timeout ?? DefaultTimeout;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Explicit type argument selects InvokeAsync<TResult>(Func<TResult>) with
            // TResult = Task<T>: the returned DispatcherOperation is abortable while queued,
            // which the Func<Task> overloads (plain Task, no Abort) are not.
            var dispatched = Dispatcher.UIThread.InvokeAsync<Task<T>>(() => operation());
            var task = dispatched.GetTask().Unwrap();

            using var delayCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var completed = await Task.WhenAny(task, Task.Delay(effectiveTimeout, delayCts.Token))
                .ConfigureAwait(false);
            if (completed == task)
            {
                delayCts.Cancel();
                return await task.ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                dispatched.Abort();
                Observe(task);
                throw new OperationCanceledException(cancellationToken);
            }

            var aborted = dispatched.Abort();
            Observe(task);
            throw aborted
                ? new InspectorRpcException(
                    InspectorErrorCode.AppUnresponsive,
                    $"The UI thread did not accept the operation within {effectiveTimeout.TotalMilliseconds:0} ms; nothing was mutated.")
                : new InspectorRpcException(
                    InspectorErrorCode.OutcomeIndeterminate,
                    $"The operation started but did not finish within {effectiveTimeout.TotalMilliseconds:0} ms; it may still complete - re-query before trusting any state.");
        }
        finally
        {
            _gate.Release();
        }
    }
```

**Steps:**

- [x] **Step 1: Failing tests** in `tests/XamlMcp.Tests/Dispatch/UiDispatcherAsyncTests.cs`
  (conventions: `HeadlessFixture.Dispatch` pumps the dispatcher; these tests instead drive
  the dispatcher from the test thread the way existing UiDispatcher tests do — READ the
  existing UiDispatcher test file first and mirror its session/pumping approach exactly):
  - `Calling_RunAsync_With_An_Async_Operation_Should_Return_Its_Result` — operation does
    `await Task.Delay(10)` then returns 42; assert 42.
  - `Calling_RunAsync_Should_Serialize_Async_Operations` — start op A (awaits a
    `TaskCompletionSource` inside), start op B; assert B's operation body has not run
    before A's TCS completes; then both finish in order.
  - `An_Async_Operation_Exceeding_The_Timeout_After_Starting_Should_Report_Outcome_Indeterminate`
    — operation awaits a never-completing TCS; timeout 100 ms; assert
    `InspectorErrorCode.OutcomeIndeterminate`.
  - `An_Async_Operation_That_Throws_Should_Propagate_The_Exception` — operation throws
    `InvalidOperationException` after an await; assert it propagates unchanged.
- [x] **Step 2: RED** (`--filter "FullyQualifiedName~UiDispatcherAsyncTests"` — compile
  failure: no such overload).
- [x] **Step 3: Implement** exactly as above.
- [x] **Step 4: GREEN + both full legs.**
- [x] **Step 5: Commit** — `git commit -m "feat(dispatch): async-operation UiDispatcher overload with the section-4 abort taxonomy"`.

---

### Task 3: PopupRegistry journal `[inline]`

**Files:**
- Modify: `src/XamlMcp.Avalonia/Nodes/PopupRegistry.cs`
- Test: `tests/XamlMcp.Tests/Nodes/PopupJournalTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  public readonly record struct TopLevelJournalEntry(string Kind, string TypeName, string? Name);
  public long JournalVersion { get; }                       // monotonic, starts at 0
  public IReadOnlyList<TopLevelJournalEntry> JournalSince(long version);
  ```
  Kinds: `"popup-opened"`, `"popup-closed"`, `"window-shown"`, `"window-hidden"`.
  `TypeName`/`Name` describe the popup's `Child` (or the window). The journal is a bounded
  ring (keep the most recent `JournalCapacity = 256` entries); `JournalSince(v)` returns
  entries recorded after version `v` that are still in the ring (older ones fell off — the
  caller's category caps make that acceptable).

**Behavioral notes:**
- The existing `Popup.IsOpenProperty` class handler now also journals close (`IsOpen`
  false) — previously it only tracked opens. New second class-level subscription:
  `Visual.IsVisibleProperty.Changed.AddClassHandler<global::Avalonia.Controls.WindowBase>(...)`
  journaling shown/hidden (design §8.5's `WindowBase.IsVisibleProperty.Changed` bullet —
  the property IS `Visual.IsVisibleProperty`; `WindowBase` only overrides its default).
  Dispose both subscriptions.
- M7's ObservationService only READS the journal — the design's "lifecycle ownership stays
  in one place" rule.

**Steps:**

- [x] **Step 1: Failing tests** in `tests/XamlMcp.Tests/Nodes/PopupJournalTests.cs`
  (headless, `HeadlessFixture.Dispatch`):
  - `Opening_And_Closing_A_Popup_Should_Journal_Both_Entries` — window + `Popup { Child =
    new TextBlock() }` attached to the window's content panel; capture `v0 =
    registry.JournalVersion`; set `popup.IsOpen = true` then `false`;
    `JournalSince(v0)` contains `("popup-opened", ...)` then `("popup-closed", ...)`.
  - `Hiding_A_Window_Should_Journal_Window_Hidden` — `window.Hide()` after show →
    `("window-hidden", "Window", ...)` present. (Show/hide via real `Window.Show/Hide` so
    the `IsVisible` transition is genuine.)
  - `JournalSince_Should_Not_Return_Entries_Before_The_Version` — journal something,
    capture v1, journal more; `JournalSince(v1)` excludes the first batch.
  - `The_Journal_Should_Cap_At_Capacity` — loop 300 popup open/close toggles; total
    retained ≤ 256 and `JournalVersion` reflects all 600 events.
- [x] **Step 2: RED.**
- [x] **Step 3: Implement** — entries appended under a small `lock` (class handlers run on
  the UI thread, but the journal reader contract shouldn't silently rely on it), ring via
  `Queue<(long Version, TopLevelJournalEntry Entry)>` with dequeue-past-capacity; update the
  class doc comment (drop the "arrive with M7" note).
- [x] **Step 4: GREEN + both full legs.**
- [x] **Step 5: Commit** — `git commit -m "feat(nodes): popup/window lifecycle journal on the popup registry"`.

---

### Task 4: Fingerprint + diff engine `[inline]`

**Files:**
- Create: `src/XamlMcp.Avalonia/Observation/TreeFingerprint.cs`,
  `src/XamlMcp.Avalonia/Observation/ChangeDiff.cs`
- Test: `tests/XamlMcp.Tests/Observation/FingerprintDiffTests.cs`

**Interfaces:**
- Produces:
  ```csharp
  // TreeFingerprint.cs
  public sealed record NodeFacts(string Path, string Type, string? Name,
      bool IsVisible, bool IsEnabled, string Bounds, string Classes, string? Text);
  public sealed class TreeFingerprint
  {
      public const int MaxNodes = 10_000;
      public IReadOnlyDictionary<global::Avalonia.AvaloniaObject, NodeFacts> Nodes { get; }
      public static TreeFingerprint Capture(IReadOnlyList<global::Avalonia.Controls.TopLevel> roots);
  }
  // ChangeDiff.cs
  public static class ChangeDiff
  {
      public const int MaxEntriesPerCategory = 20;
      public const string AttributionNote =
          "Changes are correlated by settle window, not proven causality: unrelated app "
          + "activity (timers, async work) inside the window is reported too.";
      public static ChangeDigestDto Diff(
          TreeFingerprint before, TreeFingerprint after,
          IReadOnlyList<TopLevelJournalEntry> journal,
          IReadOnlyList<string>? renderChanged, int settleMs);
  }
  ```
- Consumes: Task 1 DTOs, Task 3 `TopLevelJournalEntry`.

**Behavioral contract:**
- `Capture`: visual-tree DFS from each root (same `GetVisualChildren` walk as
  `TreeService`), reference-keyed dictionary
  (`new Dictionary<AvaloniaObject, NodeFacts>(ReferenceEqualityComparer.Instance)`), hard
  cap `MaxNodes` total. Facts: `Path` = `/Type#name` segments with a `[i]` sibling index on
  unnamed nodes (e.g. `/Window/StackPanel[0]/Button#go`); `IsVisible`/`IsEnabled` (false for
  non-`InputElement`s is fine — use `(node as InputElement)?.IsEnabled ?? true`);
  `Bounds` via `bounds.ToString()` (invariant); `Classes` = space-joined `Classes` (includes
  pseudo-classes); `Text` = the same extraction rule as `TreeService.ExtractText`
  (TextBlock/TextBox/ContentControl-string), truncated at 256 like the tree walk.
- `Diff`: added = keys in `after` not in `before` (report `after`'s facts); removed =
  reverse; property changes for surviving keys, one `DigestPropertyChangeDto` per changed
  fact with property names `isVisible`, `isEnabled`, `bounds`, `classes`, `text` (old/new as
  strings; booleans lowercase). Each category truncated to `MaxEntriesPerCategory` with the
  true total carried. `TopLevelChanges` = journal entries mapped 1:1 (capped + total).
  `RenderChanged`/`SettleMs`/`AttributionNote` pass through.

**Steps:**

- [x] **Step 1: Failing tests** in
  `tests/XamlMcp.Tests/Observation/FingerprintDiffTests.cs` (headless; build window,
  `RenderTick` helper pattern from `InputServiceTests` where bounds matter):
  - `Collapsing_A_Panel_Should_Report_The_Visibility_Change_And_Removed_Descendants` —
    window with `StackPanel > Border(name="panel") > TextBlock("inside")`; capture; set
    `panel.IsVisible = false`; **visual-tree note:** hiding does not detach, so assert the
    `isVisible` property change on `#panel` (`"true"` → `"false"`); then ALSO remove the
    Border from its parent's `Children`, recapture, and assert `#panel` and its TextBlock
    appear in `NodesRemoved` with correct paths.
  - `Adding_A_Child_Should_Report_Node_Added_With_Path` — add a named Button to the panel
    between captures; assert one `NodesAdded` entry with `Type = "Button"`, `Name` set, path
    prefix matching the parent chain.
  - `Text_And_Class_Changes_Should_Report_Old_And_New` — change a TextBlock's `Text` and
    add a style class; assert both `DigestPropertyChangeDto`s with exact old/new strings.
  - `Category_Caps_Should_Truncate_But_Count_All` — add 30 children between captures;
    `NodesAdded.Count == 20`, `NodesAddedTotal == 30`.
  - `Capture_Should_Stop_At_The_Node_Cap` — synthetic deep/wide tree above 10_000 is
    impractical; instead assert via a small custom cap: NOT configurable per the interface —
    so instead assert `Capture` on the normal window stays under the cap and contains the
    window itself (smoke), and leave the ceiling untested (documented constant).
  - `Journal_Entries_Should_Map_Into_TopLevelChanges` — feed a fabricated journal list of
    2 entries into `Diff` with identical fingerprints; assert both mapped and
    `TopLevelChangesTotal == 2`.
- [x] **Step 2: RED.**
- [x] **Step 3: Implement** both files per the contract.
- [x] **Step 4: GREEN + both full legs.**
- [x] **Step 5: Commit** — `git commit -m "feat(observation): bounded tree fingerprint and capped change diff"`.

---

### Task 5: ObservationService + dispatch wiring `[inline]`

**Files:**
- Create: `src/XamlMcp.Avalonia/Observation/ObservationService.cs`
- Modify: `src/XamlMcp.Avalonia/Nodes/TreeService.cs` (scoped-snapshot entry point),
  `src/XamlMcp.Avalonia/InspectorService.cs`
- Test: `tests/XamlMcp.Tests/Observation/ObservationServiceTests.cs`

**Interfaces:**
- TreeService gains:
  ```csharp
  /// <summary>§8.5 scoped snapshot: a fresh snapshot (NEW snapshotId, invalidating all
  /// prior refs) walked from <paramref name="root"/>.</summary>
  public TreeResult SnapshotSubtree(global::Avalonia.AvaloniaObject root, int maxNodes = 500)
  ```
  (implementation: `nodes.BeginSnapshot()` + the existing `WalkSiblings` on a single-element
  root list, visual scope, unlimited depth within `maxNodes`.)
- ObservationService:
  ```csharp
  public sealed class ObservationService(
      IRootsProvider roots, PopupRegistry popups, TreeService tree)
  {
      public const int MaxSettleMs = 5000;
      /// <summary>Runs <paramref name="mutate"/> under the §8.5 observe cycle. Must be
      /// invoked ON the UI thread (via UiDispatcher.RunAsync(Func&lt;Task&lt;T&gt;&gt;)).</summary>
      public async Task<(T Result, ChangeDigestDto? Digest, ObservedSnapshotDto? Snapshot)>
          RunObservedAsync<T>(ObserveOptionsDto? options, NodeRef? scope, Func<T> mutate);
  }
  ```
- InspectorService: the four mutating cases become (pattern, applied to all four):
  ```csharp
  "setProp" => RunOnUiThreadObserved(
      request, r => r.Observe, r => r.Ref,
      r => _properties.SetProp(r),
      (result, digest, snapshot) => result with { Digest = digest, Snapshot = snapshot },
      cancellationToken),
  ```
  — concretely a private helper:
  ```csharp
  private Task<object?> RunObserved<TRequest, TResult>(
      JsonRpcRequest request,
      Func<TRequest, ObserveOptionsDto?> observe,
      Func<TRequest, NodeRef?> scope,
      Func<TRequest, TResult> mutate,
      Func<TResult, ChangeDigestDto?, ObservedSnapshotDto?, TResult> attach,
      CancellationToken cancellationToken) where TRequest : new()
  {
      var typed = Params<TRequest>(request);
      var options = observe(typed);
      var settle = TimeSpan.FromMilliseconds(
          Math.Clamp(options?.SettleMs ?? 250, 0, ObservationService.MaxSettleMs));
      // The settle window rides on top of the normal §4 budget - otherwise a long settle
      // would eat the whole timeout and misreport outcome-indeterminate.
      var timeout = UiDispatcher.DefaultTimeout + (options?.Enabled ?? true ? settle : TimeSpan.Zero);
      return _dispatcher.RunAsync<object?>(async () =>
      {
          var (result, digest, snapshot) =
              await _observation.RunObservedAsync(options, scope(typed), () => mutate(typed));
          return attach(result, digest, snapshot);
      }, timeout, cancellationToken);
  }
  ```
  plus `_observation = new ObservationService(roots, popups, _tree)` — note this requires
  `InspectorService`'s ctor to receive the `PopupRegistry` (it currently does not — check
  `AttachExtensions.AttachCore` for where the registry lives and thread it through; that is
  an internal composition change, not a public-API break, but update every ctor call site
  incl. tests' `CreateService` helpers).
  Capabilities: add `["observe"] = true` after `"pseudo-class"`.

**RunObservedAsync contract (the §8.5 cycle, in order):**
1. `options?.Enabled == false` → run `mutate()`, return `(result, null, null)`.
2. Resolve the scope ref BEFORE mutating (it may be detached/removed by the mutation);
   staleness errors propagate per the existing validation-order rule. A null/unresolvable
   scope (input without ref) degrades snapshot `targetSubtree` → `window` → primary root.
3. `before = TreeFingerprint.Capture(roots.GetRoots())`; `journalV0 = popups.JournalVersion`.
4. `result = mutate()`.
5. Settle: `await global::Avalonia.Threading.Dispatcher.UIThread.AwaitWithPriority(
   Task.Delay(settle), global::Avalonia.Threading.DispatcherPriority.Loaded);` — the quiet
   period, resumed after a completed layout+render pass (verified fact: `Loaded` runs after
   the `Render`-priority job that executes layout). `settle` already clamped by the caller;
   clamp again defensively in the service (`Math.Clamp(options?.SettleMs ?? 250, 0, MaxSettleMs)`).
6. `after = TreeFingerprint.Capture(roots.GetRoots())` (re-read roots — popups/windows may
   have appeared); `journal = popups.JournalSince(journalV0)`.
7. Pixel hash when `options?.PixelHash == true`: per root TopLevel with positive bounds,
   render via `RenderTargetBitmap` at the §8.4 path (same pattern as `ScreenshotService`:
   `new RenderTargetBitmap(pixelSize, new Vector(96, 96))`, `.Render(topLevel)`, `.Save`
   to `MemoryStream`) and SHA-256 the PNG bytes; `renderChanged` = names/types of roots
   whose before/after hash differs (before-hashes captured in step 3 when the option is on).
   Wrap per-window render in try/catch (Exception) → treat as changed:false and skip
   (rendering must never fail the mutation) — with a comment.
8. `digest = ChangeDiff.Diff(before, after, journal, renderChanged, settleMs)`.
9. Scoped snapshot per `options?.Snapshot`: `"none"`/null → null; `"targetSubtree"` →
   `tree.SnapshotSubtree(resolvedScope)`; `"window"` →
   `tree.SnapshotSubtree(TopLevel.GetTopLevel(resolvedScope as Visual) ?? primaryRoot)`;
   unknown string → `InspectorErrorCode.InvalidQuery` (validated up front in step 2, before
   the mutation runs).
10. Return `(result, digest, snapshot)`.

**Steps:**

- [x] **Step 1: Failing tests** in
  `tests/XamlMcp.Tests/Observation/ObservationServiceTests.cs` — all via
  `HeadlessFixture.Dispatch(async () => ...)` (async overload; the dispatcher pumps
  `Task.Delay` inside the headless session), `settleMs: 25` throughout, plus the two §11
  scenarios through the real `InspectorService.HandleAsync` (construct with a
  `DesktopRootsProvider`-equivalent `ListRootsProvider` + a real `PopupRegistry`):
  - `Observing_A_Visibility_Mutation_Should_Report_The_Change` — service-level:
    `RunObservedAsync(new ObserveOptionsDto { SettleMs = 25 }, scopeRef, () => { panel.IsVisible = false; return 1; })`
    → digest `PropertyChanges` contains `#panel` `isVisible` `"true"→"false"`; result 1.
  - `Observe_Disabled_Should_Skip_The_Digest` — `Enabled = false` → digest and snapshot null.
  - `A_Transient_Flyout_Within_The_Settle_Window_Should_Still_Be_Reported` (§11) — mutate
    opens a `Popup` (attached to the window, `IsOpen = true`) and schedules
    `DispatcherTimer.RunOnce(() => popup.IsOpen = false, TimeSpan.FromMilliseconds(5))`;
    settle 50 ms → digest `TopLevelChanges` contains BOTH `popup-opened` and `popup-closed`
    even though both fingerprints agree.
  - `A_Churning_List_Should_Be_Capped_In_The_Digest` (§11) — mutate adds 30 TextBlocks to a
    panel → `NodesAdded.Count == 20`, `NodesAddedTotal == 30`.
  - `An_Unknown_Snapshot_Option_Should_Report_Invalid_Query_Before_Mutating` — snapshot
    `"everything"` → `InvalidQuery` AND the mutate lambda never ran (assert a flag).
  - `A_Scoped_Snapshot_Should_Carry_A_New_SnapshotId` — snapshot `targetSubtree` on a panel
    ref → `Snapshot.Tree.SnapshotId` differs from the scope ref's snapshot id and the tree's
    root is the panel.
  - `Calling_SetProp_Via_HandleAsync_Should_Attach_A_Digest` (§11 collapse-a-panel,
    end-to-end through dispatch) — `HandleAsync` `setProp` on `#panel` `IsVisible=false`
    with `observe: { settleMs: 25 }` → result JSON round-trips to `SetPropResult` with a
    digest whose `PropertyChanges` includes the panel's `isVisible` change; ALSO assert the
    two read-only paths (`getTree`) still carry NO digest.
  - `PixelHash_Should_Report_RenderChanged_For_A_Visual_Mutation` — `PixelHash = true`,
    mutate flips a Border's `Background` between captures (with `RenderTick` before each
    phase as needed); assert `RenderChanged` non-empty. (Real Skia rendering exists in the
    fixture — the M5 screenshot suite relies on it.)
- [x] **Step 2: RED.**
- [x] **Step 3: Implement** `ObservationService`, `TreeService.SnapshotSubtree`, and the
  `InspectorService` wiring (helper + four cases + ctor threading of `PopupRegistry` +
  `["observe"] = true`). Update `AttachExtensions.AttachCore` and every test
  `CreateService` call site for the new ctor parameter.
- [x] **Step 4: GREEN + both full legs + `dotnet build -c Release src/XamlMcp.Avalonia`.**
- [x] **Step 5: Commit** — `git commit -m "feat(observation): section-8.5 observe cycle with change digest on all mutating tools"`.

---

### Task 6: Live e2e + milestone closeout `[inline]`

**Files:**
- Modify: `tests/XamlMcp.Tests/EndToEnd/LiveAttachTests.cs`, `docs/roadmap.md`, this plan.

- [x] **Step 1: Extend the live test** (ids 12+): `input` click on `incrementButton` with
  `observe: { settleMs: 100 }` → the result carries `digest` whose `propertyChanges`
  includes `counterText`'s `text` transition (`"2"` → `"3"` given the prior clicks); then
  `invokeAction` flyout... TestHost's `flyoutButton` has an attached flyout — drive
  `input` click on `flyoutButton` (which calls `ShowAttachedFlyout` in its handler — VERIFY
  TestHost wiring first; if the handler does not open the flyout, extend TestHostApp's
  existing click handler, not the fixture list) and assert the digest's
  `topLevelChanges` contains `popup-opened`.
- [x] **Step 2: Both full legs green; Release build clean.**
- [x] **Step 3: /verify gate** — live drive per `.claude/skills/verify/SKILL.md`: observed
  click over the real pipe returns a digest; `observe.enabled=false` returns none; probes
  (bad snapshot option, settleMs over cap clamps, not errors).
- [x] **Step 4: Review gates** — `/code-review` + `/codex-review` on `git diff m6..HEAD`;
  triage into fixes or recorded rejections in this plan.
- [x] **Step 5: Closeout** — roadmap row `done (YYYY-MM-DD)`, check boxes, commit
  `docs: M7 closeout - interaction effect observation done`, tag `m7`.

---

## Review triage (m6..HEAD)

Verify gate: PASS — live out-of-process drive over the real pipe: observed click returned a
digest with the counter's text transition; a flyout-opening click reported `popup-opened`
(FlyoutPresenter) from the journal; scoped snapshot minted a new snapshotId with
`renderChanged: ["Window"]`; disabled observe omitted the digest; bad snapshot option →
typed `invalid-query` BEFORE mutating; over-cap settle clamped to 5000. The first drive
also demonstrated (the hard way) that a scoped snapshot invalidates all prior refs — §6
working as designed; the verify skill now documents the ordering gotcha.

Mid-execution discovery (before the review gates, fixed in `2c5e519`):
`Dispatcher.AwaitWithPriority`'s `DispatcherPriorityAwaitable` is a **class on 11.x, struct
on 12.x** → `TypeLoadException` at 12.x runtime from an 11-compiled await. Lesson recorded
in the verified-facts section: signature-level `_reference` checks are insufficient for
awaited/returned types — their ref-vs-value shape is compiled into the caller.

Whole-branch (opus): READY, 5 MINOR; codex: FAIL (4 HIGH / 3 MEDIUM / 1 NIT, no blockers).
Fixed in `e7cdb4f` (failing tests) + the fix commit:

1. **Gate follows abandoned operations** (codex HIGH 1): on timeout/cancel where `Abort()`
   failed, the serialization gate previously released while the zombie op was still
   mid-settle on the UI thread — the next RPC could interleave with it. Now the gate is
   released from the abandoned task's completion continuation (both overloads); pinned by
   an interleaving test (`first-start,first-timeout,released,first-end,second`).
2. **Pixel hash total-pixel ceiling + no buffer duplication** (codex HIGH 3): per-side cap
   alone allowed a ~256 MB 8192² surface; the screenshot path's 16.7 Mpx total cap now also
   applies, and hashing uses `GetBuffer()` instead of `ToArray()`.
3. **Journal ring vs *Total contract* (codex MEDIUM 7): `TopLevelChangesTotal` is now the
   journal-version delta, not the retained-entry count (ring caps at 256).
4. **`renderChanged` reports removed top-levels** (codex MEDIUM 6): union of before/after
   hash keys — a window closed during the mutation is a render change.
5. **Digest `truncated` flag** (codex MEDIUM 5, additive DTO field): when either fingerprint
   hits the 10k node ceiling, the digest says so instead of implying complete add/remove
   totals; pinned by a >10k-node test.
6. **Snapshot-option validation precedes the `enabled` check** (opus MINOR 1).
7. **`SetPropResult.EffectiveValue` timing documented** (opus MINOR 3): read before the
   settle; settle-window reactions belong to the digest.
8. **Coverage pins added** (opus MINOR 5 / codex NIT 8): async `AppUnresponsive` branch,
   `renderChanged` null-when-not-requested, observed `pseudoClass`/`invokeAction` +
   disabled-observe through the real `HandleAsync` boundary.

Rejected, with reasons:
- **12.x multi-dispatcher apps** (codex HIGH 2): verified real on master (`AvaloniaObject`
  captures `Dispatcher.CurrentDispatcher`; `VerifyAccess` enforces it) — but the entire
  agent has assumed the single `Dispatcher.UIThread` since M3 (§4 design: every RPC
  serializes onto it); a secondary-dispatcher top-level would break `getTree` and every
  other tool identically, not just observation. Out of M7 scope; recorded as a design-level
  consideration for the 12.x line (revisit if multi-dispatcher windows become a real usage
  pattern).
- **Public ctor break** (codex HIGH 4): `InspectorService`'s ctor gained the `PopupRegistry`
  parameter without a compat overload. Accepted: the package is `0.1.0-preview` with the
  wire protocol itself declared provisional until M10; consumers construct via
  `AttachXamlMcp()`, not the ctor; a compat overload would create ambiguous registry
  ownership (two registries observing one app). Pre-1.0 breaking changes are the documented
  norm for this repo (M5.5 renamed every identifier; M6 reshaped `PropsResult`).
- **Cap-boundary add/remove asymmetry beyond the flag** (codex MEDIUM 5's "stable sampling"
  suggestion): the `truncated` flag is the honest fix; sampling would trade correctness
  claims for different ones on trees that already exceed the §4 bounded-work envelope.
- **Observe-by-default latency** (opus MINOR 4): §8.5 designed on-by-default; the M8 MCP
  tool descriptions will carry the "pass observe.settleMs 0 / enabled false for rapid
  sequences" guidance (noted for the M8 plan).

Final state: 298/298 both legs; Release build clean; live e2e green.

## Self-review notes (author)

- §8.5 coverage: fingerprint (Task 4), non-blocking settle at layout-complete priority
  (Tasks 2+5), digest with all four categories + caps + attribution (Tasks 4-5), popup/window
  journaling on the registry's existing ownership (Task 3), pixel hash opt-in (Task 5),
  scoped snapshot with new snapshotId (Task 5), on-by-default observe across all four
  mutating tools (Task 5), transient-flyout and churn scenarios from §11 (Task 5 tests +
  Task 6 live).
- The §4 interplay is explicit: settle rides on top of the timeout budget; the async
  dispatcher overload preserves abort taxonomy (Task 2 tests pin it).
- Known simplification: fingerprint walks the visual tree only (the digest's purpose is
  user-visible effect; logical-only changes surface via text/classes/props of visual nodes).
- Deferred by design (§8.5 text): a standalone `observe(durationMs)` tool — natural later
  addition, not scheduled.
