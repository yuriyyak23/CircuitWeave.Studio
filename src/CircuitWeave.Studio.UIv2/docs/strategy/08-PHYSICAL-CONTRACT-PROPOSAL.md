# S08-A — proposed versioned physical-report producer/consumer contract

> Актуальная реализация и native acceptance ведутся в [STATUS](../../../../docs/current/STATUS.md). Эти материалы описывают дизайн и историю фаз. Stage 8 включает report previews и отдельные pinned WSL experiments с unqualified результатами. Полная физическая публикация и signoff требуют [отдельной приёмки](../../../../docs/current/BLOCKERS.md).

**Status: PROPOSAL / NOT IMPLEMENTED.** Owner for producing and qualifying the
data: CircuitWeave producer and reviewed Studio Contracts/Integration.
This document is a dependency specification recorded **in Studio only**.
It does not create a new accepted schema, grant authority to UIv2 or authorize
modifications to CircuitWeave/Core.

## Current source inventory (master, 2026-11-17)

- UIv2 `PhysicalWorkspacePage` previously rendered a NoData banner; the
  `StageAvailabilityProjector` intentionally reports zero physical artifacts.
- `StudioWorkspaceSession` contains inspected `StudioArtifactInspection`
  (id, kind, actual SHA-256, actual bytes, declared SHA/size) but **no**
  producer-attested physical target, corner, units, timing paths or run scope.
- `StudioArtifactKind.YosysNetlist` is a structural artifact.
  `StudioArtifactKind.VerificationReport` is generic.
  Media types alone do not authorize report admission.
- Existing Studio `PhysicalReportProjection.Read(bytes, identity, current)`
  in `Studio.Presentation/External/Physical` has a narrow EXT13 read-only
  contract for `opensta/wns-tns-text/v1`,
  `openroad/placement-text/v1`, and `nextpnr/fpga-text/v1`.
  It requires a separately host-selected exact target and pinned inputs.
  It does not provide typed timing paths, corner compatibility, power,
  placement geometry, routing, DRC/LVS or signoff. It is **not wired to UIv2**.
- Native physical GUI handoff is Blocked in EXT13 without an independently
  audited secure input broker. Tool catalog entries are not runner profiles.

## Proposed envelope (naming and schema to be agreed upstream)

Do not publish `cwstudio.physical-report/v1` as an accepted format until a
producer + Studio Contracts review fixes the JSON schema/typed DTOs and
negative validators. The following is a **field inventory**, not a parser:

| Field group | Required facts for admission | Failure policy |
|---|---|---|
| Schema | exact schema version, producer ID/version, stable report ID, subtype and supported step kind | unknown version/type → Unsupported |
| Snapshot | projectId, immutable snapshot ID/digest, accepted revision identity, publish timestamp, exact RTL/netlist artifact IDs + SHA-256/byte sizes, acceptance/candidate classification | ambiguous/missing/stale linkage → Blocked |
| Target | ASIC or FPGA (not inferred), exact technology/part/device and top design scope, run mode and PVT corner, process/voltage/temperature units and physical units | missing target/mode/corner → Unqualified/Unavailable |
| Constraints | SDC and clock/IO constraint IDs + hashes, clock definitions/units, timing scenario, false/multicycle path policy, constraint coverage | wrong/missing SDC or unmatched clocks → Blocked |
| Libraries | Liberty, LEF/PDK/technology, SRAM/IP, device database names + independently pinned versions/digests, corners | absent/wrong library or corner → Blocked |
| Tool/run | tool family/version/executable SHA-256, argv array (not a shell string), runner/approval identity, input/output artifacts, run UTC start/end, step, completion/failure reason | exit code/PASS string alone never proof |
| Parasitics | extraction tool/model, SPEF/RC artifact digest, complete vs partial scope, units, mapping to nets/edges | partial/missing SPEF → Unknown timing coverage |
| Metrics | metric ID/definition, numeric finite value or explicit missing/unknown, dimension + unit, aggregation method, clock and scope, measured vs derived status, corner/mode | no unit/definition/scope → no chart or comparison |
| Timing | bounded paths with stable IDs, start/end pins, clock domain, arrival/required/slack/delay/uncertainty, units, path type, violations and coverage | negative slack must not become PASS |
| PPA | area cell/region/die dimensions and utilization scope; power static/dynamic, activity method + voltage, coverage | do not default to zero or infer frequency |
| Physical | bounded placement/route geometry/coordinate system, congestion, DRC rule IDs/counts/locations, LVS comparison scope, exclusions, violation details | incomplete geometry → no viewport; incomplete DRC/LVS → no signoff |
| Provenance | immutable report SHA-256/length, producer artifact IDs and tool/run hashes, publication receipt + independent verifier reference if present | byte integrity is not authentication or proof |
| Status | independent artifact/execution/evidence/tool axes, explicit NotRun/Blocked/Failed/Unknown and reason per claim | a neighboring stage's PASS cannot promote physical evidence |

### Evidence and signoff semantics

A published timing row may describe an **observed** WNS or critical path
without asserting that timing closure or signoff has passed. The producer's
`Completed` and any tool `PASS` are execution observations only.
Formal/equivalence evidence has its own independently validated claim/scope.
Physical signoff requires separately admitted DRC, LVS and timing
requirements/waivers **per exact design, process corner, run and coverage**.
Neither UIv2 nor EXT13 grants that authority.

## Admission sequence (future Studio Contracts owner)

1. Obtain a manifest-bound artifact through the existing
   `StudioWorkspaceLoader`; verify SHA-256, exact declared size,
   path containment and immutable snapshot identity.
2. Independently select current target/constraints/libraries/tool pin from
   an accepted host inventory; do not trust matching self-declared values
   in the report to construct the expected target.
3. Decode exact approved schema version with strict limits, fields, units,
   finite numbers and stable IDs; reject duplicate/ambiguous references.
4. Validate report/tool/run/RTL/netlist/SPEF/SDC/Liberty/PDK scope against
   independently pinned current inputs. Reject stale revisions and cancelled
   requests before projection.
5. Produce a bounded immutable typed **consumer projection** with explicit
   unknown/unqualified states and provenance. Do not parse native logs in
   Reactor Render, and do not execute OpenROAD/OpenSTA.
6. Route selected rows with `(projectId, revision, artifactId, SHA-256,
   viewKind)` and only exact producer-provided cross-stage relations.

Do not extend `StudioArtifactReference` with speculative fields based on
this document. Unknown or extra incompatible schema fields fail closed at
the reviewed admission boundary.

## Comparison contract (future S08-D)

Comparison is **disabled** unless the caller provides two separately admitted
reports with compatible target identity, ASIC/FPGA mode, PVT corner, SDC,
library/PDK version, RTL/netlist relation, metric meaning, dimension,
units, coverage and normalization policy. An explicit user-selected,
reviewed conversion policy may then normalize compatible units; never
silently aggregate different corners, devices, path definitions, unknown
area/power scopes or missing parasitic models. A comparison never
constitutes proof of design equivalence.

## Negative contract cases / QA gates

- F00 NoProject and F04 absent physical report → prerequisites, NoAdapter,
  no fabricated zeros, percentages, MHz, watts, WNS or chart.
- Yosys-only netlist → inspected structural candidate, physical unavailable.
- Duplicate report ID, duplicate digest with differing ID, bad/absent SHA,
  wrong byte size, unknown media type, path/identity mismatch → refuse.
- Missing/incorrect SDC or library/PDK, target or PVT corner mismatch,
  stale netlist/RTL hash, incompatible run/mode/units, missing clock,
  missing/incomplete SPEF → blocked/unknown, no PPA comparison.
- Negative slack with producer PASS → show observed negative slack and
  unqualified execution, not a green timing signoff.
- Incomplete DRC/LVS scope or reports NotRun → no signoff or evidence claim.
- Cancel/switch snapshot before async projection → drop old result,
  no stale overlay; no passive tool execution.
- Native 1366×768 and 1440×900 screenshots, DPI 100/125/150/200,
  System/Light/Dark/High Contrast, keyboard, focus, UIA/Narrator;
  performance p95 requires a named Windows host and recorded dataset.

No synthetic test fixture gives evidence of a real hardware run.

## S08 slices and exact dependency

- **Current S08-B0 (Studio-only):** accepted-session prerequisites, bounded
  Yosys netlist and physical format-candidate inventory, honest
  NoAdapter/Unknown/Unqualified/Stale states. No metrics.
- **S08-A (producer + reviewed Contracts, separate authorized change):**
  schema, target/corner/units/constraints/library/RTL/netlist provenance,
  strict negative validators and publisher admission tests. **BLOCKED**.
- **S08-B1 (Studio after A):** manifest-bound report inventory and bounded
  timing table with real start/end pins, delay/slack, units, clock,
  corner and exact artifact identity. **BLOCKED**.
- **S08-C (Studio after A):** observed Area, Power, Placement, Routing,
  DRC/LVS tables or bounded geometry / external read-only viewer,
  only for actually supplied reports. **BLOCKED**.
- **S08-D:** strictly compatible comparison + producer-provided RTL/netlist
  cross-probe with explicit normalization. **BLOCKED**.
- **S08-E:** optional pinned/approved host handoff only after security QA,
  one-use consent, bounded argv, timeout/cancel/stale guards and native
  isolation-evidence review. No direct UI EDA runner. **BLOCKED**.

## Reproduction / qualification record

Repo root, Windows x64, `global.json` SDK and Windows SDK/VS environment:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
```

At authoring, no `dotnet` CLI or Windows GUI runner is available in the
execution environment. Build, native GUI/screenshots/UIA/Narrator, timing p95,
external tools and independent verification are **NotRun**; report these
separately. Source review and added test code are not a passing test run.
