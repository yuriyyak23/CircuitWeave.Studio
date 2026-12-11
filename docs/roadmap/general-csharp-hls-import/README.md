# Общий импорт C# HLS в CircuitWeave Studio

## Текущий свежий 8080 кандидат · 2026-12-11

Свежий Core run [`20261211T025937615Z-8becdbf641654bb79180ffa9bec26827`](../../../../CircuitWeave-main/artifacts/csharp-hls/runs/20261211T025937615Z-8becdbf641654bb79180ffa9bec26827/run-manifest.json) закрепляет source snapshot SHA-256 `66988f2a678119c513af14c995aa9c569d77fc5916e46e06c0eaba0a08400805` и выбирает точный owned symbol `emu8080.Core.Utils.GetHigh(System.UInt16):System.Byte` (не перегрузку с `System.Int32`). Свежая S0 проверка прошла для этого capture и request; [материализация CandidateOnly graph](../../../../CircuitWeave-main/artifacts/csharp-hls/candidate-outputs/20261211T025937615Z-8becdbf641654bb79180ffa9bec26827/candidate-materialization-receipt.json) закрепляет graph 7,599 B / SHA-256 `7a5ca5e97d7c032f494e1fc945fca470d8439a997cb4001b49a1a87c1c9d7213` и sidecar 1,031 B / `7c73e3ef2b73615bd9605e42efd94827b2cdadc9f72fb7374929994b9799ba90`. S0 log и точные Core capture, request, handoff и source pins указаны в [Core STATUS](../../../../CircuitWeave-main/docs/current/STATUS.md).

Отдельный graph-only проект [Studio](../../../artifacts/csharp-hls/actual8080/20261211T025937615Z-8becdbf641654bb79180ffa9bec26827/candidateonly-gethigh-graph-only-r1/studio.project.json) (989 B / SHA-256 `233c42fd734f7412676d99e14cc67ee0b1f69397a8d7c507f6eceee8b6907c65`) прошёл положительный smoke обычного non-WinUI loader на SDK `11.0.101` (18/18 checks, exit 0) с результатом `StructuralOnly`. [Loader receipt](../../../artifacts/csharp-hls/actual8080/20261211T025937615Z-8becdbf641654bb79180ffa9bec26827/loader-verifications/gethigh-graph-only-r1-consumer-e2e.json) (2,547 B / SHA-256 `3bb54b75a27a46b27a9b6f5e71cac3b7e6ae9bd992a7177d3cf72525d7d6e8d6`) закрепляет свежий graph и Core CandidateOnly materialization receipt и сообщает ноль RTL artifacts. Этот 18-check receipt доказывает только read-only load и сам не испытывает refusal/cancellation. Отдельный targeted non-WinUI UIv2 workspace-state smoke затем прошёл 19 checks: повреждённая копия graph отказана, а cancellation валидной копии на binding barrier до commit сохранила exact accepted session, documents, bindings, revision и freshness. Исходные inputs остались byte-identical; [log](../../../TempEnv/gethigh-r3-lastgood-smoke-20261211-r4/run.log) — 9,261 B / SHA-256 `a6b14e7b40d513dcf82bc94ff44a5947a90a1f4635fa87dad668e3d1ff9da07c`; [команда и pins](../../../tests/CircuitWeave.Studio.UIv2.Smoke/README.md). Эта проверка подтверждает только in-memory consumer workspace state, не Studio disk/pointer transaction и не Core publisher.

Свежие `request-from-capture` и `bind-companion` probes вернули `CWHLS1017` на ProjectEvaluated SDK capture schema v7 с typed GetHigh context, до binding к отдельному фактическому Csc capture и до Core-normalized companion snapshot check. Request не создан, companion binding `NotEstablished`; это не доказательство Csc-bound refusal. Core владеет атомарной producer публикацией (sources/inventory, HWIR, RTL candidate, manifest и bounded receipt); Studio-owned workspace transaction — отдельная граница consumer session и не заменяет Core publisher receipt. Первоначальный positive loader receipt сохраняет собственные `targetedRefusal=NotRun` и `targetedCancellation=NotRun`; отдельный consumer workspace-state результат описан выше. Core atomic publication и native GUI gate остаются `NotRun`; RTL — `NotRun`, Source→RTL — `Unmapped`. Strict HWIR validation отказал `HWI0301`; `canonicalHwir=NotRun`, `sourceRevision=NotEstablished`, qualification остаётся `CandidateOnly`, `sdkClosureComplete=false`. Это не producer admission, Qualification или source-to-RTL proof. Дополнительные pins и receipt materialization приведены в [Studio STATUS](../../current/STATUS.md#fresh-gethigh-s0-replay--core-only-candidateonly-evidence--2026-12-11).

Отдельный GetLow маршрут из run `20261211T013142016Z-906f243406f241928666f7b71c2d6182` остаётся собственным историческим CandidateOnly evidence: его RTL/loader проверки не относятся к GetHigh и не подтверждают GetHigh RTL или lineage. Исторический EvidenceOnly `current.json` и другие receipts не переименовываются в свежие. Physical design остаётся `Blocked / NotRun` до восстановления точных Yosys/OpenROAD runtime pins; см. [Actual8080 runtime status](../../../samples/Actual8080/README.md#physical-design-runtime-status--2026-12-11).

## Исторический 8080 checkpoint · 2026-12-10 · Core b107

Core run `20261210T221615475Z-5692af86d0554ea5a906c0834368103f` на Core HEAD `b107118` выбрал тот же exact owned symbol; S0 replay прошёл по полному домену. Prototype lowerer выдал MLIR 517 B / SHA-256 `da2f1f92e79855f96f194a711fcae869c16e034762d3e24fb6ec62a9d5ae27f0`. Закреплённый изолированный ToolBridge выдал RTL 263 B / `04d821940c7e5cdcd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`; pinned Icarus/VVP проверили 65,536 значений, `PASS-GETLOW-65536`. Проект [`GetLowPostB107`](../../../samples/Actual8080/candidate-projects/GetLowPostB107/README.md) и связанные receipts относятся только к этому run и не заменяют более свежий run выше.

## Исторические checkpoints

## Historical r6 StudioWorkspaceLoader handoff · 2026-12-10 · CandidateOnly

Run `20261210T104320612Z-11974b5b76ed4eefb81b54796458deaa` has a non-WinUI sample bundle at [`Intel8080-r6-candidate`](../../samples/HybridCPU/Intel8080-r6-candidate/README.md). Its ordinary `StudioWorkspaceLoader` smoke built and ran with exit 0, opened the final manifest-backed `CandidateOnly` workspace, selected graph top `get_low_u16` (`r6-source-bound-hwir`), and exposed the pinned RTL preview. The final replay log is 763 bytes / SHA-256 `9d18c88f9386febbb0ba38ad31edb24596efecb2574f15571ef2a5ac1643b856` ([log](../../../TempEnv/goal-continuation-20261210-r2/studio-r6-final-loader-replay.log)). The smoke refused corrupted RTL; cancellation and pre-commit input mutation preserved the prior manifest pointer and readable last-good workspace.

The manifest pins 26 artifacts and is 10,618 bytes / SHA-256 `28c17ed589a758d59ce81ddbd31a594736f0f147c8e083301d71c6aab3a30fce`. The Studio-owned bundle receipt at `artifacts/r6-20261210T104320612Z-11974b5b76ed4eefb81b54796458deaa-46fb3a4b5bc847c8b55be0601897505a/studio-candidate-bundle-receipt.json` is 13,369 bytes / SHA-256 `354d43d983294f4432769e3c2199654eff340cc4070eed0793661fecb6f1a0ef`; it records only the Studio candidate workspace transaction, not Core producer admission or a Core atomic receipt. Core producer admission/receipt remain `EvidenceUnavailable`; `sourceRevision=NotEstablished`; request-mode binding to a pre-observation request is `NotEstablished`; Source→RTL is `Unmapped`. Generated-output evidence remains `DiagnosticOnly/NotAdmitted`, and native GUI gate is `NotRun`.

## Historical 8080 candidate join checkpoint · 2026-12-10

For fresh run `20261210T000430255Z-c3fd4580e7384d3dae4913ca4c20801f`, a test-only join parsed and Prototype-validated 5,010-byte Candidate HWIR (raw SHA-256 `eddf7d648792c759ca676c9e0e0248a641e43280d96a0df7b84903135094d2f8`), lowered it to 517-byte MLIR (SHA-256 `da2f1f92e79855f96f194a711fcae869c16e034762d3e24fb6ec62a9d5ae27f0`) and matched that exact input hash to the existing ToolBridge receipt; the emitter was not rerun. The bounded join receipt is 4,140 bytes / SHA-256 `7312253a31df031f8283c6736feee30506a9fc232962558757ed5973f30c1da4` ([receipt](../../../../CircuitWeave-main/artifacts/csharp-hls/capture-verifications/20261210T000430255Z-c3fd4580e7384d3dae4913ca4c20801f/hwir-mlir-rtl-join-r2/receipt.json)). Joined RTL is 263 bytes / SHA-256 `04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`, independently `PASS-GETLOW-65536`.

This remains test-only `CandidateOnly`, not accepted Prototype or complete U3. Strict HWIR `NotRun` (`HWI0301`); `CWHLS1017` unresolved, generator closure incomplete (`sdkClosureComplete=false`), requested/effective mode negotiation absent, `sourceRevision=NotEstablished`, Source→RTL `Unmapped`, publication and positive ordinary Studio loader `NotRun`, no U8 qualification. Native GUI gate is `NotRun`. See [Studio STATUS](../../current/STATUS.md) and [Core contract](../../../../CircuitWeave-main/docs/csharp-hls-producer.md#exact-run-candidate-hwirmlirrtl-join--2026-12-10--test-only--candidateonly).

This roadmap records the Studio integration plan and acceptance boundaries. For current evidence, revisions, host pins and open blockers, use [Studio STATUS](../../current/STATUS.md) and [owner blockers](../../current/BLOCKERS.md). The roadmap is not a live completion register.

## Historical 8080 checkpoint · 2026-12-08

Core retained run [`20261207T235833626Z-a5ef955651824a65a1272615f7dfa3eb`](../../../../CircuitWeave-main/artifacts/csharp-hls/runs/20261207T235833626Z-a5ef955651824a65a1272615f7dfa3eb/run-manifest.json) completed isolated offline restore and a `net11.0` Release build, then selected `emu8080.Core.Utils.GetLow(System.UInt16):System.Byte` from the captured Csc inputs at `CandidateOnly`. Strict request formation still refuses with `CWHLS1017`; a changed capture pin refuses with `CWHLS1001`. The independent 65,536-value candidate comparison is also `CandidateOnly`. Canonical HWIR and RTL remain `NotRun`, Source-to-RTL is `Unmapped`, and no same-run Studio publication exists.

The refreshed [8080 evidence index](../../../samples/HybridCPU/Intel8080-current-evidence-v1.json) and evidence-only [runner](../../../samples/HybridCPU/Open-Intel8080-Historical-HWIR-UIv2.ps1) verify exact current-run bytes while retaining the 2026-12-02 publication as a separate historical input. Studio `ConsumerE2E` passed 21 checks for that historical manifest through the ordinary loader and three checks for a non-publication refusal. Workspace coordinator last-good retention passed 54 checks, and UIv2 run-policy compatibility passed 60 checks. These establish loader compatibility and refusal behavior for the tested artifacts. Ordinary loading of a fresh 8080 publication remains `NotRun`; the native GUI gate remains `NotRun`.

## Historical checkpoint · 2026-12-04

- **M0 exact capture:** the universal HardwareBridge still refuses the 8080 project with `CWHLS3001` because its import pins do not match Core's approved pins. Repeat evaluation only after the HardwareBridge owner approves the complete versioned SDK/import/effects contract and Core binds those exact pins. Analyzer nodes without generated bytes or an accepted signed zero-output observation retain `CWHLS1017`.
- **M6/M8 route:** Studio's refreshed machine-local final2 host profile passed its route and host-profile gates. Retained capture bytes and typed context passed route → Core request → producer → ordinary Studio loader. Core validation was `VerifiedBoundedReplay / CandidateOnly` for 29 files / 69,101,759 bytes. This is retained-capture replay, not a fresh HardwareBridge evaluation or a publication from current Core HEAD.
- **Evidence ceiling:** publication remains `CandidateOnly`; observation `StructuralOnly / NotEstablished`; Source→RTL `Unmapped`; producer-time RTL verification `NotRun`; target qualification `NotEstablished`. Separate finite-domain attachment evidence applies only to its pinned publication and endpoint. Interactive project-button acceptance, portable deployment, signing-key custody and clean-host WSL/cgroup provisioning remain open.

The current hashes, gates and logs are in [Studio STATUS](../../current/STATUS.md) and [Core STATUS](../../../../CircuitWeave-main/docs/current/STATUS.md). The previous detailed route diary remains in the [fa9c8aa Git snapshot](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/fa9c8aaa02bc3b0d52ebbc2e17d24c0ed65c56a4/docs/roadmap/general-csharp-hls-import/README.md).

Studio lets a user select a C# solution or project, configuration and HLS profile, start the shared producer, then open one publication with captured sources, diagnostics, canonical HWIR and candidate RTL. Unsupported roots remain visible with a precise diagnostic. Golden C# is a compiler input; hardware intent comes separately from companions and the selected profile.

## Владение

| Репозиторий | Ответственность |
|---|---|
| `CircuitWeave-main` Core | Exact compiler snapshot, shared CLI producer, bounded Roslyn frontend, HWIR/RTL candidate, manifest and receipt. |
| CircuitWeave Studio | Wizard, host launch, contract reading and opening the atomic publication through the ordinary loader. |
| HardwareBridge | Capture/inventory adapter where compatible with the approved shared contract. |

## Семантическая граница

HardwareBridge records observed project/compiler inputs and capture coverage. Core reconstructs the exact Roslyn compilation from frozen bytes, binds the owned symbol, applies typed hardware intent and companions, and owns semantic lowering. Studio reads and presents versioned Core outputs. Syntax navigation and source display do not make Studio a second compiler; capture metadata does not establish C# meaning or admission.

Behavioral, effect, temporal, and schedule representations discussed for future phases are Core-owned design work. An internal Behavioral IR would not by itself create a public interchange schema. Any consumer-facing projection needs a versioned contract and reader compatibility decision before a writer/host rollout. The existing HWIR contract and strict legacy route remain in force until an explicit decision changes them. Unknown required versions or requested/effective mode mismatches refuse; cancellation or refusal preserves the last accepted Studio workspace.

Source-to-RTL links are presented only when producer evidence binds the exact declaration and endpoint to the published bytes. Missing links remain `Unmapped`; Studio does not infer them from method names or reconstructed syntax.

## Architecture review crosswalk · 2026-12-11 · advisory

The attached architecture review recommends growing support through shared typed semantic operations and normalized Behavioral IR rather than making whole-method C# shape recognizers the long-term admission mechanism. This is advisory input, not an accepted ADR or a change to the public HWIR, producer, or Studio wire contracts. It is consistent with the existing ownership boundary above: Core owns compilation semantics; Studio owns versioned reading, presentation, and workspace lifecycle.

For Studio, any future source-shape corpus should keep each source variant and its exact bytes independently pinned, link each result to its own exact declaration/run, and display the declared semantic domain and verification scope. A matching result does not require identical raw graph hashes unless an approved normal form promises that identity. Semantic equivalence, generic lowering without method-name routing, refusal/mutation behavior, RTL equivalence, and performance are separate evidence fields; Studio must not infer one from another or fill missing compiler evidence. CandidateOnly remains visibly distinct from strict admission, and unsupported versions, mismatched effective mode, invalid artifact pins, refusal, or cancellation must leave the last accepted workspace intact. These are review-derived acceptance proposals; they do not assert that a source-shape suite or additional runtime behavior already exists.

## План работ

Фазовые документы описывают acceptance criteria и остаются планом. Предложенный roadmap M0–M14 помогает упорядочить задачи, но сам по себе не утверждает архитектурные изменения.

| Фаза | Результат |
|---|---|
| [01. Профиль и companions](01-profile-and-companions.md) | Явное аппаратное намерение и проверяемые параметры. |
| [02. Снимок проекта](02-project-capture.md) | Точные compiler inputs, project graph, references и generator lineage. |
| [03. Frontend](03-frontend.md) | Поиск корней, bounded lowering и точные отказы для неподдержанных конструкций. |
| [04. Публикация](04-publication.md) | Одна атомарная публикация sources, inventory, HWIR, RTL candidate, manifest и receipt. |
| [05. Wizard и host](05-host-wizard.md) | Явный запуск producer и открытие результата штатным loader. |
| [06. Acceptance](06-acceptance.md) | Инкрементальные проверки и критерии завершения. |
| [07. HardwareBridge](07-hardwarebridge.md) | Совместимый capture boundary без подмены входов или скрытых build effects. |

## Критерии публикации

Публикация пригодна к передаче только если единые manifest и bounded receipt связывают request SHA, producer identity, captured sources и inventory, canonical HWIR digest, фактически созданный RTL candidate и все artifact digests. Canonical HWIR digest и preview SHA — разные домены. Отсутствующие или неоднозначные lineage links остаются `Unmapped`. Успех producer не означает независимую проверку RTL или пригодность target.

Для M2–M4 и M10–M14 сначала проверять действующие ADR. Предлагать новый IR, timing, memory, scheduling, cache или архитектурную миграцию через ADR с invariants, совместимостью, отказами и критериями проверки.

Studio displays benchmark evidence with its pinned publication, tool identity, and declared scope. Loader/render/replay timing is separate from Core semantic correctness and hardware performance. Source-shape equivalence and non-8080 benchmark criteria belong to the [Core semantic-slice plan](../../../../CircuitWeave-main/docs/roadmap/unified-refactoring/02_HARDWAREBRIDGE.md); raw graph hashes need match only where a declared normal form promises that identity. These are acceptance criteria, not claims about current implementation or approved architecture. The architecture review's suggested paired benchmark is likewise a Core-owned semantic acceptance item; Studio may present its pinned evidence but does not define or certify that compiler behavior.

Для Studio acceptance использовать non-WinUI ToolProviders, Integration readers и Smoke gates.
