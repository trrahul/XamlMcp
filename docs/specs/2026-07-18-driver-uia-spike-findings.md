# XamlMcp.Driver UIA spike — findings

Status: recorded 2026-07-18. Feeds the v1 adapters in
[2026-07-17-xamlmcp-driver-design.md](2026-07-17-xamlmcp-driver-design.md) (§Feasibility
spike). Harness: throwaway, not committed — an Avalonia DialogHost app plus a FlaUI.UIA3
dumper; the full recipe (source included) is preserved in
[../plans/driver-uia-spike.md](../plans/driver-uia-spike.md). Recording files cited below
(`rec/11/...`, `rec/12/...`) lived in the session scratchpad and are reproducible by
re-running the plan; they are not committed because raw file-dialog dumps contain
personal file/folder names.

## Environment & coverage matrix

Recorded on: Windows 11 Pro 10.0.26200.8875, UI language `en-US` (region `en-IN`),
.NET SDK 10.0.301, FlaUI.UIA3 **5.0.0**, DialogHost `net8.0` with Avalonia
11.3.18 and 12.1.0 (same source, package-version pivot only — zero code changes needed
between the two lines).

| Cell (spec matrix: 11.3.x + 12.x × Win10 + Win11 × ≥2 locales) | Status |
|---|---|
| Avalonia 11.3.18, Windows 11 26200, en-US | RECORDED |
| Avalonia 12.1.0, Windows 11 26200, en-US | RECORDED |
| Windows 10 (either Avalonia line) | UNVERIFIED — USER ACTION: re-run plan Tasks 3–4 on a Win10 box/VM |
| Second locale (non-English) | UNVERIFIED — USER ACTION: install a language pack, switch display language, re-run Tasks 3–4 |

Locale-independence argument (unverified until the second-locale pass): every selector
below uses AutomationId / window class / ControlType — numeric Win32 control IDs and
fixed class names, never localized `Name` text. Localized names quoted here
("Save", "Cancel", "File name:") are informational only.

## Verified facts

### F1 — Native dialogs are same-pid, real top-level HWNDs (Q1)

The `StorageProvider` save/open dialogs and `MessageBoxW` each appear as a **visible
top-level HWND of class `#32770` belonging to the app's own pid** (in-process COM /
USER32; no broker process). Every UIA element beneath them reports the app's pid.
Evidence: `rec/11/save-t0.txt`, `rec/11/open-t0.txt`, `rec/11/msgbox-t0.txt` and the
`rec/12/` equivalents (Win32 section: `hwnd=… class='#32770' … visible=True`; UIA lines:
`pid=<app pid>` throughout).

### F2 — Ownership and modality are both detectable (Q2)

- `GetWindow(dialogHwnd, GW_OWNER)` returns the app's main-window HWND in all three
  scenarios, both Avalonia lines.
- While the dialog is up, the **owner window is Win32-disabled** (`IsWindowEnabled` =
  false), re-enabled after close.
- In UIA, the dialog element reports `WindowPattern.IsModal = True` in all six
  scenario×version combinations.

Evidence: `rec/11/save-t0.txt` (`owner-> … class='Avalonia-…' … enabled=False`;
`Window … class='#32770' … isModal=True`), same lines in `open-t0`/`msgbox-t0` and all
`rec/12/` counterparts; `rec/11/save-after.txt` shows the owner back to `enabled=True`.

### F3 — UIA does NOT surface the dialog as a desktop child; Win32 enumeration does (Q7, spec-relevant)

Baseline-then-delta works at the **Win32 level** (`EnumWindows` by pid: the `#32770`
appears after the trigger, is gone after close) but **not via UIA desktop children**:
the UIA tree parents the dialog *under the owner window's element*
(`desktopChildrenOfPid=1` before, during, and after in every recording). The design's
`dialog-wait` matching already snapshots "the process's top-level HWNDs", which is the
Win32 view — validated. Implementation note: the delta contains **many invisible
helper top-levels** (`IME`, `MSCTFIME UI`, `tooltips_class32`, `ComboLBox`,
`Auto-Suggest Dropdown`, `AvaloniaSimpleWindow-<guid>`, `AvaloniaMessageWindow <guid>`,
`WorkerW`), several of them owned by the dialog itself — matching must require
`IsWindowVisible` in addition to ownership ancestry.
Evidence: `rec/11/baseline.txt` vs `save-t0.txt` vs `save-after.txt` (Win32 sections);
`desktopChildrenOfPid=1` in all files.

### F4 — File-name edit: locatable by AutomationId, ValuePattern **set verified** (Q3)

Three dialog template shapes were observed — the adapter must handle all of them:

- **Save picker** (vista-style item dialog): `ComboBox aid='FileNameControlHost'
  class='AppControlHost'` containing `Edit aid='1001' class='Edit'`, ValuePattern
  supported.
- **Open picker** (classic template): `ComboBox aid='1148' class='ComboBox'` containing
  `Edit aid='1148' class='Edit'`, ValuePattern supported; file-type combo is
  `aid='1136'`.
- **Folder picker** (item dialog in folder mode; found post-spike by the M11 T8 DedupAI
  verify): direct-child `Edit aid='1152' class='Edit' name='Folder:'`, ValuePattern
  supported; accept is Button aid `1` ("Select Folder"), cancel aid `2`. The original
  1001/1148-only allow-list misclassified it as a message box.

Exercised, not just observed — **on both template shapes**: `ValuePattern.SetValue`
round-trips (read-back returns the set value) on the save dialog's `aid='1001'` edit
and on the open dialog's classic `aid='1148'` edit, on both Avalonia lines.
Evidence: `rec/11/save-t0.txt`, `rec/11/open-t0.txt`, `rec/12/` same; act runs
`rec/11/save-act.txt`, `rec/12/save-act.txt`
(`act setname: aid='1001' set='spike-set.txt' readBack='spike-set.txt'`) and
`rec/11/open-act.txt`, `rec/12/open-act.txt`
(`act setname: aid='1148' set='spike-open.txt' readBack='spike-open.txt'`).

**Release-gate correction (2026-07-24):** read-back alone did not prove that the native common
dialog committed an absolute path. The live save gate showed the displayed path while Save still
used the original directory and leaf name. `ValuePattern.SetValue` must therefore be followed by a
targeted `EN_CHANGE` notification to the exact edit's parent. This is a scoped Win32 control
notification, not synthesized keyboard input.

**Selector-scoping caveat:** `aid='1001'` is *not unique* inside the save dialog (the
breadcrumb address `ToolBar` is also `aid='1001'`), and `aid='1'`/`aid='2'` also occur
on file-list `ListItem`s. Selectors must combine ControlType (+ ClassName for the edit,
+ direct-child position for the buttons), never AutomationId alone.

### F5 — Accept/cancel buttons: located by AutomationId, InvokePattern **invoke verified** (Q4)

Save/Open = `Button aid='1'`, Cancel = `Button aid='2'` — direct children of the
`#32770` element, `InvokePattern` supported, in both pickers and both Avalonia lines
(the classic Win32 command IDs: IDOK=1, IDCANCEL=2). Exercised on both pickers:
`InvokePattern.Invoke()` on `aid='2'` **closes the dialog** (post-invoke
`IsWindowVisible(dialog)` = false, dialog absent from the follow-up dump).
Evidence: `rec/11/save-t0.txt`, `rec/11/open-t0.txt`, `rec/12/` same; act runs
`rec/11/save-act.txt`, `rec/12/save-act.txt`, `rec/11/open-act.txt`,
`rec/12/open-act.txt` (`act invoke: aid='2' invoked; dialogStillVisible=False`).

### F6 — MessageBox structure (Q5)

`MessageBoxW(owner, …, MB_YESNOCANCEL)` produces a `#32770` window, owned by the (then
disabled) app window, `isModal=True`, with three direct `Button` children carrying
**distinct AutomationIds equal to the Win32 command IDs**: Yes=`6`, No=`7`, Cancel=`2`,
all with `InvokePattern`. Identical on both Avalonia lines. The driver's
`select-button <automationId>` maps 1:1 onto this.
Evidence: `rec/11/msgbox-t0.txt`, `rec/12/msgbox-t0.txt`.

### F7 — The UI thread's dispatcher stays LIVE during native modals (Q6 — spec amendment required)

The heartbeat (a `DispatcherTimer` writing a counter into the window title every
100 ms) **kept advancing during all three native dialogs**, on both Avalonia lines:
save 11.x `hb=25→39`, open 11.x `hb=23→39`, msgbox 11.x `hb=23→34`, save 12.x
`hb=20→34`, open 12.x `hb=23→38`, msgbox 12.x `hb=23→34` between dumps taken
~1–1.5 s apart. This includes the synchronous
`MessageBoxW` case: the native modal message loop pumps the thread's queue, so Avalonia
dispatcher jobs (timers included) continue to run while the *triggering* job is parked
inside the modal loop.

Impact on the driver design's "canonical choreography" section: the claim that a native
modal blocks "the UI thread — and with it the agent's dispatcher" is **falsified**. What
remains true: the specific dispatcher job (and therefore the specific agent RPC) that
synchronously opened the dialog cannot complete until the dialog closes — so
`outcome-indeterminate` for *that call* is still the expected result, but the agent
remains responsive to *subsequent* RPCs during the modal. The choreography's step 2–3
(out-of-process `dialog-wait`/`dialog-act`) remains valid and necessary (the dialog is
still invisible to the visual tree); only the wording about a blocked dispatcher must be
amended before the Driver plan is written.
Evidence: heartbeat values in `rec/11/save-t0.txt` vs `save-t1.txt`,
`rec/11/open-t0.txt` vs `open-t1.txt`, `rec/11/msgbox-t0.txt` vs `msgbox-t1.txt`,
and the `rec/12/` counterparts.

### F8 — 11.3.18 vs 12.1.0: identical in every recorded respect (Q8)

Same window classes, same ownership/modality behavior, same AutomationIds, same
patterns, same live-dispatcher behavior, and the harness source compiles unchanged on
both lines. No 11-vs-12 fork is needed in the v1 adapters.
Evidence: every `rec/11/<name>.txt` vs `rec/12/<name>.txt` pair.

### F9 — Incidental facts useful for `IUiaSurface` design

- Avalonia's main-window **Win32 class name is `Avalonia-<random guid>`** (new guid per
  process) — window-class matching can never identify Avalonia app windows; use pid +
  ownership instead.
- Avalonia's UIA elements report `ClassName` as the **.NET type name** (`MainWindow`,
  `Button`) — and some Avalonia elements do not support the ClassName property at all:
  FlaUI's convenience accessors (`element.ClassName`, `.Name`, …) **throw
  `PropertyNotSupportedException`** on them. The driver's UIA surface must read via
  `Properties.X.ValueOrDefault` (or equivalent COM-level graceful default) everywhere.
- The save dialog's shell items view exposes the user's real file/folder names through
  element `Name`s — reinforcing the design's "no control values in `dialog-wait`
  results" rule; even structural dumps must exclude list contents.

## Draft v1 adapter selectors

Derived only from the facts above; "dialog" means the matched `#32770` element.

| Adapter | Element | Selector | Evidence |
|---|---|---|---|
| File dialog | dialog window | visible top-level HWND, class `#32770`, `GW_OWNER` → app window, same pid | F1, F2, F3 |
| File dialog | file-name edit | descendant, ControlType=Edit, ClassName=`Edit`, aid `1001` (item dialog), `1148` (classic), or `1152` (folder picker) | F4 |
| File dialog | accept button | direct child, ControlType=Button, aid `1` | F5 |
| File dialog | cancel button | direct child, ControlType=Button, aid `2` | F5 |
| Message box | dialog window | as file dialog (class `#32770`) | F1, F2, F6 |
| Message box | buttons | direct children, ControlType=Button, aid = Win32 command ID (`1` OK, `2` Cancel, `6` Yes, `7` No) | F6 |

## Exit criterion (design §Feasibility spike)

**Verdict: trees USABLE.** Every element the v1 adapters need is locatable by
locale-independent AutomationId/ControlType selectors, and the two act primitives
(`ValuePattern.SetValue`, `InvokePattern.Invoke`) were exercised end-to-end
successfully on both Avalonia lines. No return to brainstorming needed. One design
amendment is required before the Driver plan (F7: choreography wording).

## Open items

- Win10 and second-locale passes (USER ACTIONs in the coverage matrix) — the spec's
  matrix is not satisfied by this recording alone; they must land before the Driver
  *plan* is written.
- ~~Amend the driver design's "canonical choreography" section per F7~~ — done
  2026-07-18 (amendment note in
  [2026-07-17-xamlmcp-driver-design.md](2026-07-17-xamlmcp-driver-design.md)
  §Purpose and §canonical choreography).
- WPF gets the same recording pass at its own milestone (M10), per the design.
