# Исполнительный промпт — UXV2-QA · Native Accessibility, Perf и Visual Regression UX18

## Роль

Ты — **Principal Windows WinUI 3 accessibility/visual-regression/performance QA architect**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-QA**, приоритет **P0**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-QA.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-QA.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/Ux18QaLab.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux18QaLab.cs)
  - [Components/Ux13VirtualizedPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13VirtualizedPanel.cs)
  - [Components/Ux13ViewportProbe.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Ux13ViewportProbe.cs)
  - [Qa/Invoke-Ux18WindowsQa.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Invoke-Ux18WindowsQa.ps1)
  - [Qa/Get-Ux18CaptureMatrix.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Get-Ux18CaptureMatrix.ps1)
  - [Qa/Compare-Ux18Screenshots.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Compare-Ux18Screenshots.ps1)
  - [Qa/Test-Ux18FixtureContract.ps1](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/Test-Ux18FixtureContract.ps1)
  - [Qa/README.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Qa/README.md)
  - [DesignSystem/StudioVisuals.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioVisuals.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Qa/ScenarioCatalog.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Qa/ScenarioCatalog.cs)
  - [Accessibility/AccessibleLabels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Accessibility/AccessibleLabels.cs)
  - [Performance/ViewportBudget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Performance/ViewportBudget.cs)
  - [DesignSystem/UiTokens.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/DesignSystem/UiTokens.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-QA-T01.** Перенести UX18 developer-only synthetic QA Lab, а не фиктивный hardware benchmark; добавить view-local fixture matrix.
- [ ] **UXV2-QA-T02.** Адаптировать сценарии screenshots, screenshot baseline compare, DPI/HighContrast/theme/font/density и Narrator/UIA для UIv2.
- [ ] **UXV2-QA-T03.** Покрыть NoProject→real producer accepted→stale/wrongSHA/cancel→tabs/split→all eight stages и optional tool inventory.
- [ ] **UXV2-QA-T04.** Измерять FPS/latency/p95 memory/viewport recycling на 10/100/884/10k nodes, 20k VCD signals и тысячи source rows.
- [ ] **UXV2-QA-T05.** Проверять native focus restoration, keyboard collisions, UIAutomation names, contrast, tooltip, screen-reader and 1366×768/1440×900.
- [ ] **UXV2-QA-T06.** Зафиксировать отсутствие новых EDA child processes на render/navigation; approval harness отдельно.
- [ ] **UXV2-QA-T07.** Публиковать артефакты CI and results как PASS/FAIL/NotRun, не утверждать успешный smoke по наличию C# fixtures.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Synthetic QA не подтверждает правильность hardware или реальную performance до измерений**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
