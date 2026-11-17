# Open a real Golden HybridCPU-v2 AddWord HWIR publication

## Captured working-tree alternative

The partial word dispatcher can be published and opened with:

```cmd
Run-HybridCpu-Working-WordDispatch.cmd "C:\Users\Yuriy\Desktop\CircuitWeave-main" "C:\Users\Yuriy\Desktop\HybridCPU ISE" "%TEMP%\cw-word-dispatch" --publish-only
Run-CircuitWeave-Studio.cmd "%TEMP%\cw-word-dispatch\studio.project.json"
```

This candidate includes `Compute`'s ADDW, SUBW and MULW branches only. Its
`supported` output is false for every other opcode; the fallback `result` is
not a claim about full `Compute`. The publisher includes HWIR, MLIR, source map
and unqualified source inventory, with no RTL or independent proof.

The same bounded path also publishes `MultiplyWord` and `SignExtendWord` as
`scalar_mulw`. With the sibling directories and Git on PATH, run:

```cmd
Run-HybridCpu-Working-MultiplyWord.cmd "C:\Users\Yuriy\Desktop\CircuitWeave-main" "C:\Users\Yuriy\Desktop\HybridCPU ISE" "%TEMP%\cw-working-multiplyword" --publish-only
Run-CircuitWeave-Studio.cmd "%TEMP%\cw-working-multiplyword\studio.project.json"
```

The launcher publishes HWIR and MLIR. A separate Windows CIRCT/Icarus finite-vector
run may be produced with the producer's `tests/CircuitWeave.P14.Cli/WindowsGoldenRtlSmoke.ps1`
using `-Operation MultiplyWord`; its pinned tool paths and other required arguments
are declared in the script. To import that run, pass its new output directory as
`--candidate-run` to `studio publish-working-multiplyword`, together with the same
absolute inputs used by the launcher. The receipt is unattested and neither the
launcher nor Studio promotes this result to verified RTL.

The launcher uses the v3 source capture and project graph together with the v4
source index. The producer rechecks the root project hash and the listed source
and reference-project bytes before publication. It also checks observed MSBuild
imports from six independent project evaluations against
`eng/hybridcpu-debug-msbuild-import-graph-v1.json` and embeds the listing in the
source inventory. Complete property propagation and evaluation completeness
remain unqualified. Studio labels this as a
producer-reported check, not current freshness, complete MSBuild evaluation, or
hardware verification. Historical captures without a root-project hash remain
readable but do not report that check.

When the semantic report contains output from the explicitly selected SDK JSON
generator, the publication includes its UTF-8 generated texts and their reported
generator/hint identities. Studio checks their hashes and shows generated partial
declarations separately from disk files. This does not qualify all project
generators or generated hardware.

Before publication the source-index projection passes through the HardwareBridge
HWIR path for bounded identity, declaration and member consistency checks. Its
summary is labelled source-only and unqualified; it does not imply that the
inventory was independently recompiled, that every active generator is included,
or that Processor hardware has been elaborated.

An explicit `--candidate-run <absolute-run-directory>` on the working AddWord or SubWord
producer command can import a Windows smoke run's RTL and VCD after matching
the receipt's MLIR and payload hashes. The receipt is stored as unattested
`candidateRunProvenance`; the producer does not rerun the tools or promote
verification. Older Studio versions may reject this additive artifact kind.

The pinned Golden launcher below still requires its exact Git object. For the
local sibling directories `CircuitWeave-main` and `HybridCPU ISE`, use
`Run-HybridCpu-Working-AddWord.cmd` to publish the previously captured Debug
working bytes, extended source metadata inventory and observed dependency index and open Studio.
The producer checks the dependency index against the pinned semantic report;
the edges remain incomplete source observations, not hardware connectivity.
This is a different provenance: HEAD is base
context and does not imply a clean working tree. The launcher refuses stale
captured inputs and opens Studio only after successful publication. For a
publication-only run with explicit paths:

```cmd
Run-HybridCpu-Working-AddWord.cmd "C:\Users\Yuriy\Desktop\CircuitWeave-main" "C:\Users\Yuriy\Desktop\HybridCPU ISE" "%TEMP%\cw-working-addword" --publish-only
```

Git and .NET must be discoverable on PATH. The source inventory remains
unqualified, and the published scalar candidate has no RTL or independent proof.

This integration is **source-derived, not a full CPU implementation or verified RTL**. A screenshot with "DEMO · NOT EXTRACTED" means no real `studio.project.json` was loaded. Studio is a file-only consumer; it cannot turn a conceptual HybridCPU-v2 graph, a HardwareBridge diagnostic sidecar, or a `candidate-*.json` file directly into published RTL.

## Quick start on Windows

Requirements: Windows x64, the repository's pinned .NET 11 SDK; trusted local Git checkouts of `CircuitWeave-Studio`, `CircuitWeave`, and `HybridCPU-v2`; and the **producer command** `studio publish-addword` from [CircuitWeave producer PR #87](https://github.com/yuriyyak23/CircuitWeave/pull/87) (or its merged equivalent). The Golden repo must contain Git object `6946ccab9d888f7dae0a4d8e18480f436138acd9`. This process neither downloads source nor executes untrusted assembly files.

If the repositories are siblings of Studio, from the Studio root run or double-click:

```cmd
Run-HybridCpu-AddWord.cmd
```

For independent checkout locations and an existing or new explicit output directory:

```cmd
Run-HybridCpu-AddWord.cmd "D:\\source\\CircuitWeave" "D:\\source\\HybridCPU-v2" "D:\\out\\cwstudio-addword"
```

The `.cmd` launcher checks Git and .NET, obtains the **exact pinned Golden Git blob** from the given local checkout (not the current edited file or an unpinned latest branch), writes one temporary source file, and invokes the existing CircuitWeave CLI. That CLI independently validates the Git blob/source SHA-256 and proposed binding manifest, compiles the pinned `AddWord` + `SignExtendWord` AST subset through Roslyn, checks the HWIR semantic digest and publishes a versioned, immutable Studio snapshot. The script removes the temporary source and launches Studio **only after a fresh successful publication**; failure preserves old snapshots without opening them.

The default publication is under `%LOCALAPPDATA%\CircuitWeaveStudio\HybridCpuAddWord\` (or `%TEMP%` fallback). The manifest is `studio.project.json`; the real file contents are in `snapshots/<sha256>/`. CLI output states both the actual source/preview digests and `publicationStatus: blocked`. No simulator, CIRCT, EDA or native compiled Golden assembly is invoked.

## Launching Studio again

After the Studio loader validates a published project, it stores **only its absolute manifest path** in `%LOCALAPPDATA%\CircuitWeaveStudio\last-validated-project.txt`. Future double-click/F5 starts prefer an existing explicitly supplied CLI path, then the environment variable, then that remembered last-validated path. There is **no directory recursion or arbitrary project guessing**.

```cmd
Run-CircuitWeave-Studio.cmd "D:\\out\\cwstudio-addword\\studio.project.json"
```

Alternatively set `CIRCUITWEAVE_STUDIO_PROJECT` to an **absolute** path, or launch the WinUI app with `--project "D:\\out\\cwstudio-addword\\studio.project.json"`. The packaged CMD launch accepts the simple positional argument shown above. If no real manifest exists, Studio shows a **No published project loaded** onboarding page, not synthetic CPU lanes or mock RTL. Browse/Open is also available. A missing or malformed manifest is refused by the existing secure bounded `StudioWorkspaceLoader`, and no stale/incomplete snapshot is silently promoted.

## Expected result

| Tab | Real data now | Explicit limitation |
|---|---|---|
| Architecture | Actual scalar AddWord HWIR module and port/node topology | Not a complete 8-lane HybridCPU |
| HWIR Graph | Source-derived AddWord operations and connections where exporter exposes them | Structural inspection only |
| Source Map | Actual Golden source origin and partial graph association | No qualified RTL signal mapping |
| Verification/Diagnostics | Published producer stages and SHA-256 checks | `blocked`, NotRun; no proof |
| SystemVerilog / Waveforms | None until separately published by CircuitWeave | No generated RTL/VCD is invented |
| CPU Inspector | Only actual imported module inventory | No fabricated SMT contexts, lanes or live state |

A **HardwareBridge** in `HybridCPU-Compilers` is only diagnostic source/PE/PDB/Golden observations. It does **not** by itself generate CPU-wide HWIR, RTL or waveforms, and Studio cannot read it as a `studio.project.json`. Full HybridCPU-v2 hardware visualization requires independent CircuitWeave compiler coverage, CIRCT native backend artifacts and separately qualified verification/trace transport.

## Checks and failure modes

On a .NET 11 host:

```sh
dotnet run --project tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke/CircuitWeave.Studio.Smoke.csproj -c Release
```

The producer test runs the pinned Golden fixture through actual compilation/publication, checks no forged SV/VCD, hashes and replay. Studio model tests exercise CLI/env/recent path priority and the no-demo/missing manifest behavior. Windows WinUI CI must compile separately. In the ChatGPT execution environment `dotnet` is **not installed**, so local compilation and desktop-launch checks were **NOT RUN**; GitHub CI statuses must be checked before merging either PR.
