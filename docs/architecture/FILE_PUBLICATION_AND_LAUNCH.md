# Studio publication and launch

[Run history](../current/STATUS.md) · [Compatibility](FORMATS_AND_EVIDENCE.md) · [Windows build and launcher](../../README.md#build-and-launch)

## Selection and startup

`UIv2.Program` starts Reactor `Application.StudioRoot`. `StartupOptions` accepts one absolute `--project <path>` or positional path, with an optional absolute `--external-tools-profile <file.json>`. Quote paths containing spaces. With no CLI project, the workbench opens without a publication. A successful open can persist a recent path for explicit selection. The portable `StudioStartupProject.Resolve` helper implements CLI → existing `CIRCUITWEAVE_STUDIO_PROJECT` → last validated path for its callers. UIv2's entry point does not invoke that helper.

The profile override takes precedence over the saved profile hint. When neither is selected, the settings loader prefers the conventional user-local profile, then searches for a nearby `config/external-tools.local.json` hint. If neither exists it reports the conventional user-local path. It performs passive setup and validates local path and profile shape. UIv2 uses the passive Tool Center loader, which leaves a missing profile absent. The separate scaffolding API has its own callers. With malformed startup options, `Program` clears the explicit choices and surfaces the error. `StudioRoot` still performs passive saved/default profile initialization. Profile hints, parsed settings and approval have distinct lifetimes.

| File | Supported reader and content |
|---|---|
| `studio.project.json` | `StudioWorkspaceLoader.OpenAsync` admits a Core publication with a default HWIR artifact. |
| `.cwsolution` and `.cwproject` | UIv2 `StudioSolutionFile` reads/writes `cwstudio.solution/v1` JSON. It carries a `publication` reference, up to 32 C# solution/project input paths, up to 32 distinct supported `tabs` and an `activeTab` among them. Paths resolve relative to the settings file or from absolute local drive paths. The solution reader has a 256 KiB cap and refuses linked solution paths and unknown JSON members. The publication still goes through the same loader. C# inputs are references, with no build or execution implied. |
| C# input through Import / Export Hardware Sources | A passive solution or project inventory supports an `ExplicitFilesOnly` draft. The live producer route takes a selected supported SDK `.csproj`, TFM, configuration and typed semantic context. The wizard also accepts supported prepared Core captures or requests. |

The [Whole Intel 8080 CPU demonstration](../../samples/Actual8080/README.md) describes the clocked-transition SDK export, selected root, exact publication pins and separate Host boundaries. The normal CPU opener expects a reviewed workspace not present in the current Git tree; retained older CPU manifests can be inspected with their own identities. The downloadable RTL/physical archive is not a Studio publication.

## C# project to Core publication

1. UIv2 shows the selected project, TFM, configuration and typed semantic context. The context carries the Core profile and root intent. Passive inventory can help the operator choose inputs and records only explicitly captured files.
2. `CSharpHlsBuildCoordinator` delegates project evaluation to pinned Core `capture-project` after one-use approval. ToolProviders leases the bounded input and SDK closure, stages output on WSL ext4 and checks the returned capture identity. Supported evaluated inputs carry the `ProjectEvaluated` scope.
3. If the exact capture requires generator observations, Studio prompts for separate one-use route approval. The pinned route handles supported dependency-first graph nodes and attaches signed generated output or a signed zero-output observation. Studio validates receipt v2 against the capture, graph order, per-node identities and capture SHA chain. A required missing route or unattested generation is refused with `CWHLS1017`.
4. Core constructs the versioned request from the capture and semantic context. Studio shows the frozen request preview and obtains producer approval. The producer host validates request, runtime and receipt bindings, then UIv2 opens the resulting manifest through `StudioRoot` → `ReadOnlyProjectGateway` → `StudioWorkspaceLoader`. Refusal or cancellation preserves the last admitted workspace.
5. Project Overview exposes published roots and refusal reasons. Sources, HWIR and SystemVerilog use admitted artifacts. Exact endpoints require validated publication joins. A root with RTL can still have `Unmapped` navigation or lack the target package required for publication-bound Physical Design.

The 2026-11-29 [live ToolProviders record](../technical-debt/TODO.md) covers a single-root SDK capture and an analyzer-bearing two-node ProjectReference graph through signed observation, request v10, Core production and the normal loader. Earlier [prepared-publication UIv2 replay](../implementation/GENERAL_CSHARP_HLS_IMPORT_2026-11-28.md) covers inspection and root switching. Native project-button acceptance and a reproducible runtime distribution remain open. The [artifact and evidence guide](FORMATS_AND_EVIDENCE.md#run-evidence-and-retention) explains how to read references to retained outputs.

## Admission and session lifetime

1. Capture one bounded `studio.project.json` pointer (4 MiB). Parse its version and project/artifact identities. Validate artifact path containment and reject aliases including case or separator collisions.
2. Capture all declared artifact bytes in a private temporary root. The caps are 32 MiB per artifact and 128 MiB aggregate. Where every artifact carries digest and length, use `StudioSecureArtifactReader` on Windows x64 or Linux x64 and fail closed when the required platform primitives are unavailable. The compatibility branch copies and hashes bytes with bounded reads and compares any declared pins. Missing pins reduce authority and block operations that need exact identity.
3. Compare declared SHA-256 and size with captured raw bytes. Import the default `HardwareIr` as `hwir/v0.1`. Check optional sidecars against their applicable schema, cardinality and identity rules. An unsupported mandatory schema, missing referenced file, stale digest, an invalid default HWIR or an ambiguous mandatory identity refuses the load. An invalid optional preview can be withheld with a diagnostic. An invalid source inventory can leave structural inspection available with source joins unavailable.
4. Publish the in-memory read-only session only after admission. Cancellation propagates and the temporary capture is cleaned up on a best-effort basis. A refusal creates no new workspace, tool action or evidence projection. Existing sessions retain their admitted snapshot. Reload/watcher logic handles stale state and revalidation. It does not repair or republish artifacts.
5. UIv2 projects session data. A provider action is a separate explicit operation. It rechecks its own current workspace, artifact and runtime pins. A changed live source file does not update the captured publication. A changed artifact can block an action even when the old inspection remains visible.

The producer publishes its pointer last. Bounded hashing, path checks and handle checks have a narrower guarantee than OS-atomic capture of an adversarially changing directory. See [security and UI](SECURITY_AND_UI.md).
