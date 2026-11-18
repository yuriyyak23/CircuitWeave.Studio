# S02 · Bindings/IP, CSR и provenance — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Partial / native acceptance NotRun*. **Baseline для нового S02 инкремента:** `master` `9eb44128f424d20407b4cd28d3354aa823e598ab` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [02-BINDINGS.md](../02-BINDINGS.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Resolver, qualification, SDK/parser и запуск CSR/EDA остаются у существующих producer/providers.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/IpBindingExamplePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/IpBindingExamplePanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/CsrAccessReceiptPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/CsrAccessReceiptPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/SystemRdlSourcePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/SystemRdlSourcePanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/PeakRdlDumpPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/PeakRdlDumpPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/ExternalTools/FuseSocCorePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/FuseSocCorePanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Views/BindingsWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/BindingsWorkspacePage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Views/BindingsLockComparePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/BindingsLockComparePanel.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Bindings](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Bindings) | Актуальный компонент / архитектурная точка интеграции |
| [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **S02-BINDINGS-T01.** Сохранить реализованные dense Contract Matrix, triage, manifest/lock comparison и exact artifact choice.
- [ ] **S02-BINDINGS-T02.** Добавить контекстные read-only панели IP provider, CSR access receipt, SystemRDL source, PeakRDL dump и FuseSoC core из старого UX11.
- [ ] **S02-BINDINGS-T03.** Разделять declared implementation, pinned provider, inspected bytes, resolution evidence и independent qualification.
- [ ] **S02-BINDINGS-T04.** Добавить safe provenance drill-down, совместимость manifest/lock и явные diagnostic code при ambiguous, missing и stale.
- [ ] **S02-BINDINGS-T05.** Открывать C#↔HWIR↔IP только по producer-поставленному точному соответствию обоих digests.
- [ ] **S02-BINDINGS-T06.** Оставить missing lock/provider как Blocked/Unqualified без автоматической генерации IP или RDL.
- [ ] **S02-BINDINGS-T07.** Проверить wrong lock SHA, conflicting ID, license/clock/reset/width mismatch и cancellation выбора.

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

[PROMPT_04-BINDINGS-IP.md](prompts/PROMPT_04-BINDINGS-IP.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_04-BINDINGS-IP.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.

## S02 scoped increment · admitted pair + passive captures (Draft PR, 18.11.2026)

**Scope, not a release completion.** На указанном `master` уже существуют
`BindingsWorkspacePage`, `BindingArtifactSelection`, `BindingLockComparePanel`,
`BindingMatrixProjection`, `ObjectInspectorPanel` и `StudioRoot` gating.
Предложен небольшой UIv2-only draft поверх master; никакого кода old WinUI,
resolver, ToolBridge, install/profile, runtime parser или schema v0.3 не переносится.

| Reference old internal class | UIv2 source / state / точная обвязка | Результат |
|---|---|---|
| `IpBindingExamplePanel` | `BindingsWorkspacePage` / `BindingMatrixProjection` / `ObjectInspectorPanel` | Только loader-accepted authoring bytes; отдельный candidate-import из локального пути **NotAvailable** |
| `CsrAccessReceiptPanel` | новый `BindingsPassiveCapturePanel`, `SessionPageProps`, `StudioWorkspaceSession.CsrCandidateRunReceipt` | Read-only validated receipt/status/SHA/linked pins, producer-candidate only; отсутствующий либо несовпадающий receipt **NotAvailable/Blocked** |
| `SystemRdlSourcePanel` / `PeakRdlDumpPanel` | `BindingsPassiveCapturePanel` | **NotAvailable** до importer-admitted typed RDL/dump capture; нет file picker, local reader или проверки compatibility |
| `FuseSocCorePanel` | `BindingsPassiveCapturePanel` | **NotAvailable** до bounded captured CAPI=2 contract; hooks/dependencies не исполняются |
| `WorkbenchSidePanels` | existing `StudioRoot` → `WorkspaceRouter` → `BindingsWorkspacePage` → shared `ObjectInspectorPanel` | Same WorkbenchView.Bindings / TabView, no second shell |

**Concretely wired:** existing Stages/Bindings route and view ComboBox
(`Contract Matrix`, `Compare admitted locks`, `Diagnostic triage`,
`Passive CSR / IP captures`); existing accepted manifest/lock ComboBox
passes exact artifact IDs to `StudioRoot.SelectBindingArtifactsAsync` →
`AcceptedBindingsReader.ReadSelectedAsync` → strict public
`BindingsWorkspaceReader`; `ChangeBindingArtifacts` cancels pending choice
and clears matrix/Inspector immediately. No new menu, command, file picker,
tool profile, DI or ProjectReference.

**Trust contracts:** materialized manifest + lock must each match
`StudioWorkspaceSession`/project ID, SHA-256, declared byte length and
reader's observed bytes. The typed lock canonical manifest/toolchain
digest must match its inspected manifest; another admitted lock with a
different canonical scope is **Blocked**, not qualified, even if its own
SHA/size matches. `BindingRowSelection` now includes the selected lock ID
and SHA, so a later lock selection cannot keep the previous inspector
identity. Lock diff still compares separately admitted A/B sides (not
hardware equivalence), always Unqualified.

**Targeted TEST-ONLY scenarios (added, execution unconfirmed):**
1. Wrong canonical manifest/lock pair → `S02_PAIR_SCOPE` / `Blocked`.
2. Changed accepted lock SHA → previous `BindingRowSelection.Resolve`
   returns null; picker callback clears Inspector and cancels in-flight read.

**CI/native acceptance:** no local Windows/.NET 11 available.
PR #40 SHA `ba6d4e8b3935c1099b9d2e22e834cfe6f9bbdaa2`:
[UIv2 Windows build and smoke](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202082590)
and [External tools no-EDA validation](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202082616)
both show GitHub conclusion `failure`, but API reports **zero job steps**
and both job log downloads returned `404 BlobNotFound`. Therefore
**CI Infrastructure/Unknown; restore/build/smoke NotRun (no executed step evidence)**.
No compiler error, test failure or PASS can be inferred. New smoke assertions are
source present only.
Native WinUI keyboard, UIA/Narrator, High Contrast, DPI 100–200%,
1366×768/1440×900 and zero unsolicited-process capture remain deferred
acceptance gates, not draft-creation prerequisites.

**Remaining owner gates:** hwbindings v0.3/lock v0.2 reader/resolver and
exact source↔HWIR/IP relations; independent IP qualification and producer
license/ports/protocol/clock/reset diagnostics; admitted SystemRDL,
PeakRDL and FuseSoC capture contracts; durable handle-bound immutable read
under hostile concurrent replacement; real Windows native acceptance.

## BINDINGS-01 · CSR provenance drill-down

Passive CSR capture now shows producer-reported source and tool hashes and the
distinct published preview and run HWIR hashes. The structural run graph summary
requires the contract-owned receipt and run IDs, exact SHA and byte lengths,
and unique manifest/inspection membership. A stale session, substituted receipt
ID or mismatched run identity fails closed. The summary uses only the existing
typed loader captures.

Three smoke assertions in the active BindingMatrixChecks entry point cover exact
pins and stale state, same-digest receipt substitution, and run graph size mismatch.
T02 remains Partial. RDL/dump and FuseSoC capture require typed importer contracts.
Independent qualification and exact cross-stage links remain producer-owned.
Windows build, smoke and native accessibility require executed evidence.
