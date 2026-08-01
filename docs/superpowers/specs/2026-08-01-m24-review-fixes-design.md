# M24 Review Fixes Design

## Goal

Make durable target resolution snapshot-neutral, bounded, and proven through real framework and MCP paths.

## Resolver architecture

Split resolution from reference issuance. `TargetResolver<TNode>` resolves exact references or
locators to a live node without starting a snapshot. Framework operations resolve a target once on
their UI dispatcher and reuse that node reference for observation and execution. The resolver starts
a snapshot only when it must return references to the client, such as ambiguity candidates.

Resolve `within` recursively to a live scope node, then search its descendants. This prevents hidden
intermediate snapshots from consuming the four-snapshot retention window.

## Traversal and ambiguity bounds

Cap locator traversal at 10,000 visited nodes, matching framework search limits. Stream matches
instead of materializing the full set. An indexed locator may stop after reaching its requested
match. A locator that requires uniqueness continues until it finds a second match or exhausts the
tree. Exceeding the traversal budget returns `too-large`.

Ambiguity details contain at most eight candidates. Candidate text, style-class count, and individual
class length have fixed limits. Each candidate also carries its nearest named ancestor so repeated
controls have a durable `within` disambiguator. The structured details remain intact across the
agent JSON-RPC boundary and use a canonical JSON envelope at the MCP boundary.

## Framework integration

Each framework supplies roots, children, node metadata, and parent metadata needed for the nearest
named ancestor. Avalonia, WPF, WinUI, and MAUI endpoints resolve targets once inside their existing
UI dispatch. Unsupported framework predicates retain their typed `unsupported-capability` behavior.

No protocol-v1 or flat-target compatibility path will be added.

## Tests

Use test-first changes for each behavior:

- prove locator and nested `within` resolution leave the current snapshot unchanged;
- prove traversal stops at its budget and indexed lookup avoids unnecessary traversal;
- prove ambiguity candidates bound all variable-length fields and include named ancestors;
- prove ambiguity details survive agent and MCP transport;
- exercise a locator read and mutation through real Avalonia, WPF, WinUI, and MAUI endpoints;
- exercise a real MCP flow that uses locators without a preceding `tree` or `search` call.

Run focused tests after each change, then the four framework suites and both Avalonia version legs.
