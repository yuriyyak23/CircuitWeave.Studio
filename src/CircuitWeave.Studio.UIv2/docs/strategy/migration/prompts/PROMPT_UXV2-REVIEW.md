# Исполнительный промпт — UXV2-REVIEW · Review Bookmarks и Safe Report Export UX19

## Роль

Ты — **Principal engineering review/provenance engineer and privacy-preserving report export architect**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-REVIEW**, приоритет **P2**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-REVIEW.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-REVIEW.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/WorkbenchDocuments.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchDocuments.cs)
  - [Components/WorkbenchLayoutStore.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchLayoutStore.cs)
  - [Components/TraceabilityExplorer.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/TraceabilityExplorer.cs)
  - [Components/VerificationDashboard.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/VerificationDashboard.cs)
  - [refactoring/UX19-review-workspace.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/refactoring/UX19-review-workspace.md)
- Новые интеграционные места (проверить текущее состояние):
  - [Review/ReviewBookmark.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Review/ReviewBookmark.cs)
  - [State/ArtifactDocumentIdentity.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/ArtifactDocumentIdentity.cs)
  - [Views/VerificationWorkspacePage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/VerificationWorkspacePage.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-REVIEW-T01.** Это новое направление по UX19 roadmap, не заявлять готовый old Review Workspace если его не было.
- [ ] **UXV2-REVIEW-T02.** Добавить user-created review session с exact project/revision/artifact SHA/selected object без модификации публикации.
- [ ] **UXV2-REVIEW-T03.** Сделать bounded bookmarks, curated findings и local notes в отдельном UI-only store с sanitization/privacy.
- [ ] **UXV2-REVIEW-T04.** Показывать orphaned/stale annotations после смены публикации, не пытаться открыть чужой path или подменить SHA.
- [ ] **UXV2-REVIEW-T05.** Генерировать preview summary с точным provenance и видимым UNQUALIFIED/NOT SIGNOFF disclaimer.
- [ ] **UXV2-REVIEW-T06.** Перед export Markdown/JSON дать явный user consent и preview sensitive absolute paths, code, tool logs, license/IP.
- [ ] **UXV2-REVIEW-T07.** Выполнять collision-safe write только через выбранный локальный Save Picker, cancellation must not write a file.
- [ ] **UXV2-REVIEW-T08.** Проверить malicious notes, wrong project, symlink path, export denial, leakage, UIA/accessibility.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Ни review, ни пользовательские notes не повышают confidence hardware evidence**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
