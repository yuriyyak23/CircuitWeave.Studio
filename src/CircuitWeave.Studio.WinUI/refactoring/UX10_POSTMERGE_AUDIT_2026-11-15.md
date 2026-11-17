# UX10 — post-merge correctness and completion audit (2026-11-15)

> **Post-merge audit:** code corrections are already merged in [PR #39](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/39) (merge commit `2838b171e4f3892089c6bbaa75fc355ee504b094`). This documentation-only follow-up must not be interpreted
> as completion of upstream physical APIs, PDK qualification, Windows GUI
> testing or ASIC signoff.
>
> Merged source PR: [#7](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/7),
> merged 2026-11-15 00:56:15 UTC at
> `dbcfd5a533c9682187bdafd4d652ea61ff123994`.
>
> The code correction branch was created from master
> `abbea2646ebabce1d4becd3e7bbf04d44eae3319` and merged separately.
> This documentation follow-up is based on master
> `8faa6fda06d98682206e426df1a0426bb36c3821`.
> This follow-up changes only a WinUI-local audit Markdown file.

## Normative evidence and scope

Read current `refactoring/UX10-physical-views.md` (UX-172–188),
`README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`,
`BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md` and the original
`UX10_IMPLEMENTATION_EVIDENCE.md`. Audited all eight files from PR #7,
including `PhysicalDashboard.cs`, `PhysicalDashboardModel.cs`,
`Ux10Smoke/Program.cs`, `Ux10Smoke/*.csproj`, navigation, shell,
WinUI project and evidence markdown. Reviewed read-only upstream physical
contracts `PhysicalReportProjection` and `PhysicalGuiHandoff`.

On the latest master, `PhysicalReportProjection` still provides only
OpenSTA WNS/TNS (unknown configured time unit), OpenROAD area/utilization
and nextpnr text. `StudioWorkspaceSession` still has no trusted
`PhysicalReportView`-producing host pipeline, selected physical PDK/corner
pins, independently controlled report UTC or exact placed/RC/PDN mapping.
An observed SHA in `StudioArtifactInspection` cannot substitute for the
independently selected `PhysicalCurrentTarget` required by the
upstream projector. The physical native GUI handoff remains Blocked.

## Verified code-level deficiencies in merged #7

1. **Length mismatch incorrectly labeled "Observed only"** because
   `declared` required matching byte length before determining whether
   a declared digest existed. A forged declared length therefore lost
   its explicit BLOCKED status.
2. **Incomplete search over accepted manifest:** Build took only first 4096
   artifacts before filtering. Searching an ID after that prefix returned
   no result even though the accepted session contained it. Candidate
   count also reported prefix, not the entire manifest.
3. **Ambiguous report provenance:** numeric binding used `Any` by digest
   without checking that only one manifest artifact matched the asserted
   media format/hash/length. Multiple distinct IDs with identical physical
   bytes were silently accepted as one report.
4. **Cross-UX02 secondary panel misroute:** when `Physical` was the split
   secondary view, `StudioWorkbench` called the generic
   `WorkbenchContent` renderer, whose fallback is unrelated Settings.
5. **Incomplete provenance presentation:** the metric row did not expose
   the exact manifest report ID and collapsed technology/Liberty/device
   into one digest label. Reviewers could not distinguish the physical
   technology and Liberty constraints.

## Corrective changes

- `Components/PhysicalDashboardModel.cs`: exact named integrity states
  distinguish invalid/missing digest, declared-vs-observed SHA mismatch,
  declared-vs-observed byte-length mismatch, and observed-only metadata.
  Search the **whole accepted manifest** with ordinal case-sensitive
  ID/media filter while materializing only first 4096 *matches*; expose
  full match count/truncation. Numeric report binding now requires a
  **unique** inspected `VerificationReport` entry with exact supported
  format, byte length, declared/observed hash and current project revision;
  duplicate bindings cannot duplicate metrics. Each metric retains exact
  manifest ID and separate Liberty/technology/device digests.
- `Components/PhysicalDashboard.cs`: searchable accepted manifest
  displays real matching counts, relative path text, declared bytes,
  explicit truncation and precise integrity diagnostics. Metric rows
  display each pinned technology digest separately.
- `StudioWorkbench.cs`: secondary `Physical` split view uses
  `PhysicalDashboard`; navigation availability no longer claims a
  missing qualified report is an available physical result.
- `Ux10Smoke/Program.cs`: headless deterministic negatives for
  SHA/length mismatch, missing length/declared digest, duplicate artifact
  identity, duplicate binding, 5000-item search, stale revision and
  wrong workspace, plus genuine upstream projector WNS/TNS and area
  extraction from synthetic bytes.
- No changes to loader, native broker, tool pins, processes, project
  formats, outside Projects, or accepted immutable publications.

## Coverage of all 17 normative task IDs after correction

| ID | State | Observable code and acceptance evidence | Still missing |
|---|---|---|---|
| UX-172 | **Partial** | Snapshot-aware summary counts all matching physical candidates; exact projector metric binding + smoke | Trusted host delivery of `PhysicalReportView` |
| UX-173 | **Blocked** | Explicit Timing Report NoData state | OpenSTA path rows/typed path schema |
| UX-174 | **Partial** | Only admitted WNS/TNS and upstream configured time unit, never zero defaults; stale and hash tests | Actual report binding to current session |
| UX-175 | **Blocked** | Critical Paths Explorer NoData with no inferred path | Typed path observations |
| UX-176 | **Blocked** | No synthetic slack/delay rows or units | Typed per-path slack/delay and their units |
| UX-177 | **Blocked** | Exact artifact-ID filter is not mislabeled endpoint search | Producer endpoint identifiers |
| UX-178 | **Partial** | Each metric remains scoped to exactly one physical report; never combines corners | Corner metadata, comparable PDK/constraints/run schema |
| UX-179 | **Partial** | Existing OpenROAD design area/utilization data path and unit tests | Annotated area breakdown and host binding |
| UX-180 | **Blocked** | No fabricated power estimate | Qualified power observations and units |
| UX-181 | **Implemented (bounded UI)** | Full accepted manifest search, observed/declared hashes/bytes, explicit integrity + truncation; 5000-item smoke | Windows GUI/Narrator/scroll proof still NotRun |
| UX-182 | **Implemented (Blocked UI)** | KLayout/OpenROAD explicitly Blocked; no launch action | Native broker remains intentionally out of scope |
| UX-183 | **Blocked** | No unsafe launch or invented layout navigation | Qualified input-handle-bound external viewer |
| UX-184 | **Blocked** | No name-based placed-object highlighting | Exact physical identities and placement observations |
| UX-185 | **Blocked** | IR heatmap NotAvailable | Measured coordinates/grid/unit/corner |
| UX-186 | **Blocked** | Thermal overlay NotAvailable | Thermal field geometry, units and corner |
| UX-187 | **Blocked** | RC overlay NotAvailable | Segment/net physical mapping and units |
| UX-188 | **Blocked** | Physical Inspector Unmapped, no HWIR/RTL name cross-probe | Independent exact validated physical relations |

This is a **scoped correctness PR**, not a blanket UX10 completion claim.
Do not mark the 17 normative Markdown checkboxes complete.

## Required validation gates

| Check | State | Exact command / action |
|---|---|---|
| GitHub review, scope and source-level inspection | **Inspected** | `git diff master...fix/ux10-postmerge-integrity-search-split-20261115 -- src/CircuitWeave.Studio.WinUI/` |
| Release Windows build | **NotRun** | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` |
| UX10 new headless regression | **NotRun** | `dotnet run --project src/CircuitWeave.Studio.WinUI/Ux10Smoke/CircuitWeave.Studio.Ux10Smoke.csproj -c Release` |
| Existing Workbench smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` |
| Existing EXT13 smoke | **NotRun** | `dotnet run --project tests/CircuitWeave.Studio.EXT13.Physical/CircuitWeave.Studio.EXT13.Physical.csproj -c Release` |
| Native click-through, keyboard, Narrator, High Contrast, 100/150/200% DPI | **NotRun** | Windows desktop host unavailable |
| Real 10/100/4096/5000-item UI performance / p95 / memory | **NotRun** | Windows GUI and measured fixtures unavailable |
| Real OpenSTA/OpenROAD physical/PDK/corner data | **NotRun** | Qualified observations absent |
| Tool safety / native GUI process | **NotRun; blocked by policy** | Never invoke GUI or approve arbitrary physical input |

Actual authoring environment: Linux x86-64, no installed `dotnet`
or Windows GUI. Static source review cannot establish Release build
PASS, Reactor runtime compatibility or visual accessibility.

### Windows acceptance sequence

Build both WinUI and the headless UX10 smoke. Run existing Workbench/EXT13
smokes. Open an accepted publication and navigate to Physical in both the
primary and UX02 split secondary slot. Verify that the second slot shows
Physical (not Settings), no external processes are created and all
old panels still work. Exercise filter with a 5000-item accepted fixture:
full count, truncation, exact artifact `timing-4999` visible after filtering;
4096+ matches never allocate 4096+ UI cards (32/page). Check cases:
no project, invalid/absent digest, length mismatch, duplicate identical
artifact IDs/hash ambiguity, stale watcher and cancelled manual load.
Verify keyboard focus order, Narrator and DPI/High Contrast. Record
actual screenshots and p95/memory only when measured.

### Risk, boundaries and rollback

The correction adds in-memory O(n) manifest search and bounded row
materialization; it never reads paths, reparses reports, invokes
`PhysicalGuiHandoff`, runs `Process.Start`, opens a viewer or changes
WinUI framework. Confirm UX02/UX13/UX14 and downstream feature interaction
on Windows. For rollback revert this corrective PR only; the merged
UX10 baseline panel remains accessible. Existing `WorkbenchLoadGate`,
immutable snapshots, legacy fallback, security policy and evidence
authority remain unchanged.
