# 00 — Исходная точка и замечания аудита

[README](README.md) · [реестр](08_EXECUTION_AND_ACCEPTANCE.md) · [traceability](09_TRACEABILITY.md).

## Проверенная удалённая база

| Проект | SHA master |
|---|---|
| Studio | [aabf3a15aee6fe1f6211cf2b94606d1410917ff8](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/aabf3a15aee6fe1f6211cf2b94606d1410917ff8) |
| Core | [2e8ad11dd5da64380ad74dac7f3bc09433c13fcf](https://github.com/yuriyyak23/CircuitWeave/commit/2e8ad11dd5da64380ad74dac7f3bc09433c13fcf) |
| HB | [93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e](https://github.com/yuriyyak23/HybridCPU-Compilers/commit/93c0f6b5a3aa0f0f685e56fc1ecd2817b73b261e) |

Повторная проверка перед подготовкой v2: открытых PR/Issues Studio не найдено; каталог v2 отсутствует. От PR #116 (655141e69df7b2a86ea590e54eccb8f39463f55c) до базы — 23 commits, 71 changed files по [compare](https://github.com/yuriyyak23/CircuitWeave.Studio/compare/655141e69df7b2a86ea590e54eccb8f39463f55c...aabf3a15aee6fe1f6211cf2b94606d1410917ff8). Локальные dirty state, runtime, native UI и hardware tests не проверялись. Это целевой review ключевых компонентов и CI, не exhaustive review каждого файла.

| Принятый срез | PR | Результат |
|---|---|---|
| UI-STATE-01 | [117](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/117) | exact gate token, Icarus disposal |
| UI-STATE-02 | [118](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/118) | typed ticket, reference/revision, delivery guards |
| UI-STATE-03 | [119](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/119) | AcceptedWorkspaceState, atomic commit |
| UI-STATE-04 | [120](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/120) | WorkspaceLoadCoordinator, preparation/delivery |
| UI-STATE-05 | [121](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/121) | physical lane, cleanup quarantine |
| UI-STATE-06 | [122](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/122) | shared instrument lifecycle and window drain |
| UI-STATE-07 | [123](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/123) | owned root/dialog operations and viewer jobs |
| UI-MODE-01 / UI-COMPAT-01 | [124](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/124) | reader/typed pair/refusal only |

Не повторять эти срезы с нуля. Сохранять [AcceptedWorkspaceState](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/State/AcceptedWorkspaceState.cs), [WorkspaceLoadCoordinator](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/Services/WorkspaceLoadCoordinator.cs), [ReadOnlyProjectGateway](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs), [OperationLane](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/State/PhysicalOperationLane.cs), [OwnedOperationGroup](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/State/OwnedOperationGroup.cs).

## Наблюдавшиеся CI

[Windows run 47587712982 / job 145886566185](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47587712982/job/145886566185) — exact Studio SHA выше: Release x64 PASS; UI-STATE-03 21, -04 27, -05 34, -06 27, -07 17, UI-MODE/COMPAT 48 = **174 checks PASS**. Viewer handoff и source export draft также PASS. Full pure smoke FAIL: Artifact byte length differs from manifest (HybridCPU sample). WorkspaceReload, WorkspaceSecurity, Studio.Smoke и ConsumerE2E skipped.

[External no-EDA run 47587713099 / job 145886566905](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47587713099/job/145886566905) — тот же SHA: build, ToolProviders fake/negative и EXT11 PASS; EXT15 FAIL CS2001 missing eng/packaging/ReleasePackage.cs; subsequent pure/consumer skipped. Оба workflow завершились failure. Изолированные тесты не доказывают полный consumer или native run.

## Реестр замечаний

| ID | Приоритет | Установленный факт / риск | Закрытие |
|---|---|---|---|
| AUD-01 | P0 | [HybridCPU manifest](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/samples/HybridCPU/studio.project.json): CSharpSample/sample-source-inventory.json 1537 declared / 1496 Git bytes; sample-captured-sources.json 522 / 513. CI refusal. CRLF/LF гипотеза, не доказанное происхождение | V2-CI-01 |
| AUD-02 | P0 | [EXT15 project](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/tests/CircuitWeave.Studio.EXT15.Release/CircuitWeave.Studio.EXT15.Release.csproj) references missing eng/packaging/ReleasePackage.cs; CS2001 | V2-CI-02 |
| AUD-03 | P1 | [v1 inventory](../unified-refactoring/00_ARCHITECTURE.md) неполный, StudioRoot 2367 lines (сам размер не дефект), нет requirement→receipt | V2-AUD-01, V2-ACCEPT-01 |
| AUD-04 | P1 | Accepted state выделен, но draft/run/accepted/presentation не полностью разделены; actual policy context не интегрирован | V2-STATE-02, V2-MODE-02 |
| AUD-05 | P1 | [OpenAsync](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs#L1000-L1122) on refusal SetStale(workspace != null), before commit invalidates tools/watcher. Static risk of changing unrelated retained workspace, native repro NotRun | V2-STATE-01 |
| AUD-06 | P1 | [ProjectLoadGate](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/Services/ProjectLoadGate.cs) and OperationLane call CTS.Cancel directly; throwing registered callback can interrupt cleanup. Static risk, not observed runtime failure | V2-LIFE-01 |
| AUD-07 | P1 | [OnClosing](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs#L1955-L2026) drains tracked owners; native picker/approval/import/producer/viewer, child pages and dispatcher refusal/forced close not fully accepted | V2-LIFE-02, V2-LIFE-03, V2-NATIVE-01 |

Additional gaps at this audited baseline: Core ADR-0023 Proposed; actual CLI CWHLS2010 refuses new route, no atomic policy binding or paired handshake. Studio reader limits 64 KiB/depth 8/256 chars/128 rows vs Core 1 MiB/depth 16 and different row/string limits (recheck before changing). Core current confined restore known-folder failure, HB import pins and capture approval; fresh 8080 NotRun. Existing retained and synthetic examples are not fresh P. Source→RTL signed v3 lineage remains Unmapped without exact independent evidence. Clean-host deployment, cgroup/Windows isolation, provenance gaps and signing custody remain per [BLOCKERS](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/aabf3a15aee6fe1f6211cf2b94606d1410917ff8/docs/current/BLOCKERS.md). Existing stage viewers are real but do not cover all v1 semantic/UX/DSE requirements.

**Current reader-limit recheck · 2026-12-06:** the historical Core/Studio limit mismatch above is closed for current Core, universal HardwareBridge and Studio non-WinUI readers. All three now exercise byte-identical P/E/Q fixtures with shared 64 KiB, depth 8, trimmed-string 256-character and 128-row bounds; see [current Studio status](../../../../docs/current/STATUS.md) for commands and evidence hashes. ADR-0023 remains Proposed, production policy binding/handshake and E/Q execution are still `NotRun`, hosted CI is `NotRun`, and the normative schema plus full boundary/mutation/version matrix remain open. The original observation and exact old-revision citations stay historical in [external review A-10](10_EXTERNAL_AUDIT_REVIEW.md).

No finding is silently closed by this document. The reader-limit baseline finding is explicitly updated above; all other historical findings retain their exact revision and scope, and current v2 package states are maintained in [execution and acceptance](08_EXECUTION_AND_ACCEPTANCE.md) and [traceability](09_TRACEABILITY.md).
