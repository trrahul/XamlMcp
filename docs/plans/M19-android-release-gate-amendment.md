# M19 Android Release-Gate Amendment Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close M19 using its API-26-or-later emulator as the required Android runtime gate while retaining physical-device tests as optional validation.

**Architecture:** Amend M19's release policy and evidence claims, plus the bounded Android runtime
corrections accepted during review. The runtime work retains attachments across non-authoritative
ADB states, hardens input/property/client handling, makes listener death recoverable through the
shared MAUI lifetime, and makes catalog shutdown fault-safe. Protocol contracts, the physical test
lane, M15 history, and future Apple requirements remain unchanged. Every closeout gate must be
rerun after the last packaged-binary change before integration or creation of `m19`.

**Tech Stack:** C#, xUnit, Markdown governance documents, PowerShell, .NET 10, .NET MAUI 10.0.80, Android SDK/ADB, Git.

**Status:** Complete in the final tagged repository. Tasks 1–5 and the bounded runtime corrections
are complete; current-tree evidence proves gates 1–9, and gate 10 is satisfied when the controller
fast-forwards the reviewed closeout commit and the annotated `m19` tag resolves to it. Earlier
evidence remains historical and is not current-tree proof.

## Global Constraints

- One clean API-26-or-later Android emulator run is M19's required Android runtime gate.
- Physical Android validation is optional and must never be reported as completed without a real physical run.
- Preserve `LiveMauiAndroidPhysicalTests`, `XAMLMCP_ANDROID_PHYSICAL`, emulator rejection, and sanitized evidence rules.
- Do not modify M15's historical designs or move the `m15` tag.
- Do not change iOS or Mac Catalyst requirements.
- Do not stage the user-owned `.mcp.json` or unrelated `tests/XamlMcp.Tests/Interaction/ActionServiceTests.cs` change.
- Create `m19` only after all amended M19 gates pass, the verified branch is integrated, and the
  annotated tag can be placed on that integrated closeout commit.

---

### Task 1: Preserve Android Attachments Across Transient Device States

**Completed:** commit `d89c82d`; behavioral coverage is in
`AndroidAdbCatalogSourceTests.NonAuthoritative_Device_States_Should_Hide_Items_Without_Disposing_Cached_Connectors`
and the authoritative marker-mismatch test.

**Files:**
- Modify: `src/XamlMcp.Server/Android/AndroidAdbCatalogSource.cs`
- Modify: `tests/XamlMcp.Tests/Mcp/Android/AndroidAdbCatalogSourceTests.cs`

**Interfaces:**
- Consumes: `AdbDevice.State`, `CacheEntry.PackageIdentity`, and the existing cache gate.
- Produces: cached connector retention when device enumeration cannot authoritatively prove death.

- [x] **Step 1: Add failing offline, unauthorized, and absent-device tests**

  Start from one online descriptor and connector. Refresh with the same serial in `Offline` and
  `Unauthorized` states, then with an empty device list. Each refresh must hide the catalog item
  without disposing its connector. Restore the online device and assert the same connector returns.
  Preserve the existing marker-mismatch test as the authoritative-death disposal proof.

- [x] **Step 2: Run the focused tests and verify failure**

  ```powershell
  dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Debug --filter FullyQualifiedName~AndroidAdbCatalogSourceTests
  ```

  Expected before the fix: the offline/unauthorized/absent cases fail because the connector is
  disposed.

- [x] **Step 3: Retain cache entries for non-authoritative device states**

  Build a set of serials that were enumerated online and eligible for the configured filter. During
  the stale sweep, retain a cached entry when its package was unread or its serial was not in that
  authoritative-online set. Continue disposing entries when an online descriptor is replaced or
  its process-start marker proves the cached identity dead.

- [x] **Step 4: Run focused and session/catalog tests**

  ```powershell
  dotnet test tests/XamlMcp.Tests/XamlMcp.Tests.csproj -c Debug --filter "FullyQualifiedName~AndroidAdbCatalogSourceTests|FullyQualifiedName~CompositeAgentCatalogTests|FullyQualifiedName~AgentSessionTests"
  ```

  Expected: all selected tests pass, including connector reuse and authoritative-death disposal.

- [x] **Step 5: Commit**

  ```powershell
  git add src/XamlMcp.Server/Android/AndroidAdbCatalogSource.cs tests/XamlMcp.Tests/Mcp/Android/AndroidAdbCatalogSourceTests.cs
  git commit -m "fix(android): retain attachments through device discovery gaps"
  ```

### Task 2: Harden Android Input, Properties, and Connection Setup

**Completed:** commits `6764a12` and `93e1577`; deterministic coverage is in
`AndroidInputPolicyTests`, `MauiPropertyServiceTests`, and `AndroidMauiHostingSourceTests`, with the
caret workflow in `LiveMauiAndroidCapabilityTests`. The prior live result is historical only until
Task 4 reruns it against the final packaged binary.

**Files:**
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiKeyMap.cs`
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidInputPolicy.cs`
- Modify: `src/XamlMcp.Maui/Platforms/Android/AndroidMauiAgentServer.cs`
- Modify: `src/XamlMcp.Maui/Values/MauiPropertyService.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Android/AndroidInputPolicyTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Android/AndroidMauiHostingSourceTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Values/MauiPropertyServiceTests.cs`
- Modify: `tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidCapabilityTests.cs`

**Interfaces:**
- Consumes: protocol `home` caret-navigation semantics and logical-first `props.complete=false`.
- Produces: Android keycode 122 for `home`, best-effort native patterns, recoverable accepted-client
  setup, and successful standalone move dispatch even when no view consumes hover.

- [x] **Step 1: Add failing deterministic tests**

  Assert `AndroidInputPolicy.KeyCode("home") == 122`, `end == 123`, and an unhandled standalone
  `TouchMove` completes while an unhandled first click step still fails. Add property-service stubs
  whose `GetPatterns` throws `ObjectDisposedException`; logical props must survive. Assert caller
  cancellation still propagates. Extend the Android server source contract to require an
  unfiltered recoverable per-client exception catch that continues the loop.

- [x] **Step 2: Run the deterministic tests and verify failure**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Debug --filter "FullyQualifiedName~AndroidInputPolicyTests|FullyQualifiedName~MauiPropertyServiceTests|FullyQualifiedName~AndroidMauiHostingSourceTests"
  ```

  Expected before the fix: the home, move, property degradation, and server source assertions fail.

- [x] **Step 3: Implement the narrow fixes**

  Map `home` to Android `KEYCODE_MOVE_HOME` value 122. Let only standalone `TouchMove` complete
  after dispatch even when unhandled. Resolve logical refs before the platform-pattern recovery
  boundary, rethrow cancellation, and return logical props for other platform failures. Catch
  `SocketException`, `IOException`, and `ObjectDisposedException` from accepted-client setup/run
  during normal operation, clear the active client, and continue accepting; keep listener-level
  accept failures visible.

- [x] **Step 4: Add live caret-navigation evidence**

  In the emulator capability workflow, focus the Entry, place text in it, send `home`, type one
  character, and assert the character appears at the beginning while the activity remains attached.
  Keep existing Button move evidence.

- [x] **Step 5: Run focused tests and Android builds**

  ```powershell
  dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Debug --filter "FullyQualifiedName~AndroidInputPolicyTests|FullyQualifiedName~MauiPropertyServiceTests|FullyQualifiedName~AndroidMauiHostingSourceTests"
  dotnet build src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Debug -f net10.0-android
  dotnet build tests/MauiAndroidTestHost/MauiAndroidTestHost.csproj -c Debug -f net10.0-android
  ```

  Expected: selected tests and both Android builds pass with zero errors.

- [x] **Step 6: Commit**

  ```powershell
  git add src/XamlMcp.Maui/Platforms/Android/AndroidMauiKeyMap.cs `
    src/XamlMcp.Maui/Platforms/Android/AndroidInputPolicy.cs `
    src/XamlMcp.Maui/Platforms/Android/AndroidMauiAgentServer.cs `
    src/XamlMcp.Maui/Values/MauiPropertyService.cs `
    tests/XamlMcp.Maui.Tests/Android/AndroidInputPolicyTests.cs `
    tests/XamlMcp.Maui.Tests/Android/AndroidMauiHostingSourceTests.cs `
    tests/XamlMcp.Maui.Tests/Values/MauiPropertyServiceTests.cs `
    tests/XamlMcp.Maui.Tests/Live/LiveMauiAndroidCapabilityTests.cs
  git commit -m "fix(android): harden routed input and agent recovery"
  ```

### Task 3: Amend M19 Governance and Public Claims

**Completed:** policy commit `c4135ee` and sequencing correction `1429817`; the governing evidence
is `docs/specs/2026-07-20-m19-android-release-gate-amendment.md` plus the optional-lane statement in
`docs/evidence/m19/android-physical.md`.

**Files:**
- Modify: `docs/specs/2026-07-19-m19-maui-multiplatform-backbone-design.md`
- Modify: `docs/roadmap.md`
- Modify: `README.md`
- Modify: `docs/framework-feature-matrix.md`
- Modify: `docs/evidence/m19/android-physical.md`
- Modify: `docs/plans/M19-maui-multiplatform-backbone.md`

**Interfaces:**
- Consumes: `docs/specs/2026-07-20-m19-android-release-gate-amendment.md`.
- Produces: one consistent emulator-gated definition of M19 completion.

- [x] **Step 1: Amend the authoritative M19 design**

  Replace requirements for both emulator and physical-device runs with one API-26-or-later
  emulator run. State that the retained physical lane is optional and does not govern M19 status,
  matrix promotion, closeout, or tagging.

- [x] **Step 2: Align the roadmap and README**

  Change the M19 roadmap exit to require the emulator workflow. Remove release-candidate and
  physical-blocker wording from the README while stating accurately that current Android runtime
  evidence comes from an emulator and package consumers.

- [x] **Step 3: Promote the framework matrix without overstating capabilities**

  Remove the `R` status if no row still uses it. Mark the Android transport shipped and keep
  platform-, node-, and fidelity-dependent MAUI rows capability-limited. Preserve all documented
  unsupported modes and Apple targets.

- [x] **Step 4: Reclassify physical evidence as optional**

  Keep the command, opt-ins, emulator rejection, and sanitization rules in
  `docs/evidence/m19/android-physical.md`, but state that no physical run has occurred and none is
  required for M19.

- [x] **Step 5: Reconcile the main M19 plan**

  Mark the former physical-device step superseded by the approved amendment. Update the exit-gate
  table so gates 2, 3, and 7 rely on emulator evidence but remain pending the fresh current-tree
  Task 4 rerun. After Task 4 passes gates 1 through 9, gate 10 alone remains pending until the
  closeout commit and tag.

- [x] **Step 6: Verify documentation consistency**

  Run:

  ```powershell
  rg -n -i "physical[- ]device.*(required|mandatory|block|pending)|physical gate pending|release candidate" README.md docs/roadmap.md docs/framework-feature-matrix.md docs/specs/2026-07-19-m19-maui-multiplatform-backbone-design.md docs/plans/M19-maui-multiplatform-backbone.md docs/evidence/m19
  git diff --check
  ```

  Expected: no claim that physical Android hardware blocks M19; intentional optional-lane wording
  may remain; `git diff --check` exits 0.

- [x] **Step 7: Commit the policy implementation**

  Stage only the six files listed in this task and commit:

  ```powershell
  git commit -m "docs(m19): adopt emulator release gate"
  ```

### Final-review corrections before Task 4

- [x] Expose server completion through `IMauiAgentServer`; on an unexpected Android listener fault,
  detach only the matching lifetime instance, record the constant `agent-server-failed` journal
  event, dispose its resources, and let the next lifecycle activation create a replacement.
- [x] Move Android accepted-client recovery into an injectable connection-loop seam with behavioral
  tests. Accepted-client `SocketException`, `IOException`, and `ObjectDisposedException` continue
  the loop; unexpected accept faults remain observable; canceled accept completes as normal
  shutdown.
- [x] Keep `Completion` as the sole listener-fault channel. Private cleanup observes and consumes
  that already-authoritative fault, always disposes its cancellation source, and completes
  housekeeping without producing a duplicate raw fault.
- [x] Detach the ADB catalog cache before disposal, attempt every connector, and report only a
  bounded aggregate count after all attempts. A second disposal remains a no-op.

These corrections change the packaged runtime. Results recorded by the earlier `9526591` evidence
commit do not prove the new binary; Task 4 is intentionally reopened and must replace those hashes,
totals, and live results before closeout.

### Task 4: Re-run Every Amended M19 Gate

**Files:**
- Modify: `docs/evidence/m19/android-emulator.md`
- Modify: `docs/evidence/m19/fresh-consumers.md`
- Modify: `docs/plans/M19-maui-multiplatform-backbone.md`
- Modify: `docs/plans/M19-android-release-gate-amendment.md`

**Interfaces:**
- Consumes: the final reviewed M19 runtime and test suites, including the listener-lifetime and
  catalog-disposal corrections above.
- Produces: current-tree command results, candidate hashes, and a completed exit-gate audit.

- [x] **Step 1: Run Android emulator live tests**

  ```powershell
  $env:XAMLMCP_ANDROID_LIVE='1'
  $env:XAMLMCP_ANDROID_DEVICE='emulator-5554'
  dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Debug --filter FullyQualifiedName~LiveMauiAndroid
  Remove-Item Env:XAMLMCP_ANDROID_DEVICE,Env:XAMLMCP_ANDROID_LIVE
  ```

  Expected: three required emulator tests pass; package-consumer and optional physical facts skip.

- [x] **Step 2: Run exact package consumers**

  ```powershell
  powershell -ExecutionPolicy Bypass -File tests/MauiAndroidAttachProbe/run-consumer-proof.ps1
  ```

  Expected: Windows and Android package-only consumers pass against one unique package candidate;
  record its version and SHA-256.

- [x] **Step 3: Run the Windows live collection**

  ```powershell
  $env:XAMLMCP_MAUI_DESKTOP_TESTS='1'
  dotnet test tests/XamlMcp.Maui.Tests/XamlMcp.Maui.Tests.csproj -c Debug --filter "FullyQualifiedName~LiveMauiAgentTests|FullyQualifiedName~LiveMauiMcpTests|FullyQualifiedName~LiveMauiWindowsCapabilityTests|FullyQualifiedName~LiveMauiWindowsDriverTests"
  Remove-Item Env:XAMLMCP_MAUI_DESKTOP_TESTS
  ```

  Expected: five tests pass.

- [x] **Step 4: Run clean build and deterministic matrices**

  ```powershell
  dotnet restore XamlMcp.slnx
  dotnet build XamlMcp.slnx -c Release --no-restore
  dotnet test -c Debug -m:1
  dotnet test -c Debug -m:1 -p:AvaloniaTestVersion=12.1.0
  ```

  Expected: build exits 0 with no warnings or errors; both matrices exit 0 with only declared
  opt-in live tests skipped.

- [x] **Step 5: Pack and inspect the final package**

  ```powershell
  dotnet pack src/XamlMcp.Maui/XamlMcp.Maui.csproj -c Release -o artifacts/m19-final
  Get-FileHash artifacts/m19-final/XamlMcp.Maui.0.1.0-dev.nupkg -Algorithm SHA256
  ```

  Expected: the package contains neutral DLL/XML, Windows DLL/PRI/XML, Android DLL/AAR/XML,
  `buildTransitive/XamlMcp.Maui.targets`, README, and nuspec; record the SHA-256.

- [x] **Step 6: Update evidence and the gate audit**

  Record the current date, emulator result, exact consumer candidate/version/hash, deterministic
  totals, and final package hash. Mark amended gates 1 through 9 passed and gate 10 pending.

- [x] **Step 7: Commit refreshed evidence**

  Stage only the four files listed in this task and commit:

  ```powershell
  git commit -m "test(m19): refresh final closeout evidence"
  ```

Current-tree verification on `569edc9` passed the required Android emulator collection (3 passed,
2 expected skips), the exact Windows and Android package consumers (1/1 each) against
`XamlMcp.Maui.0.19.0-consumer.20260720123344.nupkg` with SHA-256
`5545BCF5C31A3BFA1B1CF7E1A73372505F9D24D85BA429692D710C2262F5A110`, and the Windows live
collection (5/5 after shutting down stale MSBuild workers). The Release build completed with 0
warnings and 0 errors; both deterministic matrices completed with 990 passed, 19 declared
opt-in/live skips, and 0 failures. The final package SHA-256 is
`53C5E49B07662753716B0C003B25E2A03833ABF1379A793CDFFCE0BC772DB17A`. Gates 1–9 pass. The
optional physical-device suite was not run. Task 5 records the reviewed closeout procedure; in the
final repository, the controller-integrated closeout commit and its annotated `m19` tag satisfy
gate 10.

### Task 5: Review, Close, and Tag M19

**Files:**
- Modify: `docs/roadmap.md`
- Modify: `docs/plans/M19-maui-multiplatform-backbone.md`

**Interfaces:**
- Consumes: fresh passing Task 4 evidence, a clean final review, and the immutable `m15` anchor.
- Produces: the M19 closeout commit and annotated `m19` tag.

- [x] **Step 1: Run the final scope and governance audit**

  ```powershell
  git diff --check
  git status --short
  git tag -l m19
  git rev-parse 'm15^{}'
  rg -n "TO[D]O|TB[D]|docs/superpowers/specs|m15 tag moves" README.md docs src tests samples
  ```

  Expected: no M19 drafting marker or moved-tag claim, no existing `m19` tag, and only the preserved
  user-owned/unrelated worktree changes remain unstaged.

- [x] **Step 2: Run final spec and code review**

  Review the cumulative M19 changes against the original design plus the approved release-gate
  amendment. Resolve every Critical or Important finding and rerun each affected verification.

- [x] **Step 3: Prepare the M19 closeout documents**

  Change the roadmap row to `done (2026-07-20)`, check the completed implementation and evidence
  work, and state that optional physical evidence remains unrun. The reviewed closeout commit is
  integrated before the controller creates the annotated tag; gate 10 is evaluated in that final
  tagged repository state.

- [x] **Step 4: Commit only the closeout documents**

  ```powershell
  git add docs/roadmap.md docs/plans/M19-maui-multiplatform-backbone.md `
    docs/plans/M19-android-release-gate-amendment.md
  git commit -m "docs(m19): finalize multiplatform backbone closeout"
  ```

- [x] **Step 5: Integrate the verified closeout branch**

  Fast-forward the target branch to the reviewed closeout commit without disturbing unrelated
  user-owned changes. Recheck that the integrated commit is exactly the reviewed commit.

- [x] **Step 6: Create and verify the immutable tag**

  ```powershell
  git tag -a m19 -m "M19 MAUI multiplatform backbone"
  git show --stat --oneline m19
  git rev-parse 'm15^{}'
  git status --short
  ```

  Expected: only after integration and annotated-tag creation does gate 10 pass. `m19` resolves to
  the integrated closeout commit, `m15^{}` remains
  `d8897a4e0fa0bdf7ce333bfa1c58bed76faa947a`, and unrelated user-owned changes remain untouched.
