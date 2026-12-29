# CircuitWeave Studio

**Windows engineering workbench for C# hardware compilation, architecture exploration and evidence-aware design review — WinUI 3 + experimental Reactor.**

CircuitWeave Studio is the desktop companion to [CircuitWeave Core](https://github.com/yuriyyak23/CircuitWeave). UIv2 is the supported desktop entry point. It brings source/project preparation, explicitly approved compiler requests, saved architecture variants, HWIR, SystemVerilog, simulation, verification and physical design evidence into one workspace.

Core owns semantic analysis, executable Behavioral IR (BIR), architecture synthesis, scheduling, HWIR, RTL and publication. [HardwareBridge](https://github.com/yuriyyak23/HybridCPU-Compilers/tree/master/Compilers/HybridCPU_Compiler/HardwareBridge) supplies compiler provenance and persistent capture/stage retention for applicable routes. [HybridCPU-v2](https://github.com/yuriyyak23/HybridCPU-v2) provides the Golden ISE reference for specific scenarios.

> **Development status.** UIv2 exposes bounded C# HLS workflows, scheduled and RAM/FSM exploration, structural/ranked/temporal candidates and exact staged publication for supported routes. Ordinary Local Standard and ExtendedLocal have documented integrated attempts; packed CPU publication, resumed execution, independent verification and physical acceptance remain separate work. [Current status](docs/current/STATUS.md) · [Open gates](docs/current/BLOCKERS.md)

> **Whole Intel 8080 CPU:** C# → HWIR → SystemVerilog → SKY130 HD mapped netlist → externally routed layout. [Download the RTL and physical artifact](whole8080-sky130-rtl.zip) or [read the demonstration](#whole-cpu-intel-8080-demonstration). Candidate only, not qualified silicon.

UIv2 opens publications through `StudioWorkspaceLoader`. The admitted snapshot and Design Catalog supply the engineering views. Source, HWIR and RTL navigation uses exact endpoints when the publisher supplies them and the loader validates them. Candidate results retain their original scope; independent verification, target qualification and physical signoff each require separate evidence.

<img width="1426" height="746" alt="CircuitWeave Studio workspace screenshot" src="https://github.com/user-attachments/assets/9940c8d5-f4fb-4957-b516-8f86bd7cc3dc" />

whole8080-sky130-rtl.zip rtl SKY130 intel 8080 from C# model
<img width="400" height="400" alt="image" src="https://github.com/user-attachments/assets/5d70ecc0-81f5-4664-b195-a19a3e9e2294" />

## Architecture 4.0 engineering workflow

Studio implements the consumer side of the [shared Architecture 4.0 strategy](https://github.com/yuriyyak23/CircuitWeave/blob/master/docs/roadmap/unified-refactoring/STRATEGY_V4.md): one admitted source/semantic identity, multiple physical implementations and a persistent engineering workspace. Studio requests Core services and compares their published results; it does not duplicate semantic analysis, scheduling or hardware synthesis.

| Capability | Current scope |
|---|---|
| Project workflow | Source drafts, explicit request/capture approvals, pinned producer execution and ordinary publication admission. |
| Compiler stages | Stage-only requests, dependency keys and checkpoint export/resume; scheduled timing and retained schedule inspection. |
| Architecture variants | Same-profile scheduled variant discovery, comparison and switching; bounded RAM dedicated/shared/multi-cycle and explicit ADD/MUL capacity selections. |
| RAM architecture evidence | Typed allocation, channel-pool, loop-bound and execution-map readers; structural counts and bounded transaction timing. |
| Persistent RAM workspace | Saved `.cw-ram` packages with request/receipt, publication and optional pinned BIR; reopening and comparison through normal workspace admission. |
| Evidence handling | Candidate scope, artifact identities, request/policy binding, explicit external-tool approval and separately scoped verification. |

The staged RAM route uses the selected HWIR checkpoint and separate publication approval. Saved variants bind the manifest, artifacts and the exact plan. Authoritative reopen requires a live HardwareBridge pin. Open integration work includes cross-profile comparison, retained-stage recovery, packed Host publication and independently accepted evidence. [Roadmap](src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md)

### Project boundaries

```mermaid
flowchart TD
    Input["C# project or captured input"] --> Studio["Studio UIv2"]
    Studio -->|"Explicit capture and build request"| Core["Core: BIR, architecture, scheduling, HWIR, RTL"]
    HB["HardwareBridge provenance"] -.->|"Where required"| Core
    Core -->|"Versioned candidate / publication"| Loader["Studio publication loader"]
    Loader --> Catalog["Design Catalog / saved variants"]
    Catalog --> Views["S01–S08 engineering views"]
    Studio -->|"Explicit approved action"| Tools["Pinned external tools"]
    Golden["HybridCPU Golden ISE"] -.->|"Reference in selected workflows"| Studio
```

| Component | Responsibility |
|---|---|
| **Studio** | Windows workbench, local draft preparation, explicit orchestration and approvals, publication admission, navigation and presentation. |
| **CircuitWeave Core** | Supported capture and admission, executable BIR, physical architecture and schedule selection, HWIR/RTL production, compiler stages and publication. |
| **HardwareBridge** | Compiler-input closure and provenance, content-addressed capture and stage retention for applicable routes; ordinary supported Core capture does not universally require HardwareBridge. |
| **SDK / Host services** | Typed Core operations exposed by supported CLI/Host contracts; HardwareBridge capture and Studio Integration/ToolProviders adapters remain in their owning repositories. No standalone SDK distribution is implied. |
| **External tools** | Separately configured capabilities such as diagnostics, simulation and physical experiments; availability depends on the specific provider and pins. |
| **Golden ISE / independent verification** | Reference or verification for explicitly defined scenarios; neither is inferred from visual similarity or a successful tool exit. |

The arrows describe ownership and data flow, not a claim that every input supports every stage. See [interface and dependency rules](docs/architecture/INTERFACES.md) and the [compatibility and evidence matrix](docs/architecture/FORMATS_AND_EVIDENCE.md).

### From source to an inspectable result

```mermaid
flowchart TD
    Source["Select project or explicit sources"] --> Choice{"Choose workflow"}
    Choice --> Draft["Local source draft"]
    Choice --> Capture["Approved capture and Core request"]
    Capture --> Production["Core admission and production"]
    Production --> Publication["Versioned publication"]
    Publication --> Admission["Studio validates and loads snapshot"]
    Admission --> Inspect["Inspect available artifacts"]
    Inspect --> Experiment["Optional approved tool experiment"]
```

A draft is a bounded local source selection, not evidence that hardware was admitted or RTL was generated. The Core route needs the supported request, runtime identities and approvals described in [publication and launch](docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication). If capture, generators, producer or publication admission cannot satisfy their prerequisites, the corresponding step remains blocked. Loading an existing publication can be useful independently of producing a new one.

### Eight engineering stages (UIv2)

| Stage | What an engineer can inspect | Boundary |
|---|---|---|
| S01 — C# Sources | Project/source inventory, drafts, documents, symbols and source locations. | Exact source-to-hardware navigation requires validated producer endpoints. |
| S02 — Bindings & IP | Binding metadata, hardware intent, RAM banks and resource evidence when published. | Intent is not hardware legality or IP qualification. |
| S03 — HWIR | Structural graphs, scheduled assignments, available logical-to-physical lineage and RAM allocation/control evidence. | Structure and lineage alone do not establish behavioral equivalence. |
| S04 — Optimization | Supported scheduled/RAM architecture choices, saved variant discovery, comparison and checkpoint reuse. | Structural metrics and declared timing are not measured PPA; full cross-profile DSE is not established. |
| S05 — SystemVerilog | Published RTL, lexical module markers and available schematic/netlist views. | A lexical top hint is not an independently verified top or design closure. |
| S06 — Simulation | Available VCD, timing observations, imported reports and selected approved tool handoffs. | A sample waveform does not prove equivalence. |
| S07 — Verification | Published provenance, validated mappings and scoped evidence. | Verification requires independent evidence bound to exact inputs and claims. |
| S08 — Physical Design | Report previews and explicit bounded WSL synthesis, place-and-route or timing experiments for supported profiles. | Sample results may be `CompletedUnqualified` / `Unmapped`; target qualification and signoff are separate. |

For the precise list of enabled commands, identity checks and prerequisites, use the [provider matrix](docs/architecture/PROVIDERS.md). Views can have partial or absent content depending on the loaded publication. Immutable optimization pass journals, simulation receipts, canonical whole-CPU Source→RTL lineage and physical evidence require producer-bound artifacts; preview mappings or similar names cannot fill missing lineage.

<table width="100%">

  <tr>

<td><img width="1426" height="746" alt="image" src="https://github.com/user-attachments/assets/419333c2-4109-49ee-99d4-c9b65e63c6a6" /></td>
<td><img width="1426" height="795" alt="image" src="https://github.com/user-attachments/assets/bc851e26-4e8a-4a53-8e5c-9e10ba3d410d" /></td>
<td><img width="1426" height="795" alt="image" src="https://github.com/user-attachments/assets/48a15152-c8d2-4724-b661-d67cbb240439" /></td>

 </tr>

  <tr>

<td><img width="1426" height="856" alt="image" src="https://github.com/user-attachments/assets/138210ff-d0d4-420e-90dc-336c2d015d7c" /></td>
<td><img width="1920" height="1032" alt="image" src="https://github.com/user-attachments/assets/5bfb2cc6-db20-4fda-a3d5-bb20cbaa6343" /></td>
<td><img width="1920" height="1032" alt="image" src="https://github.com/user-attachments/assets/7ee82e61-3e1f-4a81-bed9-1394716001f7" /></td>
  </tr>
</table>

Screenshots illustrate the workspace; they are not acceptance evidence.

## Run modes, acceptance and evidence

[ADR-0031](https://github.com/yuriyyak23/CircuitWeave/blob/master/docs/adr/ADR-0031-optional-qualification.md) separates requested mode (Prototype, Engineering or Qualification) from evidence profile (Standard, ExtendedLocal or StrictIndependent). Ordinary Local Standard and ExtendedLocal have historical live applied-run/v2 acceptance with exact pins. StrictIndependent requires its own approved providers and evidence; unavailable mandatory providers refuse without silent downgrade. UI settings or capability discovery alone do not authorize a run.

The Host, not Studio, controls compiler-input capture, execution scope and store admission. Studio validates independently pinned request/result context, manifest and artifact identities before accepting a new workspace state. Cancellation, stale/conflicting results and reader refusal preserve the last accepted session; uncertain acknowledgement uses reconciliation rather than an automatic second commit. The broader retained-stage and post-restart recovery paths remain open. CandidateOnly/reader acceptance is not independent equivalence or qualification.

## Getting started and installation

Start with the [installation and setup manual](docs/manuals/INSTALLATION.md). It covers the Windows x64 prerequisites, exact SDK, checkout and launch, WSL 2 setup, external-tool installation, local profile and troubleshooting. The [manuals index](docs/manuals/README.md) links to the detailed provider and publication guides.

| What you want to do | What to prepare |
|---|---|
| Launch UIv2 and inspect a publication | Windows x64, .NET SDK 11.0.101 and compatible WinUI build tooling. External EDA tools and WSL are not required for passive inspection. |
| Install optional external tools | Python 3.12+, network access and the [installer](CircuitWeave_External_Tools_Install/README.md). Inspect the plan before explicitly installing a profile. A broad selection may need **about 20 GB** as a planning estimate, plus space for WSL, caches, extraction and outputs; actual consumption varies. |
| Run supported WSL physical experiments | WSL 2 and a suitable Ubuntu environment, plus the action-specific pinned Linux runtime, collateral and isolation prerequisites in the [provider matrix](docs/architecture/PROVIDERS.md#stage-8-wsl-experiments). |
| Capture a C# project and request Core HLS | Separately configured Core producer, capture/SDK/generator route locks, trusted key and host-budget prerequisites. See [C# project to publication](docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md#c-project-to-core-publication) and [current blockers](docs/current/BLOCKERS.md). |

Installing a tool does not register or authorize it in Studio. Review the [local profile setup](docs/architecture/EXTERNAL_TOOL_SETUP.md), Tool Center diagnostics and the action's explicit approval and evidence requirements. Some installer catalog entries are source-only, manual or platform-dependent; the installer does not establish RTL correctness or physical signoff.

## Build and launch

Install the exact stable .NET SDK **11.0.101** from [global.json](global.json). The SDK pin disables roll-forward and prerelease. For IDE builds targeting `net11.0`, use Visual Studio 2026 **18.12 or later**; `dotnet` CLI uses MSBuild bundled with the pinned SDK. Visual Studio 2022's MSBuild 17.14 cannot resolve this SDK and reports `NETSDK1141`. UIv2 targets `net11.0-windows10.0.22621.0` with a declared minimum platform version of `10.0.19041.0`. It uses Microsoft.UI.Reactor **0.1.0-preview.19** and Windows App SDK **2.7.2** in an unpackaged `win-x64` configuration with the Windows App SDK self-contained.

From the repository root, build and exercise the portable libraries with the [Core solution](CircuitWeave.Studio.Core.slnx):

```sh
dotnet restore CircuitWeave.Studio.Core.slnx
dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
```

On Windows x64, use the [UIv2 solution](CircuitWeave.Studio.UIv2.slnx) with Visual Studio 2026 18.12+ or the `dotnet` CLI. In Visual Studio, select the UIv2 startup project and x64 configuration. The separate `CircuitWeave.Studio.WinUI` project is outside this build guidance.

```powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx -p:Platform=x64
dotnet build CircuitWeave.Studio.UIv2.slnx --no-restore -c Release -p:Platform=x64
```

From CMD at the repository root, use [the launcher](Run-CircuitWeave-Studio.cmd). Substitute absolute paths for the example paths.

```cmd
Run-CircuitWeave-Studio.cmd
Run-CircuitWeave-Studio.cmd --project "C:\work\publication\studio.project.json"
Run-CircuitWeave-Studio.cmd --project "C:\work\project.cwsolution" --external-tools-profile "C:\work\external-tools.local.json"
```

The launcher uses Debug/x64 and forwards arguments to UIv2. With no project argument the workbench opens without a publication. Open a publication or Studio solution from the workbench, or explicitly select a recent entry. The optional tool profile establishes local settings. External actions require their own prerequisites and approval. See [publication and launch](docs/architecture/FILE_PUBLICATION_AND_LAUNCH.md) and [external tool setup](docs/architecture/EXTERNAL_TOOL_SETUP.md).

## Workflows

| Workflow | Entry and scope |
|---|---|
| Inspect the Whole Intel 8080 CPU | Use the [Actual8080 guide](samples/Actual8080/README.md) to inspect a pinned CPU workspace or download the [RTL and routed-layout archive](whole8080-sky130-rtl.zip). |
| Browse C# Sources | The read-only source workspace provides project and symbol views, a resizable outline, document tabs, literal search and line navigation. Published source identity and mappings stay attached to their admitted snapshot. Local inputs and draft files carry the corresponding local scope. |
| Export a local C# draft | Use **File → Import C# Solution / Project (draft)** or **Project → Export Hardware Sources (draft)** to select local inputs and export a bounded source set to a separate directory. The draft has `ExplicitFilesOnly` scope. It carries advisory dependency observations and its own manifest. |
| Request Core C# HLS | In the same wizard, **Build from Core request** accepts a versioned request and **Capture project and build Core C# HLS** evaluates a supported selected `.csproj` with configured pinned runtimes. Project capture, a required generator route and producer execution use scoped one-use approvals. The versioned context supplies semantic roots, hardware intent and companions. On successful production, UIv2 admits the publication through the ordinary loader. Prepared-capture inspection and a fresh wizard replay have separate acceptance records. |
| Explore architecture variants | Use the supported Core request/stage workflow for scheduled or bounded RAM/FSM variants. Inspect published timing, allocation and resource evidence in S02–S04; save and reopen compatible variants using the ordinary workspace path. RAM capacity selection is bounded by the producer's admitted profile. |
| Reopen a retained result | Open saved RAM packages or accepted scheduled publications with their trusted recovery context. Revalidation binds the selected manifest, design, artifacts and checkpoint before workspace commit; a Recent path alone is not evidence. |
| Inspect RTL and prepare Physical Design | The read-only SystemVerilog workspace provides a lexical marker explorer and paged preview. An eligible module marker can send an editable top hint to Physical Design. The handoff checks the active session and exact RTL artifact identity. The hint is lexical, and synthesis remains a separate explicit action. |
| Run a Physical Design experiment | Supported pinned WSL profiles expose bounded Yosys, boardless nextpnr, SKY130 HD mapping and OpenROAD/OpenSTA experiments. Active operations display indeterminate progress with artifact and top context and offer cancellation when available. Cleanup may continue after cancellation is requested. Sample output is `CompletedUnqualified` / `Unmapped`. A project-qualified physical result requires a publication-bound top and target, constraints and libraries, physical lineage and independent checks appropriate to the claim. |

See the [C# HLS implementation and replay record](docs/implementation/GENERAL_CSHARP_HLS_IMPORT_2026-11-28.md), the [artifact and evidence matrix](docs/architecture/FORMATS_AND_EVIDENCE.md) and the [provider matrix](docs/architecture/PROVIDERS.md) for exact scope and prerequisites.

## Whole CPU Intel 8080 demonstration

[**Download the Whole 8080 SKY130 RTL and routed-layout archive**](whole8080-sky130-rtl.zip) · [CPU sample and reproduction guide](samples/Actual8080/README.md)

The demonstration compiles the complete **clocked CPU transition** from C# into synthesizable SystemVerilog, not a single arithmetic operation. The hardware root is [`ClockedCpuExecute.Tick`](samples/Actual8080/source/emu8080.Core/ClockedCpuExecute.cs); the managed `Cpu.Step` and clocked software runner are separate reference paths. Memory, I/O and interrupt inputs are modeled at the CPU boundary; the result is a CPU core, not a complete computer/SoC or a pin-compatible reproduction of the original chip.

| Result | Recorded evidence |
|---|---|
| C# input | 12 captured source files; SDK `ExplicitFilesOnly` export on 2026-12-25 |
| HWIR / SystemVerilog | One selected top, `actual8080_clocked_execute`; 329,275-byte RTL in the archive; structural Yosys check and SDK reader acceptance recorded |
| SKY130 HD mapping | 3,374 initial mapped instances; 21,705.818 µm² cell area |
| External OpenROAD experiment, 2026-12-26 | 330 × 330 µm die; detailed routing completed, 0 reported final routing violations; routed DEF and layout PNG included |
| Timing observation | 20 ns target clock (50 MHz); reported worst slack +5.13 ns, critical path 14.75 ns; estimated global-routing parasitics, ideal clock, pre-CTS |
| Semantic checks | 256 opcode bytes in source dispatch; historical four-way evidence covers 81/256 distinct bytes and 3,110 retirement observations; not a fresh equivalence verdict for the archived RTL |

The downloadable archive contains the exact generated `rtl/transition.sv`, SKY130-mapped Verilog, physical flow scripts, inventory and log, routed DEF and rendered layout. Its RTL SHA-256 is `cf706eef82cb7c150c68c455f5890290eccfbdc64f3f301a3211077745fe5336`, matching the latest recorded SDK export. See the [archive inventory and limitations](samples/Actual8080/README.md#sky130-hd-physical-artifact).

The [SDK export](samples/Actual8080/Export-Actual8080-Sdk.ps1) drives the Core CLI with captured C# bytes and separate structural and reader checks. The [whole-CPU opener](samples/Actual8080/Open-Actual8080-WholeCpuSdk.ps1) checks its selected workspace and source pins. The reviewed 2026-12-25 workspace referenced by that opener is not included in this Git checkout; obtain the reviewed bundle or regenerate and review the export before using the default launch command. Earlier [retained SDK workspaces](samples/Actual8080/candidate-projects/Actual8080WholeCpuSdkCurrent/README.md) are independently inspectable historical snapshots, not replacements for the latest workspace.

**Evidence boundary:** `CandidateOnly / StructuralOnly`. The external routed artifact is real recorded physical-design output, but it is not an admitted S08 report, independent CPU equivalence, trusted Host publication or ASIC signoff. The current built-in Studio OpenROAD experiment has a packed-root gate and an undersized fixed floorplan for this design. CTS, extracted-parasitic timing, foundry DRC/LVS and target qualification have not been established. [Opcode coverage](samples/Actual8080/cpu-opcode-coverage.md) · [Bus contract](samples/Actual8080/cpu-bus-contract.md) · [Development handoff](samples/Actual8080/handoff-actual8080.md).

## Repository guide

| Path | Contents |
|---|---|
| [src](src) | UIv2 and portable Studio projects for contracts, loading, presentation, source navigation, traces and tool providers. |
| [tests](tests) | Portable smoke, contract and integration checks, plus Windows UIv2 test projects. |
| [samples](samples) | Whole Intel 8080 CPU sources, export scripts and retained candidate workspaces; other fixtures are retained for engineering regression. |
| [whole8080-sky130-rtl.zip](whole8080-sky130-rtl.zip) | Generated Whole CPU RTL, mapped Verilog and external SKY130 routed artifact. |
| [schemas](schemas) | Versioned project and artifact schema definitions. |
| [config](config) | Example local configuration; machine-specific tool profiles are separate. |
| [eng](eng) | Engineering scripts, including external-tool profile generation and checks. |
| [CircuitWeave_External_Tools_Install](CircuitWeave_External_Tools_Install) | Optional installer, profiles, lock and inventories for external tools. |
| [docs](docs) | Manuals, current status, architecture, whitebook, roadmap and decisions. |

## Test and contribution guidance

The portable smoke command in [Build and launch](#build-and-launch) exercises a subset of the repository. A Windows UIv2 build, interactive UI acceptance, external-tool execution and independent verification are different checks; passing one does not establish the others. For the applicable test matrix and trust rules, start with [CONTRIBUTING.md](CONTRIBUTING.md), [current status](docs/current/STATUS.md) and [open tasks](docs/current/BLOCKERS.md). Record the exact revision, command, environment and result when reporting validation.

## Evidence and documentation

Large logs, proofs, captured inputs and tool outputs may be retained outside Git because of their size. The checked-in notes and retained fixtures record the applicable scope, revisions, input and artifact digests, commands and outcomes where available. A documented result with unavailable bytes is a recorded observation. Reproduce it or obtain the pinned artifacts before claiming independent replay. A candidate publication, a tool experiment, a Windows UI check and independent verification each cover different acceptance criteria.

- [Core RepairPlan](https://github.com/yuriyyak23/CircuitWeave/tree/master/docs/roadmap/RepairPlan) and [separate QualificationTrustPlan](https://github.com/yuriyyak23/CircuitWeave/tree/master/docs/roadmap/QualificationTrustPlan)
- [Current status and verification](docs/current/STATUS.md) and [open owner tasks](docs/current/BLOCKERS.md)
- [Whitebook](docs/whitebook/README.md), [project interfaces](docs/architecture/INTERFACES.md) and [security model](docs/architecture/SECURITY_AND_UI.md)
- [UIv2 modernization](src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md), [eight-stage strategy](src/CircuitWeave.Studio.UIv2/docs/strategy/README.md) and [architecture decisions](docs/adr/README.md)
- [Source and license policy](docs/sources/README.md), [contributing](CONTRIBUTING.md) and [GPL-3.0 license](LICENSE)
