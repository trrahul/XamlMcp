# WPF invoke postcondition race

## Observed failure

`LiveWpfControlMatrixTests.Invoke_And_Command_Cells_Should_Have_Observable_Postconditions`
occasionally returned from `action(incrementButton, invoke, settleMs: 0)` before the button's
queued Click changed `counterText`. A following `props` call could therefore read the old value.

## Root cause

The WPF public automation invoke provider queues Click work at dispatcher Input priority. The WPF
observation path previously yielded at Loaded priority after mutation. Loaded runs before Input, so
that yield did not form a completion boundary for the provider-enqueued action. Under solution load,
the next Normal-priority MCP operation could read state before the queued Click ran.

The focused regression
`Invoke_With_Zero_Settle_Should_Complete_Provider_Queued_Click_Before_Returning` failed with the
Loaded sentinel. It invokes a real hosted WPF Button through `WpfInspectorEndpoint` and checks the
Click postcondition immediately after the endpoint task returns.

## Contract and fix

An observed WPF action now yields at Background priority after mutation. Input-priority provider
work runs before that sentinel, so the action response establishes the postcondition boundary even
when `settleMs` is zero. This is queue ordering, not a fixed delay. Later digest capture and any
following MCP operation see the provider action in order.

The release gate runs the focused regression and the shared WPF live matrix. If the full-solution
cell fails again, its action result, before/after text, PID, and timing must be captured before any
further synchronization change.

## Verification status

The focused zero-settle regression passes with the Background sentinel. Initial attempts to run
the original live matrix cell with `-c Release` did not reach the action because the sample's
`[Conditional("DEBUG")]` attachment is intentionally omitted from Release builds. The release
matrix's authoritative WPF live lane is Debug; the stress harness therefore uses Debug while the
separate Release contract lane continues to test non-sample code.

The Debug isolated scope passed 100 of 100 runs at `settleMs=0`. The whole-project scope then
exposed an independent deterministic fixture defect: the transient popup's delayed async close
never completed inside the observation window. Making the fixture's open-close transition
synchronous strengthened its intended journal contract, and the focused popup regression passed.
Repeated whole-project execution was stopped after corrected green runs to avoid spending more
time on repetition without new evidence.
