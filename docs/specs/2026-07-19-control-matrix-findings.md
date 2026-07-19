# M12 Control-Interaction Matrix — Findings Ledger

Cell outcomes from the M12 control-interaction matrix (`docs/plans/M12-control-matrix.md`).
Every cell either passes or is a documented gap asserted as a typed error — a silent no-op is
always a failure. Rows are appended by task as the matrix suites are built; this file may receive
concurrent appends from multiple tasks.

| Control | Pattern | Outcome | Notes |
|---|---|---|---|
| TreeViewItem | expand/collapse | gap: no-provider | `TreeViewItemAutomationPeer` never implements `IExpandCollapseProvider` on either Avalonia line (`_reference/Avalonia{-11}/src/Avalonia.Controls/Automation/Peers/TreeViewItemAutomationPeer.cs`); `IsExpanded` has no action-pattern hook. `ActionService.InvokeAction` reports a typed `CannotExecute`, never a silent no-op. Pinned by `ControlPatternMatrixTests.Calling_Expand_On_A_TreeViewItem_Should_Report_Cannot_Execute`. |
| TreeViewItem | select/addToSelection/removeFromSelection | pass (12.x only) | `TreeViewItemAutomationPeer` gains `ISelectionItemProvider` only on the 12.x line; 11.3.18's peer is scroll-only (`ItemsControlAutomationPeer`). Per-line pin in `ControlPatternMatrixTests.ExpectedPatterns`. |
| NumericUpDown | (all) | gap: no-provider (11.3.18 only) | 11.3.18 has no dedicated automation peer for `NumericUpDown` (`Control.OnCreateAutomationPeer` falls back to `NoneAutomationPeer`) — `props.Patterns` is empty. 12.x adds `NumericUpDownAutomationPeer : IRangeValueProvider`, so `rangeValue` becomes available. Per-line pin in `ControlPatternMatrixTests.ExpectedPatterns`. |
| AutoCompleteBox | (all) | gap: no-provider (11.3.18 only) | Same shape as NumericUpDown: 11.3.18 has no `AutoCompleteBox` automation peer (empty `props.Patterns`); 12.x adds `AutoCompleteBoxAutomationPeer : IExpandCollapseProvider, IValueProvider` (`expand`/`collapse`/`value`). Per-line pin in `ControlPatternMatrixTests.ExpectedPatterns`. |
| MenuItem | toggle | gap: no-provider (default state) | `MenuItemAutomationPeer.GetProviderCore` excludes `IToggleProvider` whenever `ToggleType == MenuItemToggleType.None` (the default for a plain, non-checkable `MenuItem`), on both lines - `props.Patterns` is empty for an untyped MenuItem. Pinned in `ControlPatternMatrixTests.ExpectedPatterns["MenuItem"] = []`. |
