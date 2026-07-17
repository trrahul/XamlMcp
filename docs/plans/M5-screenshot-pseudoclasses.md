# M5 — Screenshot, pseudo-classes: Implementation Plan
> Historical record - written before the M5.5 rename to XamlMcp; names herein are pre-rename.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `screenshot` (design §8.4: `RenderTargetBitmap` PNG with DPI/background options and a
size cap returning typed `too-large`) and `pseudoClass` (§8.2: public
`PseudoClassesExtensions.Set`), with headless render assertions (non-empty PNG, expected
dimensions) and pseudo-class effects visible through `getProps`.

**Architecture:** A `ScreenshotService` and a `PseudoClassService` beside the existing
node-scoped services, composed inside `InspectorService`. The headless test session (and
TestHost `--headless`) switch from stub drawing to **Skia headless drawing** — the default
headless render interface returns a stub whose `Save` writes nothing (verified), so real PNG
assertions require `UseSkia()` + `UseHeadlessDrawing = false`, the same arrangement Avalonia's
own render tests use.

**Execution mode (roadmap M5 = subagent):** Tasks 1–3 `[subagent]`, Task 4 gates `[inline]`.

## Global Constraints

- Agent compiles against Avalonia `11.3.18`; nothing compile-time differs between lines.
- Matrix gate before any commit: `dotnet test` AND `dotnet test -p:AvaloniaTestVersion=12.1.0`.
- Typed errors only via `InspectorRpcException`; staleness first; bounded responses (§4).
- All UI access via `UiDispatcher`/`HeadlessFixture.Dispatch`. TDD; conventional commits; no AI
  trailers.

## Verified API facts (from `_reference/`, both lines)

- `RenderTargetBitmap` public: ctors `(PixelSize)` / `(PixelSize, Vector dpi)`,
  `Render(Visual)`, `Save(Stream)` (PNG via Bitmap base), `CreateDrawingContext()` (clears) and
  `CreateDrawingContext(bool clear)` — identical signatures on both lines
  (`Media/Imaging/RenderTargetBitmap.cs`).
- `Render(visual)` internally does `CreateDrawingContext()` (clearing) + `ImmediateRenderer`
  (internal) — so a background fill CANNOT precede `Render` on the same bitmap. **Background
  mechanism = two-bitmap composite:** RTB₁.`Render(visual)`; RTB₂ → `CreateDrawingContext(true)`
  → `FillRectangle(bgBrush, rect)` → `DrawImage(RTB₁, rect)` — all public.
- **Headless drawing default is a stub:** `HeadlessPlatformRenderInterface.CreateRenderTargetBitmap`
  returns `HeadlessBitmapStub` whose `Save(Stream)` body is empty (verified 11.x; the design's
  own note says real capture needs `.UseSkia()` + `UseHeadlessDrawing = false`).
- Pseudo-classes: `PseudoClassesExtensions.Set(this IPseudoClasses, string, bool)` public,
  `IPseudoClasses` public, `StyledElement.Classes` implements it — both lines
  (`Controls/PseudoClassesExtensions.cs`).
- DPI route: `TopLevel.RenderScaling` public on both lines. **Hazard:** `IRenderRoot.RenderScaling`
  exists on 11.x but was moved off `IRenderRoot` on 12.x (now on internal `IPresentationSource`)
  — never compile against `IRenderRoot.RenderScaling`; always go through
  `TopLevel.GetTopLevel(visual)?.RenderScaling`.
- `PixelSize.FromSize(Size, double scale)` public.

---

### Task 1: Skia headless drawing for tests + TestHost `[subagent]`

**Files:**
- Modify: `tests/AvaloniaAiInspector.Tests/AvaloniaAiInspector.Tests.csproj`
  (add `<PackageReference Include="Avalonia.Skia" Version="$(AvaloniaTestVersion)" />`)
- Modify: `tests/AvaloniaAiInspector.Tests/Compat/HeadlessFixture.cs` (TestApp builder:
  `AppBuilder.Configure<TestApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })`)
- Modify: `tests/TestHost/TestHost.csproj` (add `Avalonia.Skia` 11.3.18),
  `tests/TestHost/Program.cs` (`--headless` branch gains `.UseSkia()` +
  `UseHeadlessDrawing = false` — the live screenshot gate in Task 4 needs real pixels)
- Test: `tests/AvaloniaAiInspector.Tests/Compat/SkiaRenderSmokeTests.cs`

**Steps:**
- [ ] Failing smoke test `Rendering_A_Shown_Window_To_A_Bitmap_Should_Produce_Png_Bytes`:
  inside `HeadlessFixture.Dispatch`, shown 100×50 window, `new RenderTargetBitmap(new PixelSize(100, 50))`,
  `Render(window)`, `Save(memoryStream)` → assert bytes start with the PNG signature
  `89 50 4E 47` and length > 8. (Fails today: stub writes nothing.)
- [ ] Commit `test(agent): failing smoke test for real headless rendering`.
- [ ] Wire Skia; **entire existing suite must stay green on both legs** (193 tests are the
  regression net for this session-wide change); commit
  `feat(tests): Skia headless drawing - real render surface for tests and TestHost`.

### Task 2: ScreenshotService + `screenshot` RPC `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Values/ScreenshotService.cs`
- Create: `src/AvaloniaAiInspector.Protocol/ScreenshotDtos.cs`
- Modify: `src/AvaloniaAiInspector.Agent/InspectorService.cs` (compose + `"screenshot"`)
- Test: `tests/AvaloniaAiInspector.Tests/Values/ScreenshotServiceTests.cs`

**Interfaces:**

```csharp
// Protocol:
public sealed record ScreenshotRequest
{
    public NodeRef? Ref { get; init; }        // null = first root from IRootsProvider
    public string? Background { get; init; }  // Color.Parse'able; null = transparent
    public int MaxBytes { get; init; } = 2 * 1024 * 1024;
}
public sealed record ScreenshotResult(
    string Format,        // "png"
    int PixelWidth,
    int PixelHeight,
    double Scaling,
    byte[] Data);         // STJ base64

// Agent:
public sealed class ScreenshotService(NodeRegistry nodes, IRootsProvider roots)
{
    public ScreenshotResult Capture(ScreenshotRequest request);   // UI thread only
}
```

Capture: resolve `Ref` (staleness first) → must be a `Visual` (else `InvalidQuery`); null `Ref` →
first root or `InvalidQuery` when none. Size = `visual.Bounds.Size`; empty → `InvalidQuery`
("node has no rendered bounds - is it visible and laid out?"). Scaling =
`TopLevel.GetTopLevel(visual)?.RenderScaling ?? 1.0` (the §8.4 DPI note; never
`IRenderRoot.RenderScaling` — 12.x hazard above). `PixelSize.FromSize(size, scaling)`, dpi
vector `new Vector(96 * scaling, 96 * scaling)`. Render; when `Background` present:
`Color.Parse` (bad → `InvalidQuery`) and the two-bitmap composite (facts above). `Save` to
`MemoryStream`; `bytes.Length > MaxBytes` → `InspectorRpcException(TooLarge, …)` naming actual
vs cap; `MaxBytes <= 0` → `InvalidQuery`. Result carries the pixel size + scaling.
Capabilities `Tools` gains `["screenshot"] = true`.

**Steps:**
- [ ] Failing tests: shown 120×80 window → PNG signature + `PixelWidth == 120 && PixelHeight == 80`
  (scaling 1.0 headless) and decoded non-empty data; child-control capture uses the CHILD's
  bounds; `Background = "#FFFF0000"` produces bytes that differ from the transparent render
  (byte-array inequality is enough); tiny `MaxBytes` (e.g. 10) → `TooLarge`; `MaxBytes = 0` →
  `InvalidQuery`; stale ref → `StaleSnapshot`; unparseable background → `InvalidQuery`;
  capabilities include `screenshot`.
- [ ] Commit `test(agent): failing tests for screenshot capture`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): screenshot - RenderTargetBitmap PNG with DPI, background fill, size cap`.

### Task 3: PseudoClassService + `pseudoClass` RPC `[subagent]`

**Files:**
- Create: `src/AvaloniaAiInspector.Agent/Values/PseudoClassService.cs`
- Create: `src/AvaloniaAiInspector.Protocol/PseudoClassDtos.cs`
- Modify: `src/AvaloniaAiInspector.Agent/InspectorService.cs` (compose + `"pseudoClass"`)
- Test: `tests/AvaloniaAiInspector.Tests/Values/PseudoClassServiceTests.cs`

**Interfaces:**

```csharp
// Protocol:
public sealed record PseudoClassRequest
{
    public NodeRef Ref { get; init; }
    public string Name { get; init; } = "";   // ":pressed"; leading ':' added when missing
    public bool On { get; init; }
}
public sealed record PseudoClassResult(IReadOnlyList<string> Classes);  // full list incl. pseudo

// Agent:
public sealed class PseudoClassService(NodeRegistry nodes)
{
    public PseudoClassResult Set(PseudoClassRequest request);   // UI thread only
}
```

Set: resolve (staleness first) → must be `StyledElement` (else `InvalidQuery`); empty `Name` →
`InvalidQuery`; normalize the leading `:`;
`((IPseudoClasses)element.Classes).Set(name, request.On)` (public `PseudoClassesExtensions.Set`,
§8.2 — the guard-free route F12 uses); result = snapshot of `element.Classes` (pseudo included —
they share the list, M3 fact). Capabilities gains `["pseudo-class"] = true`.

**Steps:**
- [ ] Failing tests: toggling `:pointerover` on → returned classes contain it; off → gone;
  **roadmap exit criterion:** window `Styles` has
  `Style(x => x.OfType<Button>().Class(":pointerover"))` setting `Background` red — after the
  toggle, `getProps` on the button reports `Background` red with a style-priority source (the
  toggle is *visible in props output*); name without `:` normalizes; non-StyledElement ref →
  `InvalidQuery`; stale ref → `StaleSnapshot`; capabilities include `pseudo-class`.
- [ ] Commit `test(agent): failing tests for pseudo-class toggling`.
- [ ] Implement; green; matrix gate; commit
  `feat(agent): pseudoClass - public IPseudoClasses.Set with props-visible effects`.

### Task 4: Gates + closeout `[inline]`

- [x] Full suite green both legs (211/211 after review fixes); `dotnet pack` Agent + Protocol.
- [x] Verify gate: `LiveAttachTests` extended — a real PNG (signature + nonzero dimensions)
  rendered by the TestHost process and delivered over the pipe.
- [x] `/code-review` (opus whole-branch) + `/codex-review` on `m4..HEAD`; triage below.
- [x] Roadmap M5 → `done`; tag `m5`.

## Review triage (m4..HEAD)

Whole-branch (opus): READY — full 11.x/12.x hazard sweep of the new files found no third
compile-vs-runtime hazard beyond the two this milestone already caught and fixed
(`IRenderRoot.RenderScaling` absent on 12.x; `PseudolassesExtensions` holder-class typo).
Codex: FAIL — 2 HIGH / 1 MEDIUM:

**Fixed** (commits `0088a20` + `62b160d`):

1. **Server-side resource ceilings** (codex HIGH): screenshot pixel dimensions are now capped
   (8192/side, 16M total) *before* any bitmap allocation, and the byte cap is
   `min(request.MaxBytes, 8 MiB)` — the client can lower the ceiling, never raise it (§4
   bounded responses).
2. **Composite fill/dest rounding** (codex MEDIUM): the background fill and `DrawImage` dest
   now use the final bitmap's own logical size instead of the DIP bounds, closing the
   transparent-edge gap `PixelSize.FromSize`'s round-up produced on fractional sizes.

**Refuted after red-green investigation** (recorded in detail because both reviewers and the
orchestrator initially believed it):

- *Positioned-child captures clip/blank on 11.x* (codex HIGH): the claim was sourced from
  `_reference/Avalonia-11`, which was pinned at `release/11.3.9`. The failing-test-first
  discipline showed the repro PASSING on the real 11.3.18 package; upstream fixed non-zero
  bounds rendering (PR #20174, commit `e365849`) before this project's floor. The clone is now
  re-pinned to tag `11.3.18` and CLAUDE.md documents the keep-clones-at-the-floor rule.

**Deferred (whole-branch triage):** null-`Ref` screenshot root not `Record`ed (result carries
no ref field — traceability nicety); pseudo-class toggles are last-write-wins vs. internal
control state (documented on the service; same semantics as F12); the M8 MCP reader must size
its frame cap ≥ `MaxBytes × ~1.37` (carried to M8); `InspectorService` ctor doc omits the two
new services (cosmetic); suite now carries a native SkiaSharp dependency (CI-portability note).

## Self-review notes

- Roadmap M5 exit = "headless render assertions (non-empty PNG, expected dimensions);
  pseudo-class toggles visible in props output" → Tasks 1+2 (PNG signature + pixel dimensions),
  Task 3 (props-visible style activation).
- The §8.4 caveats (no GPU content, popups excluded from window renders, local-origin render)
  are MCP tool-description text — that surface is M8; nothing to implement here beyond honest
  behavior.
- The screenshot response rides inside a JSON-RPC frame as base64 (~1.37× raw): the 2 MiB
  default `MaxBytes` stays within sane frame sizes; the agent's 1 MiB read cap gates only
  *requests*, not responses. Clients (and the live test) read with a larger cap — already the
  case since M3.
- Session-wide Skia switch (Task 1) is the risk point; the full existing suite on both legs is
  the regression gate before anything else lands on top.
