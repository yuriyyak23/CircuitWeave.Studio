# Upstream request: admitted pass-execution journal for UIv2 S04

**Owner:** CircuitWeave.Orchestration / Backend and Studio producer publishing.
**Status:** proposal only; no Studio schema, parser, pass executor or tool-run change
is authorized in the S04-A UI pull request.

## Why required

`HardwarePassPlan.Waves` and `HardwareModulePassExecutionRecord` are not a
published proof of which immutable IR bytes an executed pass consumed and
produced. A single `StudioMlirPreview` has artifact identity but no named
transform edge. A P09 cache input/output digest or EXT16 candidate text digest
must not be silently promoted to a canonical HWIR/MLIR pass transition.

## Proposed versioned producer data (normative only after separate review)

An atomic, bounded, versioned `pass-execution-journal/v1` (name provisional)
with one explicit run root and zero or more step records.

**Run root:** schema version; snapshot/project/revision identity; canonical
HWIR/MLIR codec identity; design/top/specialization digest; source/lock/target/
toolchain/policy digests; actual run status (NotRun / Completed / Failed /
Blocked / Interrupted / Unknown); stable source artifact IDs; step count and
boundedness limits; tool audit and evidence level. Distinguish planned steps
from executed results.

**Each step:** stable run-local step ID and passId + pass version; full module
definition plus specialization identity (parameters/target/contract); exact
immutable input artifact IDs, media/codec, canonical digest and byte length;
exact output artifact IDs, media/codec, canonical digest and byte length;
options schema/digest; scheduling FullyParallel/BottomUp/Serial; deterministic
wave index and within-wave order; dependency step IDs; barrier/child completion
information; tool ID/executable SHA/version-output SHA/approved policy digest;
target digest; actual start/end timestamps with declared clock/time units,
measured duration and real worker count; cache-hit semantics; outcome status
and typed failure/cancellation reason. No output digest may be published as
completed until every relevant worker/barrier succeeds and immutable output
artifacts are materialized/verified. Preserve known partial diagnostics without
turning them into success.

**Admission rules:** reject unknown versions, unsupported codecs/options,
missing child or specialization, repeated/ambiguous IDs, dependency cycles,
noncanonical wave/step order, absent bottom-up child barrier, tool/target/policy
SHA drift, invalid timestamps, missing output after success, digest/size
mismatch and conflicting cached outputs. Treat interrupted/failed tasks and
incomplete waves as non-completed. A producer signature or structural record
is not independent hardware equivalence.

**Publication:** bind every digest to a reader-accepted content-addressed
artifact and enforce artifact type + canonicalizer version. Publish journal and
referenced outputs transactionally; verify race-free exact path/size/SHA and
snapshot ownership with bounded I/O. Studio Integration owns schema-admission
and negative fixtures; UIv2 consumes only `StudioWorkspaceSession` fields
after that separate change. No bare JSON sidecar inference.

## Planned consumer interfaces (not part of this PR)

- Filter true *observed* passes by module specialization, pass ID, status,
  wave, and exact identity.
- Show step inspector with options, dependencies, input/output digests, tool,
  target, timing and failure reason (only if actually recorded).
- Present before/after immutable decoded IR or a graph diff for one
  journal-proven exact pair; never compare unrelated snapshot artifacts and
  attribute their differences to a pass.
- Allow linked selection exclusively when both sides publish matching stable
  canonical node IDs; otherwise show no mapping.
- Display explicit execution/evidence/tool/artifact axes without promotion.
  Changes in node count are **not** area, frequency, power or equivalence metrics.

## Release-blocking negative fixtures

1. Planner-only wave + MLIR blob, no run: Execution NotRun, no timeline.
2. Missing child specialization, dependency cycle, duplicated pass/step ID,
   invalid mode or noncanonical wave/step order: reject journal.
3. BottomUp wave without completed child barrier: Blocked.
4. Changed tool executable/version-output/policy/target SHA: Stale/Blocked.
5. Cancel, worker failure or incomplete output: Interrupted/Failed; no
   Completed or speculative before/after association.
6. Input/output canonical digest mismatch, wrong artifact size, duplicate
   source paths or ambiguous IDs: refuse both edges and diff.
7. Revoked or refreshed accepted publication: old selection, async projection,
   cached text and compare scope cannot apply to the new revision.
8. A structurally executed pass without independent verifier: evidence stays
   Unqualified; area/frequency/power remain unavailable without typed Stage 8
   report with unit, corner, library, target and constraint scope.

Core producer work must be separately scoped/reviewed in
`yuriyyak23/CircuitWeave`. This S04 UI branch intentionally does not change it.
