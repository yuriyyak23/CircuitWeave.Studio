# Исполнительный промпт — UXV2-TRACE · Traceability Explorer UX06 и F12

## Роль

Ты — **Principal hardware source-map/traceability engineer and exact cross-probe UX specialist**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-TRACE**, приоритет **P0**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-TRACE.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-TRACE.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/TraceabilityExplorer.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityExplorer.cs)
  - [Components/TraceabilityProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityProjection.cs)
  - [Components/TraceabilitySourceDocument.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilitySourceDocument.cs)
  - [Accessibility/Ux14ExactDefinition.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14ExactDefinition.cs)
  - [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Traceability/ExactSourceTarget.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Traceability/ExactSourceTarget.cs)
  - [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs)
  - [Views/HwirWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/HwirWorkspacePage.cs)
  - [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-TRACE-T01.** Создать общий read-only Traceability Workspace на producer-published map с SHA/size/unique graph/project identity.
- [ ] **UXV2-TRACE-T02.** Перенести relation table Source/HWIR/RTL/Physical с точными statuses ExactPublished/Ambiguous/Unmapped/NotAvailable и explanatory reasons.
- [ ] **UXV2-TRACE-T03.** Добавить filter/group/pagination, coverage-unknown denominator и контекстный Inspector с digest/commit/path/span.
- [ ] **UXV2-TRACE-T04.** Сделать comparison двух captured source map sets только при точном scope с bounded Added/Removed и без inferred links.
- [ ] **UXV2-TRACE-T05.** Связать F12 definition с unique source-map artifact SHA, единственным node row, positive line и accepted revision; иначе disabled.
- [ ] **UXV2-TRACE-T06.** Использовать настоящее typed cross-stage navigation only if both endpoint digests published and matched, никогда displayName join.
- [ ] **UXV2-TRACE-T07.** Проверить duplicate source location, wrong source SHA, stale graph, 1:N, mismatched commit, unresolved physical, accessibility.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Producer source map и Roslyn provenance — authority вне UI**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
