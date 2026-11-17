# UIv2 — актуальный статус архитектурной фазы и оставшиеся задачи

**Срез исходников:** `master` `7bcc4c2c6a28d7d10971577e55ea5398980f77c9`, 17 ноября 2026 г. (PR #20 объединён). Обновление UXV2-DOCS описывает **изменения в предлагаемом PR**, а не уже принятую в master функцию; см. [отчёт реализации](../implementation/UXV2_DOCS_MRU_COMMAND_PALETTE.md).

**Уровни достоверности:** «исходники реализованы» означает наличие кода; «smoke добавлен» не означает его прохождение; «нативная Windows QA» требует реального запуска на целевых DPI, UIA/Narrator, скриншотов и измерений. Пользователь подтвердил запуск программы после прошлых слияний, но это не является нативной приёмкой настоящей ветки и не доказывает корректность hardware/evidence.

## Общая оболочка: UXV2-BASE / UXV2-DOCS

| Возможность | Состояние после PR #20 и предлагаемого UXV2-DOCS | Оставшийся gate |
|---|---|---|
| WinUI 3/Reactor MenuBar, TabView, Project Explorer, Inspector, Output | Реализовано в исходниках | Windows keyboard/focus/UIA и DPI acceptance |
| Проверенный `studio.project.json`, cancellation, latest-wins | Existing StudioWorkspaceLoader через единственный gateway, есть UI обвязка | Реальные негативные публикации/симлинки/права/rollback |
| First-run NoProject, Project Overview с четырьмя независимыми осями | Реализовано; восемь компактных строк; HWIR требует manifest SHA/size/top | Проверка с действительным producer bundle, 1366×768/1440×900 |
| P0 quick navigation/MRU/shell keyboard | **Исходники добавлены в UXV2-DOCS PR; не приняты и не QA** | Windows build/smoke/keyboard/Narrator; ревью focus and key collisions |
| Недавно открытые проекты | Не реализовано (нет revalidation-safe persistent history) | Хранилище/приватность, повторный digest check |
| Встроенная демонстрация | Отсутствует; тестовые DTO не показываются как данные устройства | Настоящие отдельно маркированные байты и manifest |
| Artifact-document tabs по (project/revision/artifactId/digest/viewKind), split и docking | Не реализовано на общем shell; stage-level viewers могут иметь свой selection | Отдельный identity/tab UX PR, native acceptance |
| Глобальные Back/Forward, F12, Ctrl+F cross-workspace | Back/Forward и Alt+Left/Right добавлены в исходники PR #28 с bounded navigation history; **native QA NotRun**. F12 остаётся заблокированным без exact source-map, Ctrl+F — локальный | Проверка Windows input/focus и mapping proof для F12 |

Новый UXV2-DOCS предлагает `Ctrl+O`, `Ctrl+Tab`, `Ctrl+Shift+Tab`, `Ctrl+W`, `Ctrl+P`, `Ctrl+Shift+P`, `Esc` (только для открытой панели), MRU на 16 tab slots с reset при принятии новой публикации, UI-only searchable palette. KeyboardReference перечисляет **связанный в коде**, а не проверенный нативно набор. Shortcut не запускает EDA, не сканирует файловую систему и не повышает trust.

## Функциональные стадии S01–S08

| Этап | Наблюдаемое состояние в исходниках master | Не закрыто / заблокировано |
|---|---|---|
| S01 C# Sources | Read-only captured text editor, bounded symbol/search, source editor shell-owned state, exact source-only facts, snapshot compare | Roslyn qualified per-member mapping; реальная публикация, UIA/perf |
| S02 Bindings & IP | Dense binding matrix, triage, lock-side comparison, explicit refused/missing inputs | Producer resolver evidence и IP qualification; native review |
| S03 HWIR | Bounded graph/hierarchy/table, directed layout/windows, node selection, exact admitted graph guard (PR #20) | Full 10k UI virtualization/performance, qualified semantic cross-probe, optional approved Graphviz |
| S04 Optimization | Read-only MLIR preview, bounded paging/search and independent before/after display | Producer-owned pass journal with input/output SHA and trusted chronology; no invented optimizations |
| S05 RTL/SystemVerilog | Read-only RTL editor, bounded module/diagnostic/netlist connectivity inspection | Source map/RTL acceptance equivalence, universal SV parser запрещён Studio, source execution gate |
| S06 Simulation | VCD preview, bounded indexed viewport, signals, ruler and exact cursor probe/signal search (when pinned bytes exist) | FST full indexing, producer-owned VCD↔retire/Golden mapping, real 100k native viewport/QA |
| S07 Verification | Evidence matrix, read-only digest-bound formal report viewer, bounded compare, producer PASS stays Unqualified | Independent verifier admission, exact assumptions/witness/first-mismatch trace and proof scope |
| S08 Physical | Prerequisites/dashboard and manifest candidate inspection; optional host-pinned EXT13 report projection and bounded same-scope metrics | Default loader supplies no independently admitted target/corner/unit report; power/layout/DRC/LVS/signoff blocked |

**Ни один viewer не означает, что Core выполнил этот этап.** `Qualified` и signoff не выводятся из файла, сообщения tool, candidate receipt, появления графа или цвета состояния; tool names в каталоге ≠ установленный, утверждённый и безопасный runtime.

## Приоритет следующей очереди после UXV2-DOCS

1. Пройти Windows .NET 11 build + headless smoke для конкретного PR; затем UIA/Narrator, focus, High Contrast, DPI 100/125/150/200%, 1366×768 и 1440×900, скриншоты до/после, zero EDA processes.
2. Провести сценарий настоящей опубликованной HybridCPU (NoProject → project accepted → C# → HWIR → RTL → VCD → Verification) и отказа WrongSHA/duplicate/missing/cancel/stale без переноса выделения.
3. UXV2-DOCS next: stable exact artifact-tab identity, close/focus/MRU/split/Back history with no implicit cross-document relation; не переписывать старый Studio.
4. UXV2-BASE next: Recent с повторной SHA/size проверкой; допустимый отдельно маркированный demo; resizable panes с сохранением только UI layout state.
5. Producer-only задачи: independent evidence verification, pass journal, typed physical target/corner/units/constraint contracts, exact cross-stage relations. Их нельзя подменять Studio UI парсерами или запуском EDA.

## Доказательства приёмки

- **Код:** конкретные модули и отчёты listed выше доступны в дереве проекта.
- **Smoke:** UXV2-DOCS дополняет portable test harness 14 TEST-ONLY assertions, но до реально выполненного процесса статус **NotRun**.
- **Native Windows & security:** новая итерация **NotRun**. Исторические GitHub Actions падали до исполнения шагов и сами по себе не являются компиляторской диагностикой.
- **Evidence:** независимо подтверждённый verifier и физический signoff **Blocked** до версионированных producer contracts/authority.

## UXV2-DOCS II: интеграция после параллельного shell MRU/Palette

PR #28 переработан поверх текущего master без второго keyboard router.
Сохранены существующие `CycleRecent`, Ctrl+P/Shift+P, palette UI и S02
async choice gate; добавлены Back/Forward, Alt+Left/Right, stage key
`(projectId, revision, view)`, guards текущего accepted snapshot и
тестовые отрицательные сценарии. Это **изменения исходников**, а не
подтверждённая Windows QA. Подробности: [phase ledger](../implementation/UXV2_DOCS_PHASE_II.md).

## S02 Bindings/IP · proposed scoped PR (18 ноября 2026)

На актуальном `master` `9eb44128f424d20407b4cd28d3354aa823e598ab`
подтверждены existing Matrix/Triage/LockCompare/Inspector и
`StudioRoot` → `WorkspaceRouter` → `WorkbenchView.Bindings`.
**В отдельной draft-ветке, не в master:** byte/size-pinned pair scope
refusal `S02_PAIR_SCOPE`; lock-bound typed Inspector selection с
инвалидацией при смене manifest/lock ComboBox; пассивная карточка
`StudioWorkspaceSession.CsrCandidateRunReceipt` без запуска процессов.
SystemRDL/PeakRDL/FuseSoC не имеют typed admitted capture в текущем
`StudioWorkspaceSession` и показываются как `NotAvailable`.

Точные изменения, mapping old→new, 2 TEST-ONLY сценария и незакрытые
producer gates: [PLAN_S02-BINDINGS](migration/PLAN_S02-BINDINGS.md).
**Статус:** proposed source changes / two smoke assertions source-present.
PR #40 Windows UIv2 run [44202082590](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202082590)
and external validation run [44202082616](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202082616):
GitHub `failure`, **job steps = []**, logs `404 BlobNotFound`;
classification **Infrastructure/Unknown, build/smoke NotRun**, neither PASS nor
code/test failure diagnosed. Native gate remains separate. **Native Windows UIA/Narrator/High Contrast/DPI:** NotRun;
upstream independent IP qualification/evidence: Blocked.
