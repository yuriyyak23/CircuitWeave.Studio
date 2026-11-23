# UXV2-SETTINGS-SETUP · Настройки интерфейса, языка и мастер настройки внешних программ

**Приоритет:** P0/P1. **Текущая локальная сверка 23.11.2026:** Settings route, versioned UI-only preferences, Recent-6, passive setup wizard and Tool Center profile reading are implemented in UIv2. Theme native Finish/restart/Cancel and profile/sample flows have focused evidence; broad native accessibility and complete localization remain open. Entries below are historical baselines or dated implementation notes, not hosted-CI evidence. **Владение:** UIv2/Reactor + локальные UI preferences; ToolProviders API остаётся единственным инструментальным контрактом. **Не изменять Core/ToolProviders policy без отдельного согласованного изменения.**

## Исторический inventory и текущая сверка

Ниже исходный inventory, он больше не описывает актуальное состояние без пометок последующих итераций. Срез 23.11.2026: UIv2 уже предоставляет versioned local preferences через `UiPreferenceStore`, явные Settings/Setup и Recent, сохранение при Finish, пассивную загрузку профиля ToolProviders и явное bounded сохранение layout. Native UI/restart/accessibility acceptance остаётся NotRun; локально установлен .NET 11.

- **Исторически:** `Localization/UiStrings.cs` содержал ограниченный набор переводов, а settings persistence ещё не был обнаружен. Сейчас предпочтения языка/темы/плотности/reduced motion сохраняются локально; локализация S01–S07 и shell-wide acceptance остаются открытыми.
- Current UIv2 has a Settings/Setup wizard routed through `StudioRoot`; `Program.cs` has no optional `--external-tools-profile` override. Profile path selection and reading use the shared ToolProviders contract.
- UIv2 `Views/ToolCenterWorkspacePage.cs` shows a descriptive catalog plus passive local profile/runtime inventory. `ExternalToolStartupSettingsLoader`/approved hosts **уже существуют** в shared ToolProviders, а не в UIv2; нельзя добавлять второй JSON profile parser, registry или process runner.
- Старый `Program.cs` загружает `ShellLayoutStore`, `StudioAppearanceStore`, `OnboardingHintsStore` и `ExternalToolStartupSettingsLoader`, используя `StudioStartupCommandLine` с ``--external-tools-profile` `. Старые UI классы `internal`, прямой import не сработает.

## Архивные референсы старого WinUI (не цель модернизации)

Перечисленные ниже файлы сохранены только как исторический контекст. Дальнейшие изменения выполняются в UIv2 и shared contracts; старый WinUI не изменять и не развивать.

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

- [x] **SET-01 — Shell routing:** Settings view/menu/Setup Wizard route are in the existing shell and were reached in native Release x64 UI. User-facing shell routing is implemented; broader UIA/accessibility remains a separate gate.
- [~] **SET-02 — UI language:** English/Russian is persisted through bounded versioned local preferences and changes UI-owned strings only. Full shell and S01–S08 localization plus native acceptance remain open.
- [~] **SET-03 — Appearance:** System/Light/Dark, density and reduced-motion are persisted; native Finish/restart and Cancel were confirmed for Theme only. Complete field-by-field native persistence, shell-wide density/motion, invalid JSON/ACL/link recovery and High Contrast remain open.
- [~] **SET-04 — Wizard welcome:** first-run help, Open Publication, bounded Recent/revalidation, guided actions and Cancel are implemented; missing-manifest coordinator negative smoke passes. Full import/template journey, watcher overflow and native stale Recent acceptance remain open.
- [~] **SET-05 — Paths:** distinct project/profile/report/root pickers and path labels exist; native Tool Center selected-profile persistence and sample Recent persistence were checked. Picker ACL/denial and all hint lifecycle combinations remain open.
- [~] **SET-06 — Tool profile validation:** shared `ExternalToolStartupSettingsLoader.LoadForInspectionAsync` and `ExternalToolProfileReader.ReadAsync` read the local profile. Current passive inspection found 10 configured pins; 10/10 executable and 656/656 typed runtime file hashes match. Approval remains `NotRun`, `HostAvailable=0`; command-line versions, full dynamic closure and source execution remain unqualified/Blocked.
- [~] **SET-07 — Setup instructions:** source-checkout guidance and copy-only profile command exist when scripts are available; the published application correctly reports scripts unavailable. This wizard never runs PowerShell, downloader, EDA or Python. Installer UX in a source checkout still needs native review.
- [~] **SET-08 — Versioning/security:** UI preferences use a bounded versioned atomic local store and reject linked path components; profiles/pins remain outside projects. ACL-denied native behavior, broader corruption recovery and secret-path logging review remain open.
- [~] **SET-09 — Wiring:** StudioRoot and Tool Center use the shared passive profile capture; native Tool Center loaded the persisted selected profile. The optional startup CLI override remains absent; do not add another registry/parser/runner.
- [~] **SET-10 — Validation:** valid field round-trip, invalid enum rejection, Cancel and no-launch code paths have smoke coverage; native Theme Finish/restart/Cancel, profile read, one explicit SHA/PE inspection, and sample/Recent were observed. Windows hosted CI, Narrator, High Contrast, DPI 100–200%, broad keyboard/focus/UIA and runtime gates remain `NotRun`.

## Отличия установки / выбора путей / разрешения на запуск

1. **Установка инструментов** — отдельные скрипты/оператор, не `Render`, не факт готовности профиля.
2. **Путь** — локальный machine preference и явный picker, сам по себе не повышает состояние в `Ready`.
3. **Profile pin** — `id`, `version`, `executable`, SHA-256 и runtime map; `ExternalToolProfileReader` валидирует форму, инспекция перепроверяет байты.
4. **Approval** — отдельное краткоживущее user gesture в existing approved host, UIv2 не создаёт его заново.

## Definition of Done и границы проверки

Settings/Setup path реализован через menu → UI → validate → summary/cancel; preferences ограничены UI-only storage, настройки фиксируются на Finish, а tool profile остаётся пассивным. File round-trip smoke PASS. Native Windows x64 smoke 23.11.2026: значения Russian/Light/Compact/reduced-motion-off сохраняются при Finish и отображаются после закрытия/повторного запуска; Recent sample survived restart and was re-admitted. Это не полный DPI/accessibility acceptance. Tool profile в native Tool Center прочитан: 12 downloaded / 19 declared / 10 configured, host adapter unavailable, approval NO; passive wizard сообщает paths/declarations only, NOT runtime qualified. Hosted status этой рабочей ревизии NotRun/Unknown; workflow пока локальный. Ни одна операция wizard не является разрешением инструмента.


## Draft source increment — safe Settings/Setup (18.11.2026)

Baseline master: 9eb44128f424d20407b4cd28d3354aa823e598ab. Implementation ledger:
[UXV2_SETTINGS_SETUP_SAFE_SLICE](PLAN_UXV2-SETTINGS-SETUP.md).

- **SET-01** source implemented: Settings utility tab in existing Stage TabView, File/View/Tools/Help and Command Palette.
- **SET-02** partial: one versioned local UiLanguage preference and menu/wizard/NoProject strings. Native review confirmed mixed localization: several menu and Setup strings are Russian while Project Overview, guided tasks and engineering labels remain English. S01–S08 content localization remains open. Producer values, evidence states, artifact identities and published bytes stay verbatim.
- **SET-03** partial: persisted theme/density/reduced-motion; native root RequestedTheme and wizard spacing; shell-wide density/motion/High Contrast QA remains NotRun.
- **SET-04/05** partial: six-step UI, explicit picker paths, bounded six-entry Recent, revalidation through original loader. Extended guided tasks and opt-in watcher remain open.
- **SET-06** partial: shared ToolProviders passive loader/profile reader, separate Downloaded/Declared/Configured/Inspected/Approved NO; native runtime/host identity and approval remain blocked.
- **SET-07** partial: checkout scripts checked at user-triggered inspection, copy-only pin command if both exist. **Installer Install-ExternalTools.ps1 absent from audited master** (only New-ExternalToolProfile.ps1 and Test-ExternalToolProfile.ps1 present); show unavailable, never run scripts.
- **SET-08/09** partial: bounded atomic UI-only store with link checks; StudioRoot / Tool Center share the same in-memory passive inspection. No new JSON tool profile parser/runner, no optional startup CLI override yet.
- **SET-10** file round-trip and local native restart checks PASS. Hosted CI, Narrator, High Contrast, DPI 100–200%, broad keyboard/focus and UIA acceptance remain **NotRun** until separate execution/logs.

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

## SET-08 · Tool Center / Settings draft reconciliation (23.11.2026)

Code review found a real overwrite path: Settings keeps its draft while its tab
is inactive; Tool Center commits a newly chosen profile hint immediately; a
later Finish on the still-open Settings tab could write the older profile path
back. Tool Center selection now reconciles only `ProfilePath` into the pending
Settings draft, preserving unsaved language, theme, density, motion and Recent
values. The regression smoke proves the new profile hint survives reconciliation
while those unrelated staged values remain intact. Release x64 UIv2 project
build PASS (0 errors) and UIv2 smoke PASS (957 checks). The native
Settings → choose a different profile in Tool Center → return → Finish → restart
sequence is still NotRun; denial/cancel/ACL behavior remains separately scoped.

23.11.2026 follow-up: the smoke now also saves the reconciled Settings draft
through the preference store used by Finish, reloads it, and checks the profile
path together with language, theme, density, motion and Recent. This closes the
pure persistence round-trip gap for the reconciled draft; it does not replace
the native cross-page Finish/restart acceptance above.

The native light/dark preview was spot-checked in the current UI: opening
Settings showed saved Russian/Light/Compact/reduced-motion-off; selecting Dark
changed the active shell immediately; navigating back to Overview reverted the
shell to saved Light. No Finish was pressed, so no preference was changed. This
confirms only theme preview/revert, not persistence after restart.

## SET-02 · Project Overview Russian presentation slice (2026-11-23)

The saved `UiLanguage` now flows into Project Overview. UI-owned headings,
empty/stale/coherence explanations, stage names/subtitles, guided task copy,
next actions, summary labels and stage workspace automation names have Russian presentation strings.
The semantic `StageOverviewProjector` remains language-neutral and English by
default; displayed project titles, producer/tool values, artifact IDs and
unrecognized refusal details remain verbatim. UIv2 smoke covers Russian labels,
stage/summary/guided/next-action copy, workspace automation names and refusal
detail passthrough. Release x64 build and UIv2 smoke pass (866 checks, 83
existing warnings). Native UIA confirmed the current Release binary's Russian
empty state and workspace names. A previous rebuilt Debug session opened the
HybridCPU sample and showed Russian Overview labels; reopening that sample in
the latest Release process remains NotRun. Localization of S01–S08 engineering
workspaces remains open.

**Localization inventory update 23.11.2026:** S02 Bindings and S03 HWIR now have partial
UI-owned Russian layer for workspace/mode headings, artifact selection,
matrix filters/status labels, table headings, commands and selected
AutomationNames, plus HWIR graph modes/search/navigation/filters, fixed
Inspector labels and related accessibility strings; evidence is recorded in [PLAN S02](PLAN_S02-BINDINGS.md)
and [PLAN S03](PLAN_S03-HWIR.md). S01 Sources and S08 Physical have separate
partial helpers. S04 Optimization, S05 RTL, S06 Simulation and S07 Verification
still contain English UI chrome; native locale/Narrator acceptance remains
NotRun. Project, producer and provider data, identifiers and diagnostics remain
verbatim.

## SET-02 · Settings labels and automation names (23.11.2026)

Russian UI now translates the fixed Settings choices for theme and density,
selection state, path picker actions, wizard steps, and Settings action
AutomationName values. The persisted enum values and stored preference schema
are unchanged. File paths, profile/tool values, producer statuses and unknown
diagnostic content remain verbatim. Four grouped pure smoke assertions cover
Russian labels/accessibility names, English stability, enum-neutral display
translation and unknown status passthrough; the full UIv2 smoke passes 967
checks and the Release x64 solution build has 83 warnings and 0 errors.
Native Settings UIA/Narrator acceptance and cross-page different-profile
Finish/restart remain NotRun. This closes only the source/smoke localization
slice, not complete Settings or S01–S08 localization.

## SET-11 · Passive inspection diagnostic localization (23.11.2026)

Fixed Settings diagnostics now translate the downloaded/declared/configured
counts, inspected state, profile-only fallback, approval and launch labels,
and empty path fallback when Russian is selected. English labels are stable;
profile paths, counts, dynamic inspection guidance and unknown profile/status
values remain unchanged. UIv2 smoke covers both language variants and
unknown-value passthrough (993 checks total). Release x64 UIv2 project build
passed with 84 warnings and 0 errors. This closes one localization slice only;
native UIA/Narrator and different-profile Tool Center → Finish → restart remain
NotRun, as does full S01–S08 localization.

## SET-02 · Summary-step value localization (23.11.2026)

The Finish summary now localizes the displayed theme, density, reduced-motion
boolean, and empty installation-root/profile hints. The persisted enum values,
preference schema, and actual user paths are unchanged; unknown fallback keys
remain verbatim. Smoke covers every defined theme and density value, both
boolean values in Russian and English, both Russian empty hints, and unknown
value passthrough. UIv2 pure smoke passes 1009 checks. Release x64 UIv2
solution build passes with 0 warnings and 0 errors after the previously running
Studio process was closed gracefully. Native Settings UIA/Narrator and
different-profile Finish/restart remain NotRun; dynamic diagnostic guidance
and producer/tool status values are still intentionally verbatim.

## SET-08 · Native Tool Center profile-path persistence (23.11.2026)

On the running Release UIv2 window, the Tool Center picker selected a prepared
temporary copy of the local profile. Preferences recorded that exact path
(SHA-256 `551361CAAF906BE1DC2BE96802ED515719A82185869A70BB5B29A90C7A489CB5`).
After passive reading settled, Tool Center showed `Configured` with 10
configured pins, `approval NotRun`, and no process start. The original profile
path was then reselected through the UI; Tool Center returned to Configured and
the preferences file SHA-256 returned exactly to its baseline
`50DFD38AAA87F8184EEF9CB4DCF945798C7A453E997446CAC406BFF460CA2AF8`.

This confirms the native Tool Center path selection writes the local preference
and the original user settings were restored. It does not verify Settings
Finish or a process restart; those remain NotRun. Host discovery, runtime
identity/closure, approval and launches were not attempted.

## SET-02 · Resume an open Settings draft (23.11.2026)

Re-entering Settings from the command while its tab is still open now resumes
the staged preferences and wizard step instead of replacing them with saved
preferences. A newly opened Settings tab still starts from saved preferences;
Cancel or closing Settings still discards the draft. Switching to another
workspace continues to show the saved theme, while returning to the open
Settings tab restores the staged preview. Durable persistence remains explicit
through Finish; no autosave-on-tab-switch behavior was added.

UIv2 pure smoke passes 1010 checks, including the open-tab/new-tab/empty-draft
selection policy. Existing nullable warnings remain in unrelated projections
and smoke fixtures. The current local preferences file SHA-256 remained
`50DFD38AAA87F8184EEF9CB4DCF945798C7A453E997446CAC406BFF460CA2AF8`; this
iteration did not exercise Finish or mutate user preferences. Native
Tool Center → alternate profile → Finish → restart, Cancel, picker/ACL, UIA,
and Narrator acceptance remain NotRun.

## SET-03 · Native Finish and restart persistence (23.11.2026)

Backed up the exact current preferences bytes (SHA-256
`030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`),
then launched an isolated Release x64 UIv2 build. In Settings → step 2/6,
changed only Theme from Light to Dark; Language remained Russian, Density
Compact, ReducedMotion false, and the Tools profile hint unchanged. The step
6/6 summary showed the staged Dark choice. Finish closed Settings and wrote
`Theme: Dark` to `%LOCALAPPDATA%\CircuitWeaveStudio\uiv2-preferences.v1.json`
(SHA-256 `B51FE1772102301B832C6D8C4EEB418C93A4ADC6F6EB862EA467001431279BB1`).
After gracefully closing and relaunching the same binary, the startup shell was
dark and Settings step 2/6 marked Dark selected, confirming load after process
restart. Cancelled the read-only verification draft, closed the test process,
and restored the original preferences bytes; final SHA-256 exactly matched
`030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`.

This confirms native Finish + restart persistence for Theme only. It does not
qualify localization coverage, picker/ACL, Cancel-on-unsaved-change beyond the
post-restart verification draft, UIA/Narrator, or every preference field.
Previous “Finish/restart NotRun” entries above are historical and superseded
for this one tested field; remaining acceptance stays open.

## SET-03 · Native Cancel of staged theme (23.11.2026)

On the isolated Release x64 build, opened Settings, advanced to step 2/6,
selected Dark while the saved theme was Light, then pressed Cancel. The
Settings tab closed and Project Overview returned. The preferences file kept
its baseline SHA-256 `030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`,
so the staged theme was not persisted. This confirms the native Cancel
discard path for Theme and complements the Finish/restart test above. Other
preference fields, picker/ACL and UIA/Narrator remain open.

## SET-04 · Reject undefined preference enums on save (23.11.2026)

Code review found an asymmetric validation boundary: `Parse` rejected undefined
Language/Theme/Density enum values, while `TrySave` serialized them. A future
load would then replace the entire preferences document with defaults. `TrySave`
now rejects undefined values before writing. Three negative smoke cases submit
invalid Language, Theme and Density and verify each returns `Invalid local
settings`, leaves the previous valid bytes untouched and keeps that valid value
loadable. `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release`
passed 1027 checks; build emitted 7 nullable warnings in existing projection /
smoke code and exited 0. Native persistence smoke for all fields and UIA remain
separate acceptance gates.
