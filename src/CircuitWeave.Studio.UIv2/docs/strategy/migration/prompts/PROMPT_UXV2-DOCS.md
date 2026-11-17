# Исполнительный промпт — UXV2-DOCS · Artifact Tabs, split, focus и keyboard UX

## Роль

Ты — **Principal native document workspace UX architect, immutable snapshot identity and focus engineer**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-DOCS**, приоритет **P0**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-DOCS.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-DOCS.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/WorkbenchDocuments.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs)
  - [Components/WorkbenchArtifactDocumentPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchArtifactDocumentPanel.cs)
  - [Components/WorkbenchTabs.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchTabs.cs)
  - [Components/WorkbenchNavigationSurface.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigationSurface.cs)
  - [Components/WorkbenchLayoutStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs)
  - [Accessibility/Ux14ExactDefinition.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14ExactDefinition.cs)
  - [Accessibility/Ux14PalettePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14PalettePanel.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Navigation/DocumentWorkspace.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Navigation/DocumentWorkspace.cs)
  - [State/ArtifactDocumentIdentity.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/ArtifactDocumentIdentity.cs)
  - [Shell/DocumentTabHost.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/DocumentTabHost.cs)
  - [Shell/ShellPalettePanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/ShellPalettePanel.cs)
  - [Commands/CommandPaletteIndex.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Commands/CommandPaletteIndex.cs)
  - [State/UiLayoutState.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-DOCS-T01.** Сохранить уже внедрённые stage tabs/MRU/Back/Forward/Ctrl+P/Shift+P; не делать второй keyboard router.
- [ ] **UXV2-DOCS-T02.** Перенести full document key projectId/revision/artifactId/sha256/viewKind/selection с проверкой unique admitted artifact.
- [ ] **UXV2-DOCS-T03.** Добавить разные artifact tabs в общем TabView, pin/reorder/favorites и guards на stale/duplicate SHA, закрытие с MRU focus fallback.
- [ ] **UXV2-DOCS-T04.** Реализовать split-view с двумя независимо прокручиваемыми документами и независимым selection, без implicit cross-probe.
- [ ] **UXV2-DOCS-T05.** Сделать persist local UI-only layout/history с bounded JSON, symlink/reparse/ACL guard и повторной validation sha/size при restore.
- [ ] **UXV2-DOCS-T06.** Добавить deterministic focus restoration, Ctrl+Tab/MRU, command palette/Quick Open без tool execution; F12 лишь после unique exact source-map.
- [ ] **UXV2-DOCS-T07.** Тестировать lost focus, keyboard collisions, project A→B, refused reload, wrong SHA, popup cancellation, UIA/Narrator/DPI.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Artifact tabs не превращаются в hardware claims; никаких автоматических relation по displayName**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
