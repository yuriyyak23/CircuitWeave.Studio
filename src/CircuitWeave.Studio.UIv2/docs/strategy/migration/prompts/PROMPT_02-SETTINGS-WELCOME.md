# Промпт 02-SETTINGS-WELCOME — Settings Wizard, язык, внешний путь/профиль и Welcome

## Роль

Ты — **Principal Windows settings UX, localization and safe setup/onboarding engineer**. Работай с кодом, как главный инженер UIv2, а не как автор дорожной карты: цель — один маленький полезный Draft PR с обновлением документации.

## Вводные

- Репозиторий: `yuriyyak23/CircuitWeave.Studio`, ветка `master`; только `src/CircuitWeave.Studio.UIv2/**` + существующий UIv2 Smoke. **Приоритет:** P0/P1.
- Планы соответствующих фаз: [UXV2-SETTINGS-SETUP](../PLAN_UXV2-SETTINGS-SETUP.md), [UXV2-WELCOME](../PLAN_UXV2-WELCOME.md), [UXV2-BASE](../PLAN_UXV2-BASE.md). Текущий [wiring audit](../WIRING_AND_SETTINGS_AUDIT.md) и [общие правила](../EXECUTION_RULES.md) обязательны.
- **Уже есть в UIv2:** UIv2 умеет вручную принимать `studio.project.json`, показывает Overview и каталог инструментов; **нет полноценного Settings/Setup Wizard, persistent языка, Recent и проверенного профиля инструмента**. Старый WinUI предоставляет примеры preference stores, но НЕ полностью переносимый Setup Wizard.

## Код старой версии, который изучить для переноса

- [`Program.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Program.cs)
- [`StudioWorkbench.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/StudioWorkbench.cs)
- [`DesignSystem/StudioAppearanceStore.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioAppearanceStore.cs)
- [`DesignSystem/StudioDesignSystem.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioDesignSystem.cs)
- [`Components/Onboarding/OnboardingPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingPanel.cs)
- [`Components/Onboarding/OnboardingGuide.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingGuide.cs)
- [`Components/ExternalTools/InstallationReportPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/InstallationReportPanel.cs)
- [`Components/ExternalTools/ToolCenterProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterProjection.cs)
- [`Shell/ShellLayoutState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/ShellLayoutState.cs)
- [`Accessibility/Ux14Interaction.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Accessibility/Ux14Interaction.cs)

## Реальные точки интеграции UIv2 (не дублировать)

- [`Program.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Program.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
- [`Pages/ProjectOverviewPage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs)
- [`Services/ProjectPicker.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs)
- [`Services/ReadOnlyProjectGateway.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs)
- [`Localization/UiStrings.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Localization/UiStrings.cs)
- [`DesignSystem/VisualDensity.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/DesignSystem/VisualDensity.cs)
- [`State/UiLayoutState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs)
- [`Views/ToolCenterWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/ToolCenterWorkspacePage.cs)
- [`Shell/MainMenuBar.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/MainMenuBar.cs)

## Какие классы переносить / импортировать

Ориентиры/реюз: `OnboardingPanel`, `OnboardingAssessment`, `OnboardingRecentStore`, `OnboardingHintsStore`, `StudioAppearanceStore`, `StudioThemeChoice/StudioDensity`, `ShellLayoutStore` — **internal old UI, переносить подход**, не ссылаться на старую сборку. UIv2: `UiStrings`, `UiLanguage`, `AppearancePreferences`, `UiLayoutState`, `StudioRoot`. **Публичные сервисы провайдера** (нужна отдельная проверка `ProjectReference`): `ExternalToolStartupSettingsLoader.LoadForInspectionAsync`, `ExternalToolProfileReader.ReadAsync`, `ExternalToolSetupGuidance.BuildMessage`, `InstallationReportPathHint.FindProfile`, `ExternalToolSetupDiagnostics`. Не писать второй JSON parser или файл профиля вручную.

## Задачи и полная обвязка

1. Создать явный доступный экран `Settings` и пошаговый `Setup Wizard`: ① Welcome/публикация → ② интерфейсный язык English/Русский, theme System/Light/Dark, density, reduced motion → ③ каталоги/пути рабочего проекта и Recent (только UI hints) → ④ Local External Tools Profile path и installation-report path → ⑤ passive validate/diagnostics с различением Downloaded/Declared/Configured/Inspected/Approved → ⑥ Summary/Finish. Back/Cancel ничего не записывает в публикацию.
2. UI язык: единый `UiLanguage` и versioned bounded user-local preference (без symlinks), `UiStrings` расширить для меню/форм/empty states; публикации и tool receipts показывать в оригинале; не путать UI language с C#/SystemVerilog artifact kind.
3. Только явный Windows picker для путей. Профиль `external-tools.local.json` — единственный machine-local источник pin `id/version/executable/sha256` и typed runtime; показать реальный selected root и **кнопку открыть инструкции**, а не автоматически устанавливать программы.
4. Мастер *не* скачивает/запускает инструменты. Для установки показать пути к существующим `eng/external-tools/{Install-ExternalTools,New-ExternalToolProfile}.ps1` и копируемую команду; если checkout/scripts отсутствуют — сказать, что установка отсюда недоступна. Для генерации pin — переход в существующий workflow/scripts **по явному действию пользователя**, не подменять policy.
5. Recent 6: persisted bounded, повторная валидация через `StudioWorkspaceLoader` при выборе, Empty/Refused/Cancel retain old snapshot. Настройки и hint не grant tool execution; отдельные ошибки прав доступа/invalid JSON показывать безопасно.
6. Внесение в обвязку: File/View/Tools/Help menu + Command Palette; `StudioRoot` принимает новое state/settings и обновляет UI, без чтения диска в `Render()`; не создавать новый EDA registry.

## Минимальные проверки и отчётность

- **Только затронутые инварианты:** 3 проверки: неверная настройка/ACL/symlink => safe default и no launch; переключение языка не меняет artifact bytes; Recent/Cancel сохраняет accepted snapshot.
- Не создавать десятки тестов; при отсутствии локального Windows/.NET 11 использовать GitHub Actions и честный `CI NotRun/Failure/Unknown` без догадок. Native UIA/Narrator/DPI — deferred gate, **не причина отказываться от PR**.
- В описании PR укажи: старый класс → новый класс, точную связку menu/route/state/picker/profile (если есть), что работает, что `Blocked`, 1–3 сценария, CI logs/отсутствие steps; обнови план и phase ledger. Merge делает пользователь.

## Общие правила выполнения и приёмки

1. **Только актуальный `master`**: заново проверить каждую функцию и путь из источников; документация описывает функциональный референс, а не готовый взаимозаменяемый класс. Реализовывать маленьким независимым **Draft PR**, не менять чужие фазы. `docs/strategy/migration/PLAN_*.md`, норматива `docs/strategy/{SHARED-UX,DATA-AND-TRUST,ACCEPTANCE,DELIVERY-PLAN}.md` обязательны.
2. **Нет локальной .NET 11/Windows среды.** Не предлагать обязательную локальную сборку, установку SDK, множество тестовых проектов, ручные скриншоты или многодневную матрицу DPI как условие создания PR. Проверить доступные GitHub Actions и написать `CI PASS/FAIL/NotRun` по факту; если job не начал шаги или журнал недоступен — `Infrastructure/Unknown`, **не придумывать причину**. В отдельном follow-up/acceptance gate оставить native WinUI keyboard, UIA/Narrator, High Contrast и DPI для реального Windows-раннера, но **не блокировать создание Draft PR** отсутствием среды.
3. **Сокращённые тесты:** сохранить или добавить **1–3 точечных assertion/scenario** только на затронутые identity/state/security правила (например stale revision, wrong SHA, cancel/no launch); переиспользовать существующий `tests/CircuitWeave.Studio.UIv2.Smoke` при необходимости. Не дублировать все наследованные UX-тесты, не писать новые обширные harness'ы без фактического дефекта. Для чисто документального/визуального изменения допустим ручной checklist без новых тестовых файлов.
4. UIv2 читает только immutable `StudioWorkspaceSession` из единственного `StudioWorkspaceLoader` через `ReadOnlyProjectGateway`; project/revision/artifactId/SHA/byteLength должны совпадать. Любой ambiguous, missing, stale или wrong SHA => `NotAvailable/Blocked/Unmapped`. Без второго parser/resolver/ToolBridge/registry/verifier, без автозапуска EDA и повышения producer PASS/`Unqualified` до `Verified`.
5. В PR: указать точно изменённые классы и обвязку (UI route/menu/command/state/picker/props/DI/project references), контракты и пробелы, реальные тестовые результаты, краткую запись в phase ledger и незакрытые задачи. Не утверждать о готовности UIA/Windows без результатов.
