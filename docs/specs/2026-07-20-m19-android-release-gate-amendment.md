# M19 Android release-gate amendment

**Status:** approved design

**Date:** 2026-07-20

**Amends:** `docs/specs/2026-07-19-m19-maui-multiplatform-backbone-design.md`

## Decision

M19 requires one clean API-26-or-later Android emulator run. It does not require a physical-device
run. The emulator gate, real MCP workflow, isolated package-consumer proof, transport-security
tests, and full repository regression matrix together provide the required Android release
evidence.

The existing physical-device suite remains an optional validation lane. A passing physical run may
add evidence after M19 closes, but an absent phone, skipped physical test, or missing physical
evidence does not block the roadmap status, framework matrix, closeout commit, or `m19` tag.

## Rationale

M19 ships an early-preview development tool, not a production mobile runtime. Its configured
emulator exercises the Android API level, application lifecycle, private descriptor, authenticated
loopback transport, ADB forwarding, screenshots, routed input, actions, assets, observation, MCP
attachment, restart, reconnect, and cleanup. The isolated consumer also proves the package and API
floor outside the repository build graph.

Physical hardware can reveal vendor, driver, graphics, and input differences. Those differences
make the optional lane useful, but they do not invalidate the backbone or its supported protocol
contract. Documentation must state that Android has emulator evidence and no physical-device
evidence until such a run occurs.

## Required changes

1. Amend the M19 design and roadmap so the API-26-or-later emulator is the Android runtime gate.
2. Mark the physical suite and `docs/evidence/m19/android-physical.md` as optional follow-up
   validation.
3. Remove physical-gate and release-candidate wording from the README, M19 plan, and framework
   feature matrix.
4. Treat Android as shipped but capability-limited. Keep node-, platform-, and fidelity-dependent
   rows marked capability-limited; do not claim unsupported Apple targets or native-node support.
5. Preserve `LiveMauiAndroidPhysicalTests`, its explicit opt-ins, emulator rejection, and sanitized
   evidence rules.
6. Close and tag M19 only after fresh verification confirms the emulator lane, package consumers,
   Windows live lane, deterministic matrices, package contents, documentation, and governance.

## Boundaries

This amendment does not rewrite M15's historical documents or move its tag. It does not change the
physical-device requirements recorded for future iOS work. It changes no runtime API or Android
capability; it changes only M19's release policy and closeout evidence.

## Acceptance

The amendment is complete when current documentation contains no statement that a physical Android
device blocks M19, the optional physical lane still rejects emulators, all required M19 gates pass,
the roadmap marks M19 done, and a new immutable `m19` tag points to the closeout commit.
