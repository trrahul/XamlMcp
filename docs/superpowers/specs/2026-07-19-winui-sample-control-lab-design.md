# WinUI Sample Control Lab Design

**Date:** 2026-07-19

## Goal

Expand `samples/WinUiSampleApp` into the canonical public WinUI gallery and the real MCP
end-to-end target. The sample must demonstrate the supported WinUI surface with the same model as
the Avalonia and WPF samples: readable UI, stable named controls, observable behavior, and live
tests through the production server.

## Decisions

- Expand the existing public sample instead of creating another test application.
- Keep `WinUiTestHost` focused on discovery, authentication, reconnect, dispatcher, and shutdown
  edge cases.
- Exercise `WinUiSampleApp` through a dedicated process fixture and real MCP client.
- Preserve the approved M14 deployment floor: Windows App SDK 2.3.1,
  `net10.0-windows10.0.26100.0`, Windows 10 1809 minimum, self-contained unpackaged `win-x64`.
- Attach XamlMcp only in Debug builds. A normal Release build remains an ordinary sample app.
- Keep protocol v1 unchanged. Tests assert typed gaps for unsupported WinUI operations.

## Non-goals

This work does not add synthetic WinUI input, logical-tree emulation, pseudo-classes, visual-state
mutation, MSIX packaging, XAML Islands, multiple UI threads, or exhaustive certification of every
WinUI control. The sample covers every supported MCP operation and every advertised action verb
with representative controls.

## Application structure

`MainWindow` becomes a sectioned control gallery inside one scrollable window. Each target has a
stable `x:Name`; those names form the contract between the sample and its live tests. The window
remains useful when launched by a person and does not expose test-only controls or diagnostic
language.

### Basics

- `incrementButton` invokes a click handler and updates `counterText`.
- `editableText` exposes a writable string value.
- `disabledButton` proves disabled action discovery and rejection.
- `commandButton` owns a public `ICommand` and updates `commandStatus` with its parameter.

### Toggle and range

- `sampleToggle` demonstrates a two-state checkbox.
- `triStateToggle` cycles unchecked, checked, and indeterminate.
- `modeSwitch` demonstrates `ToggleSwitch` state.
- `rangeSlider` exposes bounded numeric mutation.
- `quantityBox` demonstrates NumberBox text and range state.

### Selection and expansion

- `choiceCombo` demonstrates single selection and expand/collapse.
- `singleList` demonstrates exclusive selection.
- `multiList` demonstrates select, add-to-selection, and remove-from-selection.
- `detailsExpander` demonstrates expand/collapse with content that enters the visual tree.
- `folderTree` provides nested `TreeViewNode` data for traversal and expansion. WinUI generates the
  `TreeViewItem` containers, so tests locate the `Documents` and `Reports` items by text rather than
  assigning unsupported stable names to generated containers.

### Text

- `notesText` accepts multiline text.
- `suggestText` exposes AutoSuggestBox text with a small in-memory suggestion list.
- `editableCombo` exposes editable ComboBox text.

### Styles, resources, and rendering

- Application resources define an application-level brush and style.
- The window defines ancestor resources and a merged dictionary.
- `resourceScope` defines a local resource that shadows an ancestor key.
- `styledStatus` uses an explicit style and displays action results.
- `renderProbe` provides deterministic color, size, alpha, and rounded corners for screenshots.

### Scroll and observation

- `sampleScroll` contains a named tail target and supports percentage scrolling.
- `addObservedItemButton` and `removeObservedItemButton` mutate `observedItems` visibly.
- `changeObservedColorButton` changes a render-only property on `observationProbe`.
- `swapContentButton` replaces a named content host's live child to exercise root-safe content
  changes without replacing the registered window root.
- `openFlyoutButton` opens a named `Popup` target for popup traversal, screenshots, and observation.

### Desktop integration

- `openSecondWindowButton` creates and registers one additional sample window; closing it disposes
  only that registration.
- `openDialogButton` opens the existing native file dialog and reports its result in
  `dialogStatus`.
- The main window continues to support Driver activate, move, resize, and confirmed close.

### Assets

Keep `Assets/fixture.txt` and add a small deterministic binary fixture. The project copies both to
build and publish output. Live tests enumerate opaque asset identifiers and compare returned bytes,
MIME type, and text decoding with the source files.

## Runtime lifecycle

`App` creates one `WinUiXamlMcpSession` in Debug builds and registers the main window before
activation. It recognizes `--hidden` for unattended tests and moves the window off-screen only after
the root loads. The hidden path uses the same window, controls, and event handlers as a visible run.

The app owns every window registration. It disposes a secondary registration when that window
closes. Closing the main window disposes remaining registrations, awaits session disposal, and lets
the process exit. The session and discovery token therefore span normal secondary-window churn.

## Live verification

A `WinUiSampleProcessFixture` launches the Debug sample executable, waits for its discovery record,
connects through `McpClient`, and kills the process in `DisposeAsync` if normal shutdown fails. It
must drain stdout and stderr and remove only discovery files owned by the launched process.

The live suite proves the following through the public MCP tool surface:

1. `list-apps`, `attach`, and `tree` find the sample and its named visual root.
2. `search` resolves targets by name, type, and text; `ancestors` returns their visual parents.
3. `props` returns known dependency properties; `set-prop` writes and clears a supported property
   with immediate read-back.
4. `styles` reports its documented degraded result; `resources` returns local, ancestor, merged,
   and application values in precedence order.
5. `action` verifies invoke, toggle, value, rangeValue, expand, collapse, select,
   addToSelection, removeFromSelection, scroll, and command. Each state-bearing action asserts the
   resulting control state. Disabled, read-only, multiplicity, and unsupported target/verb cases
   assert typed errors.
6. `screenshot` returns valid PNG data for the window, `renderProbe`, and an open popup.
7. `observe` reports property, structural, render, popup, and secondary-window changes. Tests avoid
   claims for the documented pure-position and undiscovered transient-popup blind spots.
8. `assets` and `open-asset` round-trip both fixtures exactly and reject traversal, missing,
   oversized, and unsupported-scheme requests with typed errors.
9. Driver tests open and cancel the native dialog, then activate, move, resize, and close the sample
   window through confirmed actions.
10. Logical tree, pseudo-class, style-class search, routed input, and raw input remain disabled and
    return `UnsupportedCapability` before dispatch.

Focused tests may group related assertions, but each failure must identify the operation and named
target. Existing unit tests remain the source of exhaustive boundary and race coverage; sample live
tests prove integration and visible behavior.

## Documentation

Update the README's WinUI section with the visible and hidden launch commands, the Debug-only attach
rule, and a short list of gallery sections. Document the live test command and state that the sample
uses the unpackaged self-contained deployment model.

## Acceptance criteria

- The Debug and Release sample projects build without warnings.
- A visible Debug launch shows every gallery section and publishes a discovery record.
- The sample-focused live MCP suite passes from a clean Debug build.
- The opt-in Driver test passes on an interactive Windows desktop.
- The full WinUI Debug and Release suites pass with only documented opt-in skips.
- A fresh self-contained `win-x64` publish contains XBF, PRI, and both asset fixtures and launches
  from the publish directory.
- `git diff --check` reports no whitespace errors.
