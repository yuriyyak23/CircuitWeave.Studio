# UXV2-WELCOME · Guided Tasks, Recent и контролируемый Watcher UX16 — план переноса и закрытия UX-фазы

**Приоритет:** P1. **Статус:** *Planned / implementation NotRun*. **Baseline:** `master` `f76f2dcace434877a644ec70e42b0e2f682f47cc` (18.11.2026). **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Перенести действительно работающие пользовательские возможности старого `CircuitWeave.Studio.WinUI` в `CircuitWeave.Studio.UIv2` **аддитивно**: существующие UIv2 рабочие экраны не переписывать, только закрывать недостающие сценарии. Факт наличия C# кода в старом приложении не означает успешной native Windows QA. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Recent path hint не разрешает произвольную загрузку и не становится trusted manifest.

## 2. Точные источники для заимствования в старом WinUI

| Файл старого WinUI (`master`) | Заимствуемый функциональный контекст |
|---|---|
| [Components/Onboarding/OnboardingPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingPanel.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/Onboarding/OnboardingGuide.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingGuide.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [StudioWorkbench.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/StudioWorkbench.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |
| [Components/WorkbenchNavigation.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigation.cs) | Функциональный референс; читать фактические guards и публичные контракты, не копировать целиком |

## 3. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ReadOnlyProjectGateway.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ProjectLoadGate.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectLoadGate.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ProjectPicker.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 4. Backlog — весь выявленный недостающий функционал

- [ ] **UXV2-WELCOME-T01.** Расширить честный first-run NoProject до Welcome действий Open Publication/Explore Artifact/Inspect Tools/Import Template без автоимпорта.
- [ ] **UXV2-WELCOME-T02.** Перенести six-entry bounded Recent Publications в UI-local preferences; recheck availability и полную SHA/size validation при каждом reopen.
- [ ] **UXV2-WELCOME-T03.** Вернуть guided workflows Graph, Source/RTL, Waveforms, Evidence, Physical с точными prerequisites и blocked cases.
- [ ] **UXV2-WELCOME-T04.** Включить существующий StudioProjectWatcher как opt-in read-only stale notification, а не безусловный auto-accept changed bytes.
- [ ] **UXV2-WELCOME-T05.** Сохранить manual load priority, latest-wins cancellation, rollback A after failed B, display progress/cancel stage.
- [ ] **UXV2-WELCOME-T06.** Добавить safe diagnostic summary/copy без paths/secrets, glossary HWIR/RTL/PDK/Unqualified и понятное UI-only keyboard help.
- [ ] **UXV2-WELCOME-T07.** Проверить broken recent path, symlink, ACL, watcher overflow, wrong digest, empty profile и real producer HybridCPU publication.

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

[PROMPT_02-SETTINGS-WELCOME.md](prompts/PROMPT_02-SETTINGS-WELCOME.md) — самостоятельные роль/вводные/задачи/gates для реализации этой фазы. Один небольшой Draft PR на согласованный инкремент; не объединять всё направление в один big-bang.

## Обновлённый формат исполнения (18.11.2026)

Этот фазовый план выполняется через [объединённый промпт](prompts/PROMPT_02-SETTINGS-WELCOME.md).
В отдельном Draft PR достаточно 1–3 целевых проверки изменённых инвариантов;
расширенная матрица native UIA/Narrator/High Contrast/DPI из этого плана
отнесена к отложенной релизной приёмке. Локальной Windows/.NET 11
среды нет: проверять имеющиеся GitHub Actions, а недоступные шаги помечать
`NotRun/Unknown`, никогда не выдавать исходники тестов за PASS.


## Draft source note — Recent/first-run (18.11.2026)

In the independent Settings safe-slice Draft PR (master baseline
9eb44128f424d20407b4cd28d3354aa823e598ab), **UXV2-WELCOME-T01/T02**
are partially implemented: NoProject Overview links to Settings/Setup and
versioned user-local Recent stores at most six successfully admitted
studio.project.json paths. Every reopen uses the same gateway/loader; a rejected
candidate does not commit a new session. In the settings wizard, recent entries
are displayed as untrusted path hints. Guided workflows, watcher, demo, native
ACL/symlink tests and UIA gates remain **open / NotRun**. See
[implementation ledger](../../implementation/UXV2_SETTINGS_SETUP_SAFE_SLICE.md).

## WELCOME-01 · Guided read-only tasks

T03 is partial. Project Overview offers guided actions for the structural
HWIR graph, source inventory and the captured VCD preview. Each action uses
its existing workspace route and displays the prerequisite when disabled.
No project and stale captures disable every guide. The graph needs its
existing exact SHA/size admission, source needs published symbols or captured
text, and the VCD guide needs a captured timeline with signals. FST and retire
inventory alone leave the VCD guide disabled. The stage matrix remains
available for exploring other publication prerequisites.

Two contract smoke assertions cover absent/stale/wrong-SHA graph states and
FST-only waveform inventory. RTL, Evidence, Physical and opt-in watcher remain
open. Windows build, smoke and native accessibility require execution evidence.

## WELCOME-02 · RTL, Evidence and Physical guided tasks

The existing Project Overview guide can open the RTL workspace and Evidence
Matrix when the publication has an exact artifact of the corresponding kind.
The Physical guide opens prerequisites for the current publication. Artifact
and evidence facets retain their independent states. A stale or absent
publication disables these actions. Two smoke assertions cover an exact RTL
artifact, wrong report SHA and the Physical prerequisite state. The optional
watcher and native acceptance remain open.
