# Исполнительный промпт — UXV2-BASE · Shell, Project Overview, explorer и appearance

## Роль

Ты — **Principal WinUI 3/Reactor shell architect, adaptive layout and accessibility lead**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-BASE**, приоритет **P0**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-BASE.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-BASE.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Shell/EngineeringShell.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/EngineeringShell.cs)
  - [Shell/ShellLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/ShellLayoutState.cs)
  - [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs)
  - [Components/WorkbenchNavigationSurface.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigationSurface.cs)
  - [DesignSystem/StudioAppearanceStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioAppearanceStore.cs)
  - [DesignSystem/StudioDesignSystem.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioDesignSystem.cs)
  - [Components/WorkbenchLayoutStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Application/StudioRoot.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
  - [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs)
  - [Panels/ProjectExplorerPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ProjectExplorerPanel.cs)
  - [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs)
  - [Shell/WorkspaceLayout.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/WorkspaceLayout.cs)
  - [State/UiLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-BASE-T01.** Не переписывать реализованные MenuBar/Overview four-axis states/ProjectExplorer/Inspector/Output, сохранить stage separation.
- [ ] **UXV2-BASE-T02.** Сделать контекстный Explorer с source inventory/nested types/dependencies/artifact tree и виртуализацией вместо top-40 graph nodes.
- [ ] **UXV2-BASE-T03.** Добавить resize/collapse explorer/inspector/output с пределами, multi-DPI сохранением UI-only layout.
- [ ] **UXV2-BASE-T04.** Восстановить preferences theme system/light/dark, density, reduce-motion, high contrast без чтения publication из Render.
- [ ] **UXV2-BASE-T05.** Использовать единый типизированный NoProject/NoArtifact/Blocked/NotRun/Unqualified/Stale и action hint.
- [ ] **UXV2-BASE-T06.** Открыть validated recent/demo только после явной переаттестации bytes; привязка к UXV2-WELCOME.
- [ ] **UXV2-BASE-T07.** Собрать native release checklist 1366×768/1440×900 and DPI 100/125/150/200, focus/UIA/perf no external processes.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **UI shell не создаёт producer evidence, локальный source parser или новую registry**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
