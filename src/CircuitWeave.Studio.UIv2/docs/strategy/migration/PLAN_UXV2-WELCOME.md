# UXV2-WELCOME · Guided Tasks, Recent и контролируемый Watcher UX16 — план переноса и закрытия UX-фазы

## WELCOME-01 · Явный repository sample в Project Overview (2026-11-23)

В source checkout Overview находит `samples/HybridCPU/studio.project.json` по
относительному пути от каталога приложения при наличии маркера проекта UIv2.
Пользователь явно открывает его обычным validated loader; автоматического
открытия, producer, EDA и инструментов нет. Sample обозначен как StructuralOnly,
не как результат producer. В установке без исходного fixture UI сообщает, что
sample недоступен. Locator smoke покрывает marker checkout и отсутствующий
fixture; loader требует ожидаемый ProjectId `hybridcpu-studio-examples`, чтобы
заменённая публикация не получила метку sample. ConsumerE2E продолжает проверять
sample через loader. Нативная кнопка
проверена в Release x64 и показала принятый sample в Overview. Все 15 файлов
fixture копируются в build и publish output как `samples/HybridCPU`; 10 путей
артефактов манифеста присутствуют в обоих каталогах. Locator поддерживает этот
app-local путь и source checkout. Release x64 publish прошёл; нативный запуск
именно из `publish` output также открыл fixture через эту кнопку и штатный
loader, показав `NOT VERIFIED`/StructuralOnly. Producer и инструменты не
запускались. Fixture остаётся демонстрационным sample и не доказывает работу
реального producer.

**Приоритет:** P1. **Owner:** UIv2 read-only presentation; исключения требуют отдельного владельца. **Нормативная стратегия:** [SHARED-UX](../SHARED-UX.md) / [DELIVERY-PLAN](../DELIVERY-PLAN.md), [DATA-AND-TRUST](../DATA-AND-TRUST.md), [ACCEPTANCE](../ACCEPTANCE.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## 1. Ценность и границы

Развивать пользовательские сценарии в `CircuitWeave.Studio.UIv2` аддитивно, сохраняя его текущие рабочие экраны и закрывая подтверждённые пробелы. Старый `CircuitWeave.Studio.WinUI` исключён из дальнейшей модернизации; исторические заметки о нём не задают scope. Статусы `Present`, `NotRun`, `Unqualified`, `Blocked`, `Stale`, `Qualified` и `Verified` не взаимозаменяемы.

**Непреодолимая граница:** Recent path hint не разрешает произвольную загрузку и не становится trusted manifest.

## 2. Точки интеграции в UIv2

| Файл или каталог UIv2 (`master`) | Что расширять |
|---|---|
| [Pages/ProjectOverviewPage.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Pages/ProjectOverviewPage.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ReadOnlyProjectGateway.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ReadOnlyProjectGateway.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ProjectLoadGate.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectLoadGate.cs) | Актуальный компонент / архитектурная точка интеграции |
| [Services/ProjectPicker.cs](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/src/CircuitWeave.Studio.UIv2/Services/ProjectPicker.cs) | Актуальный компонент / архитектурная точка интеграции |

Открытие публикаций — только через `StudioWorkspaceLoader` и существующий `ReadOnlyProjectGateway`. При переносе проверять контракты/вызовы, **не переносить слепо** старый `StudioWorkbench`/ToolBridge/парсер/registry.

## 3. Backlog — весь выявленный недостающий функционал

- [~] **UXV2-WELCOME-T01.** NoProject Overview сейчас содержит явное Open publication, открытие HybridCPU sample и guided actions; unified template/import journey и полное native acceptance остаются открыты.
- [x] **UXV2-WELCOME-T02.** Recent сохраняет максимум шесть успешно принятых project manifest path hints в UI-local preferences; каждый reopen проходит существующий loader и повторную проверку. Это не доверенная публикация и не auto-open.
- [ ] **UXV2-WELCOME-T03.** Вернуть guided workflows Graph, Source/RTL, Waveforms, Evidence, Physical с точными prerequisites и blocked cases.
- [~] **UXV2-WELCOME-T04.** UIv2 Overview supports an opt-in session-scoped stale notice via the existing StudioProjectWatcher; one native default-DPI flow spot check passed; forced overflow and broader native gates remain open.
- [ ] **UXV2-WELCOME-T05.** Сохранить manual load priority, latest-wins cancellation, rollback A after failed B, display progress/cancel stage.
- [ ] **UXV2-WELCOME-T06.** Добавить safe diagnostic summary/copy без paths/secrets, glossary HWIR/RTL/PDK/Unqualified и понятное UI-only keyboard help.
- [~] **UXV2-WELCOME-T07.** Loader/reload smoke covers wrong digest, missing referenced artifacts and now a missing Recent manifest with last-good retention; native Recent button, symlink/ACL, forced watcher overflow and real producer HybridCPU publication remain open or owner-blocked.

## 4. План поставки отдельными PR

1. **Inventory + contracts:** проверить реально подключённые old handlers и текущий UIv2 API; составить матрицу «есть / partial / blocked», зафиксировать producer owner. Никакого переименования `NotRun` в `Verified`.
2. **Read-only view model + UI:** подключить только валидированные `StudioWorkspaceSession`/artifact identities; использовать bounded projections, cancellation и существующие WinUI 3/Reactor controls. Оставить явные empty/blocked states.
3. **UX wiring:** tab/focus/Inspector/selection/Command Palette интегрировать в текущий shell; не создавать второй navigation/host; внешние инструменты — только existing approved integration.
4. **Negative smoke + native gates:** написать сценарии, выполнить на .NET 11 Windows, получить логи, screenshots/UIA/Narrator/DPI и zero unsolicited process observation. Обновить strategy ledger и acceptance отдельным коммитом.

**Зависимости:** `UXV2-BASE` → `UXV2-DOCS` (точные artifact tabs) → соответствующая функциональная стадия. `UXV2-COMPARE` и `UXV2-TRACE` можно развивать параллельно после закрепления typed identity. Producer/tool/verification contracts являются отдельными gates, не частью UI PR.

## 5. Definition of Done и отрицательная приёмка

- [ ] Все T-задачи отмечены `Implemented`, `Partial` либо `Blocked (owner/dependency)`, с указанием исходника/коммита и причины; никаких ложных done.
- [ ] NoProject, absent, wrong SHA/size, duplicate IDs, stale revision, denied ACL, cancel/timeout и ambiguous mapping fail closed; старый принятый snapshot сохраняется при отказе новой публикации.
- [ ] В Render нет произвольных filesystem/process/network/EDA операций; запуск только explicit approval существующего host (если вообще применимо).
- [ ] Подтверждены `dotnet build`/smoke на Windows .NET 11, GUI/Narrator/UIA, High Contrast, 1366×768 и 1440×900, DPI 100/125/150/200%, focus/keyboard, performance и отсутствие спонтанных дочерних процессов.
- [ ] Документация фазы обновлена с доказательствами, снимками экрана, результатами тестов, `NotRun` для непроведённых проверок и отдельными upstream blocker issues.

## Historical source note — Recent/first-run (18.11.2026)

In the independent Settings safe-slice Draft PR (master baseline
9eb44128f424d20407b4cd28d3354aa823e598ab), **UXV2-WELCOME-T01/T02**
were partially implemented in that proposed source snapshot. Current status is
tracked by WELCOME-01, the task matrix above and the current Settings/Setup
implementation ledger; this historical note is not evidence of today's source
or CI state. Recent hints remain untrusted and every open is revalidated by the
loader. Native ACL/symlink and UIA gates remain **open / NotRun**. See
[implementation ledger](PLAN_UXV2-SETTINGS-SETUP.md).

## WELCOME-01 · Guided read-only tasks

T03 is partial. Project Overview offers guided actions for the structural
HWIR graph, source inventory and the captured VCD preview. Each action uses
its existing workspace route and displays the prerequisite when disabled.
No project and stale captures disable every guide. The graph needs its
existing exact SHA/size admission, source needs published symbols or captured
text, and the VCD guide needs a captured timeline with signals. FST and retire
inventory alone leave the VCD guide disabled. The stage matrix remains
available for exploring other publication prerequisites.

Two contract smoke assertions cover absent/stale/wrong-SHA graph states and
FST-only waveform inventory. RTL, Evidence, Physical and opt-in watcher remain
open. Windows build, smoke and native accessibility require execution evidence.

## WELCOME-02 · RTL, Evidence and Physical guided tasks

The existing Project Overview guide can open the RTL workspace and Evidence
Matrix when the publication has an exact artifact of the corresponding kind.
The Physical guide opens prerequisites for the current publication. Artifact
and evidence facets retain their independent states. A stale or absent
publication disables these actions. Two smoke assertions cover an exact RTL
artifact, wrong report SHA and the Physical prerequisite state. The optional
watcher and native acceptance remain open.

## WELCOME-04 · Opt-in accepted-publication stale notice (23.11.2026)

Project Overview now offers per-session `Watch publication manifest`, initially
off. It reuses the shared `StudioProjectWatcher`, which watches only the
accepted `studio.project.json` pointer. A change or watcher fault is marshalled
to the UI and accepted only when the watcher generation, exact session object,
ProjectId, revision and normalized manifest path still match. The notice retains
the last accepted snapshot, marks it stale and requires an explicit reopen via
the existing loader; it never auto-reloads, starts producer/tools, or persists
watch consent. A new load attempt, disable action, accepted snapshot change or
app teardown disposes the watcher. UIv2 pure smoke covers disabled state,
current identity, generation, session/revision/path mismatch; full smoke PASS
(999). Shared WorkspaceReload watcher smoke PASS, including notification after
manifest pointer bursts. Release x64 solution build PASS (84 warnings, 0 errors).
This verifies source/contract and local smoke behavior, not native user flow or
forced watcher overflow; those and real-producer publication acceptance remain
NotRun.

**Native WELCOME-04 follow-up 23.11.2026:** on the current Release x64 UIv2, loaded an isolated temporary copy of the HybridCPU sample through explicit `--project`. Monitoring was initially off. After explicitly enabling it, appended only whitespace to that temporary copy's manifest; UIA showed the stale notice, `Snapshot 1` remained, stage actions were disabled, and `Re-open publication` opened the standard Windows picker. Cancelling the picker kept the last-good snapshot and stale state. The repository sample was not modified. A process snapshot after the interaction found no direct child of Studio and no process named for the scanned EDA tools; this is one snapshot, not continuous process monitoring. Native default-DPI spot check PASS for the opt-in/change/stale/cancel flow. Forced overflow, other DPI/window sizes, Narrator/High Contrast, continuous process monitoring and a real producer publication remain NotRun.

## WELCOME-04 · Deterministic watcher fault outcome (23.11.2026)

`ManifestWatchPolicy.EvaluateSignal` now projects current versus obsolete
notifications into explicit state effects. For the exact active session/revision/
manifest/generation, the outcome marks the accepted capture stale, stops
monitoring, retains the accepted snapshot and requests no reload. Old generation,
replacement session and wrong manifest path all retain current state and do not
stop the replacement watch. `StudioRoot` applies the outcome and keeps explicit
reopen as the only revalidation path. UIv2 smoke passes 1004 checks; Release x64
UIv2 build passes with 84 warnings and 0 errors. This is deterministic policy
coverage, not a simulated OS buffer overflow: forced FileSystemWatcher overflow,
watcher fault delivery on Windows, and continuous no-child-process observation
remain NotRun.

### WELCOME-04 · Dispatcher routing smoke (23.11.2026)

The signal delivery path is now factored into `ManifestWatchSignalRouter`, which
is called by `StudioRoot` with the UI dispatcher, a read of current accepted
identity and the existing stale/stop effect. UIv2 smoke drives that same router
through a deterministic queue: a current synthetic fault is inert before the UI
callback runs, then disables monitoring, marks stale, preserves the last-good
session reference and requests no reload. A queued fault is revalidated at
delivery and ignored after session/generation replacement. The smoke now passes
1008 checks; Release x64 build passes (84 warnings, 0 errors). This covers the
shared dispatcher-routing decision and effect contract; actual Reactor window
state binding, `FileSystemWatcher.Error` delivery and OS overflow remain
NotRun.

**Integration fault delivery detail:** `StudioProjectWatcher.Error` now delegates to the same internal `PublishFault` method exercised by `WorkspaceReload.Smoke` with a synthetic exception. The test confirms diagnostic delivery and that a throwing fault subscriber does not prevent a later subscriber. `Studio S03 workspace reload smoke PASS`. It does not invoke the OS `FileSystemWatcher.Error` callback or force an overflow.

## WELCOME-05 · Missing Recent manifest keeps last-good session (23.11.2026)

A Recent entry remains a fully-qualified but untrusted path hint; the loader
revalidates the manifest and referenced bytes on every open. `WorkspaceReload.Smoke`
now loads a last-good session, moves its manifest away, explicitly reloads the
same path and asserts a rejected event while retaining the exact accepted
session object; the fixture restores the manifest in `finally`. The targeted
`dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke -c Release`
passed. This verifies loader/coordinator refusal and last-good retention. It does
not exercise the native Recent button, stale banner, ACL or reparse-point path;
those remain open.

## WELCOME-06 · Current Release sample and Recent persistence (23.11.2026)

Native Release x64 UIv2 opened the explicit HybridCPU sample from Project
Overview using its normal loader. The window title showed `NOT VERIFIED`;
Overview showed `Snapshot 1`, `Structural only`, and unavailable artifact
coherence because the fixture has no digest/length pins. The app-local sample
path was written to the six-entry Recent list; preferences SHA changed to
`F32FAC91216A14F1E6713FBC1F2B1562F552AAF324B7D7E730B9F7FA1C382BE5`. One
post-action process snapshot had no known EDA/producer process names. UIv2 was
closed and the exact original preferences bytes restored (SHA-256
`030FC2D0B12C067DDE7E82FFAA552A81FAC07B80BBFFE5649DEB52BC880D71AE`). This
confirms one native sample/Recent flow only; it does not qualify producer output
or continuous no-launch monitoring.
