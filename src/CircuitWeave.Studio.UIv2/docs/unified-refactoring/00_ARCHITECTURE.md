# 00 — Аудит и целевая архитектура (U0–U1)

[Общий план](README.md) · [существующая архитектура](../ARCHITECTURE.md) · [решения D-001–D-010](../../DECISIONS.md).

## Проверенная исходная точка

| Узел | Наблюдение / дальнейшая задача |
|---|---|
| [StudioRoot](../../Application/StudioRoot.cs) | 2428 строк на исходном SHA, отдельные ProjectLoadGate для загрузки, настройки, physical, lint, waveform и других операций. Проверить связанность, повторение lifecycle и stale callbacks; не утверждать дефект только по размеру класса. |
| [CSharpHlsBuildCoordinator](../../Import/CSharpHlsBuildCoordinator.cs) | Уже вызывает штатные capture/generator/producer hosts с one-use approval; не вводить второй runner. |
| [CSharpHlsPublicationHandoff](../../Import/CSharpHlsPublicationHandoff.cs) | Сохраняет публикацию только после принятого открытия, поздняя отмена не удаляет committed результат; regression обязательна. |
| [ReadOnlyProjectGateway](../../Services/ReadOnlyProjectGateway.cs), [ProjectLoadGate](../../Services/ProjectLoadGate.cs) | Делегировать допуск существующему Integration loader; проверить все пути открытия, отказ/отмена, ограниченные ресурсы. |
| [StageCatalog](../../Navigation/StageCatalog.cs), [WorkspaceRouter](../../Pages/WorkspaceRouter.cs), [DocumentWorkspace](../../Navigation/DocumentWorkspace.cs) | Существующие восемь стадий, вкладки и маршрутизация — развивать, не заменять. |
| [PHASE_PROGRESS](../strategy/PHASE_PROGRESS.md) и [STATUS](../../../../docs/current/STATUS.md) | Уже есть shell, графы, исходники, VCD, comparison, evidence, tool center и report-only physical/отдельные experiments; сроки и текущая доступность проверяются по exact SHA, не по исторической матрице. |

## U0-AUD — инвентарь

- [ ] Сохранить пользовательские изменения, SHA/dirty всех трёх проектов; SDK/WinAppSDK/Reactor из tracked project, .NET и resolved dependencies; каталог source/commands/pages/views/state/services/providers; build/test/CI и host capabilities. Записать команды и причины NotRun.
- [ ] Проследить от каждого пользовательского действия до typed command, coordinator, loader/provider и результата; инвентарь дублирования, неиспользуемого кода, общего состояния, отмены, безопасных границ и текущих UIv2 regression tests. Удалять только доказанно неиспользуемое после review.
- [ ] Разделить технический долг Studio, зависимость Core/HB и Q-only evidence. Не путать отсутствие подписанного provenance с отсутствующими compile inputs. Fresh 8080 и native UI пока не подтверждены этим аудитом.
- Выход: краткий baseline с рисками, prioritized backlog и матрицей фактических функций. U0 не означает чистый production CI и не блокирует независимые работы.

## U1-STATE — единый контекст без второго источника истины

Целевые логические роли, не обязательные имена новых классов:

- **Draft проекта:** редактируемые input choices, semantic intent, requestedMode, optional checks, host profile. Не меняет принятый снимок и не является proof.
- **Run context:** immutable run ID, captured inputs/lock, actual producer identity, requested/effective mode, policy version, stage outcomes и operation token. Результат host или Core, не вычисление UI.
- **Accepted workspace:** только StudioWorkspaceLoader создаёт validated session; commit новой ревизии атомарный. Документы и выбор привязаны к project/revision/artifact/digest/viewKind/typed object ID. Comparison — два независимых pinned contexts.
- **Presentation state:** layout, MRU, theme, search, scroll, selection; не входит в source identity и evidence. Draft/watcher отмечает устаревание, не мутирует артефакты.

[State](../../State), [Navigation](../../Navigation), [Pages](../../Pages), [Shell](../../Shell), [Commands](../../Commands), [Settings](../../Settings) — точки расширения. Сначала извлечь проверяемые pure projections и orchestration seams из StudioRoot, затем уменьшить повторение handler/operation lifecycle, сохранить existing ProjectLoadGate boundaries и особенности отдельных инструментов. Не заменять Reactor state другим framework; не запускать side effects из Render. Один root composition; команды не вызывают произвольные shell strings; отмена и revision guard до применения результата; поздний cancel после commit не удаляет принятый workspace.

## Владение

| Компонент | Ответственность |
|---|---|
| HardwareBridge | Capture и факты проекта, не аппаратная семантика |
| Core | Semantic admission, profiles, lowering, scheduling, HWIR/RTL, policy resolver, producer artifacts и publication |
| Independent verification / target owners | Проверка заявленного scope и полномочия приёмки |
| Studio Integration / ToolProviders | Existing contracts, loader, validated receipts, approved isolated execution, реальные capability/host facts |
| UIv2 | Draft intent, запросы, видимые состояния, управление операциями, exact navigation, read-only presentation |

ADR для изменений cross-repo contracts или отступлений D-001–D-010; старый stable WinUI не заменять до отдельной Windows acceptance. Не вводить собственный parser/loader/registry, interpreter, compiler, simulator или verifier, если роль уже принадлежит Core/provider. UI может формировать bounded projections и отображать UI-derived counts с честным ярлыком, не делать выводы об аппаратной семантике.

## U0/U1 — начальный срез UI-AUD / UI-STATE (2026-12-06)

Remote baseline: Studio `655141e69df7b2a86ea590e54eccb8f39463f55c`, Core `8292c0664369d351c3c26be2097440f3ab47f00b`, HB `c0c790b0e35c8f17a4c54abc553f94db71ddba06`. Local dirty state/host not inspected. PR #116 merged at the Studio baseline; open PR/issue lists were empty. [Windows CI baseline](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47578274504): Release x64 build succeeded; Pure contract smoke failed because a HybridCPU sample artifact byte length differs from its manifest. Remaining downstream smoke steps were skipped. Do not repair by repinning or weakening admission.

- **UI-AUD InProgress:** targeted inventory of the 17 StudioRoot operation gates; Icarus was missing from the startup effect's disposal list. No assertion about full process-tree cleanup.
- **UI-STATE InProgress:** exact epoch + originating token ownership in the existing ProjectLoadGate, preserving per-operation concurrency boundaries and the ordinary loader. A default or foreign token must never pass even when epoch matches.
- **UI-LIFE InProgress:** dispose the Icarus gate on root shutdown; actual provider termination/cleanup and native shutdown are separate gates, NotRun here.
- Positive/negative pure smoke added to the existing UIv2.Smoke entry point; execution on changed revision NotRun until CI evidence. No change to Core/HB contracts or accepted publication state.

## UI-STATE-02 — typed operations and accepted-view identity

Base Studio `e95b4a67627263c2f63d82b31b109f773a3c19a1` (merged #117); Core `8292c0664369d351c3c26be2097440f3ab47f00b`; HB `c0c790b0e35c8f17a4c54abc553f94db71ddba06`. Owner reports successful compilation and application launch after #117; exact local logs/environment not inspected. [Master Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47578984138) built Release x64, Pure contract smoke failed on sample byte length. Git tree: sample-source-inventory.json 1496 vs manifest 1537 bytes; sample-captured-sources.json 513 vs 522. Preserve manifest and bytes; sample owner must resolve exact origin/checkout normalization. No integrity bypass.

**Implemented (pending review/CI):** typed OperationTicket replaces tuple at gate call sites; pure AcceptedWorkspaceIdentity captures session reference and revision together; physical UI dispatch rechecks ticket at delivery for success/error/finally. Shared invalidation resets all physical results including OpenSTA and cancels publication-bound tools on open, profile change, manifest stale and selected HLS root change. Root switch also retires old watcher and binding selection. RTL endpoint validation has its own latest-request gate; stale watch cancels in-flight root and binding reads. No second accepted workspace, runner or loader. Pure smoke covers queued stale success/finally, explicit cancel, shutdown, reference/revision/root replacement and cleared identity. Real Windows close/reopen, provider drain and full U1 acceptance remain NotRun.

## UI-STATE-03 — atomic accepted workspace

Base Studio `57f09a7f15c554b960c51815c9ce44252ae4b00b` (merged #118), Core `113b3c13a2baefbb8c60041080fae9822e3b69e3`, HB `47648dc33c181a175131445ef59ff33dbd87dce2`. [Master Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47580029556) compiled x64; Pure contract smoke failed to compile: ComparisonSmoke.cs lines 85/87 used the retired two-argument IsCurrent API (CS1501); migrated in this slice. Downstream skipped. Prior sample integrity mismatch is not bypassed.

**Implemented pending review/CI:** AcceptedWorkspaceState is the UI-thread commit value (session, bindings, documents/revision, freshness, derived path); Reactor renders the same immutable value. Project open and HLS root selection publish one coherent state only for the current gate/identity and uncancelled request. Navigation and binding/freshness edits merge into the current value without restoring old documents; old document callbacks cannot overwrite a newer tab model. Ancillary preferences/presentation failures after commit cannot report a refused handoff. The ordinary loader and Integration root selection remain the sole data admission paths; no contract changes. Isolated synthetic state smoke available via `--accepted-workspace-state` without relying on the sample. Full native/CI acceptance NotRun on changed head.

## UI-STATE-04 — workspace load orchestration

Base Studio `177afda39cc5b07c90357909138251f65fcf0a07` (merged #119), Core `113b3c13a2baefbb8c60041080fae9822e3b69e3`, HB `47648dc33c181a175131445ef59ff33dbd87dce2`. [PR #119 Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47580584256): Release x64 and export draft smoke succeeded; full pure smoke reached the existing HybridCPU sample byte-length failure after UI-STATE-03 checks; downstream skipped. [Merged master Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47580683913) reproduced the same result.

Final PR base Studio `ccc555d12c599a315c3092ad8fb9484271b731dc` adds independent ToolProviders run-policy smoke fixtures (no overlap with this slice); initial analysis/CI baseline above remains historical.

**Implemented pending review/CI:** typed WorkspaceLoadRequest selects publication/solution/reload; WorkspaceLoadCoordinator orchestrates existing gateway (including receipt-bound HLS path) and binding reader, returns Prepared/Refused/Cancelled without touching Reactor or accepted state. AtDelivery classifies superseded/current cancelled work on the UI thread, not in worker code; AcceptedWorkspaceState remains the commit guard. Prepared is not accepted. Existing bool handoff adapter returns true only after commit, even if subsequent ancillary UI fails. Reload/solution restoration uses existing StudioSolutionFile. Isolated coordinator smoke with injected test-only delegates and dedicated Windows CI steps for UI-STATE-03/04 before existing full smoke; no check removed or bypassed. Native acceptance and actual provider drain remain separate.

## UI-STATE-05 — physical operation lifecycle

Base Studio `2f7c0e1b71ff955c956a12f7911af64e1be99e0c` (merged #120 plus run-policy reader/smoke follow-up), Core `cb337c9df2e08dfa9317c6e265310a103b32ab21`, HB `47648dc33c181a175131445ef59ff33dbd87dce2`. [Master Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47581555975) built Release x64, UI-STATE-03 21 checks and UI-STATE-04 27 checks passed, export draft smoke passed; full smoke still failed at the existing HybridCPU sample byte-length mismatch; downstream skipped.

**Implemented pending review/CI:** one UI-thread PhysicalOperationLane and immutable operation state for Yosys/nextpnr/OpenROAD routing and power/OpenSTA replaces five bool hooks and five latest-request gates. Starting/Running/Cancelling/CleaningUp/Terminal, exact ticket, captured artifact/top, typed cancellation reason and terminal ToolRunStatus. All physical starts share the lane, including stale callbacks; cancellation does not release it before provider task return and UI finalization. Context/profile/root changes suppress obsolete results but cannot release a pending operation. Provider cgroup cleanup refusal and physical staging/lease cleanup exceptions become CleanupUnconfirmed, quarantine the physical lane for this Studio session, never success or ordinary cancellation. No automatic recovery or process registry; no claim that reopening Studio is safe or that OS cleanup succeeded. Native shutdown drain and other tool routes remain UI-LIFE work. Dedicated isolated lifecycle smoke and strengthened existing fake cgroup cleanup probe; native and live WSL evidence NotRun.

## UI-STATE-06 — shared instrument operation lifecycle

Base Studio `881ca14d61e56248fb5d57216860d7c0d0c6a48b` (merged #121), Core `1bc1ccdd66809cdfc02b2a8aaa10e8762156187e`, HB `47648dc33c181a175131445ef59ff33dbd87dce2`. [Master Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47582447476): Release x64, isolated state 21, coordinator 27, physical lifecycle 31, export draft smoke passed; full smoke still failed on HybridCPU sample artifact byte-length mismatch; downstream skipped. [External tools CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47582447530): build, fake/negative and EXT11 passed; EXT15 failed CS2001 (missing eng/packaging/ReleasePackage.cs); downstream skipped.

**Implemented pending review/CI:** generic OperationLane<TKind> reuses the physical lifecycle, five independent instrument lanes in ToolOperationCoordinator: Graphviz, GTKWave preview/open, Verible lint/format, Icarus compile-only and inspection (passive pin/explicit nextpnr version). Preserve RTL diagnostic mutual exclusion across views and existing inspection invalidation; no global lock on unrelated tools. Root render identity and publication/profile epoch guard commands and delivery. Provider tasks run off UI, lane transitions occur on the UI owner, external token cancellation posts exact-ticket callback, ownership retained until provider return and UI finalization. Graphviz UI admission no longer starts in Task.Run; readiness changes do not cancel its own task. Typed cleanup failure is preserved for relevant provider staging/journal/startup and bounded root/pipe cleanup; only affected lane quarantined. GTKWave committed job handoff survives late cancel, unlike generic success-shaped non-cooperative return. Handoff is not viewer exit: existing provider monitor owns live job/staging; no new viewer registry. AppWindow.Closing requests stop and awaits migrated physical and instrument tasks while UI dispatcher remains alive, blocks new starts and warns on cleanup uncertainty; unmount fallback cancels/disposes. No independent proof of detached descendant cleanup, no wait on already handed-off viewer jobs, other import/capture/generator/dialog owners remain separate. New 27 isolated checks, +3 physical shutdown checks and fake provider/viewer regressions; dedicated CI steps. Changed head compile/tests/native NotRun.

## UI-STATE-07 — long-running operation ownership

UI-STATE-07 — Implemented, review/CI pending. Base Studio `46f9338c99a133d313db273e7e68ffbaf4393e44`, Core `ebe56337c692cdc5a15c453bb6387092f937a94e`, HB `c4e138d9d7c73df7d471b9c0f9de8ac930619abf`. Merged #122; [prior Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47584471410) failed at CS1061 (StudioGraphSnapshot.ProjectId), and [external CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47584471367) failed build. Owner fixed Graphviz subject to graph.SnapshotId in the updated master, preserved here. [Updated baseline Windows CI](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/47585297347) passed Release x64, isolated state 21/coordinator 27/physical 34/instrument 27 checks, viewer handoff and draft export smoke; full pure smoke again failed on HybridCPU sample artifact byte-length mismatch, subsequent steps skipped. Updated external CI build passed; suite still in progress at review. Prior HybridCPU manifest and EXT15 failures not bypassed.

OwnedOperationGroup tracks actual root handler return, including superseded gate requests, and blocks admission during close. Import dialog holds exclusive action scope from first picker through capture/generator/producer, loader handoff and awaited disposal; close requests cancellation, dismisses exact pending approval, waits action return and only then releases outer window ownership. Native file picker may require explicit dismissal; no cancellation or drain is inferred from visibility. Marshal all producer/capture/generator approvals to UI dispatcher. Preserve explicit approvals, same producer/loader, and late committed publication custody. Typed cleanup failure from Core/Bridge staging or template partial output is retained, prevents new import/template work for session, and warns at close. GTKWave host reuses existing job monitor with a session-owned provider lifetime; shutdown stops admission, requests job termination and awaits tracked monitors' quiescence, pipes and staging cleanup result. No second runner or UI process handles. Earlier startup-failure deferred cleanup, forced termination, OS-wide detached processes and unrelated child-page work remain separate host/native acceptance. Native execution and changed-head CI NotRun at publication.

## Выход и тесты

Architecture review, small extraction PR, same behavior for legacy publication/open/cancel, stale callback/duplicate command/close/dispose, no implicit process from navigation or Render, tests of identity and pure projections. Dependency graph no cycle, no changes to legacy contract bytes. Feature off rollback; preserve old workspace. См. [07](07_EXECUTION_AND_ACCEPTANCE.md).
