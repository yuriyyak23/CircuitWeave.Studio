# Current Studio status · 2026-11-25

Studio is a Windows x64 UIv2 workbench for admitted hardware publications. Portable .NET 11 libraries read and project files. Core owns hardware production, HardwareBridge owns software provenance, and Golden ISE is a reference. Studio's physical and verification views retain those authority boundaries.

[Workspace admission](../architecture/FILE_PUBLICATION_AND_LAUNCH.md) · [Compatibility matrix](../architecture/FORMATS_AND_EVIDENCE.md) · [Provider capabilities](../architecture/PROVIDERS.md) · [Owner tasks](BLOCKERS.md) · [Document registry](documents.json)

## Revision baseline

| Repository | SHA and scope |
|---|---|
| Studio `master` | [`b92923b64adb9e1fcbefff15732ea8da68865853`](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/b92923b64adb9e1fcbefff15732ea8da68865853). Reviewed tracked documentation, entry point and routing, portable references, loader, tool hosts, profiles, sample and test drivers. |
| Core | [`66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c`](https://github.com/yuriyyak23/CircuitWeave/commit/66ffa4af96c3a8dbb1fb65f8cb8b31b1c3acae2c). CLI, visualization DTOs/export/publisher, source capture, target flow and producer test paths. |
| HB | [`d95ff907171fda783897d1a87febdc37f2bcce08`](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/d95ff907171fda783897d1a87febdc37f2bcce08). HardwareBridge HWIR and source-snapshot context plus integration boundary. |
| Golden ISE | [`6946ccab9d888f7dae0a4d8e18480f436138acd9`](https://github.com/yuriyyak23/HybridCPU-v2/commit/6946ccab9d888f7dae0a4d8e18480f436138acd9). AddWord source/launcher pin. |

Studio's baseline came from the exact Git tree and verified source blobs. The local worktree is partial. It started with clean status, an empty staged diff and no prior user edits in the materialized files. The producer reviews use tracked revisions. GitHub does not expose dirty local changes. All four inspected default branches were `master`. No tracked AGENTS.md was present in the reviewed trees. Studio’s CONTRIBUTING rules apply. No private local replay artifacts were used to characterize the current pair.

## UIv2

| Area | Current behavior and acceptance boundary |
|---|---|
| Overview, workspace and Sources | Explicit publication or recognized solution wrapper, recent selection, bounded workspace explorer and opt-in watch/reload. Captured source inventory, source preview, exact navigation and local input references have separate authority. |
| Import | Selection and import/template UX prepares local workspace data. Publications still go through the same loader. The wizard cannot admit arbitrary compiler input, assembly or raw receipt as a publication. |
| Bindings, HWIR and optimization | Bound declarations/locks, imported `StructuralOnly` graph, selected diagnostics/MLIR and layout. Built-in deterministic layout is available. Graphviz is a separate pinned action. |
| RTL and schematic | Bounded candidate HDL and supported netlist preview. Verible lint/format preview and Icarus compile-only require fresh admitted HDL and local approval. |
| Simulation / waveforms | Bounded VCD catalog, values, time range and retire observations. One-use GTKWave viewer handoff. No FST decoder, live CPU debug or replay authority in this route. |
| Comparison, Verification and Traceability | Pinned comparison inputs, candidate reports and observed events, graph/source origins when the exact relation is published. No independent Golden↔RTL equivalence based on similar names, matching values or report text. |
| Physical | Published report previews and prerequisite state. Explicit pinned WSL Yosys generic/HX synthesis and boardless nextpnr actions exist in code. Their outputs are local and unqualified. Physical publication lineage, board timing/PPA and signoff remain open. |
| Settings and native UX | The design system supplies theme/density, reduced motion, keyboard labels and layout projections. Native resize, dynamic DPI, Narrator/UIA, High Contrast, interactive launch and screenshot acceptance on this exact SHA require Windows evidence. |

## Verification

Commands are relative to the repository under test. Local host was Linux x86_64 with Git, `rg`, GitHub read access and Python 3 with `jsonschema`. `dotnet --list-sdks` failed at shell lookup (exit 127). No native provider or code selected by a manifest was executed.

| Status | Check, scope and evidence |
|---|---|
| PASS | GitHub exact revisions and Git tree/blob identities for materialized inputs. Studio branch/HEAD and clean initial index checked with `git status --short --branch`, `git rev-parse HEAD` and `git diff --cached --stat`. |
| PASS | Static Markdown/JSON and raw artifact pin checks. See the validation scope below. |
| FAIL | `python3 -m jsonschema -i samples/HybridCPU/studio.project.json schemas/project.v1.schema.json` returned exit 1 for the tracked `capturedSources` enum value. The DTO and runtime loader recognize that kind. The schema/fixture discrepancy is assigned to Studio in [owner tasks](BLOCKERS.md). |
| PARTIAL | Studio/Core project and command paths checked at the pinned trees. The historical Core PR #87 returned HTTP 404 for this connection. Current launch docs use the pinned `CircuitWeave.Cli` entry point instead. Both `CircuitWeave.Studio.slnx` and `CircuitWeave.Studio.WinUI.slnx` reference the absent legacy WinUI project. Use the Core and UIv2 solutions for their respective builds. |
| FAIL | Studio exact-head GitHub [UIv2 Windows workflow](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/45658761018) and [External tools no-EDA workflow](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/45658761239) returned `failure`. Job API step arrays were empty. Build/test stage and exit code are unavailable. |
| BLOCKED | `dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release` and `dotnet run --project tests/CircuitWeave.Studio.UIv2.ConsumerE2E.Smoke -c Release` each returned shell exit 127. Neither managed suite started. |
| BLOCKED | `dotnet run --project tests/CircuitWeave.Studio.WorkspaceSecurity.Smoke -c Release` and `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke -c Release` each returned shell exit 127. Runtime negative admission and per-tool fake-runner checks did not start. |
| BLOCKED | `dotnet run --project tests/CircuitWeave.Studio.SchemaContract.Smoke -c Release` and `dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke -c Release` each returned shell exit 127. |
| NOT RUN | Native profile validation (`ToolProviders.Smoke -- --validate-profile <absolute-profile>`), UIv2 Windows restore/build/launch, interactive QA and user screenshots. Exact SDK and eligible Windows/runtime profile are absent. No absolute local profile or credential was used. |
| NOT RUN | Core-to-Studio replay at exact pin, independent semantics, and native isolation qualification. A runnable producer-generated exact-pin publication and the execution environment are unavailable. Sample static verification covers its bytes only. |

Validation covers 649 relative links and heading anchors in 68 edited Markdown files, fence pairing, 175 registry records, three JSON Schema definitions, the wrapper shape and all ten raw sample artifact pins. Sample manifest raw SHA-256 is `9a611ceec0084cdd739f2b2fe9d6b5ebd4100b2d54f32fa9475911f12e452f9c`. Static negative controls cover wrong version, missing required member, raw receipt, missing path and mutated bytes. A static byte/schema test is distinct from `StudioWorkspaceLoader` and Windows runtime execution. [Owner acceptance criteria](BLOCKERS.md) cover the remaining positive and negative runs.

## Historical evidence

The [UIv2 launch checkpoint](../implementation/UIV2_LAUNCH_CHECKPOINT_2026-11-23.md), [Core Bridge replay](../implementation/CORE_BRIDGE_PROVENANCE_V7_2026-11-24.md), [source admission](../implementation/SOURCE_ADMISSION_CORE_DISPATCH_2026-11-24.md), [traceability replay](../implementation/TRACEABILITY_CORE_DISPATCH_REPLAY_2026-11-24.md), [physical contract gap](../implementation/STAGE8_PUBLICATION_CONTRACT_GAP_2026-11-24.md), [native physical recheck](../implementation/STAGE8_NATIVE_STATUS_RECHECK_2026-11-24.md) and [HDL boundary recheck](../implementation/STAGE8_HDL_BOUNDARY_RECHECK_2026-11-25.md) retain each result's context. Counts such as 20/20, 21/21 or 3/3 refer to their own working trees, profiles and inputs. Native observations, managed no-EDA contracts, candidate receipts and independently qualified evidence require separate acceptance. Machine-specific paths in the edited documentation are represented by placeholders.
