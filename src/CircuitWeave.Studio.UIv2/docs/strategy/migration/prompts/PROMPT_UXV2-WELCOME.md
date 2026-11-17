# Исполнительный промпт — UXV2-WELCOME · Guided Tasks, Recent и контролируемый Watcher UX16

## Роль

Ты — **Principal first-run/onboarding UX architect and secure publication lifecycle engineer**. Работай как Principal .NET 11 / WinUI 3 / Microsoft.UI.Reactor engineer, сохраняя immutable snapshots, secure-by-default UX и точную provenance identity.

## Вводные и источники

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`; основная ветка: `master`. Фаза: **UXV2-WELCOME**, приоритет **P1**.
- Обязательный план: [src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-WELCOME.md](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/docs/strategy/migration/PLAN_UXV2-WELCOME.md). Перед началом вновь прочитай актуальные `docs/strategy/README.md`, `SHARED-UX.md`, `DATA-AND-TRUST.md`, `DELIVERY-PLAN.md`, `ACCEPTANCE.md` и соответствующую S01–S08 стратегию.
- Старые рабочие источники для изучения (не копировать без аудита):
  - [Components/Onboarding/OnboardingPanel.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingPanel.cs)
  - [Components/Onboarding/OnboardingGuide.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingGuide.cs)
  - [StudioWorkbench.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/StudioWorkbench.cs)
  - [Components/WorkbenchNavigation.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/WorkbenchNavigation.cs)
- Новые интеграционные места (проверить текущее состояние):
  - [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs)
  - [Services/ReadOnlyProjectGateway.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs)
  - [Services/ProjectLoadGate.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectLoadGate.cs)
  - [Services/ProjectPicker.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs)
- Стартуй с нового фактического `master`; приведённый в плане SHA — историческая точка аудита, **не основание обходить обновлённые контракты**.

## Задачи к выполнению (по порядку)

- [ ] **UXV2-WELCOME-T01.** Расширить честный first-run NoProject до Welcome действий Open Publication/Explore Artifact/Inspect Tools/Import Template без автоимпорта.
- [ ] **UXV2-WELCOME-T02.** Перенести six-entry bounded Recent Publications в UI-local preferences; recheck availability и полную SHA/size validation при каждом reopen.
- [ ] **UXV2-WELCOME-T03.** Вернуть guided workflows Graph, Source/RTL, Waveforms, Evidence, Physical с точными prerequisites и blocked cases.
- [ ] **UXV2-WELCOME-T04.** Включить существующий StudioProjectWatcher как opt-in read-only stale notification, а не безусловный auto-accept changed bytes.
- [ ] **UXV2-WELCOME-T05.** Сохранить manual load priority, latest-wins cancellation, rollback A after failed B, display progress/cancel stage.
- [ ] **UXV2-WELCOME-T06.** Добавить safe diagnostic summary/copy без paths/secrets, glossary HWIR/RTL/PDK/Unqualified и понятное UI-only keyboard help.
- [ ] **UXV2-WELCOME-T07.** Проверить broken recent path, symlink, ACL, watcher overflow, wrong digest, empty profile и real producer HybridCPU publication.

## Технические ограничения

1. Scope C# изменений: **только** `src/CircuitWeave.Studio.UIv2/**` и UIv2 smoke/tests; producer, Contracts, ToolProviders, old WinUI, GitHub workflows не менять без отдельного согласованного PR.
2. Только уже принятые `StudioWorkspaceSession`/immutable snapshots; SHA-256 + byte length + unique identity + projectId/revision для any cross-document relation. No inferred source-map or name-based pair.
3. UIv2 **не** создаёт второй loader/parser/resolver/runner/registry/sandbox/verification authority. EDA source execution, генерация или подтверждение RTL недопустимы без owner-specific upstream contracts.
4. Работа с несколькими snapshot и async callbacks: latest wins, explicit cancellation, stale guards, отказ сохраняет предыдущую принятую публикацию. Никакого автоматического elevation `Unqualified` → `Qualified`/`Verified`.
5. Крупные выборки выполнять off Render с bounded paging/virtualization; Windows accessibility первична, не косметическая задача.

## Проверки до PR

- Добавь positive/negative pure smoke (TEST-ONLY fixtures) по каждой новой модели; отдельно wrong SHA/size, duplicate identity, stale cross-project, cancel, missing upstream data, empty state, keyboard/focus.
- Исполни на реальном Windows .NET 11: Release build, smoke, native GUI, DPI 100/125/150/200%, 1366×768 и 1440×900, UIA/Narrator/High Contrast, no unsolicited processes. При недоступном хосте честно `NotRun` и не утверждай PASS.
- Дополнительный блокер этой фазы: **Recent path hint не разрешает произвольную загрузку и не становится trusted manifest**. Реализуй надёжный `Blocked/NotAvailable` вместо fake data.

## Ожидаемый результат

Создай **один небольшой Draft PR** с фактическими изменениями и тестами для выбранного поднабора T-задач (не требуй big-bang). Обнови этот план, исходный strategy file, `PHASE_PROGRESS.md` и локальный implementation ledger: реализовано, не реализовано, что заблокировано, логи выполнения тестов, воспроизводимые шаги, ссылки на старые источники. При конфликтах повторно сверяй `master`, не переписывай чужие фазы; слияние делает пользователь. Ни один UI viewer не доказывает успешную аппаратную стадию.
