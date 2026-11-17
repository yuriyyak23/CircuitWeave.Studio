# EXT08 — actual producer bundle round-trip

## SMT legality guard-plane crosscheck (2026-11-16)

Studio now reads the exact `hybridcpu-smt-legality-guard-plane` 16-artifact
profile and its 388-byte `smt-legality-guard-plane-crosscheck`. Only the receipt
is bound to its own manifest SHA in the crosscheck projection; the receipt has
no links that bind its C# oracle claim to HWIR/RTL execution. The fixed result is
12,288 producer-reported vectors for boundary precedence, known-owner mismatch,
kernel/domain certificate behavior and replay-vs-structural certificate
selection. The certificate allow result is a supplied input.

The receipt reader does not parse the 6.38 MB testbench, simulation receipt,
version/tool-hash files, source pins, source map or source files. The generic
workspace loader still streams and hashes the full publication. Actual EXT08
passed stale bytes, re-sealed non-object root, foreign project/snapshot,
profile-path traversal, changed count/scope, altered receipt hash and
missing-receipt fallback. The Verification row states UNQUALIFIED,
StructuralOnly and Formal NotRun; this is model data, not C#-to-HWIR/RTL
equivalence or proof. No tools ran.

## Scheduler TDM legacy-rank receipts (2026-11-16)

The exact `hybridcpu-scheduler-tdm-legacy-rank` reader now accepts two explicitly
pinned profiles: `scheduler-tdm-source-mask-publication-v1` and the later
`scheduler-tdm-port-state-publication-v2`. Each has its own exact snapshot,
10 artifact IDs/types/filenames/lengths, scope, notice, and dynamic gate-input
set. Both require the fixed receipt schema/status, rank rows, and Icarus/count
claims. Receipt, RTL, testbench and simulation log
are manifest-bound. Scheduler, method, admission, eligibility and HWIR digests
remain producer-declared claims; the receipt HWIR digest differs from the
manifest hash of `hwir-preview.json`. The reader does not parse the large source
inventory/dependency/captured-source/source-map artifacts for this projection.

Actual-bundle EXT08 passed on both publications: stale bytes, re-sealed
non-object root, foreign project/snapshot, profile-path traversal, changed
phase/rank/gate/notice claims, malformed digest, each altered manifest-bound output identity,
and missing-receipt fallback. Verification displays every profile's dynamic
gate inputs and retains UNQUALIFIED/StructuralOnly/
Formal NotRun and explicitly excludes boundary/mask construction, credit-ranked
order/admission, source-to-RTL and Processor equivalence. No EDA tool ran.

## Vector-segment lifecycle RTL receipt (2026-11-16)

Studio now projects the exact `hybridcpu-vector-segment-read-v1` publication.
The reader requires the exact 20 artifact IDs, kinds, filenames and snapshot,
plus a fixed 2,515-byte receipt schema, status, trust value and dimensions. It
checks the manifest-bound receipt, lifecycle MLIR/HWIR/RTL, 10,151,923-byte
vector file and testbench by their captured artifact inspections; the generic
workspace loader streams and hashes the full publication, while the receipt
reader does not parse the vector contents. The producer-declared simulation-log
hash is not bound to a manifest artifact. The separate aggregate HWIR preview
is not confused with the lifecycle HWIR hash.

The receipt's `tools` and `simulationOutput` values, path-bearing source map and
external semantic-report reference are not interpreted or presented. EXT08 on
the actual bundle passed stale, non-object-root, foreign-project, trust/count,
re-sealed RTL hash, changed manifest-bound vector hash and missing-receipt
fallback cases. Verification labels the 4,096-vector, 65-input/70-output result
as UNQUALIFIED/StructuralOnly/Formal NotRun; it does not establish C#-to-RTL,
runtime, sequential-controller or Processor equivalence. No EDA tool ran.

## Pipeline memory-step receipts (2026-11-15)

Studio now recognizes the exact `hybridcpu-pipeline-memory-logical-step`
publication profile and reads its optional candidate, RTL-run, and independent-
evaluator receipts as bounded data. Receipt bytes are capped at 16 KiB and
manifest-bound. The reader cross-checks the receipt links for MLIR, RTL, vectors,
testbench, simulation log, and evaluator bytes by artifact ID, kind, digest, and
length; the canonical HWIR digest is kept separate from the preview file SHA.
All three receipts must be present and valid for a summary. Missing or malformed
receipt data leaves the structural workspace available with an unavailable
diagnostic. Duplicate JSON properties, including a duplicate evaluator `result`
property with a resealed manifest pin, are rejected.

The observed producer `PASS`, tool identities, source labels, runner, and
independent-reference wording remain untrusted producer declarations. Studio
labels the summary UNQUALIFIED and preserves StructuralOnly / Formal NotRun; no
physical clock/reset/RAM behavior, secure admission, shared-core CWT behavior,
CPU or Golden equivalence is established. EXT08 passes on the existing actual
producer publication with stale receipt, wrong project, changed RTL pin,
evaluator count mismatch, duplicate evaluator property, and missing-receipt
fallback controls. No compiler, simulator, evaluator or proof process was run
by Studio.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build --no-restore -- '..\CircuitWeave-main\artifacts\processor-20261114\memory-controller-edge-publication-v1\studio.project.json' --pipeline-memory-step-receipts
```

## 2026-11-15 formal candidate reader slice

The producer EXT14 publisher now supports an optional formal candidate receipt
for `sby`, `eqy` and `mcy`. It indexes the receipt as
`CandidateRunProvenance` and indexes the linked raw report as
`VerificationReport`. Studio reads up to eight receipts from the captured
snapshot, binds each report, witness and RTL link to exact manifest IDs, SHA-256
and byte lengths, and checks the report repeats the declared tool and scope.
`FormalRunCandidateSmoke` covers a valid binding, stale receipt bytes, wrong
report bytes and an unknown authority field. Producer EXT14 tests also reject
report scope/hash mismatches and ambiguous duplicate scopes while preserving the
no-receipt path.

The end-to-end path now runs through the producer's real snapshot publisher:
EXT14 writes the temporary synthetic formal bundle, including the indexed
receipt and linked report, then the Studio EXT08 probe opens that same
`studio.project.json`. Both producer assertions and the Studio loader probe
passed. Claims from receipt fields remain producer declarations, so the
imported record is UNQUALIFIED, the graph is StructuralOnly and Formal is
NotRun. No formal executable or proof was run.

The two fixture commands (run in their respective checkouts) are:

```powershell
dotnet run --project tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj -c Release -- --export-formal-bundle $bundle
dotnet run --project tests/CircuitWeave.Studio.EXT08.ProducerBundleProbe/CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release -- (Join-Path $bundle 'studio.project.json') --formal-candidate-bundle
```

`$bundle` must be a new empty temporary directory and should be removed after
the second command. The test uses a synthetic report and fake publisher inputs;
it does not execute or validate SBY itself.

## Local checkpoint (2026-11-13)

Generated a real candidate-only `cwstudio.project/v1` bundle with the current
CircuitWeave producer CLI, then opened that exact project through Studio's
`StudioWorkspaceLoader`. Inputs were the primary ExTool P00 pinned Golden
AddWord source and its `bindings.v0.2.json`:

- source SHA-256: `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`
- bindings SHA-256: `d0f85c17ba4662128ca6b42e95c91ae67dbad36c0c88399f05bcad0f6ea3f458`
- pinned Golden source commit in the binding: `6946ccab9d888f7dae0a4d8e18480f436138acd9`
- Studio snapshot digest: `22c5a4cebde55b655fbbfe78efbc967784f0b34a2a66c53bad0b47b0bcf7ede6`

The producer report returned `candidateOnly`, with Golden blob identity,
manifest admission, Roslyn projection, owned closure and scalar HWIR validation
passed. RTL emission, formal verification, independent verification and
accepted binding were `NotRun`. The bundle contains five SHA/length-pinned
artifacts: bridge provenance, DOT, HWIR preview, scalar MLIR and source map.
The Studio round-trip probe passed with eight source mappings, exact hashes
and lengths, `StructuralOnly` graph trust, pinned Golden commit in every source
mapping, and candidate-only bridge provenance. No trust promotion occurred.
The probe copied the generated bundle to a disposable directory, flipped one
HWIR byte, and confirmed that Studio rejected the import without returning a
partial workspace.

The producer tree was not modified. It has no Git metadata in this local
checkout, so its producer revision and upstream CI state are unverified. This
proves a local producer-to-Studio candidate bundle contract for the pinned
Golden lane; it does not supply RTL, VCD, formal reports, producer revision
identity, full-CPU coverage, accepted hardware or equivalence evidence. The
separate P00 simulation files are not silently appended to this publication.

Reproduction (build products and export stay under `%TEMP%`):

```powershell
$producerRoot = 'C:\path\to\CircuitWeave-main'
$fixture = 'C:\path\to\CircuitWeave ExTool\artifacts\candidate-golden-addword-2026-11-13-p00'
$producerArtifacts = Join-Path $env:TEMP 'cw-real-producer-build'
$studioArtifacts = Join-Path $env:TEMP 'cw-ext08-producer-probe'
$output = Join-Path $env:TEMP ('cw-studio-producer-bundle-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $output | Out-Null
dotnet run --project (Join-Path $producerRoot 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj') `
  --artifacts-path $producerArtifacts -- studio publish-addword `
  --golden-source (Join-Path $fixture 'ScalarAluOps.golden.cs') `
  --manifest (Join-Path $fixture 'bindings.v0.2.json') --output $output
dotnet run --project tests/CircuitWeave.Studio.EXT08.ProducerBundleProbe/CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj `
  --artifacts-path $studioArtifacts -- (Join-Path $output 'studio.project.json')
```

## Captured working-tree RTL/VCD attachment (2026-11-13)

A second, separate captured-working-tree AddWord lane used the checked-out
producer source at base commit `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`
(source SHA-256 `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62`).
The producer published an 11-artifact candidate bundle with the Windows finite
vector run's RTL, VCD and imported run receipt attached. Its snapshot digest is
`f21495ff28a427ae0ea1a87e598c5e35793282a5213b4f0a685feb2dbe212f69`; the
captured HWIR digest is
`7034edd02cc5b94fc30adabce51017df20c63ea4c638740f458ed40acac615cd`.
Studio imported the bundle, checked every declared length/digest, bound the
receipt to the actual MLIR/RTL/VCD bytes, and indexed the VCD through the Studio
VCD reader. The index exposed
`scalar_addw_golden_vectors.dut.result`, with nonzero events and a timescale.
The run receipt reports 8,292 AddWord vectors; the producer's Windows
`WindowsGoldenRtlSmoke.ps1` reported all 8,292 candidate RTL outputs matching
the C# oracle. The tool pins matched CIRCT `firtool-1.163.0` (`circt-opt.exe`
SHA-256 `8997e1567ee76ffe5bc1943df19790ed551e0a52ec4131076f7542870f89bc85`),
Icarus 14.0-devel s20260301 (`iverilog.exe` SHA-256
`d6fcb17a2fd25b045ff2f65437c162f57a7bf675c51e9a859c28baa4338b3f87`) and
the pinned `vvp.exe` SHA-256
`85580ee2f352070b0df32a244186bea81461d35756bac26e698e144c3b2c3797`.

This is a finite candidate-vector result for the captured AddWord projection,
not formal equivalence, a full CPU run, or hardware timing evidence. The VCD
timescale is testbench-generated. The producer's RTL/formal/independent/accepted
stages remain `NotRun`: attaching an external run receipt does not rewrite
producer verification state. Studio records the imported run as
`unattested-candidate` and keeps graph trust `StructuralOnly`; the probe also
mutates HWIR and verifies fail-closed import. Source and producer trees were
not edited. The run used the producer report v2 with its matching
`hybridcpu-debug-dependency-index-v1.json`; a mismatched v2 dependency index
was refused by the producer identity check before the successful run bundle was
created. The local producer checkout has no Git metadata, so its exact revision
and upstream CI remain unverified.

The executable probe now exercises both lanes: pinned Golden (five artifacts,
no candidate run) and captured working tree (eleven artifacts and receipt-bound
RTL/VCD indexing). Both completed successfully on 2026-11-13.

The pinned Golden bundle was re-imported after the EXT07 display-reader change
using a fresh `%TEMP%` artifacts directory. Studio again checked the five
artifact identities, eight source mappings and rejected the tampered HWIR; the
result stayed `StructuralOnly`, with no candidate run or formal result. This
checks that display hardening did not change the producer bundle contract; no
producer or EDA executable ran during this re-import.

## Fresh local rerun (2026-11-14)

The current contents of `C:\Users\Yuriy\Desktop\CircuitWeave ExTool\artifacts\candidate-golden-addword-2026-11-13-p00` contain the pinned Golden source and bindings manifest but no `studio.project.json`. Rather than probe a stale/nonexistent manifest, the current `CircuitWeave-main` CLI regenerated a new candidate bundle into `%TEMP%` from those exact source and manifest inputs. The producer command exited 0 with status `candidateOnly` / `HWC1413`; golden blob identity, manifest admission, Roslyn projection, owned closure and scalar HWIR validation passed. RTL emission, formal, independent verification and accepted binding remained `NotRun`. Snapshot digest was `22c5a4cebde55b655fbbfe78efbc967784f0b34a2a66c53bad0b47b0bcf7ede6`; source SHA-256 remained `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`.


### CSR candidate publication compatibility (2026-11-14)

The current producer also publishes a CSR access-policy candidate at
`artifacts/processor-20261114/csr-access-publication-v2/studio.project.json`.
Its manifest SHA-256 is
`53A5D7ECCBD2ECE1353C94A36BD168F278E900A94C1EEF50E037712FF12EE1D3`; the
manifest declares 14 artifacts totaling 52,467,118 bytes. Studio's loader
accepts the project, but the original AddWord-only producer probe rejected its
project ID. Added the explicit `--csr-candidate` mode to
`EXT08.ProducerBundleProbe` rather than weakening the AddWord assertions.

The fresh probe verified all 14 declared artifact lengths and SHA-256 values,
the bounded `cwstudio.sourcemap/v1` mapping, the CSR run receipt's published
MLIR/RTL/vector/testbench/log hashes, 105,808 source and simulated vectors,
and its explicit `StructuralOnly; candidate simulation is not Golden
equivalence` trust label. It also confirmed the graph remains `StructuralOnly`,
formal/build verification is not promoted, and a copied bundle with one
modified HWIR byte is refused. Command:

```powershell
$producerRoot = 'C:\path\to\CircuitWeave-main'
$csrProject = Join-Path $producerRoot 'artifacts\processor-20261114\csr-access-publication-v2\studio.project.json'
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj `
  -c Release --no-restore -- $csrProject --csr-candidate
```

The original pinned-Golden AddWord probe also passed unchanged (five artifacts,
eight mappings, `StructuralOnly`, `formal=NotRun`, tampered-HWIR refused). No
producer source or EDA tool was changed/run. The CSR receipt's
`hwirArtifactSha256` is syntactically valid but differs from the exported
`hwir-preview.json` artifact digest; that run-file identity is therefore not
claimed to bind the published preview. CIRCT/Icarus version and executable
hashes in the receipt are likewise producer-supplied metadata, not a fresh
verification of installed binaries. This closes bundle-reader compatibility
for the current CSR candidate shape only; it does not create a typed CSR/IP
projection, qualify the source revision, or establish RTL equivalence/formal
evidence.

### CSR run-HWIR byte identity follow-up (2026-11-14)

The earlier publication included `hwirArtifactSha256` for the canonical
`csr-access.hwir.json` in the candidate run, but did not publish those raw bytes
as an artifact. Studio had compared that digest with the separately serialized
`hwir-preview.json`; the values differed, correctly, but the UI called this a
published-HWIR mismatch. The producer now includes the run file as the pinned
`csr-access-run-hwir` candidate-provenance artifact. Studio verifies its
manifest identity against the receipt digest and displays that SHA separately
from the Studio preview SHA. The preview remains the default graph artifact.
This does not establish independent evidence that an arbitrary preview was
derived from the run-HWIR; the producer CLI checks its own publication path,
and Studio keeps trust `StructuralOnly`.

The producer CLI Release build passed (29 existing nullable warnings; 0 errors)
and republished the existing pinned CSR run to a fresh TEMP directory without
running EDA. The new manifest has 15 artifacts, including the exact run-HWIR
bytes. EXT08 verified the new bundle, receipt/run-HWIR SHA equality, separate
preview SHA, tampered receipt digest refusal, modified-preview refusal and
unchanged StructuralOnly/Formal NotRun state. The previous 14-artifact CSR
publication also remains readable and now clearly reports that it lacks the
separate run-HWIR bytes. ToolProviders smoke passed 118 assertions and WinUI
Release x64 built with 0 warnings/errors.

### Import-bound CSR receipt view (2026-11-14)

Studio now recognizes this exact candidate receipt in the loader's private
validated snapshot and carries only a bounded immutable display projection
into the workspace session. It checks unique manifest references and all seven
receipt-linked output hashes against the loader's captured identities. The
WinUI CSR receipt panel displays source pins, producer-reported vector counts,
simulation text and CIRCT/Icarus metadata; it labels Formal NotRun and
StructuralOnly, and explicitly shows the HWIR digest mismatch. A malformed
receipt disables only this optional view while the validated generic project
remains importable. Negative tests include duplicates, unknown fields, Unicode
bidi formatting, invalid counts/status, wrong project, missing/duplicate
links, digest mismatch, stale bytes, and a manifest-updated duplicate-key bundle. The main Release x64
workbench was visually confirmed on the local CSR project. This is still not
an accepted production IP catalog, tool qualification, formal result, or
RTL/Golden equivalence claim.
Interactive follow-up: the rebuilt WinUI x64 app loaded the new publication and the CSR receipt panel displayed separate run-HWIR/preview identities and the receipt-match status, with StructuralOnly and Formal NotRun unchanged. It did not exercise clean-image startup or the complete accessibility review.


### Current power-control CSR producer schema (2026-11-14)

The producer now also publishes `hybridcpu-power-control-csr` from
`power-control-csr-publication-v2/studio.project.json` using receipt schema
`circuitweave.power-control-csr-run/v1`. Studio's prior focused reader only
recognized `hybridcpu-csr-access` / `circuitweave.csr-access-run/v1`, leaving
the current producer without its CSR receipt projection. Studio now uses an
explicit two-contract allowlist: each project ID selects one receipt artifact,
exact schema, exact field set, seven artifact ID/kind/hash links, and the
expected run-HWIR artifact ID. The new schema additionally checks the exact
three named source-hash fields, 40-hex source commit, fixed `waveform: not
produced`, and the producer's bounded candidate-scope claim. Tool identities
remain metadata. Unknown/duplicate fields, wrong schema/project, stale receipt,
changed linked RTL digest, waveform assertion, and trust-raising claim fail
closed.

The current power-control bundle has 14 pinned artifacts and 41 source
mappings. Its receipt declares 315,559 source and simulated vectors and an
`hwirArtifactSha256` for run bytes that are not separately present in this
publication; Studio keeps that digest distinct from the published HWIR preview
and explicitly says it cannot check the run-file identity. The rebuilt WinUI
x64 app loaded this manifest and displayed the typed receipt, three source
hashes, vector counts, all seven linked artifact digests, run-HWIR and preview
SHA values, and `STRUCTURAL ONLY · Formal NotRun · no Golden equivalence · no
RTL verification`. This is a read-only projection, not verification of the
producer's source hashes, simulation, tools, or trace-to-RTL relation. The
receipt reader now additionally requires each reported source digest to match
exactly one entry in the already loaded captured-source inventory. This is an
internal consistency check between two producer-reported declarations; it does
not authenticate the source bytes or prove that the reported simulation used
them.

Commands and results:

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-restore
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build --no-restore -- '<csr-access-publication-v2 manifest>' --csr-candidate
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build --no-restore -- '<power-control-csr-publication-v2 manifest>' --power-control-csr-candidate
```

Both producer formats passed the positive probe. The new format passed seven
receipt negative cases. No producer file or EDA tool was modified or run.

### Source-capture cross-reference follow-up (2026-11-15)

The receipt projection binds each source label to its expected captured-source
path suffix, then compares the receipt digest to that unique entry. This closes
a substitution gap where an unrelated but unique source digest could otherwise
be displayed under a different receipt label. EXT08 reseals a PowerControl CSR
receipt with the digest of another unique captured file in place of
`PowerControlCsr.cs` and confirms refusal, alongside the absent-digest control.
Actual PowerControl CSR v2 and CSR access v2 bundles both pass the corrected
check and remain `StructuralOnly` / `Formal=NotRun`. The comparison still
connects producer declarations; it does not authenticate captured source bytes
or simulation claims.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build -- '<power-control-csr-publication-v2 manifest>' --power-control-csr-candidate
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build -- '<csr-access-publication-v2 manifest>' --csr-candidate
```

### Scheduler cycle-counter candidate receipt (2026-11-15)

Studio now has an exact-profile, bounded data-only reader for the actual
`hybridcpu-scheduler-cycle-counter` publication v1. It pins the 16 KiB receipt
to the imported manifest and binds only four direct digest links: RTL,
testbench, simulation log and source vectors. Scheduler/method source hashes
and the canonical HWIR digest remain producer declarations; the canonical
serialization digest is not confused with a manifest file SHA. The captured
view is exposed in `StudioWorkspaceSession` and the modernized Verification
dashboard. Producer counts such as 1,028 attempts, 736 accepted calls and
32,768 vectors are displayed as unqualified observations; `StructuralOnly` and
`Formal NotRun` remain unchanged. The receipt itself disclaims a full scheduler,
Processor, target power-up, retire/replay or Golden-equivalence result.

EXT08 passed against the actual v1 publication with ten negatives covering
unknown/duplicate fields, trust-raising status, invalid/inconsistent counts,
wrong linked RTL/vector digests, wrong project, stale bytes and cancellation;
removing the optional receipt preserves structural fallback. UX11 projection
smoke covers the dashboard caveats. This consumer does not run or reproduce
the producer's Icarus simulation, and no EDA tool or proof/evidence was run.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build -- '<scheduler-cycle-counter-publication-v1 manifest>' --scheduler-cycle-counter
dotnet exec <modernized-winui-assembly.dll> --ux11-self-test
```


### Accessible name follow-up (2026-11-14)

The rebuilt Tools navigation showed the receipt entry as `CSR receipt`, while
its automation name still said `Open CSR access receipt`. Since the same panel
now handles both the legacy access and current power-control CSR contracts, the
automation name was changed to `Open CSR candidate receipt`. The receipt parser
security review found no additional contract issue; schema pins, source hashes,
linked artifact bytes, and the unqualified trust state remain as described
above.

### Power-control CSR run-HWIR publication follow-up (2026-11-15)

The producer receipt already pinned the exact `power-control-csr.hwir.json`
run bytes, but the publication omitted those bytes and carried only the
separately generated default `hwir` preview. The producer's explicit
`--publish` contract now adds `power-control-run-hwir` as a
`CandidateRunProvenance` artifact. Studio's receipt projection validates the
run artifact SHA against the receipt while retaining a separate preview SHA;
neither digest changes `StructuralOnly` or `Formal NotRun`.

The local existing run directory contained the receipt-pinned run-HWIR bytes
(`aad6da82eb319877f05e00675108a12acc496b42dbdaab6f480d9c6e40c82dfa`). The
producer smoke project built Release with 0 warnings/errors, and its `--publish`
mode republished the already existing run/receipt without launching CIRCT or
Icarus. Snapshot `332569b4f934dda0fcfeac22f9422df30976d3ce1a371c31503c64e94eae09ea`
contains 15 pinned artifacts. The Studio EXT08 consumer build passed 0/0 and
`--power-control-csr-candidate` passed: 41 source mappings, seven receipt-linked
outputs, exact run-HWIR match, distinct preview identity, nine receipt-negative
cases including unrelated captured-source digest substitution, and
refusal of modified run-HWIR bytes. It remained StructuralOnly and
Formal NotRun; this is bundle contract/integrity validation, not RTL or formal
evidence. Earlier 14-artifact text above is a historical pre-fix checkpoint.

### Receipt-bound run-HWIR structural projection (2026-11-15)

When a supported CSR receipt binds a separately published run-HWIR artifact,
`StudioWorkspaceLoader` now parses that already captured artifact through the
existing bounded `HwirGraphImport` and exposes a separate
`StudioCsrCandidateRunHwir` projection in the workspace session. The projection
retains the artifact ID and exact captured SHA, labels its graph as candidate
structural inspection, and reports only whether the top-module display ID
matches the default preview. Different serialization is expected; that narrow
identifier match is not HWIR equivalence. Unsupported run-HWIR produces a
diagnostic and does not replace the default graph. Both graphs remain
`StructuralOnly`; receipt text, candidate simulation counts, and graph import
do not change `Formal NotRun`.

EXT08 smoke checks the actual producer PowerControl publication, including the
separate receipt-bound graph and unchanged trust state. Existing stale run-HWIR
mutation still rejects the bundle before returning a workspace. This is a
read-only projection of captured bytes, not a semantic comparison, proof, or
interactive WinUI integration; the latter remains in the modernization TODO.
The shared HWIR reader also refuses duplicate JSON properties. EXT08 exercises
duplicate/malformed schema, over-32-MiB, cancellation, and read-only node/edge
collection controls on this route.

### VectorPod CSR receipt observations (2026-11-15)

Studio now recognizes the exact `hybridcpu-vector-pod-csr` project and reads its
three bounded producer receipts (`candidate-receipt.json`,
`simulation-receipt.json`, `verification-receipt-v2.json`) as a typed compact
observation. The reader enforces exact schemas and nested fields, duplicate-key
rejection, receipt byte pins, cross-receipt source/count declarations, and
artifact kind/SHA links for the MLIR, vector inputs, and all 12 simulation
outputs. Missing or invalid optional receipts leave the structural project
loadable and add an unavailable diagnostic.

EXT08 ran against the current adjacent producer v3 bundle. It observed declared
counts of 363,584 CSR vectors, 20,036 counter transitions and 262,144
CSR_CLEAR call-event vectors; the separate receipt reports 645,764 combined
Icarus vectors. These are producer-reported simulation claims, not a test run
performed by this consumer. Summary fields explicitly retain producer-reported
status and `UNQUALIFIED`; Studio trust stays `StructuralOnly` and
`Formal NotRun`.

Negative controls cover unknown/duplicate properties, wrong schema, a
Golden-equivalence claim, count and linked-hash mismatch, unsupported nesting,
oversized input, cancellation, wrong project and missing receipt pin. The
candidate's `hwirSha256` is only compared as a producer declaration across its
receipts: its mapping to default/run HWIR bytes is ambiguous in this bundle and
is not reported as an artifact identity. Source hashes/module origins are also
producer declarations, not authenticated source. No CIRCT, Icarus, solver,
formal, or hardware proof was run; WinUI display remains in the modernization
TODO.

### Immediate-dispatch receipt observation (2026-11-15)

Studio now has a separate bounded reader for the producer's
`hybridcpu-working-scalar-dispatch` wrapper and nested immediate-dispatch
receipt. It rejects duplicate, unknown and incomplete fields, checks the exact
schema/status and size/depth limits, pins receipt bytes, and binds the declared
MLIR, candidate RTL and VCD digests to inspected manifest artifacts. ALU, enum
and vector digests have no matching artifacts in this publication and remain
unverified declarations. `unattested-candidate` and `finite-candidate` remain
`UNQUALIFIED`; this is not simulation evidence, Golden equivalence or formal
proof. Missing or invalid optional receipt data leaves the structural project
available with an unavailable diagnostic.

The focused command
`dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build --no-restore -- '<dispatch-addiw-publication-v2 manifest>' --immediate-dispatch-candidate`
passed on all nine actual producer publications using the common immediate
schema: dispatch-72 v1/v2, addiw v1/v2, auipc v1, base-rotate v1, countops v1,
sixty v1 and sixtyfour v1. Producer-reported counts ranged from 236,736 to
315,648. Each run checked three pinned output links and seven negative
controls: unknown field, trust-raising status, invalid count, changed linked
digest, wrong project, cancellation, and missing optional receipt (the project
remained loadable with a diagnostic). Probe build passed with zero
warnings/errors. An independent reviewer found no trust bypass and recommended
making the missing-receipt diagnostic explicit; that case is covered. Expanded
The actual `base-five` and `dispatch-verified-candidate` publications initially
passed the complementary unsupported-profile check; that result is historical
and superseded by the exact profiles below. Their nested receipt key sets differ
despite reusing a schema label, so each now has a separate closed key set and
bounded profile validation. Only the MLIR, RTL and VCD hashes link to manifest
artifacts. Tool, vector, bench and project hashes, case descriptions and absolute
tool paths remain untrusted declarations; no path or claim is used for launch.

### Expanded immediate-dispatch profiles (2026-11-15)

The `base-five` publication is recognized as
`immediate-dispatch-base-five-v1` (219,200 producer-reported cases); its case
breakdown total must agree with the receipt case count. The
`dispatch-verified-candidate` publication is recognized as
`immediate-dispatch-verified-candidate-v1` (197,280 cases); its declared
sub-counts are individually bounded. Both retain StructuralOnly trust and the
same UNQUALIFIED status as the common profile. EXT08 passed against both actual
producer bundles with the seven common negative controls, including missing
optional receipt fallback, plus a profile-specific malformed-count negative.
No EDA tool ran, and these receipts do not establish
C# ↔ HWIR ↔ RTL equivalence or formal proof. Other nested schemas remain
unsupported until separately surveyed and pinned by exact profiles.

The actual `dispatch-highmul-publication-v2` bundle is now accepted under a
separate `immediate-dispatch-high-multiply-v1` key set. The exact profile pins
the producer-declared case count (359,488), `MULH`/`MULHU`/`MULHSU` slice and
bounded toolchain declaration; only receipt bytes and MLIR/RTL/VCD hashes bind
to manifest artifacts. Vector, ALU/enum, toolchain and source claims stay
inert. EXT08 passed against the actual bundle with the common negatives and
profile-specific case-count, slice and Golden-claim controls, plus missing
receipt fallback. StructuralOnly / UNQUALIFIED remain; no tools ran.

### VectorPod CSR publications v1/v2 (2026-11-15)

An independent reader recognizes exact tuples candidate/v1 + simulation/v2 +
verification/v2 for publication v1, and candidate/v1 + simulation/v3 +
verification/v3 for publication v2. It pins all three receipt bytes,
matches commit/count declarations and the verification receipt's explicit SHA
links to candidate/simulation receipts, binds all four simulation output hashes,
and binds the verification outputs by manifest ID, kind, SHA-256 and byte
length (six for v1, ten for v2). The v2 profile binds the candidate receipt
from the simulation and both receipt JSON files from verification outputs.
Source paths, tool identities and the ambiguous canonical `hwirSha256` remain
untrusted declarations. The producer-reported simulation `PASS` remains
`UNQUALIFIED`; Studio trust remains StructuralOnly / Formal NotRun.

Both actual bundles passed `--vector-pod-csr-legacy-candidate`: nine direct
negatives covered unknown/duplicate fields, Golden claim, mismatched
count/receipt bytes, output SHA and byte length, wrong project, cancellation,
and oversized input; a missing optional receipt also retained structural load
with an unavailable diagnostic. The v2 profile also bounds/validates its
candidate module IDs, nested file pins, and declared no-waveform/no-stateful
scope. CSR_CLEAR now accepts an exact legacy candidate root missing only
`csrClearPathSourceContractCheck` and `retireEventInputMeaning`; its simulation/
verification tuple, receipt pins, count/source/module maps and 12 output links
remain exact. Actual CSR_CLEAR publication v1/v2 and v3 probes pass. The v1/v2
partial-semantic source inventory may retain declaration-wide member IDs not
included in the selected member projection; this is allowed only for explicitly
`incomplete-unqualified` inventories with validated `partial-semantic`
coverage. The IDs remain inert, and the actual v1 probe confirms the inventory
is partial. No EDA tool, simulator or proof command was launched.

### Scheduler run-evidence receipt (2026-11-15)

Studio now reads only the exact `hybridcpu-scheduler-outer-gate-refresh`
publication receipt schema. The 16 KiB bounded reader pins the receipt bytes
and binds 13 declared outputs, including source-projection receipt, canonical
HWIR candidate file, MLIR, RTL, vectors, simulation log and class-admission
vectors, to inspected manifest IDs/kinds/SHA values. The `compile.log` digest
has no manifest artifact and stays an inert unbound declaration; the canonical
HWIR content digest is not confused with either its file SHA or the default
preview SHA. Tool versions and receipt paths are not surfaced or executed.

The actual current producer v2 bundle passed EXT08 with positive summary
(producer-reported 521 simulation vectors and 264 class-admission cases),
unknown/duplicate/trust-raising properties, invalid count, changed linked RTL
digest, wrong project/default graph, cancellation, and missing optional receipt
fallback controls. The
project remains StructuralOnly / Formal NotRun; producer PASS is UNQUALIFIED
and is not formal proof or C#↔HWIR↔RTL equivalence. No EDA tool ran.

### SMT rank-tail receipt pair (2026-11-15)

Studio now accepts the exact `hybridcpu-smt-rank-tail` project profile with its
reference and simulation receipts captured from the imported bundle. Both
receipt bytes are pinned; the bounded parser validates the closed schema,
coverage profile, nested declarations and UTF-8 BOM used by the actual
simulation receipt. Six hashes bind to manifest artifacts (captured sources,
MLIR, RTL, testbench, the reference receipt and source inventory). The
producer-declared `smt-rank-tail.hwir.json`, source-pins and simulation-log
hashes are unbound because no corresponding manifest artifacts exist; the
canonical `sourceHwirDigest` is not treated as a file SHA. Source paths and
producer `PASS` text remain inert.

EXT08 passed against the actual `smt-rank-tail-candidate-v9` publication:
33,554,432 producer-reported reference cases, 131,072 producer-reported RTL
vectors, six linked hashes, unknown and duplicate properties, stale receipt pin,
tampered RTL link, wrong project, wrong default graph, cancellation and
missing-receipt fallback. Studio retains
StructuralOnly / Formal NotRun and makes no C#↔HWIR↔RTL, scheduler, Golden or
formal equivalence claim. No EDA tool was run by Studio. These imported
producer observations are not independently reproduced verification evidence.
An independent security/contract review found no trust-promotion or execution
bypass; duplicate-property rejection is recursive across the entire receipts.

### StageFlow CSR software-semantics cross-check (2026-11-15)

Studio now reads the exact `hybridcpu-stageflow-cycle-csr` publication profile as bounded data. The reader pins the 681-byte `circuitweave.csr-hwir-software-semantics-crosscheck/v1` artifact, 2,837-byte `circuitweave.csr-source-capture-index/v1`, 332-byte `circuitweave.stageflow-csr-source-capture-receipt/v1`, and source-inventory artifact bytes. It binds capture receipt `sourceInventorySha256` to the manifest-pinned inventory, binds the inventory's semantic report digest to the cross-check bytes, and verifies the inventory's seven source hashes/sizes against the capture index. Only finite counts and artifact digests are projected; absolute source paths and producer process/tool declarations are not surfaced.

Actual v1 EXT08 passed with producer-reported 3,360 vectors, 40 registered addresses, 42 address inputs, 8 privilege values, 5 operations, 2 state variants and 24 integrated call-event cases. Twelve negative cases cover wrong project, missing typed artifact, unknown field, trust-raising status, invalid count, capture-index digest/path substitution, duplicate paths, capture-receipt inventory digest substitution, source-inventory digest/path substitution, duplicate inventory paths, cross-check digest substitution in inventory and cancellation. Capture-index and source-inventory entries are cross-bound by normalized path, SHA-256 and length; duplicate normalized paths are rejected. Removing the optional capture receipt preserves structural-only project loading. The observation remains UNQUALIFIED / StructuralOnly / Formal NotRun; scope excludes RTL, timing, reset and Golden equivalence. No tool, EDA, proof or evidence command ran.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build -- '<stageflow-cycle-csr-studio-v1 manifest>' --stageflow-csr-semantics
```

The modernized WinUI3v2 Verification dashboard also renders the captured summary. UX11 projection checks pass for finite counts, explicit limits and stale-workspace suppression. This is projection smoke, not native click-through QA or independent semantic verification.

### SMT rank-collected semantic cross-check (2026-11-15)

Studio supports one optional exact-project artifact profile for
`hybridcpu-smt-rank-collected`: candidate artifact
`smt-rank-tail-semantic-crosscheck` must be manifest-pinned and match its actual
bytes, exact basename/kind, and bounded 2 KiB payload. Its schema-less four-field
JSON is allowlisted (`vectors`, `oracle`, `status`, `scope`), duplicate properties
are refused, and text/count/depth are bounded. The reader returns only a captured
DTO; the dashboard labels every field producer-reported and UNQUALIFIED, and
states StructuralOnly / Formal NotRun. It does not read or display the stale
simulation receipt, tool/version declarations, source inventory, paths, logs, or
PASS text from other artifacts.

Actual v6 EXT08 passed the 15-artifact active publication, nine negatives
(unknown stale tool field, duplicate property, oversized status, resealed wrong
property, manifest byte-length mismatch, stale digest, wrong project, cancellation, oversized bytes), and
missing optional-artifact StructuralOnly fallback. The active manifest SHA is
`6a7c5e19…2512053`; the cross-check is 1,149 bytes with SHA
`b8468b6c…17bc3e6`. The producer source inventory's semantic-report digest
does not match these bytes, and the simulation receipt's manifest/snapshot
references and tool versions are stale; neither is used to authenticate this
summary. UX11 synthetic projection smoke covers trust labels, fallback and path
omission. Native Verification dashboard click-through remains open. No EDA or
proof/evidence tool ran.

### CSR storage-event software cross-check (2026-11-15)

Studio now reads only the optional `csr-semantic-crosscheck` artifact for the
exact `hybridcpu-csr-storage-event` project. The reader requires the exact
project schema/default graph, unique manifest inspection projection, candidate
provenance kind, exact captured bytes, declared `ByteLength` and SHA-256. JSON
is capped at 4 KiB/depth 3, requires the exact 12-property profile and fixed
comparison/result/scope text, rejects duplicate/unknown properties, and bounds
all reported counts. The captured DTO contains no source paths or tool
declarations; its producer-reported `passed` remains UNQUALIFIED.

Actual v1 EXT08 passed for the 681-byte manifest-bound artifact (SHA
`8a5345e1…aa680d`): 3,360 vectors, 40 registered addresses, 42 address inputs,
8 privilege values, 5 operations, 2 state variants and 24 integrated
call-event vectors. Eleven negatives cover unknown and duplicate properties,
trust-raising status/scope, negative count, manifest length mismatch, stale
digest, wrong project, missing typed artifact, cancellation and oversized
payload. Removing the optional artifact preserves StructuralOnly loading.
The modern Verification projection exposes only bounded producer counts and
the exact scope with UNQUALIFIED / StructuralOnly / Formal NotRun labels; UX11
synthetic controls cover path omission and stale/missing fallback. Native
dashboard click-through and accessibility remain open. No tool, EDA,
formal, proof or evidence command ran.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build -- '<csr-storage-event-studio-v1 manifest>' --csr-storage-event-crosscheck
```

### Memory logical-event candidate summary (2026-11-15)

Studio reads the optional `memory-logical-event-candidate` artifact only for
exact project `hybridcpu-memory-logical-event`. The reader requires the v1
closed schema, 4 KiB bound, exact candidate kind/name, manifest byte length and
SHA, and consistency between the receipt's source-capture/inventory/dependency
digest declarations and corresponding manifest declarations. Counts and the
six excluded claims are bounded and fixed. These checks establish declaration
consistency only: source identity remains unauthenticated, and `hwirSha256` is
semantic metadata, never a file pin. Verification displays producer-reported
nodes, event horizon, capacity and exclusions with UNQUALIFIED / StructuralOnly
/ Formal NotRun caveats. The optional-reader fallback retains the structural
workspace. No physical cycles/timing, RTL/CPU equivalence, source authentication,
EDA run or proof follows.

Actual `memory-logical-event-publication-full` EXT08 probing covers the
manifest-bound receipt, 17 negatives across schema/trust/count/hash, artifact
kind/reference and cancellation cases, and missing optional artifact fallback.
UX11 synthetic projection smoke covers unqualified labels,
path omission and stale/missing suppression; native dashboard/accessibility
checks remain open.

```powershell
dotnet build tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release
dotnet run --project tests\CircuitWeave.Studio.EXT08.ProducerBundleProbe\CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj -c Release --no-build -- '<memory-logical-event-publication-full manifest>' --memory-logical-event-candidate
```

## 2026-11-15 formal candidate compile-identity cross-check

The producer `ExternalToolPublicationProjection` requires each formal candidate's
project/build/source/lock/HWIR/target/toolchain identity to match its publication
batch. Studio now also compares project/build/source/lock/HWIR/toolchain against
the parsed `studio-build-state.json` before projecting the receipt. CandidateRun
receipts are part of the current producer publication path, which always writes
that sidecar. If it is absent, invalid, or mismatched, Studio suppresses only the
formal candidate row and retains the structural workspace. Projects with no
formal candidate remain on their existing fallback.

`studio-build-state.json` and the formal candidate receipt are unindexed
sidecars; the loader copies them into its private captured workspace, but neither
is manifest-SHA-pinned. This is consistency between producer declarations, not
authentication or independent compile proof. Target digest remains a producer
claim because the build-state contract does not carry target digest. Producer
status, tool identity and proof scope remain unqualified; graph trust stays
StructuralOnly and Formal NotRun.

The EXT08 formal-candidate smoke checks matching identities, wrong build and
HWIR identities, and missing build-state refusal. It remains data-only; no EDA,
formal solver or proof/evidence action ran.

### Build-state sidecar bounded capture (2026-11-15)

`StudioBuildStateReader` previously relied on a pre-open `FileInfo.Length`
check before deserializing the unindexed sidecar stream. It now captures through
the workspace loader's bounded 256 KiB reader, so a sidecar that grows or is
replaced after the metadata check cannot bypass the allocation bound. Empty and
oversized sidecars remain optional diagnostics and do not reject an otherwise
valid StructuralOnly workspace. Studio cross-platform smoke covers the
oversized-sidecar fallback. This is resource-bound hardening, not sidecar
authentication or formal evidence; no EDA/proof process ran.

### Assist-ranked candidate-chain publication (2026-11-15)

The optional exact-profile consumer `AssistRankedCandidateChainReader` is now
wired into `StudioWorkspaceSession.AssistRankedCandidateChain` for project
`hybridcpu-assist-ranked-candidate-chain`. It reads only the two ≤16 KiB JSON
receipts and validates closed nested schemas, exact manifest IDs/kinds/filenames,
byte lengths and SHA-256 pins for those receipts, ranked MLIR, `rtl-000`,
testbench, simulation log, waveform, and the separately manifest-bound
fact-bus layout. It never resolves source-index paths. Attempt hashes and tool
identity declarations are not bound. The ranked HWIR canonical digest remains
semantic metadata and is not compared with the HWIR preview-file SHA.

Focused EXT08 passed on the actual adjacent producer bundle. Five reader
negatives cover stale receipt bytes, foreign project, wrong ranked RTL pin,
resealed inconsistent evaluator counts, and duplicate JSON keys. Removing the
optional evaluator artifact from a scratch copy preserves structural loading.
Producer `passed` and `IndependentCombinationalDifferential` remain explicitly
UNQUALIFIED claims; graph trust is StructuralOnly and Formal NotRun. No EDA,
producer, simulator, evaluator, source execution, proof, or evidence tool ran.

### Assist reservation publication (2026-11-15)

The optional `AssistReservationReader` consumes the exact
`hybridcpu-assist-reservation` profile. Producer v1/v2 manifests share the
same artifact IDs and receipt schemas; candidate RTL, simulation receipt/log
and waveform pins differ by publication. The reader bounds both JSON receipts
to 16 KiB, rejects unknown/duplicate keys, checks exact schemas/scopes/counts,
and links RTL/VCD/log SHA values from the simulation receipt to manifest
bytes. It does not infer source authenticity from source pins or tool hashes;
the semantic receipt contains no output digest links. Testbench is pinned to
the manifest but is not receipt-linked. Status/counts remain producer claims.

EXT08 passes against actual v1 and v2 bundles, with six negatives (stale
receipt bytes, foreign project, wrong schema, altered RTL link, resealed
scenario count and duplicate JSON property) and missing optional simulation
receipt fallback. StructuralOnly / Formal NotRun is preserved. No producer,
EDA, simulator or proof/evidence tool was launched.

### Assist attempt-chain publication (2026-11-15)

The optional `AssistAttemptChainReader` supports the exact
`hybridcpu-assist-attempt-chain-v1` project profile across producer v1/v2/v3
publication directories. Semantic and RTL receipts are bounded to 16 KiB,
closed-schema/duplicate-key checked, and manifest-byte bound. The RTL receipt
links only RTL, testbench and simulation-log bytes; its tool hashes and source
hash are producer data, not binary installation or source provenance. VCD is
explicitly not emitted and no waveform artifact is inferred.

Semantic count 4096 and RTL-receipt count 4108 (including 12 directed
scenarios) are distinct producer claims. The scope leaves admission predicates,
quota/backpressure mutation, rank3 credit definition, reservation-state cascade,
cycle lifecycle and Golden/full-Processor equivalence unproven. Status remains
UNQUALIFIED / StructuralOnly / Formal NotRun. For v1/v2 the legacy source
coverage inventory has no digest-bound captured-source identities; Studio
preserves structural loading, emits a diagnostic and performs no source-byte
join. V3's capture-index/profile passes the workspace probe without changing
the trust level.

EXT08 passes against actual v1/v2/v3 bundles with six negative mutations plus
missing optional RTL-receipt fallback. No producer, EDA, simulator, proof or
evidence tool was launched.

### Stage B lane publication (2026-11-15)

`StageBLaneReader` consumes only the exact `hybridcpu-stage-b-lane` manifest
profile and its selected `a7fba2...` snapshot. The alternate `fe23c...` snapshot
is not merged. Both JSON receipts are capped at 16 KiB and closed-schema checked;
receipt bytes are manifest-bound. Simulation-receipt RTL/VCD/log hashes are
matched to the pinned files. The testbench is checked against its manifest entry
only; the receipt does not bind it. Tool hashes are not treated as installed
binary pins.

The reader reports 74,744 vectors, 65,536 exhaustive lane masks, 5,120 replay
chooser cases and 7 directed RTL scenarios as producer-reported counts. Scope
excludes Stage A, scheduler state mutation/commit, CPU cycle/reset/stall/replay,
and Golden equivalence. The workspace remains UNQUALIFIED / StructuralOnly /
Formal NotRun.

EXT08 checks the actual top-level publication and seven negatives: stale receipt bytes, foreign
project ID, wrong schema, altered RTL link, resealed scenario count,
cross-snapshot artifact mixing, duplicate receipt key and missing optional
simulation-receipt fallback. No EDA, simulator, producer, proof or evidence tool
was launched.

### SMT Assist rank-reachability crosscheck (2026-11-15)

`SmtAssistRankReachabilityReader` consumes only the exact manifest-bound
`smt-assist-semantic-crosscheck` receipt for the pinned `0a48d608...` snapshot.
It validates its 336-byte bound, four-field schema, exact profile, and declared
396-vector status. No capture-index or source-path data is read by this reader
or projected into the product. This artifact contains no SMT executable,
solver invocation receipt, result model, or proof; its `passed` value is only a
producer-reported semantic crosscheck of an equation with abstract prior-rank
bits and unmodeled candidate admission. Status stays UNQUALIFIED / StructuralOnly
/ Formal NotRun.

EXT08 actual-bundle probe passes six negatives (stale receipt bytes, foreign
project, wrong snapshot path, resealed unexpected vector count, duplicate JSON
property, and an unrecognized absolute-path property) plus missing optional
receipt fallback. No SMT solver or other external tool was launched.

### Consumed decoded-bundle slots publication (2026-11-16)

The optional `ConsumedDecodedBundleSlotsReader` consumes the exact
`hybridcpu-consumed-decoded-bundle-slots-v1` v9 publication and its bounded
simulation receipt. It validates the receipt schema, closed key sets and fixed
profile count (4,240), and binds the receipt plus only the manifest-present RTL,
oracle JSONL and vector artifacts. Nine hashes listed inside the receipt have no
matching manifest artifacts (including the testbench, logs and mutant RTL); they
remain producer declarations. Five source hashes and the model/golden labels
also do not authenticate source bytes or a tool installation.

The producer-reported status is
`RTL_SIMULATION_PASS_SOURCE_FACTS_ONLY`; the declared lane and foreground
transport descriptors are independent inputs, with no proof they originate
from the same live Processor cycle. HWIR semantic digest remains separate from
the manifest SHA of `hwir-preview.json`. Status stays UNQUALIFIED / StructuralOnly
/ Formal NotRun; this reader starts no process and performs no equivalence check.

EXT08 passes the actual v9 publication with eight negatives (stale receipt bytes,
foreign project, cross-snapshot path, resealed wrong schema, altered manifest-bound
RTL link, resealed vector count, duplicate property and unknown trust-raising
property) plus missing optional receipt fallback. The fallback preserves the
structural workspace. No producer, EDA or proof/evidence tool ran.


## 2026-11-16 page-fault delivery receipt

The exact `hybridcpu-pagefault-delivery` publication now has a bounded optional
`PageFaultDeliveryRtlReceiptReader`. It reads the 1,067-byte
`circuitweave.processor-page-fault-delivery-rtl-check/v1` receipt and binds its
vectors, candidate SystemVerilog, HWIR preview, and MLIR digests to four
manifest artifacts. Exact snapshot, artifact set, IDs, kinds, filenames, sizes,
receipt JSON fields, six-vector/three-runtime-derived counts, candidate and
mutant claims, and Icarus version declarations are checked. The producer PASS
and mutant DETECTED remain claims. `runtime-comparison`, captured sources, and
source inventory are outside this profile; no source join, runtime attestation,
sequential/arbitration equivalence, formal proof, or tool execution is implied.
Actual-bundle EXT08 accepts the publication and rejects stale bytes, foreign
project, cross-snapshot receipt path, a re-sealed non-object JSON root, wrong
schema, and wrong tool version. The exact object-root check returns a stable
`InvalidDataException` rather than leaking a JSON API `InvalidOperationException`.
Keep UNQUALIFIED / StructuralOnly / Formal NotRun.

## 2026-11-16 stage-aware fault-winner receipt

The exact `hybridcpu-stage-aware-fault-winner` v4 publication has a bounded
optional `StageAwareFaultWinnerRtlReceiptReader`. It reads the 952-byte
`circuitweave.processor-stage-aware-fault-winner-rtl-check/v1` receipt and links
only vectors, candidate SystemVerilog, HWIR preview and MLIR to the inspected
manifest bytes. The 268-vector/3-runtime-derived counts, candidate PASS, mutant
DETECTED and Icarus/vvp 14.0-devel identities remain producer claims. Captured
sources, source inventory, source map/disposition and the unbound mutant are
excluded. Scope is combinational winner arbitration from materialized lane
facts; clock/reset/stall/replay and downstream trap equivalence are outside the
claim. Actual EXT08 rejects stale bytes, a re-sealed non-object JSON root,
foreign project, cross-snapshot path, wrong schema/version/count and mutated
RTL (eight direct negatives), then
confirms missing optional receipt preserves the structural workspace. No EDA
or proof ran.
WinUI3v2 Verification now renders the manifest-bound hashes, 268/3 producer
counts and narrow arbitration scope without displaying source/inventory paths
or treating the unbound mutant as evidence. UX11 covers current, missing and
stale receipt states; native UIA/Narrator remains open.

## 2026-11-16 trap-entry-retire receipt

The exact `hybridcpu-trap-entry-retire` v10 publication has an optional bounded
`TrapEntryRetireRtlReceiptReader`. It accepts the 5,303-byte
`circuitweave.trap-carrier-comb-rtl-receipt/v1` profile and binds the receipt
plus its three declared `inputs` to manifest bytes: candidate RTL, MLIR and
event vectors. The four-row / zero-mismatch PASS and
`CombinationalProjectionOnly` claim remain producer-reported, UNQUALIFIED data.
The scope explicitly excludes retirement state, pipeline timing, stalls,
replay and hardware equivalence.

Although the receipt includes source pins, tool identity/path metadata,
simulation output and an `artifacts` map, the reader does not read or project
those values. Captured sources, source inventory/map, runtime traces/comparison,
testbench, logs and RTL simulation outputs are outside this profile. EXT08
passes the actual v10 publication with eight direct stale/profile/root/schema/
count/hash negatives plus missing optional receipt fallback. StructuralOnly /
Formal NotRun remains; no producer tool, EDA process or proof was run.
WinUI3v2 Verification shows only the producer-reported status/count/scope and
the receipt plus manifest-bound RTL/MLIR/vector input hashes; source pins, tools,
simulation output and unbound artifact claims are omitted. UX11 covers current,
missing and stale states, scope and path omission. Native UIA/Narrator remains
open.

## Composed page-fault winner v18 receipt (2026-11-16)

`PageFaultComposedRtlReceiptReader` accepts only the exact 37-ID set and fixed
snapshot path for the `hybridcpu-pagefault-delivery-composed` v18 profile and
reads only its 2,596-byte
`composed-rtl-receipt`. The receipt's candidate RTL digest is
`5eb304cf…b002e8`, while the published `composed-systemverilog` bytes and
manifest pin are `8e7cf40b…b8349c`. These do not match, so Studio labels the
receipt inconsistent and does not associate its candidate claim with the
published RTL. HWIR and MLIR receipt digests match their selected manifest
artifacts; vectors are independently pinned by the project manifest because
the receipt has no vectors digest field. All producer counts and PASS remain
unqualified. StructuralOnly / Formal NotRun remains; no C#↔HWIR↔RTL equivalence
or proof is claimed. Source inventories/maps, captured sources, runtime
comparisons, graph, mutants and stage-aware siblings are excluded from the UI
summary.

Actual EXT08 v18 checks passed for stale bytes, a refreshed non-object JSON
root, foreign project/snapshot, path traversal, a changed receipt RTL digest
even with a refreshed receipt pin, mutated composed RTL bytes, and optional
receipt fallback. No EDA or proof tools ran. Generic workspace loading still
hashes and stages the whole manifest, including large ignored source artifacts;
the bounded receipt reader does not reduce that loader cost.

Verification rerun (2026-11-16) against the actual local v18 manifest completed
successfully with `dotnet run --project
tests/CircuitWeave.Studio.EXT08.ProducerBundleProbe/CircuitWeave.Studio.EXT08.ProducerBundleProbe.csproj
-c Release -- ..\CircuitWeave-main\artifacts\processor-20261114\pagefault-metadata-winner-studio-v18\studio.project.json
--pagefault-composed`. Output: `EXT08 composed page-fault PASS`; this confirms the
fixture is present in the current Producer checkout and the negative/fallback
checks above execute against that publication.

## Composed page-fault receipt v2 consumer contract (refreshed 2026-11-17)

The producer's HardwareBridge verifier now preserves the exact source RTL bytes
in its staged candidate and emits
`circuitweave.processor-composed-pagefault-delivery-rtl-check/v2` with both
`candidateRtlSha256` and `vectorsSha256`. The publisher checks these claims
against its copied bytes before writing the manifest. The v18 fixture above is
not rewritten or upgraded.

The Studio reader dispatches v2 only on its exact schema. The actual v7
publication uses a bounded 40-ID project profile; the older synthetic v2
compatibility profile remains bounded to its exact 37-ID set. Both use fixed
snapshot paths. The reader requires unique
typed RTL, vectors, HWIR, MLIR and receipt artifacts; closed unique JSON
properties; bounded sizes/depth; and each receipt digest to match both the
manifest pin and captured bytes. Unknown schemas, missing/duplicate fields,
wrong RTL/vector bytes and stale profiles fail closed. UI reports the receipt
schema and byte associations separately, while all producer PASS/counts remain
`UNQUALIFIED / StructuralOnly / Formal NotRun`; byte matching does not prove
producer authenticity, simulation fidelity or equivalence.

EXT08 rerun against actual v18 plus a temporary byte-corrected v2 projection
passed. The v2 positive uses the original RTL bytes already identified by the
v18 producer claim and the existing vectors; negatives cover changed RTL digest,
changed vectors digest, unknown schema, missing and duplicate v2 fields, and missing
optional receipt fallback. This is consumer contract coverage, not a generated
v2 publication or a fresh simulation. The offline HardwareBridge contract unit
test passed (2 tests); the verifier, publisher and Icarus/vvp were not run.

2026-11-17 offline HardwareBridge refresh: `python -m unittest
test_composed_receipt_contract.py -v` passed 5 tests, including preservation of
original RTL bytes and publisher validation of both RTL and vector digests. The
test explicitly does not invoke the publisher or EDA tools. The current producer adoption roadmap is under
`CircuitWeave-main/docs/roadmap/circuitweave/` (the un-nested path supplied in
the task is absent).

2026-11-17 actual v7 production-loader probe: the current Producer publication
`pagefault-delivery-composed-studio-v7/studio.project.json` was opened through
`StudioWorkspaceLoader`. The 40-ID profile was admitted, and the receipt's RTL
and vectors digests matched both manifest pins and captured bytes. EXT08 also
refused a receipt with a changed vectors digest after resealing its receipt
artifact SHA, while the existing v18 probe still passed its inconsistent/unbound
behavior and the synthetic v2 compatibility checks. No publisher, verifier,
Icarus, vvp or proof tool ran. Producer PASS/counts remain
`UNQUALIFIED / StructuralOnly / Formal NotRun`; matching bytes do not establish
producer authenticity, simulation fidelity or equivalence.

## SMT duplicate-retry crosscheck (2026-11-16)

`SmtDuplicateRetryCrosscheckReader` accepts only the exact nine-ID profile and
fixed snapshot path for `hybridcpu-smt-duplicate-retry`; it reads the 433-byte
`smt-duplicate-retry-crosscheck` receipt and binds its fixed manifest SHA-256.
The schema-less JSON is checked for exactly four unique fields and fixed
producer-reported status, vector count, oracle and scope. No output digest links
are present, so Studio does not associate the claim with HWIR, MLIR, RTL or
vectors; graph, captured source, source pins, inventory and source-map data are
excluded from the UI summary. The claim covers an abstract attempt-state
equation set, not full policy, temporal behavior, RTL/Golden equivalence or
proof. StructuralOnly / Formal NotRun remains.

Actual EXT08 passes stale bytes, a refreshed non-object root, foreign
project/snapshot, path traversal, re-sealed changed count/status/scope/unknown
field, changed receipt digest and missing optional receipt fallback. No external
tools ran. Generic workspace loading still stages and hashes all manifest
artifacts, including captured source and other ignored siblings.

## SMT nomination-repeat admission candidate (2026-11-16)

`SmtNominationRepeatCandidateReader` accepts only the exact eight-artifact
`hybridcpu-smt-nomination-repeat` profile and reads its 1,702-byte
`admission-candidate` receipt with a 2 KiB cap. The receipt SHA is manifest-
bound; seven producer source path/digest claims are parsed only for bounded
shape validation and never surfaced. The receipt has no graph/IR/RTL digest
links. The producer scope says VT-aware admission suppresses repeats after
commit while legality and other state remain external. This remains
UNQUALIFIED / StructuralOnly / Formal NotRun; no source, RTL, temporal, Golden
equivalence or proof is implied.

Actual EXT08 checks stale bytes, a refreshed non-object root, foreign project
and snapshot, manifest path traversal, re-sealed status/scope/source-input/
unknown-field changes, altered receipt and sibling digest identities, plus
missing optional receipt fallback. No tool or proof ran. The generic workspace
loader still hashes and stages every manifest artifact (about 54.8 MiB in this
publication), including excluded source siblings; the bounded receipt reader
does not reduce this cost.
# Scheduler TDM phase receipt projection (2026-11-16)

Studio now projects the exact `hybridcpu-scheduler-tdm-phase` publication through
`SchedulerTdmPhaseReceiptReader`. It requires the surveyed snapshot and exact
seven-artifact profile, exact receipt schema/status/counts, and checks the receipt,
SystemVerilog, testbench, and simulation-log hashes against their manifest rows.
The producer `schedulerSha256`, `methodSha256`, and `hwirSha256` values remain
unbound claims; in particular the declared HWIR digest is not the manifest digest
of `hwir-preview.json`. The reader does not resolve or display source-map paths.
The Verification summary labels the simulation as candidate-model data and keeps
the project `StructuralOnly`, `UNQUALIFIED`, and `Formal NotRun`; no source to RTL
or processor equivalence is implied.

The actual pinned publication passed EXT08 with stale bytes, refreshed non-object
root, foreign project, re-sealed qualified status, re-sealed RTL-link mismatch,
modified manifest-bound RTL identity, and missing-receipt fallback checks. No
external tools were launched. This receipt does not establish that the producer's
Icarus claim is true; it records the manifest-bound producer statement only.

## Typed-slot facts generic loader compatibility (2026-11-17)

The current Producer publication `typed-slot-facts-studio-publication-v2` was
opened through Studio's production `StudioWorkspaceLoader` using the EXT08
`--generic-workspace` probe. All 13 manifest artifacts were staged and matched
their declared lengths and SHA-256 pins; the default HWIR imported with
`StructuralOnly` trust. In a disposable copy, changing only the well-formed
manifest SHA for `hwir` caused a fail-closed `Artifact SHA-256 mismatch: hwir`.
This verifies generic contract compatibility and one stale-pin negative only.
At that point Studio did not yet provide a specialized typed-slot receipt projection.
The producer's claims remained unqualified; no RTL semantics, C#↔HWIR↔RTL
equivalence, proof or EDA execution was established.

## Typed-slot receipt projection (2026-11-17)

`TypedSlotFactsRunReceiptReader` accepts only the surveyed v2 profile: the exact
13 artifact IDs, kinds, paths, lengths and SHA-256 values. It caps receipt input
at 8 KiB, requires the fixed schema/status/scope and 12,002-vector, zero-reported-
error fields, and matches all five receipt output pins (MLIR, RTL, oracle
vectors, testbench and simulation log) to the current manifest and byte
inspections. The existing producer-receipt panel shows only those bounded
claims, the receipt digest and fixed qualification language. Receipt paths,
commands, source records, commit IDs and arbitrary tool-version strings are
omitted. Missing or mismatched receipts leave ordinary workspace loading
available and report the summary as unavailable.

The actual v2 publication passed the positive loader smoke. Altered receipt
bytes and a deliberately stale inspected RTL digest were both rejected. The
existing UX11 projection smoke checks disclosure, omission and stale/missing
states. This does **not** establish that the producer's Icarus simulation ran
or was trustworthy; Studio did not run Icarus. Status remains producer-reported,
`UNQUALIFIED / StructuralOnly / Formal NotRun`; no C#↔HWIR↔RTL, scheduler,
temporal or Golden equivalence or proof is claimed.
