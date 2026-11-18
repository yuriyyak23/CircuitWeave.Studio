# UIv2 — актуальный реестр независимых незакрытых итераций

**Срез:** `master` `e6749d7f2af6b0eb8c48b97c325d21611d5224e1`, 18.11.2026. **PR #39–#48: merged**, это установлено по GitHub metadata и наличию исходников в master. Следующая итерация **всегда** перечитывает новый HEAD, не наследует этот SHA вслепую.

**Критически важно:** merged = код находится в ветке; **не** означает Windows build PASS, UIA/Narrator acceptance, verification evidence или физический signoff. Списки `[ ]` в исходных 20 `PLAN_*.md` — целевая полнота старого UX и новых UX-фаз, а не отсутствие уже внесённого исходного кода. Эта ведомость приоритетнее устаревших заголовков «Planned / NotImplemented» в исторических планах **только в вопросе фактического merged-среза**. Критерии выполнения и provenance остаются в каждом плане.

Связи: [20 планов](README.md) · [12 функциональных промптов](prompts/README.md) · [общий повторяемый промпт](prompts/PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md) · [единые правила](EXECUTION_RULES.md) · [phase status](../PHASE_PROGRESS.md) · [normative trust](../DATA-AND-TRUST.md) · [External tools roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md).

## Сводка подтверждённого post-merge изменения

| Слито | Наблюдаемый source increment (не acceptance) |
|---|---|
| [#39](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/39) | Scoped Analytics, UI-derived counts/physical guard |
| [#40](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/40) | S02 admitted binding pair и passive CSR capture |
| [#41](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/41) | S03 exact HWIR/source-map association, no fabricated pass journal |
| [#42](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/42) | S06 retire observation и structural CPU inspector |
| [#43](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/43) | Local C# syntax-only import wizard |
| [#44](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/44) | Passive SHA-pinned Tool Center, no approval |
| [#45](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/45) | Strict source-map Traceability/F12, no inferred RTL jump |
| [#46](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/46) | Exact artifact tabs, split и UI-only layout |
| [#47](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/47) | Two independently admitted publication inventories, guarded clipboard |
| [#48](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/48) | Settings/Setup, bounded preferences, Recent-6, passive profile hints |

## Backlog: независимые следующие **маленькие** инкременты

Каждая строка — **одно направление**, а не один огромный PR. При запуске выбрать **одну** конкретную доступную подзадачу после проверки актуального кода. `Partial` означает, что часть целевого плана реализована в исходниках; незакрытые gates перечислены явно. `Blocked upstream` требует producer/ToolProviders/security contract и **не** оправдывает написание второго parser/executor/verifier в UIv2.

| План (источник T01–Tnn) | Приоритет, состояние source | Следующая изолированная итерация / что не считать готовым |
|---|---|---|
| [UXV2-QA](PLAN_UXV2-QA.md) | **P0 · Partial; native NotRun** | QA-01: проверить реально выполняющийся Windows .NET 11 build/Smoke и доступные step logs; отдельно native focus/UIA/Narrator/High Contrast/DPI, zero EDA child processes; `CiEvidenceGate` — только классификатор |
| [UXV2-BASE](PLAN_UXV2-BASE.md) | **P0 · Partial** | BASE-01: bounded pointer-resizable Explorer/Inspector/Output + persistence/HiDPI guard, не второй shell и не повтор настроек |
| [UXV2-DOCS](PLAN_UXV2-DOCS.md) | **P0 · Partial** | DOCS-01: native TabView pin/reorder/split independent focus и exact SHA restore, отрицательные snapshot A→B/cancel; artifact tabs уже слиты |
| [UXV2-COMPARE](PLAN_UXV2-COMPARE.md) | **P0 · Partial** | COMPARE-01: bounded paged Added/Removed/Changed/Unmapped filter без name-join; два independently admitted snapshots уже есть |
| [UXV2-CPU-RETIRE](PLAN_UXV2-CPU-RETIRE.md) | **P0 · Partial; typed lane blocked** | CPU-01: CPU retire filter/sort/pagination и incomplete records на `RetireTraces`, без slotClass→laneId; 4×8 matrix/Golden timebase только после producer schema |
| [S01-SOURCES](PLAN_S01-SOURCES.md) | **P1 · Partial** | SOURCES-01: read-only nested type/member/source reachability panel с exact captured identity, без нового Roslyn admission и второго редактора |
| [S02-BINDINGS](PLAN_S02-BINDINGS.md) | **P1 · Partial** | BINDINGS-01: безопасный passive IP/CSR/SystemRDL/PeakRDL/FuseSoC inventory и negative pairing; **qualification/resolver upstream** |
| [S03-HWIR](PLAN_S03-HWIR.md) | **P1 · Partial** | HWIR-01: measured virtualization/selection/zoom for 10k graph nodes, stale cancellation; producer semantic cross-probe отдельно |
| [S04-OPTIMIZATION](PLAN_S04-OPTIMIZATION.md) | **P1 · Partial; journal blocked** | OPT-01: explicit `NoPassJournal`/candidate status и read-only MLIR diff UX; реальная chronology только с producer-owned pass IDs/input-output digests |
| [S05-RTL](PLAN_S05-RTL.md) | **P1 · Partial** | RTL-01: per-artifact SV selection/diagnostic navigation и bounded huge-netlist negative QA; не делать универсальный SV parser |
| [S06-SIMULATION](PLAN_S06-SIMULATION.md) | **P1 · Partial** | SIM-01: indexed waveform signal groups, pin/ruler/unknown states и sparse/large-case QA; GTKWave handoff отдельно после approved host |
| [S07-VERIFICATION](PLAN_S07-VERIFICATION.md) | **P1 · Partial; proof admission blocked** | VERIFY-01: reason-code drill-down, witness/assumptions `Unmapped` при отсутствии exact scope; independent verifier authority только upstream |
| [UXV2-TRACE](PLAN_UXV2-TRACE.md) | **P0/P1 · Partial** | TRACE-01: bounded trace table filter/focus/duplicate-location negatives; F12 уже существует, typed source→RTL relation **Blocked upstream** |
| [UXV2-TOOLS](PLAN_UXV2-TOOLS.md) | **P1 · Partial; approved host blocked** | TOOLS-01: profile binary/runtime negative tests и clear `HostUnavailable` UI; one-use host adapter только после security/API review |
| [UXV2-SETTINGS-SETUP](PLAN_UXV2-SETTINGS-SETUP.md) | **P0/P1 · Partial** | SET-01: inspect Settings/Tool Center snapshot consistency, picker cancel/reparse-ACL guards; locale coverage partial; не дублировать shared profile reader |
| [UXV2-WELCOME](PLAN_UXV2-WELCOME.md) | **P1 · Partial** | WELCOME-01: Guided Tasks/prerequisites и opt-in watcher stale-only notifications; Recent-6 уже есть, каждый Open revalidated |
| [UXV2-ANALYTICS](PLAN_UXV2-ANALYTICS.md) | **P1/P2 · Partial** | ANALYTICS-01: source-provenance drill-down and bounded graph/VCD histograms, UI-derived labels; physical tuple remains producer-blocked |
| [S08-PHYSICAL](PLAN_S08-PHYSICAL.md) | **P2 · Partial; signoff blocked** | PHYS-01: NoData Timing/Area/Power/Placement/DRC/LVS subviews and target/corner/units refusal; signoff report tuple producer-owned |
| [UXV2-IMPORT](PLAN_UXV2-IMPORT.md) | **P2 · Partial** | IMPORT-01: native picker/reparse/ACL/TOCTOU new-file collision negatives для явного local authoring; не publish HWIR |
| [UXV2-REVIEW](PLAN_UXV2-REVIEW.md) | **P2 · Partial (clipboard preview only)** | REVIEW-01: small UI-only SHA-bound bookmarks/notes with orphan-on-revision and privacy, no automatic export/signoff |

## Разделение независимых работ

- **Ready UI-only:** QA source/CI evidence, BASE layout, DOCS focus, COMPARE pagination, CPU retire table, S01 nested inventory, S02 passive panel, S03 virtualization, S05 RTL UX, S06 waveform UX, S07 report diagnostics, TRACE filters, SETTINGS security tests, WELCOME guidance, ANALYTICS bounded counts, IMPORT negative tests, REVIEW bounded local notes. Каждая задача выбирается **лишь после live code audit**.
- **Producer-blocked, отдельные owners:** qualified Roslyn→HWIR/RTL mapping, resolver/IP qualification, pass execution journal, Golden/retire timebase, independent verification admission, physical run/PDK/target/corner/constraints/units/signoff. UIv2 показывает `Blocked/Unmapped/NotRun`, не синтезирует доказательства.
- **Tool/security-blocked:** approved-host adapter and one-use launch; pin+runtime closure/version/consent/zero child processes need ToolProviders/security review. `ToolCenterHostSession` в legacy WinUI `internal` и не импортируется напрямую. UIv2 не создаёт новый EDA runner/registry.
- **External-tools setup nuance:** на этом срезе есть `eng/external-tools/New-ExternalToolProfile.ps1`, но **нет** `eng/external-tools/Install-ExternalTools.ps1`; прежняя документация с обязательной ссылкой на installer — *задуманная процедура*, не исполнимый путь в этом checkout. Setup Wizard корректно показывает unavailable, не исполняет команды.

## Фактические gates и правила закрытия

- Наблюдались recent master Actions `External tools no-EDA validation` [44211760258](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44211760258): workflow `failure`, Windows job без шагов (step API `[]`). **Infrastructure/Unknown**, не C# compile failure и не PASS. Результат реального UIv2 .NET 11 build/smoke на текущем merged `master`: **NotRun/не подтверждён**, native UIA/Narrator/DPI/perf: **NotRun**.
- Завершение одного инкремента: маленький Draft PR от актуального `master`, конкретный code/contract diff + 1–3 targeted smoke cases, документированный wiring/negative QA, CI links и правдивый статус. `[x]` ставить только при подтверждённом коде и завершённой конкретной заявленной проверке; не закрывать целую фазу из-за одного PR.
- **Убрать merge-conflict factory:** не редактировать общий `PHASE_PROGRESS.md` из каждого функционального PR. Добавлять краткий append-only ledger **в свой** `PLAN_*.md` или `docs/implementation/`, затем периодически отдельным docs-only PR синхронизировать эту сводку. В новых независимых PR избегать общей строки/сигнатуры `StudioRoot` и `WorkspaceRouter` там, где можно внедрить изолированные props/компонент.
