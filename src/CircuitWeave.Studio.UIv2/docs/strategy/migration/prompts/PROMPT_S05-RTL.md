# Исполнительный промпт — S05 · SystemVerilog, netlist и диагностика

## Роль

Ты — **Principal SystemVerilog/RTL tooling integration engineer and native code-editor architect**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **S05-RTL**, приоритет **P1**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S05-RTL.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_S05-RTL.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/SystemVerilogCodeView.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/SystemVerilogCodeView.cs)
  - [Components/CodeWorkbench.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeWorkbench.cs)
  - [Components/CodeViewerModel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/CodeViewerModel.cs)
  - [Components/ExternalTools/YosysNetlistPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/YosysNetlistPanel.cs)
  - [Components/ExternalTools/YosysConnectivityView.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/YosysConnectivityView.cs)
  - [Components/ExternalTools/VeribleLintPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/VeribleLintPanel.cs)
  - [Components/ExternalTools/SlangDefinitionPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/SlangDefinitionPanel.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Views/RtlWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/RtlWorkspacePage.cs)
  - [Rtl](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Rtl)
  - [Views/DiagnosticsWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/DiagnosticsWorkspacePage.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **S05-RTL-T01.** Сохранить read-only RTL viewer, bounded lexical navigation, netlist connectivity и диагностику в UIv2.
- [ ] **S05-RTL-T02.** Перенести улучшенные old code-document controls: per-artifact tabs, compare, selection/search and syntax/diagnostic panels.
- [ ] **S05-RTL-T03.** Подключить Yosys JSON connectivity только как validated producer artifact с bounded parser/reader текущего SDK, без универсального SV parser.
- [ ] **S05-RTL-T04.** Перенести ясную разницу between lint candidate, published diagnostics, accepted RTL и independently verified correspondence.
- [ ] **S05-RTL-T05.** Verible/Slang/Yosys выводить через existing pinned host только при явно разрешённой операции, source execution оставить Blocked по isolation gate.
- [ ] **S05-RTL-T06.** Связать source/HWIR/RTL сигналы только по exact typed mapping и двум sha, F12 при отсутствии relation disabled.
- [ ] **S05-RTL-T07.** Проверить malformed SV, duplicate module names, stale artifact, huge netlist, keyboard/UIA, no implicit launches.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **SV compilation, compiler source-map authority и EDA host ownership вне UIv2**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
