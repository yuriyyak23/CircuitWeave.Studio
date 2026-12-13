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

Run the ordinary UIv2 project route against the pinned SyntheticOnly ALU package (Core artifacts, shared workspace path):

```powershell
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj -c Release -- --synthetic-alu-ordinary-import C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\csharp-hls\studio-import\20261213-synthetic-alu-uiv2-r1\studio.project.json
```

This checks normal manifest loading, selected `module:synthetic_alu` graph and `StructuralOnly` trust, byte pins, digest refusal and in-memory last accepted state retention. The [package notes and pins](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-synthetic-alu-uiv2-r1/README.md) and [run receipt](../../../CircuitWeave-main/artifacts/csharp-hls/studio-import/20261213-synthetic-alu-uiv2-r1/loader-verification/receipt.json) are cross-repository diagnostic artifacts. They make no actual 8080, RTL lineage, publication, qualification or native GUI claim.