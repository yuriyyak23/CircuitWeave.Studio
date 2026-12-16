# UIv2 — объединённый план рефакторинга v2: стабилизация и функциональная приёмка

**Обновлено:** 2026-12-11. **Статус:** активный план исполнения; это не ADR и не утверждение о приёмке. UI-STATE-01–07 и consumer-first policy reader относятся только к своим закреплённым ревизиям. UIv2 сохраняет requested-mode preference v2; smoke `1,446 checks` (exit 0; SHA `eea3660c…e6b4aa`) и v1 LegacyStrict/Invalid behavior — исторические implementation receipts, не доказательства текущего producer route. Порядок исполнения задают [08](08_EXECUTION_AND_ACCEPTANCE.md) и [09](09_TRACEABILITY.md); этот README — обзор, не второй backlog. Старые CI/audit baselines ниже ограничены их исходными SHA.

## Текущая очередь и параллельная работа

Текущий U2 checkpoint — GetValue run [`20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f`](../../../../../CircuitWeave-main/artifacts/csharp-hls/runs/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/run-manifest.json): изолированные offline restore и Release `net11.0` AppContainer build прошли (0/0); same-build Csc capture содержит 9 совпавших source rows, 176 references и 10 analyzer roots. Roslyn `CandidateOnly` выбрал exact owned `emu8080.Core.Utils.GetValue(System.Byte,System.Byte):System.UInt16`. Новый same-run S0 exited 0: exact request/Csc bindings, byte and wrong-SHA refusals, 65,536 byte-pair oracle/DLL comparisons, shape/mutation/CS0266, CandidatePayloadV1 reproduction and Prototype revalidation прошли ([log](../../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/getvalue-verification-r3/s0-semantic-replay.log), 1,296 B / `4e6a0df16d8b6be04c6ba2193ed013c69b7186521eaead074d0583cdd61398a8`). Verifier `Refused(HWI0301)` is on CandidateOnly candidate encoding with `materialized=NotRequested`; canonical HWIR remains `NotRun`. Это не свежая Studio publication: source pin остаётся caller-candidate, `sourceRevision=NotEstablished`, dependency closure `NotEstablished` (`sdkClosureComplete=false`), generated-output `DiagnosticOnly/NotAdmitted` (0 files), callback/accepted-zero-output `NotEstablished`, strict request/companions не установлены; canonical HWIR, RTL, publication и Studio loader `NotRun`, Source→RTL `Unmapped`. Актуальные локальные ревизии для этого checkpoint: Studio `013997d715c7aa1988b9c682d9fe60f5e468433a`, Core `7f20307526277c5b54236ef70d57ca4325e6b751`, HardwareBridge `30a230584249baeb53481a320b131bedbc1901c3`; все три рабочих дерева dirty, поэтому прежние commit anchors ниже не описывают весь текущий checkout. Подробные pins — в [Actual8080 README](../../../../samples/Actual8080/README.md) и [general import plan](../../../../docs/roadmap/general-csharp-hls-import/README.md#fresh-8080-u2-csc-capture--2026-12-11--candidateonly).

Отдельное prior-run GetHigh evidence сохраняется без переиспользования receipts: run `20261211T025937615Z-8becdbf641654bb79180ffa9bec26827` прошёл CandidateOnly S0; его graph-only проект открылся штатным non-WinUI loader (18/18, exit 0, `StructuralOnly`, без RTL). Отдельный workspace-state smoke на этой копии прошёл 19 checks, но проверяет только in-memory состояние. Это не Studio publication текущего GetValue run и не Core producer publication. Точные прежние pins и ограничения указаны в [Actual8080 README](../../../../samples/Actual8080/README.md), [Studio STATUS](../../../../docs/current/STATUS.md) и [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md). Native GUI gate остаётся `NotRun`; physical design остаётся `Blocked / NotRun` до точных Yosys/OpenROAD runtime pins. Реестр [08](08_EXECUTION_AND_ACCEPTANCE.md) остаётся единственным backlog.

## Основания и область действия

- [Первоначальный план](../unified-refactoring/README.md), [его реестр](../unified-refactoring/07_EXECUTION_AND_ACCEPTANCE.md), [traceability](../unified-refactoring/08_TRACEABILITY.md), [D-001–D-010](../../DECISIONS.md), [Security](../SECURITY.md), [native acceptance](../strategy/ACCEPTANCE.md).
- [Core unified roadmap](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/roadmap/unified-refactoring/README.md), [Core packages](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md), [semantic slices](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [ADR-0023](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/adr/ADR-0023-validation-modes.md), [Core STATUS](https://github.com/yuriyyak23/CircuitWeave/blob/e3958ca8d0deda7795e03826d3f6b97d008b8b5d/docs/current/STATUS.md), [HB STATUS](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/7dbae8a4f4798d31eff3224038de9abe684b58da/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [HB compatibility](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/7dbae8a4f4798d31eff3224038de9abe684b58da/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/compatibility.json).
- [Baseline и выводы аудита](00_BASELINE_AND_FINDINGS.md), [Studio STATUS](../../../../docs/current/STATUS.md), [BLOCKERS](../../../../docs/current/BLOCKERS.md).

Текущая очередь — только [08_EXECUTION_AND_ACCEPTANCE](08_EXECUTION_AND_ACCEPTANCE.md), [09_TRACEABILITY](09_TRACEABILITY.md) — её evidence map. v1 сохраняет исходные требования; не дублировать её пакеты и исторические CI receipts в активных статусных абзацах. Ссылки на Core/HB выше — commit anchors на HEAD, сверенные 2026-12-07; в обоих деревьях есть незакоммиченные изменения, поэтому anchors не включают весь локальный evidence. Для статуса использовать локальные [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md), [HB STATUS](../../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), этот репозиторный [Studio STATUS](../../../../docs/current/STATUS.md) и [BLOCKERS](../../../../docs/current/BLOCKERS.md). Ссылки на аудит и baseline фиксируют только их исходные revisions. Существующие strategy/migration, P0–P10, EXT и общий Core roadmap остаются нормативными для своих областей.

## Historical 8080 checkpoint · 2026-12-07 · superseded

Run `20261207T103735363Z-ec2ba5d8c053464fb4f501bc2b1fa153` was captured on Core `e3958ca8` and reported incomplete generator crosswalk plus strict `CWHLS1017`. It is not the current 8080 run; exact prior scope and pins remain in [09_TRACEABILITY](09_TRACEABILITY.md#current-8080-handoff-and-artifact-status--2026-12-07) and [Core STATUS](../../../../../CircuitWeave-main/docs/current/STATUS.md#latest-isolated-8080-diagnostic-run-with-sdk-declaration-observation--2026-12-07). Use the 2026-12-11 current checkpoint above for current state.

## Целевые результаты

| Поток | Результат | Выход |
|---|---|---|
| R0 / U0–U1 | Здоровая база | Восстановлены CI и происхождение sample/release, инвентарь завершён |
| R1 / U1–U3 | Безопасное состояние и lifecycle | Реальная приёмка отказа, отмены, закрытия, изоляции и cleanup |
| R2 / U1–U3 | Production Prototype | Согласованный policy contract, fresh 8080 → HWIR → RTL → штатный loader → Windows UI |
| R3 / U4–U6 | Семантика и восемь стадий | Реальные typed projections, intent и точная навигация |
| R4 / U1–U7 | IDE и производительность | Проверяемые UX, доступность, bounds и измерения |
| R5 / U7 | Engineering / DSE | Frozen replay, сопоставимые варианты, actual schedule/metrics |
| R6 / U8 | Qualification | Независимые доказательства конкретной области и FPGA/ASIC target gates |

R — локальные потоки исполнения, не новые фазы Core. R0 и R1 идут параллельно с R2 по владельцам. R3/R4 развиваются на уже допущенных данных, не ждут всех R2/R5/R6. Нельзя задерживать первый P до полного Q, DSE или всех шести моделей исполнения. Нельзя запускать новый маршрут без применимых security/semantic/lifecycle gates. R6 может квалифицировать узкий поддержанный срез независимо от других. Blocked не равно Accepted и не является основанием закрывать весь план.

## Документы

| Файл | Содержание |
|---|---|
| [00_BASELINE_AND_FINDINGS](00_BASELINE_AND_FINDINGS.md) | Проверенный baseline и AUD-01–07 |
| [01_STABILIZATION](01_STABILIZATION.md) | CI, sample, packaging и полный аудит |
| [02_STATE_AND_LIFECYCLE](02_STATE_AND_LIFECYCLE.md) | Остаток UI-STATE/UI-TOOL/UI-LIFE, native shutdown |
| [03_POLICY_AND_PROTOTYPE](03_POLICY_AND_PROTOTYPE.md) | P/E/Q, paired contract, fresh 8080 |
| [04_HLS_STAGES_01_04](04_HLS_STAGES_01_04.md) | Sources, intent, HWIR, schedule |
| [05_HLS_STAGES_05_08](05_HLS_STAGES_05_08.md) | RTL, simulation, verification, physical |
| [06_UX_PERFORMANCE](06_UX_PERFORMANCE.md) | Native IDE и измерения |
| [07_ENGINEERING_DSE_QUALIFICATION](07_ENGINEERING_DSE_QUALIFICATION.md) | Replay, DSE и qualification |
| [08_EXECUTION_AND_ACCEPTANCE](08_EXECUTION_AND_ACCEPTANCE.md) | Пакеты, DAG, критерии, исполнение |
| [09_TRACEABILITY](09_TRACEABILITY.md) | Все 22 исходных UI-ID, AUD и receipts |
| [11_PARALLEL_EXECUTION](11_PARALLEL_EXECUTION.md) | Актуальный checkpoint, ownership, параллельные slices, gates и handoffs |
| [10_EXTERNAL_AUDIT_REVIEW](10_EXTERNAL_AUDIT_REVIEW.md) | Проверенный внешний аудит A-01–16, обновлённые CI facts, crosswalk существующих задач |

## Инварианты

Сохранять WinUI 3 / Reactor / .NET 11, DesignSystem и D-001–D-010. HardwareBridge получает факты; Core владеет семантикой, policy resolver, scheduling, HWIR/RTL; независимые владельцы — доказательствами; Integration/ToolProviders — допуском и изоляцией; UI — draft, requests, orchestration, presentation. StudioWorkspaceLoader остаётся единственной точкой допуска публикаций. Не создавать альтернативный compiler/loader/runner/verifier/registry. Не менять Golden или принятые bytes, не переподписывать артефакты ради PASS, не ослаблять проверку, не включать unbound routes, не запускать инструменты при просмотре. Legacy strict не называть Qualification. Не переносить PASS между SHA/host/scope. Прямой commit в master, merge без разрешения, изменения чужих репозиториев и защиты веток не входят в этот план.

## Влияние внешнего архитектурного обзора · рекомендация, не ADR

Обзор предлагает развивать семантическую композиционность через общий typed Behavioral IR, CFG/SSA, effects/fault semantics и общие backend primitives, а обобщаемость измерять закреплёнными source-shape, composition, refusal/mutation и независимыми benchmark проверками. Это Core-owned roadmap work; UIv2 не становится вторым frontend, compiler или admission authority. Не выводить compiler capability из наличия страницы/preview и не трактовать один benchmark RTL как завершение semantic profile.

Для Studio это означает draft hardware intent и requests, import версионированных Core результатов, навигацию по закреплённым source origins и presentation фактически объявленных semantic/effect/time projections. Studio не реконструирует смысл из синтаксиса C# и не владеет решением о strict admission. Эта роль и предложенные acceptance gates остаются на review соответствующих Core/Studio contract owners; CandidateOnly и strict границы не объединяются, а любой новый consumer projection проходит существующий версионный и paired-reader процесс.

Studio-facing crosswalk по §§5–18, ownership, точности отображаемых evidence и границам acceptance поддерживается в [general C# HLS import plan](../../../../docs/roadmap/general-csharp-hls-import/README.md#crosswalk-to-studio-owned-work). Он уточняет существующие U4–U8 и reader acceptance; это не новый backlog и не утверждение о принятой реализации.

Свежий GetValue run теперь имеет фактический same-build Csc input capture и CandidateOnly Roslyn selection точного owned symbol. SDK dependency closure остаётся `NotEstablished` (`sdkClosureComplete=false`); analyzer crosswalk refused, generated-output `DiagnosticOnly/NotAdmitted` без файлов, callback/accepted-zero-output `NotEstablished`. Strict request/companions не установлены; canonical HWIR, RTL, publication и loader `NotRun`, Source→RTL `Unmapped`. Полные pins и handoff — в [general import plan](../../../../docs/roadmap/general-csharp-hls-import/README.md#fresh-8080-u2-csc-capture--2026-12-11--candidateonly); prior run-specific loader receipts остаются в собственной области действия.

Для будущего чтения таких evidence UIv2 должен показывать отдельными полями точную декларацию и pinned run, semantic domain, mode, canonical HWIR digest, validator/preview/RTL digests, independent-verification scope и source-to-endpoint lineage. Эквивалентные исходные формы связываются с собственными pins/run; одинаковый сырой graph hash не требуется без принятого normal form. Неизвестная обязательная версия, несовпадение requested/effective mode, неверный размер/SHA, typed refusal или отмена не должны заменять last accepted workspace. Это предлагаемые acceptance criteria, а не утверждение о наличии реализации или approval владельцев; подробный Studio crosswalk находится в [general C# HLS import plan](../../../../docs/roadmap/general-csharp-hls-import/README.md).

## Fresh GetValue r3 consumer workspace retention · 2026-12-11

The separate non-WinUI workspace-state smoke passed 48 checks on SDK `11.0.101` (exit 0): it accepted the pinned fresh GetValue r3 project, refused a mutated graph copy, and cancelled at the binding barrier while preserving accepted session/documents/bindings/revision/freshness. The bounded receipt is [GetValue-r3 workspace retention](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/TempEnv/GetValue-r3-workspace-retention-20261211-r1/receipt.json>), 1,501 B / SHA-256 `B16548E7FB3D189BD9C5A19FE1B4812177E3C364E7D536E02AAC8A82FEB1AC8E`.

This is an in-memory consumer check. Core atomic publication, Studio disk/pointer last-good transaction and native GUI remain `NotRun`; the product remains `CandidateOnly` / `StructuralOnly`, strict validation `Refused(HWI0301)`, canonical HWIR `NotRun`, Source→RTL `Unmapped`. Core owns source-shape/composition/generalization acceptance; Studio checks versioned loading, evidence fidelity and retention behavior without reinterpreting C# or granting semantic admission.

The exercised `StudioWorkspaceLoader.OpenAsync` route [creates a temporary `cwstudio-readonly-*` root](../../../CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs#L57) and [deletes it on completion](../../../CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs#L1503). `AcceptedWorkspaceState` provides [in-memory `TryAccept`](../../State/AcceptedWorkspaceState.cs#L32) and [`TryRetainAfterUnprepared`](../../State/AcceptedWorkspaceState.cs#L90). The tested r3 consumer route has no connected durable pointer/commit API; this is a missing route API, not a failed durable-transaction test. Owner: Studio UIv2 workspace-persistence owner. Retry the r3 failure/cancel last-good check after the durable API and ordinary-loader contract exist, comparing the exact prior pointer and published bytes. Keep this separate from the Core publisher's provenance gate.


Текущие strict probes r3 завершились отказом: `request-from-capture` против capture SHA-256 `5bf0611945e290d12cb63179ba2be313f896f38e1166d5d3397b71718e2a19ae` — exit 2 `CWHLS1017`, request не записан (analyzer inputs требуют generated sources или signed zero-output attestation); [receipt](../../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/getvalue-verification-r3/strict-request-r1/observation.json), SHA-256 `57407008dbda0c247a01c1a72abdf9255b0c241ebb419f403df7d768ba85e70f`. Отдельный `bind-companion` завершился exit 2 `CWHLS1017`, output не записан, normalized companion digest `NotEstablished`; [receipt](../../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261211T123149282Z-98eb9a1c3b044d849bd0dabd57046b0f/getvalue-verification-r3/bind-companion-r1/observation.json), 1,521 B / SHA-256 `25d5cd727febe0e2d4804f8a6619594e337c3a021d07a81fea320b793120d43b`. Оба текущих strict probe — `Refused(CWHLS1017)`, а не `NotRun`; typed-intent/companions acceptance остаётся `NotEstablished`. Canonical HWIR, RTL, publication и fresh loader остаются `NotRun`; Source→RTL — `Unmapped`.


## CW-AUD-49 packed reset contract · 2026-12-16

The ToolProviders smoke fixture uses a 16-bit shared v1 `resetBits` value for its two 16-bit fields (`packedWidth` is 32): the shared reset length must equal each field width. `registerControls` is optional for v1, so absent/null is valid. `resetBits` remains a required constructor argument despite its nullable CLR type; omission rejects under `RespectRequiredConstructorParameters`. Explicit null is accepted only for v2/v3 with complete per-register controls; v2/v3 refuse missing/null controls. The smoke source includes v1 missing/null/wrong-length reset refusals and v2/v3 missing/null controls and per-register width refusals.

This source correction is not a test result. Current Studio ref `a1a2fca45357f18506cbb8feb1722dfb3092d21d` build/runtime verification remains `NotRun` because Git/.NET cannot start under system resource pressure. Earlier cross-project receipts use historical refs and do not verify this local HEAD. `Studio.WinUI` remains outside scope.

## Проверка 2026-12-16

UIv2 smoke на 40fed7c подтвердил loader (19), handoff accept/refusal/cancel, run-policy compatibility (60) и workspace load coordinator (54), exit 0. Подробности и ссылки на логи находятся в [STATUS](../../../../docs/current/STATUS.md). Проверка отдельной копии GetHigh не устанавливает новую квалификацию Actual8080 или Source→RTL.