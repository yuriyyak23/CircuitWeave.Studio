# S15 CPU probe consumer adapter — `cwstudio.cpu-probes/v1`

This schema is **new and consumer-side only**. The current CircuitWeave producer
is not known to publish it. This library does not consume `retire-trace/v1` as a
lane-proven CPU trace: its `slotClass` is not an explicit lane probe identity.

`CpuInspectorConceptualExample.Create()` returns static topology (4 SMT
contexts, ALU lanes 0–3, LSU 4–5, DMA/MatrixTile 6, Branch/System 7). It
contains **no cycles, events, source tags, or HardPinned=true**.

The only way to obtain `ImportedTrace` is
`CpuProbeReader.ReadAsync(callerSelectedFile, expectedArtifact, cancellationToken)`.
The caller must obtain `CpuProbeArtifact` **independently of the probe bytes**,
from an artifact reference selected by the trusted workspace loader. The reader
requires exact snapshot ID, artifact ID, probe-set ID, declared SHA-256 and
byte length. The SHA covers **only bytes**, not correctness or authenticity.
The caller is responsible for workspace path/manifest validation and safe file
selection; this provider does not process paths or commands embedded in JSON.

Required document fields: `schemaVersion`, `snapshotId`, `artifactId`,
`probeSetId`, `disposition` (`candidateUnqualified` only), `contexts`, `lanes`,
`probes`. Every one of 4 contexts and 8 lanes must carry a unique `sourceTag`.
Each lane must declare its exact `laneType`; `hardPinned` is true only when
explicitly tagged for lane 6. Each event must have `origin=probe`, globally
unique `sourceTag`, `signalId`, `contextId` (0–3), `laneId` (0–7), matching
`laneType`, `cycle`, `timestamp` and a typed `kind`. Events are ordered by
nondecreasing cycle and timestamp; retire sequences are strictly increasing.
Because v1 has no sub-timestamp ordering/delta identifier, the same `signalId`
may not appear twice at one `timestamp` (even with distinct `sourceTag` values).
A future producer needing several transitions of one signal at the same instant
must publish a separate versioned adapter that provides their ordering.
Only typed fields (`state`, `operation`, `registerName`, `registerValue`,
`trapCode`, `retireSequence`) are allowed for their associated subsystems.
Unknown/duplicate properties and forged proof claims are rejected.

Read limits: 2 MiB, 20,000 observations, JSON depth 16, exact four-context
and eight-lane declarations, bounded text, cancellation, SHA/length checking,
reparse-point refusal for the file **and its existing parent components**.
The path check is best-effort defense in depth and **cannot close the
check/open race**; a future trusted workspace integration must anchor the
opened file handle to the approved snapshot root. This reader does **not** run Golden C#, RTL, scripts,
assemblies, shells, plugin providers, or other tools.

Queries and heatmap include only observed probe rows. An absent probe is
*unknown*, never an idle cycle, scheduler choice, or register value. No
independent verification authority is involved, so exported trust remains
`StructuralOnly`, evidence remains `NotRun` and the label is `UNQUALIFIED`.

## Deferred ownership

- **CW-STUDIO-10 / CW-STUDIO-07** (CircuitWeave producer): publish real clocked
  4-SMT/8-lane typed signals and per-event source identities, with lane6
  HardPinned provenance, retirement/timing contract and documented time base.
  Currently unimplemented/unsupported; the fixture is synthetic test data.
- **I01** (Studio integration): render this library in the WinUI CPU views after
  S15 merge and a versioned producer contract; no UI shell changes in S15.
- **CW-STUDIO-05** (upstream): independent proof authority is required before
  any `VerifiedEvidence` or Golden↔RTL equivalence display is permissible.
