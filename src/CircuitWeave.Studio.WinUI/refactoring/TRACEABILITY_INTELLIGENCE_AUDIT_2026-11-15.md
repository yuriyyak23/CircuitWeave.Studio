# UX01–UX19: аудит соответствия Hardware Engineering Traceability & Intelligence

> **Аудит задач, а не отчёт об их реализации.** Базовая ревизия `master`: `117ab2b921be855e6f94e774c6431fbe68f86c1a` (15.11.2026). Рассмотрены UX01–UX19, `src/CircuitWeave.Studio.WinUI`, существующие `ExactExternalSelectionMapper`, `StudioWorkspaceLoader`, `PhysicalReportProjection`, `ToolProviders`. Все существующие numbered UX-001…UX-350 остаются на месте; UX00 не меняется.

## Продуктовая цель

**Точная межуровневая прослеживаемость + независимая доказательная модель + объяснимый анализ инженерных результатов.**

Studio — **read-only представление**, не источник аппаратной семантики, verification authority, physical solver или arbitrary EDA execution. Даже полностью реализованная UX-фаза не даёт аппаратной эквивалентности, signoff или security qualification без producer/provider evidence.

### Три измерения

- **T — Traceability:** admitted artifact identity, immutable snapshot revision, typed endpoints, relation provenance/scope; exact vs ambiguous vs unmapped. Name matching не годится для proof.
- **E — Independent Evidence:** отдельные producer assertion, raw tool receipt, observed report и independently qualified proof; assumptions, bound/property/target, tool hash, source/output hashes, authority и absence-of-evidence. `PASS`/exit code/valid JSON не повышают trust.
- **I — Explainable Intelligence:** каждый выведенный score, plot, diff или suggested root-cause имеет raw source, единицы, measurement/transform context, filters, coverage, limitations и безопасный drill-down. UI-only вывод не hardware proof.

## Матрица соответствия (план → дополнение)

Условные оценки **покрытия существующих задач**, а не стадии реализации: **Сильное** — цель явно сформулирована, **Частичное** — важные отсутствующие критерии, **Косвенное** — вспомогательный UX без прямой формулировки измерения.

| Фаза | T | E | I | Какой новый контроль внесён |
|---|---|---|---|---|
| UX01 Shell | Частичное | Косвенное | Частичное | Виден snapshot/revision и trust, stale old capture не маскируется |
| UX02 Navigation | Частичное | Косвенное | Частичное | Exact relation для transitions/history; никакого name-guess |
| UX03 Explorer | Частичное | Частичное | Частичное | Observation vs UI projection и raw source в Inspector |
| UX04 HWIR Graph | Частичное | Косвенное | Частичное | Structural graph не semantic/physical proof |
| UX05 Source/RTL | Сильное | Частичное | Частичное | Exact published spans vs regex, decoded-text limits |
| UX06 Traceability | Сильное | Частичное | Частичное | Relation provenance, 1:N, отказ ложной транзитивности, physical API gap |
| UX07 Waveforms | Сильное | Частичное | Частичное | Signal/time/bit identity, X/Z, witness-vs-transition |
| UX08 CPU/Retire | Частичное | Частичное | Частичное | SMT/run/time scope и независимость mismatch proof |
| UX09 Evidence | Частичное | Сильное | Частичное | Observation/assertion/receipt/qualified evidence раздельно |
| UX10 Physical | Частичное | Частичное | Частичное | Target/PDK/corner/constraints, no spatial invention |
| UX11 Tool Center | Частичное | Частичное | Частичное | Download/pin/runtime/approved/executed/qualified раздельно |
| UX12 Import | Частичное | Частичное | Косвенное | Source inventory/template не admitted hardware |
| UX13 Performance | Косвенное | Частичное | Частичное | Truncated viewport ≠ 100% traceability coverage |
| UX14 Accessibility | Частичное | Частичное | Частичное | Screen reader и keyboard evidence navigation |
| UX15 Comparison | Частичное | Частичное | Сильное | Incomparable cohorts и metric delta ≠ equivalence |
| UX16 Onboarding | Частичное | Частичное | Частичное | End-to-end guided investigation, explicit blocked gates |
| UX17 Analytics | Частичное | Частичное | Сильное | Source-backed metric lineage, dimensions, formula, data coverage |
| UX18 QA | Частичное | Частичное | Частичное | False positive cross-probe и synthetic-proof negative matrix |
| UX19 Review | Частичное | Частичное | Частичное | User note ≠ proof; reproducible non-attested review export |

**Итог:** все 19 фаз соответствуют цели как части UI-продукта, но исходные критерии приёмки недостаточны для доказательной сквозной цепочки. В каждый фазовый Markdown добавлены дополнительные checkbox-гейты без новых UX-ID.

## Актуальные ограничители из существующего кода

1. `ExactExternalSelectionMapper` знает только representations `source`, `yosys-net`, `waveform-signal`, `formal-witness` и отношения `source-to-net`, `net-to-signal`, `witness-to-signal`. Physical/RTL-bit/cell/pin/placement/timing/RC/PDN relations **не объявлены**. Studio не должна создавать их в UI по именам.
2. `PhysicalReportProjection` обрабатывает ограниченные read-only text observations OpenSTA/OpenROAD/nextpnr; `IsVerifiedEvidence` всегда `false`. Отчёт с WNS, area и SHA не предоставляет spatial placement, SPEF/PDN semantics или доказанный RTL-to-physical mapping.
3. `StudioWorkspaceLoader` делает bounded snapshot validation, но признание байтов правильными не является independent semantic verification. `ToolRunStatus.CompletedUnqualified` — наблюдение исполнения, не proof.
4. `SlangExecutionPolicy`, `YosysExecutionPolicy` и `PhysicalGuiHandoff` сохраняют текущие security blockers. UX11, UX10 или onboarding не имеют права включать неподтверждённый native execution.
5. Фазовые PR по-прежнему ограничены `src/CircuitWeave.Studio.WinUI/**`; отсутствующие новые producer relations и independent evidence — **внешние backlog dependencies**, не скрытые WinUI changes.

## Сквозные сценарии приёмки

| Сценарий | Что может быть показано сейчас | Что нужно для полного результата |
|---|---|---|
| Source declaration → HWIR → RTL | Опубликованные source/graph/RTL и точные relations, если API их реально предоставляет | Полный producer scope/identity для каждой стадии, особенно после оптимизаций |
| Netlist → waveform → formal witness | Текущие exact relation kinds при совпадении snapshot/mapping scope | Независимая formal qualification и отдельные clock/time domains |
| HWIR operation → placed cell → timing path → RC/IR | Bounded physical report и честное `Unmapped/NotAvailable` | Producer-backed N:M mapping, physical object identity, matched PDK/corner/SDC/Liberty/SPEF/PDN |
| Compare two runs → explain regression | Exact artifact differences и raw metrics при сопоставимости | Separate causal evidence; визуальный diff **не** доказывает регрессию/эквивалентность |
| Export review → audit | UI notes + source links, явно не signoff | Независимая attestation/authority только через отдельный квалифицированный producer |

## Обязательные негативные контрпримеры для каждой релевантной фазы

- Два объекта с одинаковым именем, но разными SHA/snapshot/semantic scope → **не** Exact.
- `PASS`/exit code 0 из инструмента без qualified property, assumptions, target, source hash → **не** Verified.
- Одинаковая WNS при разных PDK/Liberty/SDC/corners → **не** comparable PPA.
- Несколько pairwise edges с несовместимым mapping provenance → **не** доказанная транзитивная source-to-physical цепочка.
- Неполный/усечённый отчёт, отсутствующий source, отменённая/устаревшая UI projection → **не** полная coverage.
- Synthetic/fixture screenshot и user review note → **не** аппаратное evidence.

## Правила Definition of Done

Для каждого отдельного PR UX01–UX19 зафиксировать:
- UX-IDs и добавленные criterion-checklists; реальные current-main APIs, не вымышленные;
- `UI implemented`, `Windows compiled`, `Windows GUI verified`, `upstream Blocked`, `NotRun` отдельно;
- одну успешную linked-observation навигацию и одну отрицательную ambiguous/stale/mismatched навигацию, если фаза её поддерживает;
- как UI позволяет получить raw evidence/source origin и объяснить ограничения конкретного вывода;
- отсутствие новых compiler/EDA runtime/verification authority и сохранение read-only/fail-closed границы;
- rollback старой панели без изменения published artifacts или ToolProviders.

## Внешние источники и совместимость

- [OpenSTA](https://openroad.readthedocs.io/en/latest/main/src/sta/README.html): gate-level timing использует Verilog, Liberty, SDC, SPEF и имеет собственный набор assumptions; совпадающая метрика не удостоверяет logical equivalence.
- [OpenROAD](https://github.com/The-OpenROAD-Project/OpenROAD): placement, routing, OpenRCX, PDN и physical visualization — внешние engines; GUI не генерирует producer-backed traceability автоматически.

Это документационный аудит и корректировка задач, **не реализация UX01–UX19**, не подтверждённые Windows tests и не изменение аппаратных контрактов.
