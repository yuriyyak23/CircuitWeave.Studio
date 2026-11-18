# CircuitWeave Studio UIv2 — post-merge source status and acceptance gates

**Актуализировано 18.11.2026 по `master` `e6749d7f2af6b0eb8c48b97c325d21611d5224e1`.** GitHub подтверждает слияние **PR #39–#48**. Это наличие исходников в master, **не** подтверждение корректности компиляции, test PASS, Windows native acceptance, исполнения EDA, доказательства эквивалентности или физического signoff.

**Главный действующий каталог ещё открытых задач:** [20 независимых направлений / критерии и owner blockers](migration/OPEN_ITERATION_REGISTER_2026-11-18.md). **Общий повторяемый рабочий промпт:** [PROMPT_CONTINUE_INDEPENDENT_ITERATIONS](migration/prompts/PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md). [Планы S01–S08/UXV2](migration/README.md) остаются детальными целевыми списками и НЕ отражают автоматически пост-merge completion в старых заголовках.

## Как трактовать статус

- **Merged source / Partial** — существуют код, навигация, модели и/или smoke assertions; проверить повторно live source и реальный CI прежде чем ставить `[x]` на acceptance.
- **NotRun** — проверка не исполнялась или не представлено наблюдаемого результата. Само наличие `.cs` tests и workflow yaml ничего не доказывает.
- **Infrastructure/Unknown** — GitHub workflow `failure`, но отсутствуют job steps и/или логи; не называть C# compile FAIL без diagnostic.
- **Blocked upstream** — нужен независимый producer/ToolProviders/security contract. UI обязан оставлять NoData/Blocked/Unmapped/Unqualified, а не выдумывать значения или повышать trust.
- **Verified/Qualified** — не возникает от merge, наличия артефакта, runtime profile, candidate `PASS`, номера шага или UI-цвета. Требует отдельно admitted independent evidence.

## Source-покрытие после PR #39–#48

| Направление | Что теперь есть в master | Незакрытый функционал / owner |
|---|---|---|
| UXV2-BASE / DOCS | Native MenuBar/TabView/command palette, stage MRU, exact artifact tabs + split + UI-only layout | Resizable pane grips, native focus, cross-stage selection, 1366×768/UIA/High Contrast/DPI; [BASE](migration/PLAN_UXV2-BASE.md), [DOCS](migration/PLAN_UXV2-DOCS.md) |
| UXV2-SETTINGS-SETUP / WELCOME | Settings/Setup, local bounded language/theme/density/reduce-motion state, Recent-6 reopen via loader | Partial localization, guided first-run, opt-in stale watcher, ACL/reparse cases; [SETTINGS](migration/PLAN_UXV2-SETTINGS-SETUP.md), [WELCOME](migration/PLAN_UXV2-WELCOME.md) |
| UXV2-COMPARE / REVIEW | Two independently accepted inventories, guarded copy preview and scope-aware count deltas | Paired identity navigation, filter/paging and actual SHA-bound notes/review session/export; [COMPARE](migration/PLAN_UXV2-COMPARE.md), [REVIEW](migration/PLAN_UXV2-REVIEW.md) |
| UXV2-TOOLS | Public ToolProviders passive profile, declared pins, explicit executable SHA inspection; no host authority | Approved host/one-use authorization and security QA, actual runtime closure; [TOOLS](migration/PLAN_UXV2-TOOLS.md) |
| S01 Sources | Read-only captured source, symbol/search, source-only selection, local explicit C# import wizard | Rich nested/reachability panels, exact Roslyn per-member relation (producer), hostile import-path QA; [S01](migration/PLAN_S01-SOURCES.md), [IMPORT](migration/PLAN_UXV2-IMPORT.md) |
| S02 Bindings | Matrix, manifest/lock pair guards, passive CSR receipt/candidate panels | IP provider/CSR/RDL completeness and independent producer resolver/qualification; [S02](migration/PLAN_S02-BINDINGS.md) |
| S03 HWIR | Graph/hierarchy, exact SHA/size source-map association and inspector, pass no-journal fallback | Native 10k graph virtualization/zoom/focus, qualified semantic source↔RTL relation (producer); [S03](migration/PLAN_S03-HWIR.md) |
| S04 Optimization | Bounded read-only MLIR preview and independent diff; no invented chronology | Producer-owned typed pass journal input/output digest and deterministic ordered observations; [S04](migration/PLAN_S04-OPTIMIZATION.md) |
| S05 RTL | Read-only SystemVerilog code, diagnostics and bounded netlist connectivity | Full artifact selection/large-file QA, exact cross-stage producer relations, host-approved lint separate; [S05](migration/PLAN_S05-RTL.md) |
| S06 / CPU retire | Indexed VCD viewport/cursor/probes and new bounded Retire/structural CPU inspection | Real producer clock relation, Golden↔RTL first mismatch, 4 SMT×8 typed lane schema, 100k native perf; [S06](migration/PLAN_S06-SIMULATION.md), [CPU](migration/PLAN_UXV2-CPU-RETIRE.md) |
| S07 / TRACE | Evidence matrix/report reader and strict SHA-pinned trace projector/F12 gated to HWIR | Full independent verifier admission, witness/assumption mapping, typed RTL/physical cross-jump; [S07](migration/PLAN_S07-VERIFICATION.md), [TRACE](migration/PLAN_UXV2-TRACE.md) |
| S08 / Analytics | Prerequisites and report inventory, conditional EXT13 measured tuples, scoped read-only UI-derived analytics | Independently admitted PDK/target/corner/constraint/units, power/layout/DRC/LVS/signoff and full dashboard; [S08](migration/PLAN_S08-PHYSICAL.md), [ANALYTICS](migration/PLAN_UXV2-ANALYTICS.md) |
| UXV2-QA | Pure `CiEvidenceGate` classifier and smoke scenario sources | Executed Windows .NET 11 restore/build/smoke, UIA/Narrator, DPI, High Contrast, zero EDA child processes, latency/RSS, real producer bundles; [QA](migration/PLAN_UXV2-QA.md) |

## CI и нативная приёмка

- На post-merge интервале доступен [GitHub Actions run 44211760258](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44211760258) (External tools no-EDA validation): `failure`, job `Windows contracts and static WinUI build` с **нулём наблюдаемых steps**. Классификация **Infrastructure/Unknown**, не `FAIL` компиляции и не `PASS` smoke. Точные результаты .NET 11 build/smoke merged HEAD `e6749d7f` **не подтверждены**.
- Native Windows UIv2: F5, keyboard/menu focus/TabView drag, UIA/Narrator/High Contrast, DPI 100/125/150/200%, 1366×768/1440×900, zero unsolicited EDA processes — **NotRun** до реального Windows runner и журналов.
- Реальная опубликованная HybridCPU / HardwareBridge цепочка, producer witness/proof и physical target/corner signoff — **Blocked/NotRun** в UI acceptance, пока не представлены конкретные опубликованные admitted bytes/contracts.
- В master есть `New-ExternalToolProfile.ps1`, **нет** `Install-ExternalTools.ps1`. Упоминания installer в старом roadmap означают желаемую процедуру, **не** доступную команду этого checkout.

## Режим последующих PR

Один маленький независимый Draft PR на реально открытый `PLAN/Tnn`, начальный HEAD master обязателен; 1–3 targeted smoke проверки либо doc-only checklist; правдивые CI и Windows QA; обновлять **профильный** `PLAN_*.md` или `docs/implementation/`. Не превращать этот общий phase ledger обратно в конфликтующий файл каждой параллельной feature-ветки. Периодически обновлять phase status отдельным docs-only PR.

Нормативные границы: [DATA-AND-TRUST](DATA-AND-TRUST.md), [SHARED-UX](SHARED-UX.md), [ACCEPTANCE](ACCEPTANCE.md), [DELIVERY-PLAN](DELIVERY-PLAN.md), [External Tools Roadmap](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/master/docs/roadmap/External_Tools_Refactor_Plan.md). Старые implementation ledgers с `Draft/not merged` имеют исторический смысл на момент написания — новые статусы определяются live GitHub.
