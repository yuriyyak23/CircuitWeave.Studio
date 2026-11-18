# UXV2-SETTINGS-SETUP · Настройки интерфейса, языка и мастер настройки внешних программ

**Приоритет:** P0/P1. **Состояние на актуальном master 18.11.2026:** **Partial, source merged (PR #48)**: Settings route, UI-only preferences, Recent-6 и passive wizard уже находятся в master. Native QA и complete localization **NotRun/Partial**; проверять через [post-merge register](OPEN_ITERATION_REGISTER_2026-11-18.md). **Исторический baseline ниже:** Planned / NotImplemented в UIv2 (состояние сверить с актуальным master перед реализацией). **Владение:** WinUI3/Reactor + локальные UI preferences; ToolProviders API остаётся единственным инструментальным контрактом. **Не изменять Core/ToolProviders policy без отдельного согласованного изменения.**

## Проверенный inventory (что есть и чего нет)

- В UIv2: `Localization/UiStrings.cs` определяет `UiLanguage.English/Russian` и несколько строк, но **не предоставляет сохранение/переключение языка для всей оболочки**; `DesignSystem/VisualDensity.cs` описывает `AppearancePreferences` и плотность, `State/UiLayoutState.cs` — размер и видимость, однако end-to-end persistence/settings UI не обнаружен.
- UIv2 `Program.cs` принимает лишь `--project`; отдельного settings/setup wizard и `--external-tools-profile` в нём пока нет.
- UIv2 `Views/ToolCenterWorkspacePage.cs` — только descriptive catalog. `ExternalToolStartupSettingsLoader`/approved hosts **уже существуют** в shared ToolProviders, а не в UIv2; нельзя добавлять второй JSON profile parser, registry или process runner.
- Старый `Program.cs` загружает `ShellLayoutStore`, `StudioAppearanceStore`, `OnboardingHintsStore` и `ExternalToolStartupSettingsLoader`, используя `StudioStartupCommandLine` с ``--external-tools-profile` `. Старые UI классы `internal`, прямой import не сработает.

## Заимствуемые референсы (точные файлы)

- [`Program.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Program.cs)
- [`StudioWorkbench.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/StudioWorkbench.cs)
- [`DesignSystem/StudioAppearanceStore.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioAppearanceStore.cs)
- [`DesignSystem/StudioDesignSystem.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/DesignSystem/StudioDesignSystem.cs)
- [`Shell/ShellLayoutState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Shell/ShellLayoutState.cs)
- [`Components/Onboarding/OnboardingPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingPanel.cs)
- [`Components/Onboarding/OnboardingGuide.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/Onboarding/OnboardingGuide.cs)
- [`Components/ExternalTools/InstallationReportPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/InstallationReportPanel.cs)
- [`Components/ExternalTools/ToolCenterProjection.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterProjection.cs)
- [`Components/ExternalTools/ToolCenterPanel.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterPanel.cs)
- [`Components/ExternalTools/ToolCenterHostSession.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.WinUI/Components/ExternalTools/ToolCenterHostSession.cs)

**Публичные реюзы / setup contracts:**

- [`src/CircuitWeave.Studio.ToolProviders/External/ExternalToolStartupSettings.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.ToolProviders/External/ExternalToolStartupSettings.cs)
- [`src/CircuitWeave.Studio.ToolProviders/External/ExternalToolProfileReader.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.ToolProviders/External/ExternalToolProfileReader.cs)
- [`src/CircuitWeave.Studio.ToolProviders/External/InstallationReportPathHint.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.ToolProviders/External/InstallationReportPathHint.cs)
- [`src/CircuitWeave.Studio.ToolProviders/External/ExternalToolSetupGuidance.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.ToolProviders/External/ExternalToolSetupGuidance.cs)
- [`src/CircuitWeave.Studio.Model/StudioStartupCommandLine.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.Model/StudioStartupCommandLine.cs)
- [`docs/architecture/EXTERNAL_TOOL_SETUP.md`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/architecture/EXTERNAL_TOOL_SETUP.md)
- [`config/external-tools.example.json`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/config/external-tools.example.json)
- [`eng/external-tools/New-ExternalToolProfile.ps1`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/eng/external-tools/New-ExternalToolProfile.ps1)

**UIv2 интеграция:**

- [`Program.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Program.cs)
- [`Application/StudioRoot.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs)
- [`Services/ReadOnlyProjectGateway.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs)
- [`Services/ProjectPicker.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs)
- [`Localization/UiStrings.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Localization/UiStrings.cs)
- [`DesignSystem/VisualDensity.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/DesignSystem/VisualDensity.cs)
- [`State/UiLayoutState.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/State/UiLayoutState.cs)
- [`Shell/MainMenuBar.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Shell/MainMenuBar.cs)
- [`Views/ToolCenterWorkspacePage.cs`](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Views/ToolCenterWorkspacePage.cs)

## Поэтапный план (Settings / Setup Wizard)

- [ ] **SET-01 — Shell routing:** добавить Settings view/menu и route к Setup Wizard, команда только UI-only. Не нарушить `Project Overview` и immutable accepted snapshot.
- [ ] **SET-02 — UI language:** переключение `English` / `Русский` с bounded versioned local preferences; менять только UI strings. Не переводить и не переписывать C# / SV / VCD / manifests / tool output, не делать Roslyn/HDL parser.
- [ ] **SET-03 — Appearance:** `System/Light/Dark`, density `Comfortable/Balanced/Compact`, размеры шрифта и reduce motion в отдельном UI-only persistence; сброс invalid JSON/ACL/link к default без исключений в Render.
- [ ] **SET-04 — Wizard welcome:** короткий help/проверка first-run, Open Publication, Recent (макс. 6; revalidation через единый loader), Guided Tasks; Cancel не меняет уже принятую публикацию.
- [ ] **SET-05 — Paths:** отдельные поля/pickers для `studio.project.json`, `external-tools.local.json`, installation report, install root (опционально), с явным отображением выбранного пути и типом пути; не считать downloader cache installed root.
- [ ] **SET-06 — Tool profile validation:** прочитать существующий `circuitweave.studio.external-tools-profile/v1` через `ExternalToolStartupSettingsLoader.LoadForInspectionAsync` и `ExternalToolProfileReader.ReadAsync`; различить `NotFound`, `Configured`, `Inspected`, `HostAvailable`, `Blocked`; report/download metadata не дают approvals.
- [ ] **SET-07 — Инструкция установки:** показывать `Install-ExternalTools.ps1` только при наличии (plan-only по умолчанию, `-Install` только внешнее явное решение пользователя), `New-ExternalToolProfile.ps1 -OutputPath <chosen>`; безопасный copy-command/link к инструкции. Мастер UIv2 **не запускает PowerShell, downloader, EDA или Python** при открытии и Finish. При отсутствии checkout показать «setup scripts unavailable here».
- [ ] **SET-08 — Versioning/security:** `%LOCALAPPDATA%/CircuitWeaveStudio` для локальных preferences; профили/пины не копировать внутрь project, не логировать secret paths по умолчанию; no symlink/reparse points и fail closed. Допустимы disabled input + reason, не fake Ready.
- [ ] **SET-09 — Wiring:** `Program` опционально принимает explicit ``--external-tools-profile` ` через уже существующий startup contract лишь после проверки совместимости; `StudioRoot` получает settings snapshot; Tool Center использует **тот же** inspected profile state. При недоступном публичном адаптере показать Blocked и вынести integration в отдельный PR.
- [ ] **SET-10 — Minimal validation:** не больше трёх узконаправленных тестов (invalid settings, change language keeps source bytes, cancel/tool no-launch). Windows .NET 11 GUI/UIA/DPI — deferred acceptance через GitHub runner с честным `NotRun`.

## Отличия установки / выбора путей / разрешения на запуск

1. **Установка инструментов** — отдельные скрипты/оператор, не `Render`, не факт готовности профиля.
2. **Путь** — локальный machine preference и явный picker, сам по себе не повышает состояние в `Ready`.
3. **Profile pin** — `id`, `version`, `executable`, SHA-256 и runtime map; `ExternalToolProfileReader` валидирует форму, инспекция перепроверяет байты.
4. **Approval** — отдельное краткоживущее user gesture в existing approved host, UIv2 не создаёт его заново.

## Definition of Done и границы проверки

В PR виден работающий Settings/Setup path через menu → native UI → validate → summary/cancel, есть UI-only storage, snapshot safety, ясный статус tool profile и ссылки на скрипты. Один маленький PR может реализовать только часть SET-01…SET-10 с явно открытыми пунктами. **Среды .NET 11 локально нет**: без местного `dotnet` не требовать запуск; GitHub Actions отчёт использовать как доступный сигнал, отсутствие шагов/логов записывать как NotRun/Unknown. Ни одна операция wizard не является разрешением инструмента.


## Draft source increment — safe Settings/Setup (18.11.2026)

Baseline master: 9eb44128f424d20407b4cd28d3354aa823e598ab. Implementation ledger:
[UXV2_SETTINGS_SETUP_SAFE_SLICE](PLAN_UXV2-SETTINGS-SETUP.md).

- **SET-01** source implemented: Settings utility tab in existing Stage TabView, File/View/Tools/Help and Command Palette.
- **SET-02** partial: one versioned local UiLanguage preference and menu/wizard/NoProject strings; S01–S08 page bodies remain untranslated. Published bytes stay original.
- **SET-03** partial: persisted theme/density/reduced-motion; native root RequestedTheme and wizard spacing; shell-wide density/motion/High Contrast QA remains NotRun.
- **SET-04/05** partial: six-step UI, explicit picker paths, bounded six-entry Recent, revalidation through original loader. Extended guided tasks and opt-in watcher remain open.
- **SET-06** partial: shared ToolProviders passive loader/profile reader, separate Downloaded/Declared/Configured/Inspected/Approved NO; native runtime/host identity and approval remain blocked.
- **SET-07** partial: checkout scripts checked at user-triggered inspection, copy-only pin command if both exist. **Installer Install-ExternalTools.ps1 absent from audited master** (only New-ExternalToolProfile.ps1 and Test-ExternalToolProfile.ps1 present); show unavailable, never run scripts.
- **SET-08/09** partial: bounded atomic UI-only store with link checks; StudioRoot / Tool Center share the same in-memory passive inspection. No new JSON tool profile parser/runner, no optional startup CLI override yet.
- **SET-10** three smoke source assertions added; CI and native UIA/Narrator/DPI are **NotRun** until actual runs/logs are obtained.

No setup action installs software, changes publication artifacts or confers verification/execution authority. This plan is not a claim of merged code or completed Windows acceptance.

## SET-01 · Setup picker completion ownership

Native Setup path picks now use a dedicated latest-request gate. A new pick,
reopened or changed draft, leaving Settings through the stage controls, Finish,
Cancel, accepted publication replacement or teardown invalidates old results.
The current completion may stage only a valid profile, report or root hint.
Native Cancel leaves the draft and saved preferences intact. No inspection,
preference write or tool launch is initiated by staging a pick.

Two contract smoke assertions cover superseded or cancelled picks and invalid
hints. Native picker/ACL and Settings–Tool Center alignment remain open.
Windows build, smoke and native acceptance are NotRun without executed steps.

## SET-09 · Tool Center inventory and saved profile scope

Tool Center now uses the same current passive capture for inventory counts,
profile/report paths and executable pins. A stale capture hides setup inventory
until refresh completes. Settings diagnostics remain tied to the staged Setup
draft. A successful Finish that changes the profile path activates the new
passive capture. At startup an explicit CLI profile takes precedence over the
saved hint, and Refresh retries the most recent selected path.

The active ToolProfileSmoke adds one capture-scope assertion. Native picker,
ACL, UIA and remaining localization still require acceptance. No setup action
grants approval or starts a process.

## SET-03 · Предпросмотр и применение темы оболочки

Настройки сразу показывают System, Light или Dark на корневом Grid оболочки.
При выходе из активной вкладки Settings интерфейс возвращается к сохранённой теме.
Finish сохраняет выбор для следующего запуска, Cancel отбрасывает черновик.
Корень оболочки применяет RequestedTheme и фоновый ресурс Reactor декларативно.

Windows-приёмка: из Dark выберите Light и проверьте фон, текст и элементы
управления в текущем окне. Повторите с System и Dark. Проверьте Cancel,
возврат к Settings после смены вкладки, Finish, перезапуск и High Contrast.
Нативная проверка требует запуска UI на Windows.
