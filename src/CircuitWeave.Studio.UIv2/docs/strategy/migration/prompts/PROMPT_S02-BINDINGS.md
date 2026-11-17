# Исполнительный промпт — S02 · Bindings/IP, CSR и provenance

## Роль

Ты — **Principal hardware bindings/IP qualification engineer, CSR provenance and WinUI 3 UX lead**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **S02-BINDINGS**, приоритет **P1**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S02-BINDINGS.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S02-BINDINGS.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/WorkbenchSidePanels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchSidePanels.cs)
  - [Components/ExternalTools/IpBindingExamplePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/IpBindingExamplePanel.cs)
  - [Components/ExternalTools/CsrAccessReceiptPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/CsrAccessReceiptPanel.cs)
  - [Components/ExternalTools/SystemRdlSourcePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/SystemRdlSourcePanel.cs)
  - [Components/ExternalTools/PeakRdlDumpPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/PeakRdlDumpPanel.cs)
  - [Components/ExternalTools/FuseSocCorePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/FuseSocCorePanel.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Views/BindingsWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/BindingsWorkspacePage.cs)
  - [Views/BindingsLockComparePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/BindingsLockComparePanel.cs)
  - [Bindings](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Bindings)
  - [Panels/ObjectInspectorPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorPanel.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **S02-BINDINGS-T01.** Сохранить реализованные dense Contract Matrix, triage, manifest/lock comparison и exact artifact choice.
- [ ] **S02-BINDINGS-T02.** Добавить контекстные read-only панели IP provider, CSR access receipt, SystemRDL source, PeakRDL dump и FuseSoC core из старого UX11.
- [ ] **S02-BINDINGS-T03.** Разделять declared implementation, pinned provider, inspected bytes, resolution evidence и independent qualification.
- [ ] **S02-BINDINGS-T04.** Добавить safe provenance drill-down, совместимость manifest/lock и явные diagnostic code при ambiguous, missing и stale.
- [ ] **S02-BINDINGS-T05.** Открывать C#↔HWIR↔IP только по producer-поставленному точному соответствию обоих digests.
- [ ] **S02-BINDINGS-T06.** Оставить missing lock/provider как Blocked/Unqualified без автоматической генерации IP или RDL.
- [ ] **S02-BINDINGS-T07.** Проверить wrong lock SHA, conflicting ID, license/clock/reset/width mismatch и cancellation выбора.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Resolver, qualification, SDK/parser и запуск CSR/EDA остаются у существующих producer/providers**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
