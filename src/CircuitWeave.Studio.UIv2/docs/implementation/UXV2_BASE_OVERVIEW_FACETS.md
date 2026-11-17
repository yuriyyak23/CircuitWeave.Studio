# UXV2-BASE · Project Overview four-axis capability / first-run slice

Status: proposed source increment on a separate branch; Windows native QA **NotRun**.
Scope: \`src/CircuitWeave.Studio.UIv2\` + portable UIv2 Smoke, no producer,
ToolBridge, WinUI legacy, external executors, registry or project importer changes.

## Source audit and contract

- \`docs/strategy/DELIVERY-PLAN.md\`: P0 UXV2-BASE is the next shared shell slice.
- \`docs/strategy/SHARED-UX.md\`: Stage tiles need separate Artifact, Execution,
  Evidence, Tool facets; first run must not invent publications or demo results.
- \`docs/strategy/DATA-AND-TRUST.md\`: a validated manifest is artifact integrity
  **not** producer execution, independent verification, or installed tool capability.
- \`StudioWorkspaceSession\`: accepted immutable read-only session from
  \`StudioWorkspaceLoader\`; no filesystem access is introduced in the projection.
- \`HwirGraphCapture.Inspect\`: require unique exact HWIR artifact identity and
  SHA/length before reporting graph nodes as inspectable.
- \`StageAvailabilityProjector\`: existing per-stage presence is reused for
  the other seven stages. Its physical 0 is preserved until the report adapter
  owns an accepted, target/corner/unit-bound report.

## Implemented view semantics

For each of the eight stages, \`StageOverviewProjection\` reports:

| Axis | Current support | Never inferred |
|---|---|---|
| Artifact | NoProject / Absent / Present / Unsupported | No implicit accepted HWIR from a graph-only DTO |
| Execution | Unknown | NotRun, Running, Completed or Failed from file count |
| Evidence | Unknown / Unqualified | Qualified proof from any file or report name |
| Tool | Not inspected | Ready based on names in StageCatalog |

A separate \`Stale\` flag labels the previously accepted snapshot after a
refused reload. It does not silently transfer an object selection or proof
to the new candidate.

The WinUI 3 Reactor Project Overview renders the facets with per-stage
navigation and accessible automation names; it does not invoke EDA. The
NoProject entry explicitly offers the existing native picker to open
\`studio.project.json\`, indicates that persistent Recent is unavailable, and
does not present synthetic smoke fixtures as bundled demo artifacts.

## TEST-ONLY negative smoke (not an execution report)

\`OverviewCapabilitiesSmoke.Run\` checks:
- NoProject has eight non-completed, non-verified, non-ready stage statuses;
- a unique admitted HWIR artifact exposes node count without verified status;
- graph-only view without admitted artifact is absent;
- wrong SHA, size, duplicate identity and missing graph top are refused;
- missing source inventory is absent; physical is unsupported;
- stale state never upgrades proof; no stage gets artificial Completed/Ready/Qualified.

The portable smoke project links only the new pure projection and calls the
new test. **Tests are NotRun until executed in a suitable .NET 11 environment.**

## Partial/blocked work and native acceptance

| Requirement | State | Next gate |
|---|---|---|
| Four independent overview axes | Source implemented | Windows rendering / keyboard + Narrator |
| First-run explicit accepted picker | Existing picker reused | Native cancellation/refusal QA |
| Honest Recent/demo unavailable states | Implemented | Optional history and real demo in separate PR |
| HWIR SHA/size/duplicate guard | Source + test-only negatives | Real producer publication |
| Stale status label | Source implemented | Project A → B / refusal native QA |
| Reflow and responsive pane resizing | Not implemented | 1366×768, 1440×900, DPI 100/125/150/200 |
| Global keyboard routing, tab MRU, focus | Not implemented | Separate UXV2-DOCS PR |
| Accepted demo fixture and recent history | Blocked | Secure source contract, no arbitrary JSON |
| Actual Windows GUI / UIA / Narrator | NotRun | Windows .NET 11 / WinUI runner |
| Zero unsolicited tool process | Source contains no launch | Native instrumentation required |

This is **not** approval to call any stage Completed, Verified, or signoff-ready.
