# Исполнительный промпт — S07 · Verification/Evidence, diagnostics и формальные отчёты

## Роль

Ты — **Principal verification evidence engineer and read-only formal-report UX architect**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **S07-VERIFICATION**, приоритет **P1**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S07-VERIFICATION.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S07-VERIFICATION.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/VerificationDashboard.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/VerificationDashboard.cs)
  - [Components/VerificationProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/VerificationProjection.cs)
  - [Components/ProducerRunReceiptProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ProducerRunReceiptProjection.cs)
  - [Components/ExternalTools/FormalReportPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/FormalReportPanel.cs)
  - [Components/ExternalTools/FormalReportFileSelection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/FormalReportFileSelection.cs)
  - [Components/ExternalTools/FormalReportPanelDisclosure.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/FormalReportPanelDisclosure.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Views/VerificationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/VerificationWorkspacePage.cs)
  - [Evidence](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Evidence)
  - [Views/DiagnosticsWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/DiagnosticsWorkspacePage.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **S07-VERIFICATION-T01.** Сохранить Evidence Matrix, SHA-bound report viewer, filters и compare, которые уже есть в UIv2.
- [ ] **S07-VERIFICATION-T02.** Перенести старые producer receipt summaries, reason codes и удобный подробный diagnostic inspector с explicit copy.
- [ ] **S07-VERIFICATION-T03.** Выделить tool execution, producer claim, candidate observation, independent verifier и coverage как пять раздельных сущностей.
- [ ] **S07-VERIFICATION-T04.** Добавить просмотр формального отчёта с strict exact manifest identity и limited disclosure; file selection только существующим admitted/picker contract.
- [ ] **S07-VERIFICATION-T05.** First mismatch/witness/assumptions переходы включать лишь при exact validated scope, иначе Unmapped/Blocked.
- [ ] **S07-VERIFICATION-T06.** Показать сводку missing evidence prerequisites без вывода PASS из exit=0 или имени отчёта.
- [ ] **S07-VERIFICATION-T07.** Сценарии corrupt/stale report, wrong Golden SHA, missing assumptions, contradictory receipts, native keyboard/UIA и no process launches.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Qualified proof принадлежит независимому верификатору; Studio не запускает SBY/EQY/MCY**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
