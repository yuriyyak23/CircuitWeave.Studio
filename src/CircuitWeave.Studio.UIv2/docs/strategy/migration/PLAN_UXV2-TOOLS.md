# UXV2-TOOLS · Safe Tool Capability Inspector UX11 — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Partial · passive profile inspector proposed in Draft PR; CI/native acceptance NotRun until evidence*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Источник полномочий approved host, external tools isolation roadmap и security integration owner.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/ExternalTools/ToolCenterPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/ToolCenterProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterProjection.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/ToolCenterHostSession.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterHostSession.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/ExternalToolCapabilitiesPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ExternalToolCapabilitiesPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/InstallationReportPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/InstallationReportPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/WaveformViewerPreviewPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveformViewerPreviewPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/VeribleLintPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/VeribleLintPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/ToolCenterWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/ToolCenterWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Integrations/ToolRouteCatalog.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ToolRouteCatalog.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Integrations/ExternalViewerContract.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Tooling/ToolReadiness.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Tooling/ToolReadiness.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-TOOLS-T01.** Сохранить descriptive catalog и добавить read-only local profile/runtime declaration inventory через существующую безопасную интеграцию.
- [ ] **UXV2-TOOLS-T02.** Перенести различение DownloadMetadata/SourceCheckout/Configured/InspectedBinary/HostAvailable/Blocked с конкретными reason codes.
- [ ] **UXV2-TOOLS-T03.** Показывать SHA-pinned tool/runtime, reported installation, missing DLL, expected version, stale/approval-not-granted без ложного Ready.
- [ ] **UXV2-TOOLS-T04.** One-use inspect/approve/fixed-argv version and GTKWave handoff могут вызываться только existing ToolCenterHostSession после explicit gesture и отдельного security QA.
- [ ] **UXV2-TOOLS-T05.** Не переносить в UIv2 second ApprovedToolRegistry/ToolBridge/executor/sandbox, downloader, arbitrary shell commands.
- [ ] **UXV2-TOOLS-T06.** Разбить адекватные UX adapters: Yosys JSON read, Verible lint, Graphviz candidate, GTKWave, formal reports, CSR/IP metadata как безопасные pass-through.
- [ ] **UXV2-TOOLS-T07.** Пройти refusal/cancel/timeout/pin mismatch/symlink/source execution blocked/native no-launch regression.

## 5. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 6. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## 7. Исполнительный промпт

[PROMPT_11-TOOLS-HOST.md](prompts/PROMPT_11-TOOLS-HOST.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_11-TOOLS-HOST.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## 18.11.2026 · Draft PR increment / source status (not Windows acceptance)

- **T01 Implemented in proposed source:** `PassiveToolProfile` projects the existing public `ExternalToolStartupSettingsLoader.LoadForInspectionAsync`; UI shows profile, installation/download report and typed pin inventory. No new parser, registry or host.
- **T02 Partial:** `NotFound/Configured/Inspected/Blocked/Stale` and explicit reason codes; `HostAvailable` is displayed as unavailable, not forged. Download metadata stays visibly untrusted. Source checkout guidance comes only from `ExternalToolSetupGuidance`.
- **T03 Partial:** executable ID/version/declared SHA, typed runtime directory/aggregate SHA and bounded file hashes; explicit binary SHA/PE check. This does not independently approve runtime DLL loader closure or tool version probes.
- **T04 Blocked/security-owned:** old `ToolCenterHostSession` is `internal`; approval/Run/GTKWave handoff remain absent pending separate vetted adapter.
- **T05 Invariant retained:** no UIv2 `ApprovedToolRegistry`, ToolBridge, sandbox, scripts or per-tool command overrides.
- **T06 NotImplemented:** actual provider workflows remain phase-/security-owned.
- **T07 Partial:** three pure TEST-ONLY assertions (no profile, wrong SHA, stale/no approval); Windows no-process/UIA/keyboard/DPI acceptance deferred.

[Class-level wiring and acceptance notes](../../implementation/UXV2_TOOLS_PASSIVE_PROFILE.md). All local Windows tests NotRun; inspect the Draft PR's real Actions logs before recording PASS/FAIL.

## TOOLS-01 · Runtime declaration pages

Tool Center details now page through projected typed runtime pins in groups of
16. Details are scoped to the selected settings capture and hidden when that
profile is stale or replaced. The controls expose declared pins only. Runtime
closure, host approval and execution still require their owning integrations.
Two checks are wired into ToolProfileSmoke. Windows build, smoke and native
keyboard/UIA acceptance require executed CI and native evidence.
