# S02 · Bindings & IP — стратегия

**Цель.** Отображать строгий контракт связывания C# identities, HW компонентов
и внешних RTL/IP ресурсов. Это рабочая таблица разрешённых/заблокированных
отношений, не место, где пользователь вручную объявляет unknown binding Verified.

## Источники истины

- Accepted HardwareBindings artifacts, binding manifest и lock, provider
  references/qualifications, published reason codes и dependency identities.
- Upstream owners: CircuitWeave.Bindings resolver, lock codec, evidence gate;
  CircuitWeave.IP provider qualification, protocol/clock/reset/latency contracts.
- Studio может использовать существующий BindingsExplorer/IP panels для read-only
  scoped previews. Нельзя строить второй YAML/RDL resolver, IP package manager
  или запускать hooks из проектных деклараций.

## Экран: Contract Matrix

Главная таблица (порядок колонок): Source symbol/instance | Binding target |
Provider/version | Interface/ports | Clock/reset | Latency/protocol | Lock digest |
Resolve state | Qualification. При выборе строки справа показываются:
причины отказа, точная ссылка на scope source/HWIR, конфликтующие значения,
evidence provenance и allowed next action. Слева — группировка по
project/module/provider/source; сверху фильтры Blocked/Proposed/Qualified,
search exact ID, Compare locks. Под таблицей — dependency graph только когда
связи предоставлены producer, не по похожим именам.

### Обязательные операции

- Browse manifest/lock с проверенными SHA/size/identity и human-readable diff.
- Explain binding resolution с diagnostic code: ambiguous, missing overload,
  unsupported IP, timing, protocol or license mismatch.
- Navigate C#↔HWIR/IP только по exact relation.
- Browse provenance, pinned provider evidence and compatibility; нет кнопки
  "Force verified" или "Accept despite mismatch".
- Passive import SystemRDL/PeakRDL/FuseSoC/Bender/Edalize — через существующие
  bounded readers, без hook, генератора или автоматического fetch.

## Trust и tool policy

Статусы proposed/blocked/verified принадлежат producer/evidence gate;
UI может отображать verified только со scope/digest/source и независимым
проверяющим. Зелёная плашка "schema valid" ≠ ready hardware. Provider
enumeration не означает installed/pinned tool. Lock change invalidates
dependent coverage and should surface downstream stale warnings.

## QA / negative gates

Missing lock, modified digest, duplicated binding ID, unknown tool/provider,
clock domain crossing without contract, unbound port, width mismatch,
invalid IP license metadata, incompatible latency, stale source, cycle,
malformed/oversized resource: no inferred resolution or execution. Materially
distinct statuses, not collapsed to red/green. Verify read-only import cannot
interpret project-supplied scripts or external URLs.

## Phases

**S02-A** lock/manifest table, **S02-B** dependency & validation inspector,
**S02-C** per-IP capability links and exact cross-probe, **S02-D** native QA.
Done when a hardware engineer can explain why each binding is usable or
blocked from the table without inspecting raw JSON, and no "Verified"
appears without independently grounded evidence.
Связанные core роли: P01, P02, P11; Studio BindingsExplorer/IP Providers.

## Фактический прогресс S02 — 17 ноября 2026

> Этот раздел — инвентаризация реализованных *read-only UI-проекций*, а не
> свидетельство исполнения EDA, квалификации IP или успешной Windows-приёмки.
> Актуализировано после реализации исходников S02, итерация IV.
> [Технический отчёт IV](migration/PLAN_S02-BINDINGS.md),
> [отчёт III](migration/PLAN_S02-BINDINGS.md),
> [отчёт II](migration/PLAN_S02-BINDINGS.md).

| Доставка | Факт в исходниках | Остаточный gate |
|---|---|---|
| S02-A: Contract Matrix | **Source implemented / QA partial**. Строгий `hwbindings/v0.2` + lock `v0.1`, SHA/size и точные bindingId; 35 строк/страница, сортировки, фильтры, Inspector, authoring/reader причины. В IV добавлен **явный выбор принятой пары manifest/lock** при нескольких артефактах, без угадывания связей и без переноса старого выбора. | Windows build/smoke и native GUI; handle-pinned immutable reader capture как отдельная security integration |
| S02-B: диагностика и зависимости | **Partial**. Bounded triage по причинам и `ProviderId + ProviderVersion`; каждая запись Unqualified. Есть reader lock drift/missing/uncheckable и producer-authored blocker text с раздельным origin. | Настоящие producer-owned dependency edges, typed diagnostic codes для width/clock/protocol/license и независимая квалификация |
| S02-C: IP/Source/HWIR cross-probe | **Blocked**. Ручной переход к соседней стадии явно помечен как manual. Имён недостаточно для exact relation. Существующие passive provider tools не перенесены в новый executor. | Versioned `bindingId + source identity + HWIR identity + оба artifact SHA`, отдельно независимо проверенные provider/evidence scope |
| S02-A/B: Compare accepted locks | **Source implemented / QA partial**. Явные A/B lock IDs внутри одного принятого project, отдельные digest-проверки, изменения +/−/Δ и exact-ID контекст обоих принятых manifest, без сведения scope к «совместимо». | Реальная публикация с двумя проверяемыми locks, Windows QA/throughput; cross-project semantics запрещены |
| S02-D: native acceptance | **NotRun (у исполнителя)**. Smoke-fixtures и негативные проверки написаны, но без подтверждённого локального .NET/WinUI прогона. | Windows x64 build+smoke, keyboard/focus/UIA/Narrator/HC/DPI 100–200%, 1366×768/1440×900, p95/RSS и zero unexpected EDA process trace |

### Последовательность пользовательского сценария после IV

1. Открыть **принятую** `studio.project.json` — только loader формирует
   `StudioWorkspaceSession`. Если опубликован однозначный manifest/lock,
   прежний auto-inspect сохраняется.
2. Если несколько принятых manifest либо locks, Contract Matrix показывает
   **явный** выбор artifact ID с короткой SHA-подсказкой. `Inspect pair`
   повторно проверяет declared SHA-256 + byte length каждого выбранного файла
   через существующий bounded reader; никакого automatic `first`, поиска
   `lock` по имени или кандидатов из workspace.
3. Выбор новой пары удаляет прежний Inspector selection **до** чтения. Только
   результат того же `StudioWorkspaceSession` и revision допускается в
   общую Contract Matrix/Inspector; отмена или открытие другой публикации
   инвалидируют запрос. Нативная кнопка **Cancel read** отменяет выбор,
   очищает старый Inspector и выдаёт явный `S02_CHOICE_CANCELED`; устаревшее
   завершение не может вернуть матрицу. Нет выбранного lock — только когда
   accepted locks = 0.
4. Triage/Compare продолжает работать с отдельными источниками: triage по
   активной принятой матрице; compare независимо читает обе выбранные A/B
   пары. Ни одно действие не превращает declared `verified` в Verified.

### Незаполненные контракты и границы

- Schema-producer: typed `hwbindings/v0.3`, lock `v0.2`, exact
  binding→source/HWIR и provider/version/license/clock/reset/ports/protocol
  + структурированные диагностики (resolver/evidence authority принадлежит Core).
- Runtime: строгий handle-pinned capture вместо повторного `OpenAsync`
  исходного принятого пути. Нынешний reader повторно сверяет SHA и size,
  но это *не* полноценный race-proof immutable handle.
- S02 UI остаётся без собственного resolver, генератора, проверки RTL,
  IP package manager, auto-fetch, YAML/SystemRDL hook или EDA executor.
- Факт запуска программы после предыдущих PR не доказывает прохождение
  отдельного IV smoke, security/trust gate или native accessibility.

**Важно:** "viewer source implemented" не равнозначно `S02 Done`.
До завершения producer contracts и нативных QA S02-B/C/D остаются
**Partial/Blocked/NotRun**.
