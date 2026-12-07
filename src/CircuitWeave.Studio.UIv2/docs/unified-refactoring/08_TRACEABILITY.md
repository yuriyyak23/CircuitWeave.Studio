# 08 — Сопоставление требований и прежних планов

[README](README.md). Новый план — слой исполнения UIv2, не замена старой стратегии. Сопоставление подтверждает охват задач, не реализацию. Сохранять оригинальные требования/ID/receipts и обновлять live [STATUS](../../../../docs/current/STATUS.md) по фактическим результатам.

## Требования задания модернизации

| Область промпта | Пакеты и документ |
|---|---|
| Роль, аудит существующего кода, технический долг, архитектурные границы | UI-AUD/UI-STATE, [00](00_ARCHITECTURE.md) |
| Developer Experience, три режима, automatic actual hashes, warnings/strict, no downgrade | UI-MODE/UI-COMPAT, [01](01_MODES_AND_CONTRACTS.md) |
| Открытие .sln/.csproj, TFM/config/root, rebuild, diagnostics, частичные результаты, предыдущий workspace | UI-PROJECT/UI-PUBLISH/UI-NATIVE-P, [02](02_DEVELOPER_WORKFLOW.md) |
| HLS Architecture: шесть моделей, semantic requirements/constraints/objectives/preferences/inference/override, память/ресурсы | UI-S02/S03/S04, [03](03_HLS_STAGES_01_04.md) |
| Восемь стадий, exact cross-probe, не обязательная линейность | UI-S01–S08, [03](03_HLS_STAGES_01_04.md), [04](04_HLS_STAGES_05_08.md) |
| Schedule Explorer, DSE, сравнение альтернатив, measured vs estimated | UI-DSE/UI-S04, [05](05_UX_PERFORMANCE_DSE.md) |
| UX/UI, design system, native IDE, dark/light/accessibility, virtualization/performance | UI-UX1/UI-UX2, [05](05_UX_PERFORMANCE_DSE.md) |
| Existing ToolProviders/Integration/Tool Center, progress, cancel, cleanup, safety | UI-TOOL/UI-LIFE, [06](06_TOOLS_AND_LIFECYCLE.md) |
| Qualification, V0–V7, independent authority, FPGA/ASIC | UI-S07/S08/UI-QUAL, [04](04_HLS_STAGES_05_08.md), [07](07_EXECUTION_AND_ACCEPTANCE.md) |
| Пофазная реализация, независимые задачи при blockers, actual build/tests, native QA, отчётность/PR | UI-AUD–UI-QUAL, [07](07_EXECUTION_AND_ACCEPTANCE.md) |

## Связь с объединённой картой Core

| Core requirement | UIv2 |
|---|---|
| U0-ST / U0-A/B | UI-AUD, UI-STATE; policy ADR отдельно |
| U1-ST / U1-ST1 | UI-MODE, UI-COMPAT; consumer-first, mode echo |
| U2-ST / U2-HB1/HB2/CW1 | UI-PROJECT; actual capture facts |
| U3-ST1/ST2, M8-P / optional M6-P | UI-PUBLISH, UI-NATIVE-P; exact loader/Windows, optional verification |
| U4–U6-ST-V, semantic A/B/T/M/S/H | UI-S01–S06, UI-DSE; independent producer projections |
| U7-E1/E3/E4, M9/M10/M11/M12/M14 | UI-ENG, UI-LIFE, UI-DSE/UX2/TOOL; replay, actual telemetry, measured |
| U8-ST-Q, M6-Q/M8-Q and V0–V7 | UI-QUAL/S07/S08; separate replay/independent acceptance/target |
| CW-INT-03/04/05, 06/07/08/09 | Input/request, single Core coordinator, validated producer publication; not UI-owned compiler |
| CW-INT-10/11/12/13/14/15/16 | Independent authority, temporal scope, security, physical flows; UI consumers only |

## Связь со старыми UIv2 фазами

Все существующие [migration plans](../strategy/migration/README.md) остаются источниками detailed UI acceptance. Их исторические отметки не переносить на новые фазы.

| Исходная задача | Новый пакет |
|---|---|
| S01-SOURCES и S01-SOURCES-UX-MODERNIZATION | UI-S01/PROJECT/UX1 |
| S02-BINDINGS | UI-S02/MODE |
| S03-HWIR | UI-S03/UX2 |
| S04-OPTIMIZATION | UI-S04/DSE |
| S05-RTL | UI-S05 |
| S06-SIMULATION | UI-S06/TOOL |
| S07-VERIFICATION | UI-S07/QUAL |
| S08-PHYSICAL | UI-S08/LIFE/QUAL |
| UXV2-ANALYTICS | UI-DSE/UX2/S08 |
| UXV2-BASE | UI-STATE/UX1 |
| UXV2-COMPARE | UI-DSE/ENG/UX1 |
| UXV2-CPU-RETIRE | UI-S06/S07; typed retire/context, no invented CPU states |
| UXV2-DOCS | UI-STATE/UX1, exact tabs/split/MRU |
| UXV2-IMPORT | UI-PROJECT/PUBLISH |
| UXV2-QA | UI-AUD/NATIVE-P/ENG/QUAL and per-slice gates |
| UXV2-REVIEW | UI-UX1/S07; pinned review/bookmarks, no proof promotion |
| UXV2-SETTINGS-SETUP | UI-MODE/COMPAT/TOOL |
| UXV2-TOOLS | UI-TOOL/LIFE |
| UXV2-TRACE | UI-S01/S03/S05/S06/S07, exact mapping |
| UXV2-WELCOME | UI-PROJECT/UX1 |

Существующие [P0–P10 и external tools планы](../../../../docs/roadmap/README.md) и [general C# import 01–07](../../../../docs/roadmap/general-csharp-hls-import/README.md) не отменены: S01–S08 views, cross-repo contracts, safe provider actions and release checks продолжаются по их original scope. [Delivery plan](../strategy/DELIVERY-PLAN.md), [open iteration register](../strategy/migration/OPEN_ITERATION_REGISTER_2026-11-18.md), [queue](../strategy/migration/OPEN_STUDIO_QUEUE_2026-11-18.md) — не новые дублирующие backlog entries; сверять актуальный status before implementation.

Открытые зависимости: M0 owner-approved full SDK/Update/import/generator chain (Q) и фактически необходимые inputs (P), Core policy/semantic profiles and new projections, independent source→RTL attachment, actual native host deployment and isolation, verified target gates. Принятый общий roadmap не означает доступный runtime. Приоритет — первый реальный supported 8080 P, потом независимые slices без общего ожидания Q.

## Свежие non-WinUI smoke receipts · 2026-12-07

`ToolProviders.Smoke` прошёл с exit 0 и 324 assertions; 5 symlink/reparse negative cases были пропущены из-за отсутствия host privilege/capability. [Лог](../../../../TempEnv/toolproviders-smoke-nonwinui-rerun-20261207.log): 25,770 байт, SHA-256 `4A536EEB44CA8D45780E4CFCCDE23B798F17C18DDF4FA9A5DA0B4FDC817559B6`. `CandidatePublicationBoundary.Smoke` прошёл с exit 0 и 7 checks, включая отказ raw handoff и сохранение last-good state. [Лог](../../../../TempEnv/candidate-publication-boundary-smoke-nonwinui-rerun-20261207.log): 278 байт, SHA-256 `73E15D611DD174D7805D7C895545B06D0FC195A5A2EE9E8CD4D3266D01563DF6`. Оба test projects и проверенные прямые зависимости не имеют WinUI references. WinUI не изучался, не собирался, не тестировался и не запускался; native UI acceptance остаётся `NotRun`.
