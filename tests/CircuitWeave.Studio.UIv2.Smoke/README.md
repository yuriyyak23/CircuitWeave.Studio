# UIv2 non-WinUI smoke

## Fresh GetHigh r3 refusal/cancellation retention · 2026-12-11

The explicit `--fresh-gethigh-r3-last-good` mode verifies the fresh graph-only project inputs before loading them through `ReadOnlyProjectGateway`/`StudioWorkspaceLoader`. Its positive pins are:

- Studio `studio.project.json`: 989 B / SHA-256 `233c42fd734f7412676d99e14cc67ee0b1f69397a8d7c507f6eceee8b6907c65`.
- Candidate graph: 7,599 B / `7a5ca5e97d7c032f494e1fc945fca470d8439a997cb4001b49a1a87c1c9d7213`.
- Core CandidateOnly materialization receipt: 2,383 B / `33de0c8c31fdd59fa295feb3f6c10192bf8dc8d5985abe242f8d39951addbec6`.
- Existing positive-only Studio loader receipt: 2,547 B / `3bb54b75a27a46b27a9b6f5e71cac3b7e6ae9bd992a7177d3cf72525d7d6e8d6`.

The smoke establishes the exact fresh GetHigh graph as last-good, copies the project into an isolated input directory, then appends one byte to the copied graph while retaining its original manifest. The ordinary loader refuses the copied project on artifact size/SHA validation; the prior session, documents, bindings, accepted revision, and freshness remain identical. A second unmodified copy is loaded through the actual loader and paused at a binding barrier. Explicit cancellation before preparation completes returns `Cancelled` with no prepared replacement; the same exact last-good state remains accepted. The original manifest, graph, and Core receipt are rehashed at the end and remain unchanged. The harness rejects reparse points in every existing component of source, receipt, and isolation paths; it requires a new isolation root under Studio `TempEnv`, and verifies the copied manifest/artifacts remain contained. The test does not claim Core atomic publication, RTL, canonical HWIR, or a Studio producer transaction.

From the Studio repository root with its `global.json` SDK `11.0.101`, the targeted run was:

```powershell
$env:MSBUILD_PROJECT_EXTENSIONS_PATH = 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\gethigh-r3-lastgood-smoke-20261211-r4\obj'
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --configuration Release -p:BaseOutputPath='C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\gethigh-r3-lastgood-smoke-20261211-r4\bin\' -- --fresh-gethigh-r3-last-good 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\artifacts\csharp-hls\actual8080\20261211T025937615Z-8becdbf641654bb79180ffa9bec26827\candidateonly-gethigh-graph-only-r1\studio.project.json' 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\artifacts\csharp-hls\actual8080\20261211T025937615Z-8becdbf641654bb79180ffa9bec26827\loader-verifications\gethigh-graph-only-r1-consumer-e2e.json' 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\gethigh-r3-lastgood-smoke-20261211-r4\inputs' *> 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\gethigh-r3-lastgood-smoke-20261211-r4\run.log'
# Exit code: 0
```

The run passed 19 checks. [Log](../../TempEnv/gethigh-r3-lastgood-smoke-20261211-r4/run.log) is 9,261 B / SHA-256 `a6b14e7b40d513dcf82bc94ff44a5947a90a1f4635fa87dad668e3d1ff9da07c`; it includes 16 pre-existing nullable compiler warnings from the wider smoke project, followed by the targeted passes. `Program.cs` is 91,077 B / SHA-256 `0855b7386e8102634e9c7ea7336bbdcad0d7d21f671afb64bdd6eaabcb66508e`; `WorkspaceLoadCoordinatorSmoke.cs` is 48,348 B / SHA-256 `f40b1acc94017e23a52f1c5db610dbb4b60606bc12913bad957b14ba27811174`.

## Synthetic ALU ordinary import

Run the ordinary UIv2 project route against the tracked [SyntheticOnly ALU fixture](Fixtures/SyntheticAlu/studio.project.json). The smoke copies it into an isolated temporary package before import:

```powershell
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release -- --synthetic-alu-ordinary-import
```

This checks normal manifest loading, selected `module:synthetic_alu` graph and `StructuralOnly` trust, byte pins, digest refusal and in-memory last accepted state retention. The tracked HWIR fixture is byte-identical to the [Core artifact package](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-synthetic-alu-uiv2-r1/README.md). The default tracked-fixture [run receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-synthetic-alu-uiv2-r1/clean-fixture-verification/receipt.json) is 1,872 B / SHA-256 `887bf45b4d460bb751b236ff6aa3aba94c8203aef23e0df7c9119c98a7e5fde6`; the separate [explicit package-path receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-synthetic-alu-uiv2-r1/loader-verification/receipt.json) records the source package run. These diagnostic receipts make no actual 8080, RTL lineage, Core publication, qualification or native GUI claim.

## Historical `samples/ALU8080` r1/r2 import runs · 2026-12-13

Use the explicit ordinary-loader route:

```powershell
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --configuration Release --no-restore -- --synthetic-alu-ordinary-import samples/ALU8080/studio.project.json
```

On SDK `11.0.101`, Studio HEAD `1584231efccf106f040af6bbf18d06e8033fe166`, this passed 7 checks for `module:synthetic_selected_carry_alu`, selector, result, CY, AC, Z, S and P visibility, exact manifest pins, digest-mutation refusal and last accepted in-memory state retention. The source package and bounded [receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r1/receipt.json) record the exact input pins. Trust is `StructuralOnly`; the sample is SyntheticOnly/CandidateOnly and does not establish actual 8080 semantics, Source→RTL lineage, disk/pointer transaction, qualification or native GUI.

The r2 rerun additionally rehashed **every** declared project artifact, including the separately pinned SystemVerilog file, against both the manifest and loaded inspection. It exited `0` with 7 checks. Its [receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r2/receipt.json) and [run log](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r2/run.log) are retained as historical evidence.

## 2026-12-14 r3 experiment-manifest integrity

The current smoke validates all 12 entries in `samples/ALU8080/experiment-manifest.json`, including package-contained paths, exact lengths/SHA-256 and fixed `SyntheticOnly/CandidateOnly/NotAdmitted`, `Unmapped`, and `NotEstablished` statuses. It refuses a one-byte artifact mutation and status-promotion mutation, then continues through the ordinary loader import, digest refusal and last accepted in-memory state retention.

The focused command above exited `0` with 11 checks on SDK `11.0.101` (Studio HEAD `1584231efccf106f040af6bbf18d06e8033fe166`; Core HEAD `bc68c1a08ff6625ae040b4143662b3cd48b6c7d9`). The [r3 receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r3/receipt.json) is 880 B / SHA-256 `2512ee124052f8a8149a5771e927863adb7ed6c961602c76fdda1bc34c0d2af6`; its [log](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-u4-alu8080-sample-uiv2-r3/run.log) is 134 B / SHA-256 `f8cd325f51b42864218c21d9ddf1869e7d0aeaddf295192efd972ef080f38263`. The ancestor-directory symlink escape probe is implemented but explicitly `Skipped` because this host denied link creation. The Windows workflow restores the standalone smoke project and runs this exact sample after the UIv2 build; its clean-checkout result is pending. This remains a synthetic StructuralOnly consumer check, not Actual8080 import, publication, qualification, or RTL lineage.
