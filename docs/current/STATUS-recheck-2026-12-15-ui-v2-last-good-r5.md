# UIv2 last-good loader recheck r5 · 2026-12-15

## Revision and toolchain

Studio `.git/HEAD` resolves through `refs/heads/master` to `e2b6b54a6d8a35432be6cdf6edc608873ad8d2cb`. `git status --short` crashes on this host (exit `-1073741801`), so dirty inventory is `EvidenceUnavailable`; do not infer a clean worktree. `global.json` pins SDK `11.0.101` with roll-forward disabled.

## Ordinary UIv2 loader route

Replayed `tests/CircuitWeave.Studio.UIv2.Smoke` mode `--fresh-gethigh-r3-last-good` through the supported `ReadOnlyProjectGateway` and `StudioWorkspaceLoader` path. Input pins were rechecked before execution:

- `studio.project.json`: 989 B / SHA-256 `233c42fd734f7412676d99e14cc67ee0b1f69397a8d7c507f6eceee8b6907c65`.
- Candidate graph: 7,599 B / `7a5ca5e97d7c032f494e1fc945fca470d8439a997cb4001b49a1a87c1c9d7213`.
- Core candidate materialization receipt: 2,383 B / `33de0c8c31fdd59fa295feb3f6c10192bf8dc8d5985abe242f8d39951addbec6`.
- Loader receipt: 2,547 B / `3bb54b75a27a46b27a9b6f5e71cac3b7e6ae9bd992a7177d3cf72525d7d6e8d6`.

The 19 checks establish this exact candidate workspace as last-good, then confirm ordinary loader refusal on a mutated copy and explicit cancellation at the binding barrier preserve the same session, documents, bindings, accepted revision and freshness. The original source manifest, graph and receipt rehash unchanged. This is in-memory UIv2 session retention for a prior candidate publication; it is not evidence that UIv2 owns a durable pointer transaction or that Core publisher artifacts are RTL/semantically accepted. Native GUI remains `NotRun`.

Test source pins at execution: `tests/CircuitWeave.Studio.UIv2.Smoke/Program.cs`, 99,713 B / SHA-256 `5517b3634570e4e65d8a35be1fc45fcead23fba443f601ddd91b87eaea2a64f7`; `WorkspaceLoadCoordinatorSmoke.cs`, 48,348 B / `f40b1acc94017e23a52f1c5db610dbb4b60606bc12913bad957b14ba27811174`; project file, 17,706 B / `aed3ee89777c25e0dc9e40712c32dff045cd3da8f611485888ee367e76f30171`.

## Verification

SDK `11.0.101`; isolated MSBuild outputs and inputs under `TempEnv/goal-publisher-last-good-r5/`:

```powershell
$env:MSBUILD_PROJECT_EXTENSIONS_PATH = 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\goal-publisher-last-good-r5\obj'
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --configuration Release -p:BaseOutputPath='C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\goal-publisher-last-good-r5\bin\' -- --fresh-gethigh-r3-last-good 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\artifacts\csharp-hls\actual8080\20261211T025937615Z-8becdbf641654bb79180ffa9bec26827\candidateonly-gethigh-graph-only-r1\studio.project.json' 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\artifacts\csharp-hls\actual8080\20261211T025937615Z-8becdbf641654bb79180ffa9bec26827\loader-verifications\gethigh-graph-only-r1-consumer-e2e.json' 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\goal-publisher-last-good-r5\input-root'
# exit 0; Fresh GetHigh r3 last-good smoke passed: 19 checks
```

The first invocation used an already-created isolated input root and correctly refused the harness precondition; the successful rerun used the required new root `input-root`. Log: `TempEnv/goal-publisher-last-good-r5/run.log`, 2,088 B / SHA-256 `0c92d435455f0cf78ae5cf787efa165c3710954ac26d4dc08f10954de53da901`.

