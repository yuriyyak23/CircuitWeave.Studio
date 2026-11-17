# Исполнительный промпт — UXV2-IMPORT · C# Template Wizard UX12 (явно авторский workflow)

## Роль

Ты — **Principal Roslyn C# syntax-intake engineer and secure explicit authoring workflow designer**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-IMPORT**, приоритет **P2**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-IMPORT.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-IMPORT.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/ImportWizard/ImportWizardWindow.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/ImportWizardWindow.cs)
  - [Components/ImportWizard/ImportWizardWorkflow.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/ImportWizardWorkflow.cs)
  - [Components/ImportWizard/ImportModels.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/ImportModels.cs)
  - [Components/ImportWizard/TemplatePreviewPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/TemplatePreviewPanel.cs)
  - [Components/ImportWizard/LegacyImportWizardWindow.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ImportWizard/LegacyImportWizardWindow.cs)
  - [StudioFilePicker.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/StudioFilePicker.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs)
  - [Services/ProjectPicker.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs)
  - [Views/SourceWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/SourceWorkspacePage.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-IMPORT-T01.** Ввести отдельную команду Import C# Template, которая никогда не запускается при открытии read-only publication.
- [ ] **UXV2-IMPORT-T02.** Перенести пятишаговый C# syntax-only wizard scan files→types/warnings→preview→plan→explicit Create с native owner-bound picker.
- [ ] **UXV2-IMPORT-T03.** Использовать существующий SourceAnalyzer/ImportWizardWorkflow из старого приложения либо выделенный reusable adapter без второго Roslyn admission/RTL compiler.
- [ ] **UXV2-IMPORT-T04.** Проверять content fingerprint после анализа и перед записью, merge scans с ручными выборками, exclude reparse roots, bounded scanning/cancel.
- [ ] **UXV2-IMPORT-T05.** Записывать только новые collision-safe files в явно выбранную локальную target directory; ни байта в immutable artifact tree.
- [ ] **UXV2-IMPORT-T06.** Показать результат Written/Skipped/Failed, безопасные diagnostics, Show Folder only user gesture, open preview as test-only template not Verified HW.
- [ ] **UXV2-IMPORT-T07.** Тестировать changed same-path source, ACL, symlink, owner HWND, cancel, duplicate type IDs and hostile path.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Нельзя трактовать syntax-to-template как C#→HWIR/RTL/verified compilation**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
