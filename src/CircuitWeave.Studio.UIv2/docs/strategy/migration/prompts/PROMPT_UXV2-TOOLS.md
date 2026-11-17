# Исполнительный промпт — UXV2-TOOLS · Safe Tool Capability Inspector UX11

## Роль

Ты — **Principal EDA runtime-security integration engineer and tool capability UX architect**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-TOOLS**, приоритет **P1**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-TOOLS.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-TOOLS.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/ExternalTools/ToolCenterPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterPanel.cs)
  - [Components/ExternalTools/ToolCenterProjection.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterProjection.cs)
  - [Components/ExternalTools/ToolCenterHostSession.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterHostSession.cs)
  - [Components/ExternalTools/ExternalToolCapabilitiesPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ExternalToolCapabilitiesPanel.cs)
  - [Components/ExternalTools/InstallationReportPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/InstallationReportPanel.cs)
  - [Components/ExternalTools/WaveformViewerPreviewPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/WaveformViewerPreviewPanel.cs)
  - [Components/ExternalTools/VeribleLintPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/VeribleLintPanel.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Views/ToolCenterWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/ToolCenterWorkspacePage.cs)
  - [Integrations/ToolRouteCatalog.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ToolRouteCatalog.cs)
  - [Integrations/ExternalViewerContract.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Integrations/ExternalViewerContract.cs)
  - [Tooling/ToolReadiness.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Tooling/ToolReadiness.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-TOOLS-T01.** Сохранить descriptive catalog и добавить read-only local profile/runtime declaration inventory через существующую безопасную интеграцию.
- [ ] **UXV2-TOOLS-T02.** Перенести различение DownloadMetadata/SourceCheckout/Configured/InspectedBinary/HostAvailable/Blocked с конкретными reason codes.
- [ ] **UXV2-TOOLS-T03.** Показывать SHA-pinned tool/runtime, reported installation, missing DLL, expected version, stale/approval-not-granted без ложного Ready.
- [ ] **UXV2-TOOLS-T04.** One-use inspect/approve/fixed-argv version and GTKWave handoff могут вызываться только existing ToolCenterHostSession после explicit gesture и отдельного security QA.
- [ ] **UXV2-TOOLS-T05.** Не переносить в UIv2 second ApprovedToolRegistry/ToolBridge/executor/sandbox, downloader, arbitrary shell commands.
- [ ] **UXV2-TOOLS-T06.** Разбить адекватные UX adapters: Yosys JSON read, Verible lint, Graphviz candidate, GTKWave, formal reports, CSR/IP metadata как безопасные pass-through.
- [ ] **UXV2-TOOLS-T07.** Пройти refusal/cancel/timeout/pin mismatch/symlink/source execution blocked/native no-launch regression.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Источник полномочий approved host, external tools isolation roadmap и security integration owner**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
