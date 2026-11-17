# Dependency Gates — когда UX-фаза действительно может быть завершена

> Наличие независимого Markdown и отдельного PR не означает отсутствие зависимостей от данных, существующих API или security/Windows условий. Все программные изменения по этому roadmap допускаются только в `src/CircuitWeave.Studio.WinUI/**`.

## 1. Виды зависимостей

| Класс | Что означает | Реакция |
|---|---|---|
| **UI-only** | Достаточно существующего WinUI shell и текущих API | Разрешено полностью завершить фазу внутри WinUI |
| **Optional UX composition** | Полезен другой UI component (DesignSystem, Toolbar, Tabs), но есть старый fallback | Отдельный PR возможен с временным fallback; интеграция потом |
| **Upstream data** | Нужны producer source maps, precise identities, waveform/physical metrics и scopes | UI можно сделать, но отсутствие данных обозначать NotAvailable/Unqualified; не считать сквозной сценарий завершённым |
| **Native security blocked** | Tool/source execution or GUI handoff запрещён действующей policy | Только read-only конфигурация и объяснение, не открывать доступ |
| **Windows UI verification** | Нужно проверить реальные Picker/WebView2/Accessibility/WinUI | Markdown/baseline code compile недостаточен; запускать реальную GUI acceptance suite |
| **Out-of-scope CI integration** | Изменения в `.github/workflows` или других `tests` запрещены границей WinUI | Оставить отдельным external follow-up, не утверждать, что CI подключён |

## 2. Матрица фаз

| Фаза | Самостоятельный WinUI scope | Нужные данные/условия для полной функции | Если отсутствуют |
|---|---|---|---|
| UX00 Design | Да | System theme, WinUI UIA runtime | Fallback tokens, awaiting Windows QA |
| UX01 Shell | Да | Пиннинговый compile/runtime spike Reactor docking | Minimal existing Grid fallback |
| UX02 Navigation | Да | WorkbenchNavigation, snapshot IDs, Native TabView | Existing button navigation fallback |
| UX03 Explorer | Да | Loaded graph/source inventory/artifacts | Empty/NoProject views |
| UX04 Graph | Да | StudioGraphSnapshot nodes/edges | Structural graph only, no schematic inference |
| UX05 Source/RTL | Да | Published decoded strings, exact positions where available | Bounded text view with unmapped status |
| UX06 Cross-probe | UI да | **Exact source/net/wave/formal relations** из текущих APIs | `Unmapped` / `Unavailable`; no inferred edges |
| UX07 Waveforms | Встроенный bounded timeline — да | Indexed VCD transitions; native external viewers — separate approval | Text transitions fallback |
| UX08 CPU/Retire | UI да | Real published CPU/retire probes and time identity | Module inventory only; no fake CPU state |
| UX09 Evidence | UI да | Independent scope/verification from producer | NotRun/Unqualified; raw report only |
| UX10 Physical | UI для bounded reports — да | OpenSTA/OpenROAD report + corner/PDK + exact physical mapping; GUI broker **Blocked** | Report table/NoData, handoff remains Blocked |
| UX11 Tool Center | Да | Existing ToolProviders public APIs and approved native pins | Read-only inventory, execution Blocked |
| UX12 Import Wizard | Да | Existing ImportArtifactWriter, owner-bound picker permissions | Only explicit new-file export; no hardware compilation |
| UX13 Performance | Да | Finite viewport, owned UI budget and Windows perf harness | Paginated UI fallback, no limit increases |
| UX14 Accessibility | Да | Windows/Narrator/UI Automation and DPI testing | Manual verification NotRun |
| UX15 Comparison | UI да | Two **independently validated** sessions and exact stable ID mapping | Side-by-side inventories only, no semantic equivalence |
| UX16 Onboarding | Да | Existing availability/status/reader APIs | Guided read-only/disabled steps |
| UX17 Analytics | UI да | Numeric observations with units/corners/provenance | NoData / bounded tables, no synthetic PPA |
| UX18 QA Lab | Да внутри WinUI | Native Windows runner & manual UIA/DPI; external CI wiring outside scope | Local evidence; CI integration remains blocked |
| UX19 Reviews | Да | Local preferences/new-file writes after explicit user approval | No auto-share; fallback local selected items only |

## 3. Правильное определение независимой фазы

**Independent PR = independent code review scope, не «все фичи могут быть подтверждены без данных и других фаз».**

Для каждой фазы в реализации должны быть:
- допустимый UI-only результат с фактическим data/API availability;
- установленная процедура приёмки (unit/GUI/manual) и зафиксированный статус;
- fallback при отсутствии зависимостей, при котором пользователь не теряет доступ к старому интерфейсу;
- отдельное обозначение blocked end-to-end части (если она есть), в том числе физические и formal-proof relationships;
- rollback без изменения `CircuitWeave.Studio.Contracts`, `Integration`, `ToolProviders`, `Presentation`, producer или external tools.

## 4. Trust и собственность user-generated данных

- **Source-of-truth:** опубликованные артефакты и их hash/identity, внешняя independent verification authority.
- **UI derived:** layout, grouping, filter, screenshots, user notes, charts — вспомогательная проекция, никогда evidence.
- **User-approved exports:** текущий Import Wizard создаёт новые шаблоны; UX19 может создавать новые local review reports, только с explicit approval/collision-safe path.
- **Execution:** отдельно закреплённые one-use approvals; никакое действие из restore session/layout/widget ID не может запускать EDA.
- **Cross-project restrictions:** отсутствие native provider support нельзя «исправлять» изменением других проектов внутри WinUI-фазы.

## 5. Источники реализации

- [Результат аудита](AUDIT_2026-11-15.md)
- [Защитные архитектурные инварианты](ARCHITECTURE_GUARDS.md)
- [Исходный список 27 проблем](BASELINE_PROBLEMS.md)
- [Индекс 20 фаз](README.md)

## 6. Сквозная traceability/evidence/intelligence зависимость (15.11.2026)

| Граница | Объект и проверка | Без достаточных данных |
|---|---|---|
| Semantic identity | Snapshot, artifact SHA, relation provenance, endpoints, semantic scope | `Unmapped/Ambiguous/Blocked`; нельзя делать name guess |
| Independent evidence | Issuer, property/goal, assumptions, bound, target, tool/input/output evidence | Raw observation; никакого `Verified` или signoff |
| Cross-run analytics | Exact target/PDK/Liberty/SDC/corner/units/tool profiles | Side-by-side `NotComparable`; никаких общей PPA суммы |
| Physical RCA | Producer-backed RTL→netlist→cell/pin/physical mapping, SPEF/PDN/coordinates | Read-only raw reports, disabled heatmaps и links |
| Explanations | Trace to raw artifact + declared transformation/coverage/limits | `NoData/Unknown`; отсутствие причин не заполнить UI inference |

Подробные фазы и отрицательные сценарии: [TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md](TRACEABILITY_INTELLIGENCE_AUDIT_2026-11-15.md). Эти зависимости не дают разрешения менять Contracts, ToolProviders или producer в фазовых WinUI PR.
