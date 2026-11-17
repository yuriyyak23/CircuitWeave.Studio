# EXT07 — read-only IP catalog / CSR fixture candidate consumer

> **Current reading guide (2026-11-16):** WinUI3v2 exposes bounded read-only IP/CSR and declaration inspections. Files and declarations do not authorize resolvers, generators, downloads or hooks.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## Bender selected-file observation (2026-11-14)

`BenderManifestInspection` adds a data-only API in BindingsExplorer for an
explicitly selected `Bender.yml`, `Bender.yaml` or `Bender.lock`. It captures
at most 1 MiB as strict UTF-8, rejects unsafe display characters throughout,
returns a bounded 16,384-character preview and SHA-256, and rechecks the file
for staleness. It evaluates no YAML, resolves no dependencies and invokes no
Bender process, hooks or network. Digest is observation only. The inherited
path checks at this checkpoint were not a race-proof boundary against hostile
concurrent writers; a later Windows x64 handle-relative follow-up is recorded
below. This remains a data-only preview, not a process-execution or same-user
isolation boundary.
This API is not yet connected to the modernized WinUI, and does not mean Bender
is installed, qualified or approved to execute.

Release BindingsExplorer smoke passed on the local PULP AXI and common-cells
`Bender.yml` files plus synthetic manifest and lock, inert script text, stale,
size, preview, unsafe suffix, invalid UTF-8, wrong-name and cancellation cases:

```powershell
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release --no-restore -- --bender-manifests <axi-Bender.yml> <common-cells-Bender.yml>
```

### Windows handle-relative reader follow-up (2026-11-14)

On Windows x64, the shared local-byte reader now opens each path component
relative to a held directory handle with reparse-point no-follow flags, checks
attributes on the opened handles, refuses multiply-linked files, and bounds
reads to the existing 1 MiB limit with cancellation checks. Intermediate
directory opens do not share delete access; the leaf shares read access only,
so a conflicting existing writer fails closed during preview. Handles are
tracked for cleanup before attribute validation. Release smoke passed ordinary
positive reads, existing-writer refusal, ADS refusal, parent-junction refusal
and hard-link refusal. The file-symlink control was skipped because this
environment denied creating one. The implementation has not been validated
with synchronized concurrent rename/write/ABA stress, a same-user threat model
or blocked-I/O cancellation; writable mappings and hardlink creation racing an
open were not tested. Windows-native calls may block between cancellation
checks.
Non-Windows keeps its prior pathname-based reparse checks. Do not infer a
security boundary or use these previews for privileged/secret-file confinement.

Future UI integration must preserve explicit selection, recheck/clear stale
observations, identify raw unqualified text, and verify cancellation, picker
accessibility and that opening a project triggers no process or dependency fetch.

## Published dependency cycle refusal (2026-11-14)

The fixture-only catalog reader now rejects cycles among cores present in the
same candidate, including longer cycles beyond the existing self-reference
check. Acyclic chains and unresolved external references remain display-only
declarations; this check neither resolves dependencies nor validates their
content, license or provenance. The 256-core bound limits traversal depth.
The Release EXT07 test suite passed 52/52, including acyclic, unresolved and
three-core cycle controls. No tools or project hooks ran. Producer schema
admission and qualification remain separate blocked work.

```powershell
dotnet test tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj -c Release --no-restore
```

## Refreshed local reader verification (2026-11-13)

After the host reboot, the EXT07 test project passed all 40 tests using
`--artifacts-path %TEMP%\cw-ext07-ipviews-artifacts`. The bindings reader
smoke also passed against the current primary ExTool files
`sources/pulp-common-cells/common_cells.core` and `sources/pulp-axi/axi.core`.
The selected-core view remains raw bounded text: no FuseSoC/Edalize process,
dependency resolution, or hook ran. The smoke additionally passed alternate
data-stream refusal (Windows), PeakRDL malformed/stale/cancellation checks,
SystemRDL bounded/stale/UTF-8/cancellation checks, and the producer example
stale/duplicate/cancellation checks. These local source files and producer
example remain unqualified; this run does not publish an IP bundle or prove
RTL compatibility. The initial test build exposed an xUnit analyzer warning
about `Assert.Empty` on collections; the assertion was rewritten as
`Assert.DoesNotContain`, and the rerun passed with no analyzer warning.

## FuseSoC core raw view (2026-11-12)

The **IP binding** panel accepts an explicitly selected local `.core` file and
shows a bounded raw text preview with its captured SHA-256. The reader only
recognizes the exact `CAPI=2:` header, strict UTF-8 and a 1 MiB input limit;
the UI shows at most 16,384 characters. This is **not a YAML parser**: file
paths, conditions, filesets, dependencies, generators and scripts are neither
resolved nor executed. A selected-file monitor clears changed content and an
explicit recheck remains available; notifications are best effort. Hashes
establish observed bytes only, not license, source provenance or IP qualification.

The smoke harness read the installed PULP `common_cells.core` and `axi.core`
without changing those files, plus a synthetic core containing a script hook.
The hook remained inert; changed file, invalid header, control characters,
invalid UTF-8, cancellation and preview truncation were tested. WinUI built
locally, but the new panel was not interactively verified. No FuseSoC, Edalize
or arbitrary project command is launched by this view.

**Recheck (2026-11-14):** the Release BindingsExplorer smoke was rerun with the
two actual local PULP core paths supplied in the documented three-argument
form. Both bounded raw previews and stale rechecks passed; all other reader
fixtures passed. This is still only observation of selected files: no dependency
resolution, YAML interpretation, hooks, tool execution, provenance, license or
IP qualification was established.

**Current installed-file recheck (2026-11-15):** reran the Release smoke
against the active installation-report-declared paths
`sources/pulp-common-cells/common_cells.core` and `sources/pulp-axi/axi.core`.
Both real files passed the bounded raw-text/header and stale-recheck path; the
synthetic hook marker remained absent, and stale, cancellation, malformed,
invalid-UTF-8 and preview-limit controls passed. The broader BindingsExplorer
smoke also passed its existing parent-junction, hard-link, writer and ADS
refusals; symlink creation was skipped by the environment. This does not test
the WinUI picker/read click-through, and does not interpret FuseSoC YAML,
resolve dependencies or launch FuseSoC.

The local producer tree also contains an offline FuseSoC reader, but it expects
an explicit bounded snapshot of manifests and owned files with exact identities
and license policy; it is not a Studio publication contract. Studio's raw view
does not duplicate its YAML interpretation or infer a fileset/dependency graph.
The installed development venv's FuseSoC CLI currently fails to start under
Python 3.15.2 in `simplesat` (`re.Scanner` rejects capturing groups); see the
[runtime checkpoint](ST_EXT00_01_Windows_Checkpoint.md). This does not prevent
reading a selected `.core` as inert text and does not establish that any
dependency or build is resolved.

An optional test harness built the local producer's actual offline reader with
all build artifacts redirected to a temporary directory, then supplied the
installed PULP common_cells and axi manifests as exact captured bytes. Both
were refused at its conservative YAML gate with `Unsupported YAML/remote hook
construct`; the reader source rejects constructs including comparison `>` and
inline `{...}` maps, which occur in these local examples. The probe passed no
owned files, so it does not test dependency closure or license qualification.
The producer tree has no Git metadata, so no upstream revision is asserted.
This is evidence to coordinate a producer-owned contract/reader extension, not
a reason for Studio to bypass the gate or execute FuseSoC.

```powershell
dotnet build tests/CircuitWeave.Studio.EXT08.FuseSocProducerProbe/CircuitWeave.Studio.EXT08.FuseSocProducerProbe.csproj --artifacts-path <temporary-build-directory> '-p:CircuitWeaveProducerRoot=<absolute-local-producer-root>'
dotnet <built-probe.dll> <common_cells.core> <axi.core>
```

```powershell
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -- --fusesoc-cores <common_cells.core> <axi.core>
```

## PeakRDL dump candidate view (2026-11-12)

The Python runtime panel can read declared names and versions from captured
venv `Lib/site-packages/*.dist-info/METADATA` files without executing Python.
Each selected metadata file is bounded and checked against its captured hash;
the displayed declarations are not publisher authentication, runtime
compatibility, package qualification or permission to execute code. A later
tree comparison clears the list on detected changes. The local inventory read
35 distributions, including FuseSoC 2.4.7, Edalize 0.6.8 and PeakRDL 1.5.0.
The panel change has not been tested interactively. The existing FuseSoC
startup incompatibility and PeakRDL plugin/confinement blockers remain.

Python runtime inventory now hashes at most the length observed when each file
is opened, and refuses a detected shrink or growth instead of reading an
unbounded growing stream. The local base Python and root ExTool venv inventory
completed with 8,358 files; synthetic inventory and cancellation checks passed.
Concurrent length mutation was not independently injected, and equal-length
concurrent writes, changes after capture, empty directories and external runtime
dependencies remain outside an atomic integrity guarantee. No Python code ran.

The explicit Python tree inventory can compare a fresh capture with the earlier
one and reports counts plus the first 100 added, removed or changed file paths.
The comparison is read-only and does not authorize execution or qualify Python,
plugins, OS libraries or dependencies. Empty directories are not part of this
file identity; concurrent changes are not captured atomically. Synthetic tests
covered unchanged, added, removed and modified files. The UI has not been
interactively verified.

The saved dump panel supports explicit decimal or `0x` hexadecimal 64-bit
address lookup. It lists all observed ranges containing the address (up to 100
displayed), including overlapping ranges. This uses exactly the ranges printed
in the selected dump and does not expand compact arrays, infer access semantics,
or establish producer provenance. Synthetic tests cover overlapping ranges,
boundary values and invalid addresses; an existing real PeakRDL dump also
passed the reader smoke. The new control has not been interactively tested.

The candidate view reports the number of repeated register paths and the
number of rows whose address interval overlaps an earlier interval when sorted
by start. Nested intervals are counted using the greatest prior end. These are
observations, not validation errors: compact arrays and the unversioned dump
format prevent treating the count as a qualified CSR-map verdict. The bounded
reader was checked with nested overlaps and duplicate paths, and an existing
real PeakRDL dump was read again. The displayed counts have not been checked
interactively; no PeakRDL process is launched by the view.

The **IP binding** panel also accepts an explicitly selected, saved PeakRDL
`dump -F` text file. A bounded reader displays the address ranges, register
paths and field bit ranges it recognizes, with the captured file SHA-256.
The parser accepts a conservative ASCII subset of the unversioned dump format;
unknown or malformed lines are rejected, not silently skipped. Inputs are
limited to 1 MiB, 4,096 register rows, 16,384 fields total and 256 per row;
the panel renders at most 100 registers and 32 fields per register. File
changes or monitor failure clear the display, with explicit recheck available;
filesystem notifications are best effort.

No PeakRDL/Python process is launched by Studio. The saved dump alone does not
establish its producer, source, access permissions, reset values, completeness,
license or RTL compatibility; the panel labels it **CANDIDATE / UNQUALIFIED**.
It is not a published CircuitWeave CSR schema, qualified IP catalog or proof.

The installed PeakRDL 1.5.0 was invoked manually outside Studio on a temporary
synthetic two-register SystemRDL file. The saved actual `dump -F` output was
read by `CircuitWeave.Studio.BindingsExplorer.Smoke`; the expected ranges and
fields, malformed data refusal, stale-file refusal and cancellation passed.
The WinUI project built locally; this panel has not been interactively tested.

A second actual fixture used a two-element regfile array containing a
three-element register array. The default `dump -F` emitted one row with
`block[2].value[3]`, whereas `dump -F -u` emitted six indexed rows. Studio
preserves the printed brackets and ranges verbatim; it cannot infer whether
brackets denote dimensions or indexes, or reconstruct omitted array instances
from a compact dump. Both actual variants passed the bounded reader. The panel
now calls out this ambiguity explicitly; access and reset remain unknown.

```powershell
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -- --peakrdl-dump <saved-dump-file>
```

## Windows producer-example checkpoint

The WinUI **IP binding** panel accepts a user-selected local JSON file in the
conservative shape of CircuitWeave's `schemas/ip-binding.v0.1.schema.json`.
It displays declared provider, semantic ID, version, top, license, target,
source digest, port count, timing and dependency labels as **CANDIDATE /
UNQUALIFIED / verification NotRun**. It computes the local file SHA-256 and can
recheck captured bytes. No paths inside the JSON are opened, no dependencies
are resolved, and no FuseSoC/PeakRDL/Bender process is started. The reader
admits a bounded subset of the schema, rejects unknown or duplicate top-level
fields, and does not interpret port definitions. It does not establish that a
file was actually published by CircuitWeave. Local path checks do not eliminate
races against a hostile writer.

The local CircuitWeave `samples/HybridCPU/ip-binding.example.json` was read in
the test harness and Studio window. Its displayed values include `fusesoc`,
`NOT_PINNED`, `NOT_VALIDATED` and `NOT_QUALIFIED`; these are unresolved example
metadata, not an installed or qualified IP core. The bindings smoke test also
checked stale bytes, a duplicate JSON property and cancellation. The older
fixture-only `cwstudio.ipcatalog.fixture/v1` adapter below remains separate;
this example viewer does not accept or invent a production IP catalog contract.

**Status (2026-11-11): scoped candidate projection implemented; production integration BLOCKED.**
Wave B / Studio-only. No changes to CircuitWeave, Studio executor/registry, WebView2 CSP, shared solutions, existing evidence authority or WinUI modules.
This is **not** a qualified IP importer, production producer adapter, source-file loader or GUI panel.

## Source baseline and dependencies

- Studio `main` at implementation start: `0cd294196861c8ca58afab57adacd3f81d2e3956`, after merged [#42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42) and [#43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43).
- Read before edits: `External/IpAndBuildViewContracts.cs`, `docs/architecture/FORMATS_AND_EVIDENCE.md`, the [Studio external-tools roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md), [provider plan](../architecture/PROVIDERS.md), and [producer roadmap](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md).
- The producer contract is not merged. `cwstudio.ipcatalog/v1` is **not accepted** until an independently reviewed producer version, immutable manifest identity and cross-repo tests exist. The only accepted schema is `cwstudio.ipcatalog.fixture/v1` with `ExternalIpBuildArtifact.Role = ip-catalog-fixture`.

## Implemented projection (not qualification)

`IpCatalogCandidateReader.Read(ExternalIpBuildArtifact, ReadOnlyMemory<byte>, activeSnapshotDigest)`
projects **already supplied** byte arrays into immutable records. It accepts at most 1 MiB of strictly versioned JSON (max depth 24), verifies supplied SHA-256 and active snapshot identity, refuses duplicate JSON keys/unknown fields/duplicate core IDs and sorts stable IDs for deterministic views. This digest protects *byte identity relative to a caller-provided pin*, not producer authenticity.

Producer/kind display vocabulary: FuseSoC and Bender filesets; PeakRDL and RgGen CSR register maps; PULPCommonCells and PULPAXI IP. Actual producer files are **never loaded, generated or executed**. The projection provides file labels, file SHA-256, 40-hex immutable source revisions, locked dependency IDs/revisions/content digests, parameter name/value text, simple SPDX identifier + NOTICE reference, declared IP qualifier, bus protocol/memory window/latency/clock/reset polarity and 8/16/32/64-bit CSR registers with access/reset and offsets.

`IpCatalogReadOnlyRows.Build` exposes a deterministic **plain-text, non-interactive native-UI row model** for all these fields. All row labels retain `FIXTURE CANDIDATE`, `Unqualified` or `Blocked`, and `NOT RUN`. An external JSON `PASS`, a complete SPDX string, hash match, register-map visualization or a tool exit code can never imply `Verified`.

At the 2026-11-11 source baseline, the following paths were intentionally not implemented: production artifact selection/publication reader, manifest binding, actual FuseSoC/Bender/PeakRDL/RgGen/PULP tool invocation, IP qualification/target compatibility checking, license compatibility decision, bidirectional cross-probe, and a registered WinUI panel. Later sections document the subsequent local-file panels and fixture candidate reader. Those additions do not provide a genuine producer publication, manifest binding, tool invocation, qualification, or license clearance; the production IP catalog remains blocked.

## Proposed *producer* contract (not yet supported)

The expected future producer artifact is one transactionally published, manifest-bound JSON blob. CircuitWeave must publish a separately versioned contract, with hash and byte length in the already validated workspace snapshot. An implementation review must ratify or migrate this **candidate** shape rather than automatically admit it:

| Object | Required fixture fields |
|---|---|
| Root | `schemaVersion`, `snapshotDigest` (lowercase 64-hex), `cores[]` |
| Core | `coreId`, `producer`, `kind`, `revision` (40-hex commit), `spdx`, `noticePath`, `qualification` (`Unqualified` or `Blocked`), `files[]`, `dependencies[]`, `parameters[]`, `bus`, `csr` |
| File | `path` (portable relative **data-only**), `role`, `sha256` |
| Dependency | `coreId`, `revision` (40-hex), `contentDigest` (SHA-256) |
| Parameter | `name`, `value` (display text only) |
| Bus or null | `protocol`, `memoryBase`, `memorySize`, `latencyCycles`, `clock`, `reset`, `resetPolarity` |
| CSR or null | `baseAddress`, `sizeBytes`, `registers[]` |
| Register | `name`, `offsetBytes`, `widthBits`, `access`, `resetValue` |

For real producer adoption additionally require: producer tool version/executable SHA-256 and binary origin, exact lock graph and source closure, license/NOTICE/SBOM identifiers and contents, target/clock/reset/latency evidence, parser/schema versions, manifest inclusion and atomic publication, stable source-to-IP IDs, a separately owned IP qualification report (never accepted by this reader) and OS-specific compatibility. **No producer or EDA binary/artifact is pinned as qualified by this PR.** A fixture's byte SHA is calculated by the test over the exact UTF-8 serialization and checked against `ExternalIpBuildArtifact.ArtifactDigest`.

## Security and refusal contract

- **Trust boundary:** caller-provided untrusted bytes → bounded JSON structural validation → immutable candidate-only text rows. The reader never opens paths; paths are display-only metadata. For real source use, the *existing* Studio secure artifact loader must independently bind paths and bytes to a manifest and reject symlink/junction/TOCTOU escape. No raw file path is a capability or hyperlink.
- **No execution capability:** no shell, PATH lookup, subprocess, generator, native DLL, network, workspace script, URL, remote EDA install, auto-execution on project open or WebView2 change. The only permitted artifact extensions are `.sv`, `.v`, `.svh`, `.vh`, `.rdl`, `.json`, `.yaml`, `.yml`, `.mem`, `.hex`, `.txt`. File roles must be data-only; commands/unknown fields and script extensions are rejected.
- **Stale and malformed:** wrong schema (including future production version), stale snapshot, mismatched SHA, false qualification/evidence digest, duplicate core/file/parameter/dependency/register, unpinned or conflicting dependency locks, wrong producer/kind, unsupported width, CSR overflow/overlap/misalignment/out-of-bounds, bus range overflow, invalid latency, unsafe path or missing/ambiguous license all refuse with `InvalidDataException`.
- **Bounds:** 1 MiB JSON, 24-depth, 256 cores, 4096 files/core, 512 dependencies/core, 512 parameters/core, 8192 registers/map. These are *inspection* limits, not universal IP constraints.
- **License:** require a simple SPDX identifier (not an expression), a portable NOTICE text reference, and annotate them `declared, not audited`. Missing license, NOASSERTION, NONE and UNKNOWN are refused. NOTICE is **not** opened or verified. License compatibility with Studio's GPL-3.0 and planned commercial use is **BLOCKED pending legal review**; no unreviewed IP/code is distributed here.
- **SBOM:** production publication must include an SPDX or CycloneDX SBOM with all transitive source packages and their pinned hashes/licenses/NOTICES. This PR adds **no third-party EDA bits** and therefore has no native EDA SBOM entry or binary digest to claim.
- **Permissions:** only read-only GitHub source inspection and branch-scoped changes in this repository; CI has `contents: read`; no GPU, admin, native tool install or runtime tool permission.

## Test matrix, commands and observed status

Local runner: Linux container, `git 2.47.3`; `dotnet` absent. Exact attempted commands:

| Command | Result / exit |
|---|---|
| `dotnet --version` | **NOT RUN** — `bash: dotnet: command not found`, exit **127** |
| `dotnet build tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj -c Release` | **NOT RUN**, exit **127** |
| `dotnet test tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj -c Release` | **NOT RUN**, exit **127** |
| `command -v fusesoc`, `bender`, `peakrdl`, `rggen` | Each unavailable, exit **1**; **no EDA invocation attempted** |

Historical checkpoint SDK pin: `11.0.100-rc.2.26504.105`, `rollForward=latestPatch`; `TargetFramework=net11.0`, `LangVersion=15.0`. The current authoritative SDK pin is `global.json` (`11.0.100`, roll-forward disabled). Test packages at that checkpoint were pinned in the EXT07 test project (`Microsoft.NET.Test.Sdk 17.14.1`, `xunit 2.9.3`, `xunit.runner.visualstudio 3.1.5`); their installed package digests and runner SDK hashes were **not observed locally**, so supply-chain verification was **BLOCKED** at that checkpoint.

Own `.github/workflows/ext-st07-ip.yml` is configured to restore/build/test this independent project on `ubuntu-latest` and `windows-latest`. These workflows cover the integration library and DTO/rows; they do **not** claim to compile/launch the WinUI 3 shell, exercise EDA generators or demonstrate producer parity. PR #51 CI run [42911288103](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911288103) completed **failure**: both Ubuntu and Windows jobs contain **zero steps**, no assigned runner and no step logs/TRX. Thus no compiler/test process executed and **no exit code or test result exists**. Root cause is not exposed in the available job metadata; do not treat the run as a source/test failure or as a PASS. Negative xUnit theory exercises schema, snapshot, duplicates, CSR bounds/overlap, license, unsafe file paths, scripts, lock conflict, false Verified, overflow, and hash binding; other tests exercise six producer display categories and immutable rows.

| Tool/platform | Linux local | Ubuntu CI | Windows CI | Actual native EDA integration |
|---|---|---|---|---|
| .NET 11 portable projection | BLOCKED SDK absent | CI failure, 0 steps (NOT RUN) | CI failure, 0 steps (NOT RUN) | None |
| FuseSoC / Bender | CLI absent | NOT RUN | NOT RUN | BLOCKED no producer |
| PeakRDL / RgGen | CLI absent | NOT RUN | NOT RUN | BLOCKED no producer |
| PULP Common Cells / AXI | No native artifacts | NOT RUN | NOT RUN | BLOCKED no vetted source/target/license |
| WinUI 3 actual UI | N/A | N/A | NOT RUN | Not wired by allowlist |

## CI checkpoint after opening draft PR

- Original draft PR [#51](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/51) was **merged** (merge commit `7e8e2be87894d41c61d4ef047cc51f7367a54656`). Its initial diff contained six files within allowlist.
- EXT07 run: [42911288103](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911288103), conclusion `failure`, both `ubuntu-latest` and `windows-latest` jobs `completed/failure`, `steps=[]`, `runner_name=""`, `logs_url=null`. **No dotnet build/test actually started; exit codes unavailable.** Other triggered Studio workflow runs also have failed jobs with zero steps; the precise runner-availability/permission/billing cause is not confirmed.
- Do not merge or claim green build until an available .NET 11 runner executes the commands and the TRX results are inspected.

## Upstream pointers — source only, not license endorsements

- [FuseSoC](https://github.com/olofk/fusesoc) / [Edalize](https://github.com/olofk/edalize)
- [Bender](https://github.com/pulp-platform/bender)
- [PeakRDL](https://github.com/SystemRDL/PeakRDL) / [RgGen](https://github.com/rggen/rggen)
- [PULP Common Cells](https://github.com/pulp-platform/common_cells) / [PULP AXI](https://github.com/pulp-platform/axi)

Each real producer/native tool must have a reviewed immutable version/commit, binary digest (where applicable), provenance, SPDX license, NOTICE, transitive SBOM, target OS/architecture and redistribution approval **before enablement**. They are not bundled here. No claims of independently qualified PULP FIFO, AXI memory timing or CSR hardware semantics are made.

## Post-merge correctness audit and follow-up (2026-11-11)

**Reviewed Studio `main`:** `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`; original PR #51 merged on 2026-11-10 at 22:58:27 UTC.
Audit targets: `IpCatalogCandidateReader`, `IpCatalogReadOnlyRows`, standalone xUnit project, own workflow, read-only scaffold interfaces and evidence trust policy. Consumer and producer contracts were compared **read-only** with CircuitWeave `main` `ffeb670c002450ae95d156e46c44dea1cd823a20`, including `src/CircuitWeave.IP/External/IpCatalogContracts.cs` and EXT08 offline FuseSoC/Bender reader. The producer's `ExternalCatalogEntry` is not a Studio versioned publication, and it does not authorize direct ingestion by this fixture parser.

### Defects fixed in the scoped follow-up

1. **Uncontrolled malformed number exceptions.** Previously `JsonElement.TryGetInt32` on a string or null `widthBits` / `latencyCycles` could throw `InvalidOperationException` rather than the specified fail-closed `InvalidDataException`. Number kinds are now checked first. Added string/null negative cases.
2. **Quadratic CSR overlap admission.** Previously each register linearly checked all earlier ranges, allowing 8,192 bounded registers to demand O(n²) comparisons. Now collect ranges, sort once by start and reject neighboring overlap: O(n log n). Added one full-budget 8,192-register test. In addition, an aligned offset at a misaligned absolute base address is now rejected.
3. **Public construction of allegedly admitted snapshots.** The public positional record constructor allowed arbitrary code to synthesize an `IpCatalogCandidateSnapshot` with a valid-looking `TrustLabel` and `Verified`-qualified core without passing the reader. Snapshot construction is now internal with get-only properties; the rows builder also rejects anything but `Unqualified` or `Blocked`, never `Verified`. Reflection regression tests assert no public constructor or public property setter. **Neither an internally validated DTO nor a caller-supplied hash is hardware evidence.**
4. **Ignored alleged policy/target/provider identities.** The fixture reader previously silently accepted non-null `IpProviderId`, `LicensePolicyDigest` and `TargetDigest` without validating them. They are now refused along with any supplied qualification evidence digest. Tests use `null` (explicit absent) and cover each unwanted claim.
5. **Portable untrusted paths and missing-license aliases.** Reject DOS device path components such as `rtl/CON.sv` and `licenses/NUL.txt`, and reject forbidden SPDX markers in any capitalization, including `none` and `NOT_VALIDATED`.
6. **CI action supply chain.** Pin the three existing GitHub Actions to verified immutable upstream commit IDs: `actions/checkout@11bd71901bbe5b1630ceea73d27597364c9af683` (v4.2.2), `actions/setup-dotnet@67a3573c9a986a3f9c594539f4ab511d57bb3ce9` (v4.3.1), `actions/upload-artifact@ea165f8d65b6e75b540449e92b4886f43607fa02` (v4.6.2). The SHA values were verified against GitHub tag refs, **not** by installing executables.

### Verification status and outstanding blocks

- **Static source review:** completed for bounded C# parser control-flow and fixture-only trust boundary; this is NOT a build/test PASS; 33 parameterized negative cases (24 original + 9 added), plus standalone positives/guard tests. This is **source review**, not a compiler/test-pass claim.
- **Local command observations:** `command -v dotnet` → unavailable (exit 1); `dotnet --list-sdks` → `dotnet: command not found` (exit 127). Compiler, restore, `dotnet build`, `dotnet test`, Windows native UI, EDA tools and source-to-binary artifact comparison **NOT RUN**. The CI failure in #51 and later observed repository-wide runs does not prove the source compiles; the runner/job logs must be obtained.
- **Required commands on actual .NET 11 runner:**
  ```sh
  dotnet --info
  dotnet restore tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj
  dotnet build tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj --no-restore -c Release
  dotnet test tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj --no-build -c Release --logger "trx;LogFileName=ext07.trx"
  ```
- **Still outside allowed EXT07 scope:** genuine producer schema and transactional authenticated manifest, authenticated file reads and symlink/TOCTOU controls for a production publication, a WinUI consumer for the fixture-candidate catalog reader, license-policy decision or legal clearance, EDA invocations and independent functional/temporal/target qualification. The later local-file panels exist, but they are not a production catalog publication integration. No work was imported from unmerged producer branches, and CircuitWeave was not modified.
- This follow-up must remain **DRAFT / BLOCKED for production** until at least an executable .NET 11 test run and explicit producer/UI integration plan exist. No claims about EDA binary, PULP source-file compatibility or approved commercial use follow from the fixture tests.

### Uninterpreted port declarations (2026-11-12)

The `ip-binding.v0.1` schema declares `ports` as an array without specifying an
item schema. The Studio candidate panel now displays up to 100 entries as
bounded raw JSON (at most 1,024 characters each), plus the total count; it
does not infer port direction, width, semantics or compatibility. Input is
still user-selected, byte-pinned and read-only, with no dependency resolution
or tool execution. The real CircuitWeave example currently has no ports; the
bindings smoke also used synthetic object/string entries to check preservation,
stale detection and cancellation. WinUI built locally; the new rows were not
interactively checked. Producer qualification and a defined port contract
remain open.

### Binding file freshness (2026-11-12)

The IP binding panel now uses the existing filesystem observation monitor.
After a selected file is captured, monitoring is activated before a fresh
SHA-256 recheck; a selected-file or containing-directory change clears the
candidate. A watcher error also clears it. The manual recheck remains
available: notifications are best effort, not protection from malicious races.
The Windows bindings smoke loaded the actual producer example and confirmed
that changing its temporary copy signalled stale; the remaining stale, JSON,
and cancellation checks passed. WinUI built with the existing Reactor warnings.
The UI invalidation itself was not interactively exercised in this update.

### PeakRDL register filter (2026-11-12)

The saved dump panel can filter observed register paths or field names without
launching PeakRDL. It displays the total and matching register counts and the
first 100 matches; field rows remain limited to 32 per register. Matching is
case-insensitive and does not infer register semantics or producer authority.
The bindings smoke passed and WinUI compiled to a separate output directory.
In a local window, a real two-register dump filtered by `READY` showed one
matching register and its `ready` field. Matching fields are listed first so
that a match beyond the 32-field display cap can be seen; if more than 32
fields match, the remainder are still omitted.

### SystemRDL source observation (2026-11-12)

The IP binding panel separately displays a user-selected local `.rdl` file as
bounded raw UTF-8 text (up to 16,384 displayed characters, at most 1 MiB read),
with its own byte hash, freshness monitor and manual recheck. It does not parse
SystemRDL, resolve includes, execute PeakRDL or establish that any displayed
dump came from this source. Candidate / unqualified status remains. Smoke tests
covered raw text, invalid UTF-8, truncation, stale source and cancellation;
WinUI compiled. A local window subsequently loaded the synthetic PeakRDL
`candidate.rdl`, displayed its text and SHA-256 with the candidate warning,
and reported matching bytes after manual recheck. Interactive stale-change
handling and producer-bound semantics remain unverified.

### Installed PeakRDL CLI boundary (2026-11-12)

Read-only inspection of the root installation's PeakRDL 1.5.0 Python package
shows that `peakrdl.main` discovers configuration and loads importer/exporter
entry points before selecting its `dump` subcommand. The installed config
loader searches the current directory, `PEAKRDL_CFG`, user configuration and
`/etc`, and accepts Python search paths and importer/exporter object imports.
An explicit `dump` command alone is therefore not a fixed-code execution
boundary. The local venv also points to a separate Python 3.15.2 installation;
pinning only `Scripts/peakrdl.exe` or the venv executable would not identify
the interpreter, packages or native extensions. These are observations of the
installed files, not execution or a full dependency audit.

Before adding a generator action, stage an immutable bounded source set and
an explicitly reviewed Python/runtime and package closure, prevent inherited
configuration, search paths and unapproved plugins, and demonstrate Windows
confinement, resource limits, cancellation and malicious-input tests using the
existing approval bridge. Studio currently runs no PeakRDL process; saved dump
and raw source views remain independent unqualified observations.
# Local IP/CSR path hardening (2026-11-13)

The shared explicit local-file reader rejects Windows alternate data stream
paths before opening. This covers the IP binding example, raw SystemRDL,
FuseSoC `.core` and PeakRDL dump views. The BindingsExplorer smoke retains
ordinary-file positive cases and checks refusal for all four entry points; no
hooks or EDA tools were executed. Path-component checks are not an atomic
handle-based defense against concurrent filesystem replacement.

Raw SystemRDL and FuseSoC previews reject Unicode Control, Format,
LineSeparator and ParagraphSeparator characters across the whole selected
text, including beyond the preview limit, while preserving ordinary Unicode.
Smoke tests cover bidi controls, U+2028/U+2029, soft hyphen and zero-width
format characters, and confirm that raw core hooks remain inert; this is
display hardening, not parsing or IP qualification.

The IP-binding example projection likewise refuses these Unicode categories
in displayed scalar fields and literal port-preview text; escaped control
characters in scalar JSON are checked after decoding. Raw port declarations
remain uninterpreted data, not a validated port schema. The base smoke command
passed on the current Windows host. A second run also passed with the local
producer's unqualified example selected read-only; this does not establish a
pinned producer revision or IP qualification. No EDA command or hook executed.

```powershell
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.BindingsExplorer.Smoke -c Release -- C:\Users\Yuriy\Desktop\CircuitWeave-main\samples\HybridCPU\ip-binding.example.json
```

### PeakRDL field-overlap diagnostics (2026-11-13)

The bounded dump reader and IP-binding panel now report duplicate field names
and field rows whose printed bit intervals overlap an earlier row in the same
register. Counts are based only on the saved `dump -F` text; they do not infer
register width, array expansion, access semantics, or whether a declaration is
valid. The Windows smoke covers a duplicate name and an overlapping interval,
alongside existing address overlap, malformed input, stale bytes, alternate
data streams and cancellation checks. The base smoke and local producer
`ip-binding.example.json` smoke both passed; no EDA tool ran. WinUI Debug build
passed to a temporary output directory with 14 warnings in existing
components. Interactive verification of the new count text was not performed.

# Typed IP binding port declarations (2026-11-13)

The existing producer-owned `ip-binding.v0.1` contract now specifies bounded
port objects: unique portable name, direction, width, optional signedness, and
optional interface/protocol labels. Studio parses these fields into a typed
read-only projection and displays the labels as producer declarations. It
rejects duplicate names, unsupported direction, invalid widths, unexpected
fields and malformed labels. No protocol compatibility, timing, synthesis,
license or behavior is inferred from these declarations.

The producer example remains intentionally empty and unqualified (`NOT_PINNED`,
`UNRESOLVED`, `NOT_VALIDATED`, `NOT_QUALIFIED`). Local positive/negative reader
fixtures exercise the new port shape, but there is no real pinned IP publication
with port declarations yet. EXT07 catalog/CSR qualification remains open.

### Typed-port WinUI check (2026-11-13)

The fresh WinUI Debug build was opened and the IP binding panel read a
synthetic local fixture with `clk` (input, 1 bit, interface `clock`, protocol
`local`) and `data_out` (output, 16 bits). The visible result was
`CANDIDATE / UNQUALIFIED · verification NotRun`; rechecking unchanged bytes
reported a matching snapshot. After one byte was appended to that same
synthetic fixture, the watcher cleared the candidate and displayed `STALE`.
This interactively verifies typed projection and stale invalidation in this
UI build. The fixture is not a producer publication or IP qualification; no
EDA tool ran, and the producer sample remains empty/unqualified.

### Candidate catalog Unicode display hardening (2026-11-13)

Independent review found that the fixture candidate reader rejected C0/C1
controls and two bidi overrides, but still admitted other Unicode `Format`
characters and line/paragraph separators into fields rendered as UI rows. The
reader now rejects those Unicode categories after JSON decoding while keeping
ordinary non-ASCII text. Regression cases cover bidi embeddings/isolates,
right-to-left mark, soft hyphen, zero-width space, U+2028/U+2029 and a positive
ordinary-Unicode value. Lone UTF-16 surrogate escapes are normalized to a
bounded invalid-data refusal, and valid non-BMP Unicode remains accepted. This
only hardens display of the untrusted fixture projection; it does not accept a
producer publication or qualify IP/CSR data.

Verification after hardening (2026-11-13):
the following commands passed on the current Windows host:

```powershell
dotnet test tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj --artifacts-path (Join-Path $env:TEMP 'cw-ext07-ipviews-unicode') -c Release --logger "trx;LogFileName=ext07-unicode.trx"
pwsh -NoProfile -ExecutionPolicy Bypass -File eng/build-winui.ps1
```

The test project passed all 51 tests. The x64 WinUI compile/static PE check
passed with zero errors and seven existing warnings; GUI launch was not part of
that build. The consumer still accepts only fixture-candidate schema; no
producer or EDA tool was run for this check.

### CSR receipt presentation from an imported producer bundle (2026-11-14)

The main WinUI workbench now exposes a read-only **CSR receipt** panel for the
exact `hybridcpu-csr-access` project. `StudioWorkspaceLoader` parses only the
known `circuitweave.csr-access-run/v1` shape from its already hash-checked
private snapshot, before that temporary snapshot is deleted. The session keeps
only a bounded display projection; the UI never rereads a mutable artifact
path. Duplicate/unknown fields, wrong project/schema, invalid digests/counts,
missing or duplicate manifest artifacts, changed receipt bytes and
receipt-to-artifact digest mismatches refuse the projection. A malformed
receipt leaves the generic workspace available but records the view as
unavailable.

Every row remains producer-reported candidate metadata. The panel says
**STRUCTURAL ONLY**, **Formal NotRun**, and no Golden equivalence; CIRCT/Icarus
version and executable hashes are explicitly identified as producer metadata.
It surfaces the current receipt's mismatch between `hwirArtifactSha256` and the
published HWIR preview instead of implying a link. No EDA process, project
hook, network access or producer edit was involved. This is not acceptance of
the producer CSR schema as a qualified IP catalog or verification report.

Current Windows checks (2026-11-14): authoritative WinUI Release x64 build
passed with one existing nullable warning in `WorkbenchSidePanels.cs` and no
errors; full `CircuitWeave.Studio.slnx` Release build
passed with three existing nullable warnings in adjacent files. WorkspaceReload
and WorkspaceSecurity smokes passed. The actual local producer CSR
`--csr-candidate` probe passed with negative cases for duplicate/unknown
properties, Unicode bidi formatting, invalid vector counts, trust-raising status, digest mismatch,
wrong project, missing/duplicate artifact links and stale bytes; a manifest
digest-updated duplicate-key receipt also left the generic workspace loaded
while disabling only the CSR view. The pinned-Golden AddWord probe passed
unchanged. The main Release x64 app was launched interactively with the real
CSR bundle; accessibility text and screenshot confirmed the StructuralOnly / 
Formal NotRun labels, producer metadata disclosure, wrapped digest fields and
HWIR mismatch. The separate packaged EXT15 install and clean-image first-run
remain unverified. The attempted `artifacts\processor-20261114\final` bundle
path did not exist; `golden-publication` was used for the pinned-Golden check.
No claim is made about CI or producer revision.

### Current IP view suite rerun (2026-11-14)

```powershell
dotnet test tests\CircuitWeave.Studio.EXT07.IpViews\CircuitWeave.Studio.EXT07.IpViews.csproj -c Release --no-restore
```

The current Windows run passed all 51 fixture tests (0 failed, 0 skipped).
This rechecks the bounded IP-view consumer; it does not qualify the producer
schema, source-to-IP binding, packaged installation, or WinUI click-through.

### WSL Linux rerun (2026-11-14)

The actual xUnit project was run with `dotnet test` on Ubuntu 26.04 and the
pinned SDK `11.0.100`:

```sh
dotnet test tests/CircuitWeave.Studio.EXT07.IpViews/CircuitWeave.Studio.EXT07.IpViews.csproj -c Release --artifacts-path /tmp/cw-ext07-linux-artifacts --logger "console;verbosity=minimal"
```

Result: **51 passed, 0 failed, 0 skipped**. This confirms the portable
consumer tests on Linux; it does not establish producer schema authenticity,
source-to-IP binding or WinUI behavior. The earlier `dotnet run` invocation
was only a build and is not counted as a test execution.

### Read-only IP binding panel UX follow-up (2026-11-14)

Static review found that the nullable path field could be empty while **Read
binding** remained enabled; the handler called `path.Trim()` before entering
the reader, allowing an unhandled `NullReferenceException` for a null runtime
value. `IpBindingExamplePanel` now disables the button for blank/whitespace
input and fails closed with a short prompt before creating a busy operation.
The load path uses the validated trimmed value. Recheck of an existing
snapshot remains independent of the path field.

Verification: active WinUI Release `win-x64` build succeeded with 0 errors and
three unrelated existing warnings (two nullable arguments in
`PhysicalReportProjection.cs`; one `REACTOR_HOOKS_013` in `WorkbenchContent.cs`).
The EXT07 xUnit suite passed 51/51 portable reader tests; it does not exercise
the WinUI event handler. UI was not reopened, so control enabled state and
prompt rendering remain compile-only.

The panel now has a dedicated owner-bound `.json` picker. Choosing a file
replaces the path and clears the old snapshot; cancelling preserves the
current path and reports that no selection changed. Picker errors are shown
as bounded `Blocked` status. Busy state is set around the modal picker and
cleared in `finally`; an instance guard rejects a second picker or read while
the dialog is open. Both picker and read handlers map `SecurityException` to
`Blocked`. The action only selects a local path: reading the binding remains a
separate explicit action, and neither action grants tool approval or launches
an EDA process. The picker and event handler have not had interactive WinUI
click-through; verify open/cancel/selection and denied-path states on Windows
as the remaining UI TODO.

Verification after the picker change: Windows EXT07 xUnit passed **51/51**;
the latest active Release `win-x64` WinUI build passed with 0 warnings and 0
errors. No picker dialog was opened interactively.

### FuseSoC missing-path refusal (2026-11-15)

The raw CAPI core reader now declares its path nullable and rejects null, empty
and whitespace-only selections before extension or file access. The three
negative cases are part of `FuseSocCoreSmoke`; the BindingsExplorer Release
smoke passed with them. This remains raw bounded text preview only, and does
not parse YAML, resolve dependencies, execute hooks or launch FuseSoC.

### SystemRDL missing-path refusal (2026-11-14)

The standalone SystemRDL reader previously called `.Equals` on
`Path.GetExtension(path)` before validating `path`; a null path could therefore
escape the intended input refusal as `NullReferenceException`. It now rejects
null, empty and whitespace-only selections with `ArgumentException` before
extension inspection. The BindingsExplorer Release smoke passed after adding
these three missing-path controls. The smoke also reconfirmed data-only
behavior, stale detection, bounded preview, malformed UTF-8 and cancellation;
no real FuseSoC/Bender source paths were passed in this invocation, and no
resolver, generator, hook or EDA tool ran. No WinUI source changed.

### Real source-tree raw preview recheck (2026-11-15)

The Release BindingsExplorer smoke was rerun with two local PULP FuseSoC cores
(`pulp-axi/axi.core`, `pulp-common-cells/common_cells.core`) and separately
with a real Bender CLI regression manifest/lock from the source-only `bender`
checkout. Both readers reported 2 real files, passed capture/stale checks, and
continued to treat content as inert raw text; no YAML resolution, dependency
download, generator, hook or EDA process ran. An initial Bender invocation
used a mistaken `pulp-axi/bender/...` path and failed with file-not-found before
reader inspection; the corrected path under `sources/bender/...` passed. The
invalid-path attempt changed no files and is not counted as a reader failure.

### Direct Bender / Edalize Tool Center routes (2026-11-15)

The modernized Tool Center now opens the Bender manifest/lock reader and
Edalize config reader as separate workflows. Both remain explicit, bounded raw
text previews; dependency resolution, backend discovery, hooks, downloads and
builds are not invoked. Independent lifecycle review found a late native picker
could return after navigation away. A component generation is now captured by
picker/read/recheck/file-monitor callbacks and invalidated on unmount, so stale
callbacks cannot publish into a later panel lifetime. Release build and UX11
projection smoke are the checks for this UI composition; interactive picker
cancel, ACL refusal, focus and accessibility remain open.

### Recheck digest validation

FuseSoC core, SystemRDL source, PeakRDL dump, Bender manifest/lock, and Edalize
config observations are inert local captures. Their `RequireCurrentAsync`
entry points now validate the captured SHA-256 encoding (exactly 64 hexadecimal
characters) before touching the path, and report malformed observations as
`InvalidDataException` rather than leaking `FormatException`. The IP binding
`IsCurrentAsync` predicate similarly returns false for malformed captured
digests before file access. Smoke covers short, wrong-length, and non-hex
values; no parser, resolver, generator, hook, or external process is involved.

