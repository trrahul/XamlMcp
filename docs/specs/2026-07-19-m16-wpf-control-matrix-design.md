# M16 — WPF control-interaction matrix

- **Date:** 2026-07-19
- **Status:** approved design; implementation not started
- **Depends on:** completed M13 WPF agent implementation

## 1. Decision

M16 applies the M12 control-matrix method to WPF. It expands `WpfSampleApp` into a public,
tabbed control gallery and verifies WPF interaction semantics through two complementary suites:

1. a live suite drives the real path from an MCP client through `XamlMcp.Server`, the named pipe,
   and `XamlMcp.Wpf` into the sample application; and
2. an in-process STA suite pins automation-peer and provider behavior at the framework boundary.

The matrix covers Microsoft inbox WPF controls that exercise the existing action, input, popup,
command, and virtualization contracts. It includes `DataGrid`, which ships with WPF. It excludes
third-party control libraries.

M16 does not assume that an automation provider exists because WPF source or documentation maps a
control to one. Source inspection guides test selection; only executable behavior counts as
support. Every planned cell must pass, return a documented typed capability gap, or be explicitly
non-applicable. A successful no-op is a product defect.

## 2. Purpose

M13 proved the WPF tool surface with representative controls. It did not prove that every WPF
automation peer maps consistently to the protocol vocabulary. WPF peers vary by control, template,
state, realization, and framework ownership. M16 closes that gap before the WPF column in the
framework feature matrix is treated as broadly verified.

M16 must answer four questions for each applicable cell:

- Does `props.patterns` advertise the operation?
- Does `action` or `input` accept the same operation?
- Does the requested state or event actually occur?
- When the operation cannot work, does the agent return the correct typed error without mutation?

## 3. Scope

### 3.1 Included interaction families

M16 covers:

- invoke and repeat-invoke behavior;
- two-state, three-state, and exclusive selection semantics;
- editable value and read-only value behavior;
- range mutation and read-only range behavior;
- expand and collapse behavior;
- single, multiple, hierarchical, calendar, and grid selection;
- scrolling through automation providers and routed wheel input;
- routed click, move, wheel, key, and type input;
- `Menu`, `ContextMenu`, `ComboBox`, `DatePicker`, and `ToolTip` popup paths;
- public `ICommand` slots, parameters, and `CanExecute` rejection;
- virtualized and recycled item containers;
- popup and window entries in the transient top-level journal; and
- exact agreement between advertised patterns and action dispatch.

### 3.2 Included controls

The sample and the in-process suite cover the following WPF families. A row may contain pass,
typed-gap, and non-applicable cells; inclusion does not promise provider support.

| Family | Controls and representatives | Interactions to adjudicate |
|---|---|---|
| Invoke | `Button`, `RepeatButton`, `Hyperlink`, enabled and disabled `MenuItem` | invoke, routed click, event count, disabled rejection |
| Commands | command-bound `Button`, disabled command target | command discovery, parameter, execute, `CanExecute == false` |
| Toggle | `ToggleButton`, two-state `CheckBox`, three-state `CheckBox` | toggle, state cycle, advertisement |
| Exclusive choice | grouped `RadioButton` controls | select, group exclusivity, unsupported toggle if applicable |
| Editable value | `TextBox`, `PasswordBox`, editable `ComboBox`, `DatePicker` | value, routed type/key, read-back rules, invalid input |
| Read-only value | read-only `TextBox`, non-editable `ComboBox`, static text | typed rejection and no mutation |
| Range | `Slider`, `ScrollBar`, `ProgressBar` | range value, bounds, read-only provider behavior |
| Expand/collapse | `Expander`, `ComboBox`, `TreeViewItem`, `DatePicker`, parent `MenuItem` | expand, collapse, popup/tree state |
| Flat selection | `TabItem`, single and multiple `ListBoxItem`, `ComboBoxItem` | select, add, remove, required-selection rejection |
| Hierarchical selection | `TreeViewItem` | select, expand, collapse, nested discovery |
| Calendar selection | `Calendar` and one realized date item | select and observable selected date |
| Grid selection | `DataGrid`, `DataGridRow`, `DataGridCell` | row/cell selection, current item, realization |
| Scrolling | `ScrollViewer`, virtualized `ListBox`, `TreeView`, `DataGrid` | action scroll, wheel, percent/delta semantics, bounds |
| Rich/document text | `RichTextBox`, `DocumentViewer` representative | existing-vocabulary boundary and typed gaps |
| Popup hosts | `Menu`, `ContextMenu`, `ComboBox`, `DatePicker`, `ToolTip` | open, interact, close, root discovery, journal entry |
| Static boundaries | `TextBlock`, `Label`, `ProgressBar` | no unsupported mutation verbs advertised |

### 3.3 Non-goals

M16 excludes:

- third-party WPF control libraries;
- .NET Framework WPF;
- controls on secondary WPF UI dispatchers;
- physical or raw input equivalence;
- new protocol action verbs solely to expose every UI Automation pattern;
- new Driver tools or exhaustive native-dialog coverage;
- WebView, Windows Forms, ActiveX, or other hosted HWND interaction;
- visual-state, style-trigger, or animation mutation; and
- WinUI or MAUI implementation work.

## 4. Evidence model

Each control-interaction cell receives one of four final states:

| State | Meaning | Required evidence |
|---|---|---|
| **Pass** | The shipped operation performs the requested semantic action. | Live MCP assertion of state/event plus provider-level coverage where relevant. |
| **Typed gap** | WPF or the current contract cannot perform the operation honestly. | Exact error category and no-mutation assertion, recorded in the findings ledger. |
| **Non-applicable** | The interaction has no coherent meaning for that control. | A short rationale in the findings ledger; no fabricated test. |
| **Product defect** | The operation advertises or reports success but violates the contract. | A failing regression test followed by an in-scope fix and pass evidence. |

A paper mapping, peer class name, or successful method return does not qualify as shipped evidence.
The live assertion must verify a durable state change, event count, popup transition, selection, or
change digest. For read-only and failure cells, it must verify that state did not change.

The following outcomes are defects, not typed gaps:

- `props.patterns` advertises a verb that `action` rejects;
- `action` accepts a verb that `props.patterns` omits without a documented conditional reason;
- an operation succeeds without producing or confirming its requested state;
- routed input reports success but reaches the wrong target;
- popup interaction uses a stale node reference after another snapshot-producing call; or
- a provider silently ignores an operation that the agent could detect as unavailable.

## 5. Public sample application

`samples/WpfSampleApp` becomes a presentable tabbed gallery rather than a test-only fixture. The
window keeps the existing M13 controls and their names:

`incrementButton`, `counterText`, `inputText`, `toggleCheck`, `rangeSlider`, `detailsExpander`,
`choiceList`, `openDialogButton`, and `dialogStatus`.

The gallery adds pages for:

- **Basics:** existing M13 controls, invoke variants, command targets, and static boundaries;
- **Values and ranges:** editable/read-only text, password, editable combo, date, slider,
  scrollbar, and progress controls;
- **Selection and trees:** tabs, radio buttons, single/multiple lists, combo items, calendar, and
  hierarchical tree items;
- **Menus and popups:** menu bar, context menu, combo popup, date popup, and tooltip target;
- **Data and virtualization:** `DataGrid`, a 1,000-item recycling `ListBox`, a large tree, and a
  bounded `ScrollViewer`; and
- **Documents:** `RichTextBox` and `DocumentViewer` representatives that make vocabulary limits
  visible.

New controls receive stable `x:Name` values. Tests locate controls by name or distinctive text and
never depend on visual child indexes. The sample exposes user-visible status text for actions that
have no dependency property suitable for verification, such as a hyperlink invocation, a command
parameter, or a context-menu item. Test-only RPCs, hidden success flags, and conditional sample
behavior are forbidden.

The layout must remain usable at the existing sample size, use ordinary WPF styling, label each
family and expected interaction, and keep the native-file-dialog example for the M13 Driver gate.

## 6. Live MCP matrix

The live fixture launches `WpfSampleApp` in a separate process, waits for its discovery record,
starts the real MCP server over stdio, and attaches through `ModelContextProtocol.Client`. The data
path is:

```text
Live WPF matrix test
  -> McpClient
  -> XamlMcp.Server
  -> authenticated named pipe
  -> WpfInspectorEndpoint
  -> WPF dispatcher
  -> WpfSampleApp control
```

The fixture is shared only where state can be reset deterministically. Each test restores the
selected tab, popup state, text, selection, and scroll position it changes. A test that cannot
restore its state receives a fresh sample process.

Every mutation follows a fresh-search rule:

1. select the page that owns the target;
2. call `search` or `tree` to mint a current snapshot;
3. resolve the target in that snapshot;
4. call `props` when the cell must validate advertised patterns;
5. invoke `action` or `input` with the same snapshot and node id; and
6. use a new search before reading post-mutation state.

No helper caches node ids across snapshot-producing calls. This rule is mandatory for popups and
virtualized controls, where roots and recycled containers change between operations.

Live assertions use public MCP tools only. They verify state through `props`, `search`, tree roots,
status text, or observation digests. Tests may not reach into the sample process through a test
backchannel.

## 7. In-process provider matrix

The STA suite hosts controls in a real WPF presentation source and tests the framework boundary
without server or transport noise. It records:

- the peer type WPF creates or retrieves;
- the provider interfaces exposed for the control's current state;
- the exact `props.patterns` vocabulary derived from those providers;
- successful action effects and event counts;
- typed errors for missing, disabled, read-only, and unrealized providers; and
- advertisement/dispatch equality.

The suite tests meaningful state variants instead of treating a control type as a single case:
enabled/disabled, editable/read-only, two-state/three-state, collapsed/expanded,
single/multiple-selection, realized/unrealized, and scrollable/non-scrollable.

Pinned WPF source under `_reference/wpf` may explain a result and protect the investigation from
guesswork. It does not replace the STA or live test. The findings ledger cites source only as
supporting context after executable evidence determines the result.

## 8. Input semantics

M16 tests the routed mechanism that M13 ships. It does not reinterpret routed events as physical
input.

| Input kind | Required live proof |
|---|---|
| `click` | Correct target receives left/right click; disabled target does not invoke; menu/context paths are adjudicated. |
| `move` | Correct target receives the routed move with coordinates in the documented target space. |
| `wheel` | Scrollable target changes offset or selection as appropriate; boundary calls do not claim movement. |
| `key` | Focused text/selection representative receives a supported WPF key; unsupported protocol names remain typed gaps. |
| `type` | Explicitly targeted editable control changes text in order; read-only target does not mutate. |

Non-empty modifiers remain `unsupported-capability`, as M13 specifies. M16 verifies that rejection
and the absence of partial input. Because routed input cannot reproduce all WPF global focus,
capture, and `Mouse.DirectlyOver` state, a popup that requires those states may end as a typed gap
only after the live choreography proves the limitation.

## 9. Popup and transient-root semantics

Each popup family must prove three separate behaviors where applicable:

1. the host opens or closes through an existing public action or routed input;
2. popup content appears as a searchable root and can be interacted with through a fresh snapshot;
3. observation reports a popup that opens and closes within one settle window.

`Menu`, `ContextMenu`, `ComboBox`, and `DatePicker` are mandatory popup cases. `ToolTip` is a
boundary case because synthetic move may raise the requested routed event without establishing
WPF's global hover state. If a correct routed move does not open it, the input cell remains a pass
for event delivery and the automatic-open cell is non-applicable to the existing routed-input
vocabulary; the ledger must keep those outcomes separate. A timer-only or test-hook proof is not
acceptable.

Native file-dialog choreography remains in the M13 Driver gate. M16 reruns that gate but does not
expand the native-dialog matrix.

## 10. Virtualization and stale identity

The sample enables recycling virtualization explicitly on the large `ListBox` and uses normal WPF
virtualization for `DataGrid`. The matrix proves:

- an off-screen item is absent or unrealized before scrolling;
- automation scroll or routed wheel either realizes it or returns a typed gap;
- a fresh search returns the realized container and its current logical content;
- any pre-scroll reference used after a new search fails with `stale-snapshot`; and
- a recycled container is never treated as durable item identity.

The `TreeView` case covers collapsed descendants and realization after expansion. The `DataGrid`
case covers an off-screen row and cell, row/cell selection semantics, and current-item state. Tests
must search immediately before acting on any virtualized item.

M16 does not add logical item identifiers to protocol version 1. If executable evidence shows that
snapshot-scoped identity cannot prevent a wrong-item success, the result is a protocol finding and
blocks M16 closure until it is fixed or explicitly moved to a versioned design.

## 11. Commands

The sample supplies public `ICommand` properties with observable status text. The matrix verifies:

- command slots appear only for public command-bearing properties;
- the matching parameter is passed unchanged;
- `CanExecute` is checked immediately before execution;
- an enabled command executes once;
- a disabled command returns `cannot-execute`; and
- failed command execution does not report a successful action.

Command tests stay separate from button-provider tests. An `IInvokeProvider` pass does not prove
the `action.command` path.

## 12. Findings ledger

Implementation creates `docs/specs/2026-07-19-wpf-control-matrix-findings.md`. The ledger is the
authoritative record for matrix adjudication. Each row contains:

- control and relevant state;
- requested interaction;
- final state: pass, typed gap, non-applicable, or product defect fixed;
- advertised patterns;
- observed state/event evidence;
- exact typed error when applicable;
- working alternative, if one exists; and
- supporting WPF source or documentation note, when useful.

The ledger distinguishes framework limitations, routed-mechanism limitations, protocol-vocabulary
limits, and product defects. It never labels an unexplained no-op as a framework gap.

## 13. Defect policy

M16 may change production code when a failing matrix cell exposes a violation of an existing M13
contract. The implementation must first add a focused failing regression test, then make the
smallest framework-specific fix. Typical in-scope defects include:

- false pattern advertisement;
- missing typed rejection for a provider that cannot execute;
- wrong-target routed input;
- popup roots omitted from search after a supported open path; and
- stale-reference or virtualization behavior that can mutate the wrong logical item.

Adding a new protocol verb, weakening snapshot rules, or claiming physical input requires a new
design decision and is outside M16. Such a finding remains a typed gap and future roadmap item.

## 14. Documentation updates

At closure, M16 updates:

- `docs/framework-feature-matrix.md` with WPF interaction evidence and any conditional support;
- `docs/roadmap.md` with M16 status and a link to the findings ledger;
- sample-facing documentation if the gallery changes how users launch or navigate the sample; and
- relevant package or README capability wording when the evidence narrows a prior claim.

The framework matrix remains capability-led. A control-specific pass does not turn a conditional
provider-dependent verb into unconditional framework support.

## 15. Verification gates

M16 closes only after these gates pass:

1. **Sample gate:** `WpfSampleApp` builds, launches, remains presentable, and preserves all M13
   names and native-dialog behavior.
2. **Provider gate:** every planned provider/state cell has an STA assertion and a ledger outcome.
3. **Live MCP gate:** every applicable family is driven through the real MCP stack with durable
   postcondition or typed-error evidence.
4. **Popup gate:** menu, context menu, combo, date picker, and tooltip outcomes include root and
   transient-journal evidence where applicable.
5. **Virtualization gate:** list, tree, and grid tests prove realization, recycling, fresh search,
   and stale-reference behavior.
6. **Advertisement gate:** `props.patterns` and action dispatch agree for every tested provider
   state.
7. **Regression gate:** the complete WPF test project, WPF MCP loop, M13 Driver loop, and solution
   tests pass.
8. **Hosting compatibility gate:** both supported Avalonia package lines remain green because WPF
   and Avalonia share `XamlMcp.Agent.Hosting` and protocol code.
9. **Documentation gate:** the findings ledger, framework feature matrix, roadmap, and public sample
   wording match executable evidence.
10. **Review gate:** cumulative M16 review has no unresolved correctness, security, test, or
    documentation findings.

## 16. Exit criteria

M16 is complete when:

- every planned WPF control × interaction cell is classified with executable evidence;
- all passes verify the requested state or event rather than method completion alone;
- all attempted unsupported cells return and assert a documented typed error;
- no silent no-op, wrong-target success, or advertisement/dispatch mismatch remains;
- popup and virtualization tests obey the fresh-search rule;
- the real MCP, WPF, Driver, and both Avalonia compatibility gates pass;
- `WpfSampleApp` remains a useful public gallery rather than a hidden test rig;
- the living framework feature matrix reflects the final WPF evidence; and
- the findings ledger and cumulative review contain no unresolved M16 blockers.
