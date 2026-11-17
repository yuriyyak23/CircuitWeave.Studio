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
