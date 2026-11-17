# Исполнительный промпт — UXV2-COMPARE · Independent Publication Comparison UX15

## Роль

Ты — **Principal cross-snapshot provenance/comparison engineer and dual-pane WinUI UX architect**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-COMPARE**, приоритет **P0**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-COMPARE.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-COMPARE.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/Comparison/ComparisonPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Comparison/ComparisonPanel.cs)
  - [Components/Comparison/ComparisonProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Comparison/ComparisonProjection.cs)
  - [Components/WorkbenchDocuments.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs)
  - [Components/EngineeringAnalyticsPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/EngineeringAnalyticsPanel.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Comparison/ComparisonScope.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Comparison/ComparisonScope.cs)
  - [Application/StudioRoot.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
  - [Shell/DocumentTabHost.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-COMPARE-T01.** Добавить самостоятельный Comparison Workspace с двумя независимо принятыми read-only snapshots и явной Pin Primary/Browse Secondary/Validate.
- [ ] **UXV2-COMPARE-T02.** Оба выбора используют существующий StudioWorkspaceLoader, отдельные cancellable tickets; отказ и stale не заменяют сохранённую пару.
- [ ] **UXV2-COMPARE-T03.** Вернуть side-by-side provenance cards, counts node/edge/artifact, exact SHA and source-map scope, Swap/Reset.
- [ ] **UXV2-COMPARE-T04.** Перенести фильтры Added/Removed/Changed/Ambiguous/Unmapped, bounded paged delta table и UI-derived labels.
- [ ] **UXV2-COMPARE-T05.** Единственный paired navigation только при accepted unique source-map identity с совместимым source SHA; никакой связи по одинаковым именам.
- [ ] **UXV2-COMPARE-T06.** Добавить read-only SV/MLIR decoded code compare, per-side selected object and independent focus; physical comparable только с matched corner/constraints/units.
- [ ] **UXV2-COMPARE-T07.** Тестировать wrong manifest, 1:N mapping, digest divergence, stale watcher, cancellation race, >10k pages и native UIA.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Structural delta ≠ semantic equivalence, qualified evidence или PPA causality**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
