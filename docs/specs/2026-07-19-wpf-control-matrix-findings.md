# M16 — WPF control-interaction matrix findings

- **Date:** 2026-07-19
- **Status:** evidence collection in progress
- **Design:** [M16 WPF control-interaction matrix](2026-07-19-m16-wpf-control-matrix-design.md)
- **Plan:** [M16 implementation plan](../plans/M16-wpf-control-matrix.md)

## Method

Each row is classified only after executable evidence runs. `pass` means the requested state or
event occurred through the shipped path. `typed gap` includes the exact error and a no-mutation
assertion. `non-applicable` records why the existing vocabulary cannot express the operation.
`product defect fixed` cites the failing regression and the verified correction. WPF source may
explain a result but never substitutes for an STA or live MCP test.

## Provider and action cells

| Control/state | Interaction | Advertised | Outcome | Evidence and working alternative |
|---|---|---|---|---|
| `Button` / `RepeatButton`, enabled | `invoke` | yes | pass | `Invoke_And_Command_Cells_Should_Have_Observable_Postconditions` proves each visible counter advances exactly once through live MCP. |
| `Hyperlink` (`FrameworkContentElement`) | `invoke` | yes after M16 fix | product defect fixed; pass | `Hyperlink_Should_Advertise_And_Invoke_Its_Public_ContentElement_Provider` and the live counterpart prove public `HyperlinkAutomationPeer.IInvokeProvider` dispatch and visible status. M16 added content-node traversal plus shared UI/content peer creation. |
| ButtonBase controls with public `Command` property | `command` | yes, even when the current value is null | pass/typed by state | Live command execution passes `sample-42`; disabled command returns `cannot-execute` without changing status. Provider discovery and command-slot discovery remain separate. |
| `ToggleButton` / two-state `CheckBox` | `toggle` | yes | pass | STA truth table plus live `Toggle_Controls_Should_Expose_Their_Distinct_Wpf_Semantics`. |
| three-state `CheckBox` | `toggle` three times | yes | pass | Live state cycle is `False -> True -> null -> False`; JSON null has no `value.text`, so the helper reports an empty string. |
| `RadioButton` | `select`, `addToSelection`, `removeFromSelection`; no `toggle` | yes | pass for `select` | Live selection checks the target and clears its group peer. Container-specific add/remove behavior is adjudicated in Task 3. |
| editable `TextBox` | `value`, `scroll` | yes | pass for `value` | Live value action changes `Text`; scroll effectiveness is adjudicated in Task 5. |
| read-only `TextBox` | `value`, `scroll` | yes | typed gap for `value` | Both STA and live tests assert `cannot-execute` and unchanged text. |
| `PasswordBox` | `value`, `scroll` | yes | pass for `value` | Live action changes the password; only a user-visible character-count status is asserted. The secret itself is not copied into status text. Scroll is adjudicated in Task 5. |
| editable `ComboBox` | `value`, `expand`, `collapse`, `scroll` | yes | pass for `value` | Live action changes `Text`; popup and scroll verbs are adjudicated in Tasks 4 and 5. |
| `DatePicker` | `value`, `expand`, `collapse` | yes | pass for `value` | Live ISO-date input changes its public `Text`; popup verbs are adjudicated in Task 4. |
| `Slider` / `ScrollBar` | `rangeValue` | yes | pass | Live actions change each public `Value` to the requested in-range number. |
| enabled `ProgressBar` | `rangeValue` | yes | typed gap | WPF exposes a read-only range provider. STA and live tests assert `cannot-execute` and unchanged value. |
| `TextBlock` / `Label` / `Border` | action verbs | no | non-applicable | `Inbox_Control_Peers_Should_Advertise_The_Protocol_Vocabulary_They_Expose` asserts an empty action vocabulary. |

## Selection, hierarchy, and calendar cells

| Control/state | Interaction | Advertised | Outcome | Evidence and working alternative |
|---|---|---|---|---|
| multi-select `ListBoxItem` | `select`, `addToSelection`, `removeFromSelection` | yes | pass | Live MCP proves Red and Blue coexist in selection, removing Red preserves Blue; the STA matrix also asserts the parent `SelectedItems` count. |
| single-select combo item | `select`, `addToSelection`, `removeFromSelection` | yes after popup realization | pass / typed by state | Opening the combo, freshly searching Banana, selecting it, and collapsing passes live. Adding a conflicting item when Apple is already selected returns `cannot-execute` and preserves Apple. |
| `TabItem` | `select`, `addToSelection`, `removeFromSelection` | yes after M16 fix | pass for `select` | Direct `action(select)` switches from Selection to Basics and a fresh search finds `incrementButton`; test navigation still uses `set-prop` so other cells do not depend on the behavior under test. |
| non-leaf `TreeViewItem` | `expand`, `collapse`, selection-item verbs | yes | pass | Documents expands, Reports is found only afterward, Reports selects, and Documents collapses through live MCP. |
| leaf `TreeViewItem` | `expand`, `collapse` | yes | typed state gap | WPF advertises `IExpandCollapseProvider`, reports `LeafNode`, and throws for expansion. The agent returns `cannot-execute`; `IsExpanded` remains false. |
| realized Calendar day wrapper | `invoke`, selection-item verbs, `command` slot | yes after M16 fix | pass for `select` | The agent sees a `CalendarDayButton`, resolves its public `DateTimeAutomationPeer`, selects July 20, and a fresh snapshot proves both day `IsSelected` and `Calendar.SelectedDate`. |

## Routed input and popup cells

| Control/state | Interaction | Outcome | Evidence and working alternative |
|---|---|---|---|
| requested `Button` ref | routed left click | delivery pass; activation non-applicable | Mouse down/up arrive at the requested Button and preserve `mechanism: routed`, but the counter does not advance. Public `MouseButtonEventArgs` reads the real device's released state, so `ButtonBase` cannot complete a synthetic click. `action(invoke)` advances the counter exactly once. |
| editable `TextBox` | routed `move`, `type`, key `A` | pass | Live handlers prove preview move, ordered text mutation, preview/bubble text delivery, and final `input:key-up:A`; the focused service test pins preview-before-bubble ordering. |
| read-only `TextBox` | routed `type` | delivery pass; mutation rejected by control | Preview text delivery records `input:type:blocked`; public `Text` remains unchanged. |
| any routed target | non-empty `control` modifiers | typed gap | `unsupported-capability` is returned before delivery; both text and status remain unchanged. |
| top-level `MenuItem` and leaf | `expand`, fresh search, `invoke` | pass | Observed expand reports `popup-opened`; fresh search finds `menuRun`; invoke writes `menu:run`. |
| `ContextMenu` host | routed right click | non-applicable to automatic open | Delivery targets `contextTarget`, but no popup root or status mutation occurs. `ContextMenuService` depends on global mouse gesture state that routed event construction does not reproduce. |
| independent `ComboBox` | `expand`, fresh select, `collapse` | pass | The popup item is a searchable presentation-source root; Banana selection persists after collapse. |
| independent `DatePicker` | `expand`, fresh Calendar discovery, `collapse` | pass | Exactly one Calendar root is visible while the DatePicker popup is open. |
| tooltip-bearing target | routed move | delivery pass; automatic open non-applicable | `input:move` is recorded, but no ToolTip root appears because global hover state is absent. The input service does not misreport move as unsupported. |
| short-lived `Popup` | observed `action(invoke)` | pass | The public handler opens for 25 ms and closes; one digest retains both `popup-opened` and `popup-closed` even though before/after root sets match. |

## Virtualization and identity cells

| Control/state | Interaction | Outcome | Evidence and working alternative |
|---|---|---|---|
| bounded `ScrollViewer` | `scroll` to 100%, then 0% | pass | Live MCP reads the owner-qualified `ScrollViewer.VerticalOffset`: it advances from 0 to 640 and returns to 0. The focused STA test proves the action completes public layout before returning. |
| scrollable `ListBox`, expanded `TreeView`, and `DataGrid` | forwarding `scroll` provider | pass | The STA matrix requires each advertised provider to change its internal viewer offset. Live tests independently realize list item 0999, tree item 199, grid row 499, and its named Name cell. |
| non-scrollable `ListBox`, `TreeView`, and `DataGrid` | forwarding `scroll` provider | typed state gap | WPF still exposes the forwarding provider, but a requested vertical percentage returns `cannot-execute` and offset remains zero. Discovery is honest about provider availability; execution is honest about current state. |
| recycling `ListBox` | old item ref after container reuse | pass | A focused regression proves the same `ListBoxItem` object and node id can represent item 0999 after recycling. The old snapshot returns `stale-snapshot` for both `props` and `select`; a newly recorded ref selects only the current item. |
| collapsed/virtualized `TreeView` | expand, search, scroll | pass after M16 fix | Item 199 is absent while the root is collapsed. Expansion exposes item 000 and scrolling realizes named item 199. `HeaderedItemsControl.Header` was added to searchable text extraction so `TreeViewItem` text queries reflect the public header. |
| virtualized `DataGridRow` and `DataGridCell` wrappers | realize and select row 499 | pass | Neither named wrapper exists initially. After grid scroll, both are searchable; selecting the resolvable row wrapper changes public `IsSelected` to true. No support is inferred from an unreachable logical peer. |

## Rich text and document cells

| Control/state | Interaction | Advertised | Outcome | Evidence and working alternative |
|---|---|---|---|---|
| attached, overflowing `RichTextBox` | `value` | no | non-applicable | WPF exposes a text automation pattern, but the protocol has no text-pattern verb. Direct `action(value)` returns `cannot-execute`; both the in-process `TextRange` and live visible status remain unchanged. Routed `input(type)` remains the user-input mechanism when editing is required. |
| attached, overflowing `RichTextBox` | `scroll` | yes | pass | The peer forwards to its internal public ScrollViewer provider. STA asserts `VerticalOffset > 0`; live MCP observes a positive offset through the visible `richTextStatus`. |
| attached, two-page `DocumentViewer` | `value` | no | non-applicable | The hosted document exposes text automation, not the protocol value provider. Direct value action returns `cannot-execute` and preserves `PageCount`. |
| attached, two-page `DocumentViewer` | `scroll` | yes when the internal viewer peer exists | pass | After template application and an idle layout turn, public provider dispatch changes `DocumentViewer.VerticalOffset` or `MasterPageNumber`; the live two-page fixture proves the same MCP path. Pre-attachment peer materialization is not a client-visible agent state. |

## Product defects fixed

### Content elements were inspectable in theory but unreachable in practice

M13 already handled `FrameworkContentElement` names, parents, styles, and resources, but visual
traversal stopped at `Visual`/`Visual3D`, `props.patterns` filtered to `UIElement`, and action
dispatch rejected every other node. A named `Hyperlink` therefore had a public invoke provider but
could neither be found nor invoked through MCP.

The failing tests were:

- `WpfSearchTests.Search_Should_Expose_Named_Hyperlink_Content_Elements`;
- `WpfControlPatternMatrixTests.Hyperlink_Should_Advertise_And_Invoke_Its_Public_ContentElement_Provider`;
- `LiveWpfControlMatrixTests.Hyperlink_Should_Advertise_And_Dispatch_Its_Public_Invoke_Provider`.

M16 now includes public `TextBlock.Inlines` in traversal and uses one peer factory for
`UIElementAutomationPeer` and `ContentElementAutomationPeer`. All three tests pass.

The traversal also exposed a routed-input defect: once a text run exists as a public content
element, WPF may return that `ContentElement` from `InputHitTest`. The old service discarded the
valid hit because it cast only to `UIElement`. The failing
`Routed_Pointer_Input_Should_Accept_A_ContentElement_Hit` regression now proves pointer events are
raised on public `UIElement`, `ContentElement`, and `UIElement3D` hit receivers while result
attribution remains on the requested node.

### Template names can collide with application names

The default editable `ComboBox` template contains an internal `ToggleButton` named
`toggleButton`. The first gallery name therefore returned two legitimate exact-name matches. The
sample control is now `matrixToggleButton`; search semantics and template visibility remain
unchanged.

### Item wrapper peers hid the actionable selection providers

WPF deliberately gives realized item controls wrapper peers. For example,
[`ListBoxItem.OnCreateAutomationPeer`](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Controls/ListBoxItem.cs)
returns `ListBoxItemWrapperAutomationPeer`, which has no selection provider. The owning
[`ItemsControlAutomationPeer`](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Automation/Peers/ItemsControlAutomationPeer.cs)
creates the actionable `ItemAutomationPeer` and connects it through `EventsSource`. Calendar uses
the same wrapper/data-peer split between `CalendarButtonAutomationPeer` and
[`DateTimeAutomationPeer`](https://github.com/dotnet/wpf/blob/main/src/Microsoft.DotNet.Wpf/src/PresentationFramework/System/Windows/Automation/Peers/DateTimeAutomationPeer.cs).

The agent previously created only the wrapper peer, so reachable `TabItem`, `ListBoxItem`,
`ComboBoxItem`, and `CalendarDayButton` nodes advertised no selection patterns and every action
failed as provider unavailable. M16 now asks the owning container peer for its public children,
matches `ItemAutomationPeer.Item` to the exact container item, and otherwise follows the wrapper's
public `EventsSource`. Both pattern discovery and dispatch use the resolved peer. The focused STA
and five live selection tests now pass.

### Ref pointer routing could disappear into text content

Center hit testing may return a `Run` after public inline traversal materializes text content. For
an explicit node ref, raising pointer events on that deepest content hit could bypass the requested
control's class handlers. M16 now uses the center hit only to validate that the target is
hit-testable, then raises on the requested `UIElement`; position-based input still uses the deepest
`UIElement`, `ContentElement`, or `UIElement3D` hit. The focused tests separately pin both paths.

### Routed construction omitted the preview half of safe event pairs

The original input service raised only bubbling move, key, and text events. Normal WPF input
exposes preview then bubble, so controls listening at the preview boundary saw nothing. M16 now
raises preview then bubble for move, key, and text with distinct public event args. It deliberately
does not fabricate separate preview mouse-button or wheel args: WPF's real input manager shares
state across those routes, and independent synthetic args changed gesture behavior. Focused and
live tests pin the narrower, honest mechanism.

### Scroll completion was observable only after a later dispatcher/layout turn

`IScrollProvider.SetScrollPercent` updated the WPF scroll state, but the action returned before a
fresh public property read was guaranteed to observe the completed layout effect. The focused
`Scroll_Action_Should_Complete_The_Public_Layout_Effect_Before_Returning` regression failed until
`WpfActionService` called public `UIElement.UpdateLayout()` after provider dispatch. Live MCP now
observes the new owner-qualified `ScrollViewer.VerticalOffset` immediately after the action.

### Tree item headers were omitted from searchable text

`TreeViewItem` derives from `HeaderedItemsControl`, not `HeaderedContentControl`. Text extraction
handled the latter only, so a realized tree item with a public string header could be found by name
but not by exact type-plus-text. `Search_Should_Match_Headered_Items_Control_Text` and the live
virtual-tree test now pin public header search for this control family.

## Verification

Task 1 passed the new live sample smoke test plus the M13 live agent and MCP gates. Task 2 passed
its focused provider, content traversal, routed-input, and live MCP tests; the full non-Driver WPF
gate passed 98 tests. Tasks 3 through 6 passed their focused provider, routed-input, popup,
virtualization, recycling-identity, rich-text, and document-viewer gates. The Driver,
solution, Avalonia 12.1.0, and manual sample gates remain pending until M16 closure.
