# EXT12 — Cross-repository producer ↔ Studio interoperability

> **Current reading guide (2026-11-16):** Producer bundles are accepted as bounded structural data; successful import and hashes do not establish C#↔HWIR↔RTL or formal equivalence.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

## Local Windows producer check (2026-11-12)

**Local recheck, 2026-11-13:** Studio selected its exact stable SDK 11.0.100.
The fixed synthetic fixture passed 19 consumer checks with:

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop -c Release -- eng/interop-fixtures/fixed-v1
```

The emitter was rebuilt
against the current local `CircuitWeave-main` sources with `--artifacts-path`
outside that tree (0 errors, 1,561 producer XML-documentation warnings), then
the actual publisher generated a fresh candidate bundle in a new temporary
directory. Publisher replay and its stale CAS, forged mapping/RTL/promotion and
cancellation checks passed; Studio's consumer passed 19 bundle checks. The
local producer directory has no `.git`: the all-zero revision supplied to the
fixture is a placeholder, not a verified revision or current upstream main.
The design, candidate RTL and traces are synthetic. No EDA, CI, real Golden
admission, simulator or C# ↔ HWIR ↔ RTL equivalence was demonstrated.

Follow-up: the interop harness's v2 snapshot digest reconstruction previously
enumerated top-level files while describing the result as covering all files.
It now refuses any snapshot subdirectory as unaccounted rather than silently
ignoring nested bytes. A synthetic nested-sidecar negative case passed against
a freshly rebuilt local producer emitter; the fixed and producer-exported lanes
passed 18 and 19 checks respectively. This is a harness qualification, not a
new Studio runtime validation or a change to the producer contract.

The Studio consumer also rejects control and bidirectional-formatting characters
in source-map identities before those values reach the native UI. The fixed
fixture test re-pins modified source maps with controls in graph ID, source path
and RTL signal and checks specific refusal; ordinary Unicode remains accepted.
This is presentation hardening, not validation of source provenance or proof.

```powershell
dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop -- eng/interop-fixtures/fixed-v1
dotnet build eng/interop-fixtures/ProducerEmitter/ProducerFixtureEmitter.csproj --artifacts-path <temporary-build-directory> '-p:CircuitWeaveProducerRoot=<absolute-local-producer-root>'
dotnet <temporary-build-directory>/bin/ProducerFixtureEmitter/debug/ProducerFixtureEmitter.dll <new-temporary-bundle> 0000000000000000000000000000000000000000
dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop -- <new-temporary-bundle> 0000000000000000000000000000000000000000
```

At the original checkpoint the producer had its own `global.json` requesting
`11.0.100-rc.2.26504.105` with `latestPatch`; the Studio-root cross-repository
build selected Studio's 11.0.100 pin. This did not verify a build invoked from
the producer root or establish that producer CI used its own SDK.

The Studio source-map consumer now rejects duplicate JSON properties at any
depth before deserialization. The fixed-fixture interop suite recomputed the
artifact hash after inserting duplicate root and nested properties and confirmed
both were refused; all 16 checks passed locally. WinUI built with 10 warnings
and no errors. This is a synthetic consumer-contract check, not a producer
revision, CI, authentication or hardware-verification claim.
The duplicate-field regression was subsequently run against a previously
generated local producer candidate as well as the fixed fixture. Its nested
mutation was corrected to work with producer formatting and nonempty mappings;
the first producer-lane attempt had failed because the test had made no change.
After correction, 17 producer-bundle and 16 fixed-fixture checks passed. The
producer bundle carries the all-zero placeholder revision, not a verified commit;
no producer was rebuilt or EDA tool run for this check.
The regression now asserts the specific duplicate-property diagnostic, including
an escaped spelling of the same nested property, so a different schema error
cannot produce a false positive. Both the fixed and local producer-bundle lanes
passed again; the producer revision remains an unverified placeholder.
Null mapping entries and null source objects now fail closed with an incomplete
source-map diagnostic instead of causing an unhandled null-reference exception.
The updated fixed and local producer-bundle lanes passed 17 and 18 checks,
respectively; the local producer revision remains unverified.
Source-map identifiers and paths now also have per-field limits before UI
projection (including 1,024 characters for graph node ID and symbol and 4,096
for source path). Oversized identifiers were refused in the consumer regression;
18 fixed-fixture and 19 local producer-bundle checks passed. The producer bundle
still carries an unverified placeholder revision, and no EDA tool was executed.

The local `CircuitWeave-main` tree contains the publishing project but has no
`.git` directory; its commit and relationship to upstream main are unknown.
The emitter now accepts an explicit `CircuitWeaveProducerRoot` MSBuild property
while retaining `../_producer` as the default, and its output explicitly says
that a supplied revision label requires independent verification. A local
build used `--artifacts-path` under the temporary directory so build outputs
were not placed in the producer tree. The first full build passed with 1,561
warnings, chiefly missing public XML comments; a subsequent incremental build
passed with zero reported warnings or errors.

The stale-CAS negative fixture was corrected to update the candidate mapping's
build ID together with the request build ID: previously it failed the mapping
gate before reaching CAS. A second negative fixture now selects a forged commit
different from the expected label even when that label is all zeroes. The
consumer no longer calls every supplied producer revision `latest-main`.

The locally built publisher generated a synthetic candidate-only bundle using
the all-zero label as an explicit placeholder, not a Git commit claim. Producer
replay, stale CAS and other negative publication checks passed, as did 16
consumer checks on that bundle. The fixed fixture independently passed 15
consumer checks. No producer EDA, equivalence or independent hardware proof
was run; a verified upstream checkout and CI execution remain separate gates.

An interactive follow-up opened the existing Windows Studio executable and
entered the local candidate manifest path through UI automation. The automation
tree was available, but the captured client area was black and the Open button
reported unavailable input geometry; the click did not complete and the
previous project remained displayed in the accessibility tree. Therefore
the candidate's UI load and visual rendering were **not verified** in that
attempt. This observation does not establish the cause of the black capture.

Example local build, with outputs redirected outside the producer tree:

```powershell
dotnet build eng/interop-fixtures/ProducerEmitter/ProducerFixtureEmitter.csproj --artifacts-path <temporary-build-directory> '-p:CircuitWeaveProducerRoot=<absolute-local-producer-root>'
```

## 2026-11-11 post-merge audit — follow-up for merged PR #59

Review basis: Studio merged [#59](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/59), merge `05442b32011b81464719669a0e4c4d50400067b5`; follow-up branched from Studio `main` `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`. Read-only producer source reviewed again at its then-current `main` `a7968fde79eaa53a83cb66a24b7d066219035df0`. The pinned-lane producer ref remains `4457b4f7222b3325154365e43ca30092d0bd51d3`, while latest-main resolves and logs the actual new HEAD. Producer repository is **not modified**.

**Confirmed post-merge defects and changes confined to the original EXT12 allowlist:**

- **Definite producer build defect:** `ProducerFixtureEmitter/Program.cs` referenced `HwTargetDescription` from `CircuitWeave.Contracts` without importing that namespace. Explicit `using CircuitWeave.Contracts;` plus Backend/Verification references now match actual producer APIs. The change is source-reviewed, not yet independently compiled.
- **Definite CI design defect:** fixed Ubuntu CI invoked `git fetch origin main` after checkout with `persist-credentials: false`, incompatible with unauthenticated fetch for a private repository. It now validates changes offline using the remote tracking ref already obtained via full-depth checkout, without re-authentication or network fetch. A `push` trigger on main adds post-merge regression coverage. Upstream read permission is required **before** trying to build in cross-repo lanes; missing or refused access fails with a nonzero BLOCKED result.
- **False trace monotonicity claim:** a one-event fixed JSONL was mutated from sequence 0 to -1, which only checked negativity, not ordering. Fixture now has two valid events (0, 1). New negative mutation duplicates sequence 0; an additional negative value check remains. Its manifest and independent SHA-256 lock were recomputed from the changed bytes, not reused.
- **Incomplete real exporter coverage:** original emitter exported HWIR only and skipped trace checks in the live lane. Now the real publisher emits **synthetic, explicitly unqualified** RTL, candidate source↔RTL mapping, retire JSONL and cycle JSONL in addition to graph/HWIR/source-map/provenance/build-state. Studio tests require the retire trace, inspect candidate mapping, and recompute the producer's v2 domain-separated snapshot address from **all** snapshot files, including unindexed sidecars. Producer replay, stale CAS, forged mapping/RTL, forged promotion and cancellation must leave the active pointer unchanged.
- **Acceptance and schema boundaries:** new old/new/unknown negative cases for graph, source-map, trace and evidence; complete, self-claimed `Passed` evidence with matching claimed digests must remain `Unqualified`, not `VerifiedEvidence`. Changing an unsigned manifest title may still load structurally — explicitly tested as **untrusted data**, not misreported as a security rejection. There is no independent consumer parser for candidate mapping sidecars and therefore no statement that Studio v1 rejects an arbitrary unknown mapping sidecar schema. Its changes break the producer snapshot content-addressed identity, without granting proof authority.

**What the follow-up does not establish:** .NET compilation or smoke pass without an executing .NET 11 runner; actual Golden/Roslyn admission; real CIRCT-generated RTL or simulator/formal invocations; semantic compiler transformation proof; independently authenticated source ownership; permission to fetch the private producer in GitHub Actions; adversarial OS filesystem crash/symlink race resilience. The producer-runner invokes existing publisher code, not external EDA. No fake authority, tool execution, project auto-launch, UI/CSP change or second registry is added.

### Evidence and execution status

- **Added CI SHA-256 preflight:** a runner-native cross-platform PowerShell gate validates exact lock members, all 7 fixture SHA-256 values and every indexed manifest byte length/hash **before** any .NET restore. This supplements, not replaces, the .NET 11 consumer tests. Until the job actually runs, its outcome is **NOT RUN**.
- **Actual static integrity check** using GitHub source bytes and SHA-256: original fixed contract fixture 7/7 hashes matched prior to this audit. The changed two-event trace SHA-256 is `93946de1b0ebeaadcd16ac1fdf647a0c00d54e35df2eb6aece14f16807f60d75` (366 bytes); updated manifest SHA-256 `6b5983791f68ef64ace548bd0066d13106818bcfffea49ae563444e103fad849`. Confirm each again against the merged follow-up content before promotion.
- Original EXT12 [Actions #42911880275](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911880275) and [#42912553706](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42912553706) both report **FAILURE**, four jobs each, **zero executed steps**, no assigned runner, job logs unavailable. This is not evidence of either successful or failed test assertions. The cause cannot be inferred reliably from the available job metadata.
- Review environment (Linux container): `command -v dotnet` → **exit 1** (not installed); `git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD` → **exit 128**, DNS resolution unavailable. Local `dotnet --info`, `dotnet restore`, `dotnet build`, `dotnet run`, `dotnet test` → **NOT RUN**, exit N/A. No EDA tools downloaded or invoked. This package uses a deterministic console assertion executable; `dotnet test` by itself does **not** execute these test cases.
- **Actual follow-up PR #64 CI (2026-11-11):** [EXT12 run #43026244633](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43026244633) = **FAILURE** (4/4 jobs, zero steps and no assigned runner); [studio-net11 #43026244785](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/43026244785) = **FAILURE** (2/2 jobs, zero steps). These runs do **not** demonstrate source compile errors or a passed test; updated `dotnet` and preflight checks are **NOT RUN** on those jobs. Runner allocation / GitHub repository policy must be investigated outside this strictly scoped PR. The issue is **blocked**, not green.
- **Gate:** fixed Ubuntu/Windows must execute and pass; pinned and latest upstream publisher/consumer lanes must execute with a least-privilege cross-repo read secret. A failed/unallocated runner is FAIL/BLOCKED, not PASS. Review actual run logs and SDK host SHA from the CI step. No green claims before that happens.



**Status:** implemented test harness + isolated CI; local execution **NOT RUN**; first [EXT12 Actions run #1](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911880275) **FAILURE — all four jobs ended before any runner was assigned or any steps ran**; cross-repository integration **BLOCKED until a usable read-only Actions secret and a green run**. The failure's precise cause is not available from the job API. This document does not assert proof qualification, Windows WinUI execution, or EDA availability.

## Exact scope / source review

Studio repository: [CircuitWeave-Studio](https://github.com/yuriyyak23/CircuitWeave-Studio), base main commit `0cd294196861c8ca58afab57adacd3f81d2e3956` (merged [#42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42), [#43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43)). Upstream read-only: [CircuitWeave](https://github.com/yuriyyak23/CircuitWeave), observed main `4457b4f7222b3325154365e43ca30092d0bd51d3`. Review before changes: `schemas/project.v1.schema.json`, `schemas/graph.v1.schema.json`, `CircuitWeaveArtifactBridge.cs`; actual Studio `StudioWorkspaceLoader`, `HwirGraphImport`, `StudioCandidateRetireTraceReader`, `EvidenceMetadataExplorer`; producer `StudioArtifactBundleExporter`, `StudioSnapshotPublisher`, `StudioCandidateEvidenceGate` and producer P13 implementation notes.

Existing bridge descriptor says `unlocked`, not an upstream commit pin. EXT12 separately pins its test input revision. No change to Studio runtime contracts, schemas, executors, shared solutions, or upstream files. Producer checkout is transient and never pushed.

## Two levels of fixture evidence — do not confuse them

1. `eng/interop-fixtures/fixed-v1/` is an intentionally **hand-authored synthetic contract fixture**, **NOT** emitted by compiler. Exact SHA-256 for every byte file, including stable project manifest and unindexed sidecars, is in `EXT12.lock.json`. Its producerRevision is an *observed format reference*, not a cryptographic claim that those bytes came from the producer. Flat layout cannot demonstrate producer snapshot renames.
2. `pinned-producer-export` uses the actual upstream `StudioSnapshotPublisher` at fixed commit `4457b4...`, with producer-owned `StudioDemoDesign`. `latest-main-integration` uses its actual resolved checkout SHA recorded in the job log. Both produce real publisher output into `eng/interop-fixtures/_live-bundle`; invoke the actual Studio `StudioWorkspaceLoader` on the resulting immutable bundle, replay the publisher and refuse stale manifest CAS without changing the pointer. The sample design is **synthetic**, no CIRCT-generated RTL or independent equivalence proof. A producer checkout needs the explicitly supplied `CIRCUITWEAVE_READ_TOKEN` secret with read-only Contents scope; default Studio `GITHUB_TOKEN` is not assumed to access the other private repository.

### Tests / supported and refused cases

- Positive: exact project/v1, graph/v1 and HWIR/v0.1, source-map/v1, indexed SHA-256 and byte lengths, structural ownership, actual Studio import; real producer immutable publish/replay/CAS in the privileged lanes. Fixed fixture also has valid candidate retire-trace/v1 JSONL.
- Negative: changed HWIR digest/length, missing artifact, aliased artifact path ownership, changed manifest/project identity, old/new/unknown project/HWIR/graph/source-map schema, forged `verifiedEvidence` graph, forged unindexed `PASS`, wrong source commit/RTL-signal candidate link, stale `PASS` evidence metadata, nonmonotonic/forged/unknown trace.
- **Important limitation:** Studio intentionally parses source-map candidate links as untrusted diagnostic *data*. A wrong mapping may parse after an attacker recomputes a manifest hash, but it never yields accepted or verified status. This is not a proof-verifier test. There is no candidate→accepted transition in Studio and no simulated authority. Fixed fixture `manifest` pin detects changed external bytes; loader's own manifest has no independent signer. A file digest binds bytes, not author/owner.
- Unsupported / blocked: independent C#↔RTL mapping attestation, true Golden-to-RTL equivalence, externally generated EDA traces/RTL, full producer schema validation of bindings/v0.3 and canonical HWIR semantic admission, Windows WinUI end-to-end, hostile concurrent publisher filesystem races/crash durability, Windows proof portability. The follow-up live lane now emits and requires an actual producer-created candidate retire trace; optional EDA-generated traces remain NOT RUN. Never promote `candidateOnly`, `NotRun`, or `Unqualified` to `VerifiedEvidence` based on JSON, PASS, signature text or hashes.

## CI matrix, entry points and recorded status

| Lane | OS | Source / version | Expected semantics | Status at authoring |
| --- | --- | --- | --- | --- |
| fixed-fixture | Ubuntu latest | checked-in exact SHA files | Studio portable structural + negative smoke | **NOT RUN locally**; CI pending |
| fixed-fixture | Windows latest | same exact files | Studio portable structural + negative smoke; no WinUI | **NOT RUN locally**; CI pending |
| pinned-producer-export | Ubuntu latest | CircuitWeave `4457b4f7222b3325154365e43ca30092d0bd51d3` | publisher outputs + Studio + CAS | **BLOCKED** until read token and CI |
| latest-main-integration | Ubuntu latest | resolve and log real HEAD SHA of CircuitWeave main | integration drift gate | **BLOCKED** until read token and CI |

Pinned Studio `global.json`: .NET SDK **11.0.100**, `rollForward: disable`; C# 15 / net11.0 from `Directory.Build.props`. The producer has its own independent global SDK pin, described above. No EDA executable: tool matrix CIRCT/slang/Yosys/SBY/VCD external tools = **NOT INSTALLED/NOT RUN** at the original interop checkpoint; no binary digest or qualification claim. CI logs `dotnet --info` and SHA-256 of the actual dotnet host, while fixed fixture files pin SHA-256 in lock. Source-level dependency/NOTICE/SBOM caveats are in [fixture NOTICE](../../eng/interop-fixtures/NOTICE.md). `actions/checkout` pinned `11bd71901bbe5b1630ceea73d27597364c9af683`, `actions/setup-dotnet` pinned `d4c94342e560b34958eacfc5d055d21461ed1c5d`; actual NuGet package hashes and full SBOM require an executed restore.

Commands (repository root):

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT12.Interop/CircuitWeave.Studio.EXT12.Interop.csproj
dotnet build tests/CircuitWeave.Studio.EXT12.Interop/CircuitWeave.Studio.EXT12.Interop.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop/CircuitWeave.Studio.EXT12.Interop.csproj -c Release --no-build -- eng/interop-fixtures/fixed-v1
# Only when upstream explicitly authorized, after checkout into eng/interop-fixtures/_producer:
dotnet restore eng/interop-fixtures/ProducerEmitter/ProducerFixtureEmitter.csproj
dotnet build eng/interop-fixtures/ProducerEmitter/ProducerFixtureEmitter.csproj -c Release --no-restore
dotnet run --project eng/interop-fixtures/ProducerEmitter/ProducerFixtureEmitter.csproj -c Release --no-build -- eng/interop-fixtures/_live-bundle <40-hex-checked-out-upstream-SHA>
dotnet run --project tests/CircuitWeave.Studio.EXT12.Interop/CircuitWeave.Studio.EXT12.Interop.csproj -c Release --no-build -- eng/interop-fixtures/_live-bundle <same-SHA>
```

**Post-PR CI observation (2026-11-10 22:09 UTC):** [EXT12 Actions #42911880275](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911880275) = **FAILURE**; `fixed-fixture / ubuntu-latest`, `fixed-fixture / windows-latest`, `pinned-producer-export / ubuntu-latest`, `latest-main-integration / ubuntu-latest` all failed with **0 job steps, empty runner name and no available decoded logs** (job-log download returned 404 BlobNotFound). Consequently none of the matrix `dotnet` commands has a proven execution or exit code; classify **NOT RUN (exit N/A)** rather than failed assertion or PASS. Separate existing `studio-net11` [run #42911880201](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911880201) also failed; this cannot establish the root cause. A successful actual CI run, with logs and upstream access authorization, remains a release blocker.

Execution log before CI: `git ls-remote https://github.com/yuriyyak23/CircuitWeave-Studio.git HEAD` → exit **128** (container DNS unavailable); `command -v dotnet` → exit **1** (not installed); `dotnet --info`, restore/build/run and `dotnet test` → **NOT RUN**, exit code **N/A**. This repository uses executable smoke assertions rather than a test-runner package: `dotnet test` would not prove a test count for this isolated console harness. Producer tool invocations: **NOT RUN**, no EDA binary available. GitHub connector inspection succeeded on Studio main and upstream main; that is source inspection, not execution.

## Fresh local recheck (2026-11-13)

The fixed consumer fixture was rerun on Windows with the workspace SDK 11.0.100:
19 checks passed. The current local `CircuitWeave-main` source was then built
through `ProducerEmitter` with all build artifacts redirected to
`%TEMP%\cw-ext12-artifacts`; restore/build succeeded with zero errors and 1,571
producer XML documentation warnings. The producer tree was not modified. Its
exporter created a fresh synthetic bundle in `%TEMP%\cw-ext12-producer-*` using
the explicit all-zero placeholder label. Studio consumed it with 20 passing
checks, including snapshot address, mapping/RTL, trace, stale/malformed and
trust-monotonicity negatives. The output itself states that the revision label
is caller-supplied and must be independently verified. This is a fresh local
producer-source build and synthetic contract exercise, not a verified upstream
revision, real HybridCPU design, EDA run, equivalence proof, or authenticated
publication. The earlier CI matrix status remains NOT RUN until actual CI jobs
execute.

## Trust / permissions / threat model

Attacker controls workspace JSON, sidecar, source-map, trace, stable manifest and files; may replace files or rewrite digest declarations. Fixed fixture lock is an independent CI-controlled reference, **not** a signature for arbitrary projects. Studio takes a bounded, read-only captured snapshot, validates indexed hashes/paths and rejects torn pointer changes. The harness edits private copies under temporary folders, never the original fixture or producer repository; no arbitrary .cs/.dll or project scripts are executed. Source-map and evidence text are not attestation, and an unindexed sidecar is never a verification report. Producer publisher's cooperative rename/CAS does not protect against hostile live filesystem mutation, crash durability or unknown trust anchors.

CI's `contents: read` limits Studio GITHUB_TOKEN. A dedicated secret must grant **read-only** upstream checkout, with `persist-credentials: false`; missing/denied permission gives **BLOCKED + nonzero exit 78**, never green. No project-open launch, PATH lookup for EDA, network download of tools, workspace shell, new executor/registry, universal SV parser, waveform engine, WebView2 CSP change, Windows UI control or cross-repo write. Check source licensing before combined binary distribution: both repositories use GPL-3.0; this PR contains no prebuilt binaries.

**Review gate:** do not mark ready until fixed lanes actually pass on .NET 11, private producer integration is authorized and passes, and exact license/NuGet inventory and trust boundary are reviewed. Do not equate merged upstream or a green fixture smoke with external hardware verification.

### Local current-producer publication consumer check (2026-11-15)

Added the explicit `--inspect-published-bundle <studio.project.json>` mode to
the EXT12 executable. It invokes the current `StudioWorkspaceLoader` on an
operator-selected producer publication and requires current project/graph
schemas, at least one captured artifact and graph node, and a
`StructuralOnly` graph. This is an opt-in local file import; no project,
artifact, tool, hook or URL launches a process. Captured SHA values are checked
byte identities only.

On the adjacent producer checkout, two existing publications loaded
successfully: `golden-publication` (5 artifacts, 11 graph nodes) and the larger
`dispatch-addiw-publication-v2` (about 68.7 MB declared artifact total; 11
artifacts, 884 graph nodes). Both remained `StructuralOnly / verification
NotRun`. These bundles are local producer outputs, not independently
authenticated source builds; the check does not validate C#↔HWIR↔RTL, VCD
semantics, formal equivalence or producer CI. Command:

The same mode now copies the selected manifest and all declared artifacts into
an owned temporary directory, appends one byte to the copied default HWIR, and
requires the current consumer to refuse that copy with the exact artifact SHA
mismatch. On `dispatch-addiw-publication-v2`, the positive 11-artifact/884-node
import passed and the corrupted-copy negative was refused; the original bundle
was untouched and the temporary directory was absent after completion. This
checks the consumer's stale/integrity refusal on a real publication, not a
hostile concurrent-writer race or producer authenticity.

```powershell
dotnet run --project tests\CircuitWeave.Studio.EXT12.Interop -c Release --no-restore -- --inspect-published-bundle <path-to-studio.project.json>
```

### Latest processor publications (2026-11-15)

Rechecked the newer adjacent producer manifests through the current production `StudioWorkspaceLoader`:

- `artifacts/processor-20261114/smt-rank-tail-candidate-v9/studio.project.json`: accepted 10 artifacts / 247 graph nodes as `StructuralOnly / verification NotRun`.
- `artifacts/processor-20261114/csr-clear-retire-studio-publication-v3/studio.project.json`: accepted 22 artifacts / 141 graph nodes with the same unqualified state.

Both runs also corrupted only the private copied default HWIR; Studio rejected each with the stale HWIR SHA diagnostic. The producer bytes remained untouched. This does not qualify RTL or formal results. **Historical limitation (closed by the multi-file preview entry below):** at this checkpoint the v9 bundle contained separate design and testbench SystemVerilog artifacts while the session exposed only the first as `RtlText`.

### Producer compatibility rerun (2026-11-15)

On the current producer checkout, EXT12 opened `smt-rank-tail-candidate-v9` (10 artifacts, 247 graph nodes) and `csr-clear-retire-studio-publication-v3` (22 artifacts, 141 graph nodes) using the production `StudioWorkspaceLoader`. Both remain `StructuralOnly / verification NotRun`. The corrupted-copy negative changed only a private copied default HWIR and was refused for its stale SHA; producer publication bytes remained untouched. This is structural contract compatibility only, not producer authentication, source-to-RTL correctness or formal evidence. **Historical limitation (superseded by “Multi-file SystemVerilog preview” below):** the v9 bundle's second SystemVerilog artifact was not yet exposed by the session API.


### Multi-file SystemVerilog preview (2026-11-15)

`StudioWorkspaceSession` now exposes up to eight `StudioRtlPreview` records for integrity-captured `systemVerilog` artifacts, retaining artifact ID, absolute captured path, SHA, declared-digest status, size, and a strict UTF-8 preview capped at 1 MB per file. Larger or invalid UTF-8 files remain listed with an unavailable reason; all artifact bytes remain captured and integrity-checked. A diagnostic reports when the preview list is limited to eight. Legacy `RtlText`/`RtlArtifactPath` continue to project the first artifact. On current `smt-rank-tail-candidate-v9`, both `smt-rank-tail-rtl` and `smt-rank-tail-testbench` appeared in manifest order and their preview bytes matched. A synthetic 9-artifact fixture confirmed the eight-preview cap and diagnostic. No SV was executed or semantically parsed. EXT12 and the current v9 / CSR-v3 published-bundle inspections passed; both remained StructuralOnly/NotRun and corrupted-copy HWIR negatives were refused.

### PeakRDL reader boundary (2026-11-15)

`PeakRdlDumpInspection.LoadAsync` now rejects null, empty and whitespace-only
paths at its public entry point before delegating to the shared local-file
reader. The BindingsExplorer smoke includes all three controls; bounded,
stale-aware parsing is unchanged. This is API boundary consistency only, not
PeakRDL installation or execution.

2026-11-15 RTL mapping candidate consumer: the Studio loader captures only the
fixed unindexed mapping sidecar adjacent to the current pinned HWIR, applies a
strict bounded v1 reader, and leaves malformed/absent data non-fatal to the
StructuralOnly workspace. The Verification dashboard displays a capped,
text-only candidate table and says explicitly that its bytes are not
manifest-SHA-pinned and the claims are not an attestation. The actual producer
publisher wrote a synthetic sidecar; Studio loaded it through its production
loader and passed 19 wrong-binding/schema/duplicate/order/size/encoding/status/
missing-data controls. `dotnet build CircuitWeave.Studio.slnx -c Release
--no-restore` passed (0 errors, 147 warnings); WinUI3v2 UX11 passed including
catalog parity and GTKWave/WaveCrux/Verible cancellation smokes. Native
UIA/Narrator/stale-project review remains open. No EDA, RTL, proof or evidence
ran.
