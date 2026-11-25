# Данные, зависимости, границы доверия и capability model

> Актуальная реализация и native acceptance ведутся в [STATUS](../../../../docs/current/STATUS.md). Эти материалы описывают дизайн и историю фаз. Stage 8 включает report previews и отдельные pinned WSL experiments с unqualified результатами. Полная физическая публикация и signoff требуют [отдельной приёмки](../../../../docs/current/BLOCKERS.md).

## Источники истины

CircuitWeave владеет exact source identity, Roslyn admission, Bindings resolver,
HwComponent/HWIR, pass executor, CIRCT backend, RTL acceptance, independent verification,
provenance и publishing. Studio consumer принимает только существующий
studio.project.json через StudioWorkspaceLoader и его SHA/size/containment checks,
получая immutable StudioWorkspaceSession. UIv2 не читает arbitrary "похожие JSON"
или исходники с диска вне безопасного explicit picker.

Для совместимости `cwstudio.project/v1` допускает legacy-ссылки без SHA и/или
byteLength вне `snapshots/`. Такой набор остаётся доступным для чтения, но
`StudioWorkspaceSession.ArtifactSetCoherence` становится `Unavailable`, а Overview
показывает, что принадлежность артефактов одной immutable publication generation
не подтверждена. Фактически захваченные байты имеют вычисленный локальный SHA/size;
это не заменяет отсутствующие manifest pins и не устраняет возможность смешения
поколений. `snapshots/` по прежнему требует оба pins на schema admission.

Существующие контракты: cwstudio.project/v1, hw ir/graph v0.1/v1,
source-map, systemVerilog, vcdWaveform, retireTrace, source inventory,
toolchain/lock, receipt sidecars (non-attested). Прежде чем добавлять новый тип,
проверить Contracts/StudioWorkspaceSession/producer schema: UI не придумывает
несуществующее поле, самостоятельный parser или metadata authority.

## Четыре независимых оси статуса

| Ось | Типовые состояния | Источник |
|---|---|---|
| Artifact | Absent / Inspected / Unsupported / Stale | Manifest + inspected exact bytes |
| Execution | NotRun / Running / Completed / Failed / Blocked / Unknown | Bounded producer/tool report only |
| Evidence | NotRun / Unqualified / Failed / Qualified / Unknown | Независимый verifier + exact scope |
| Tool capability | NotInstalled / NotInspected / Ready / Blocked / Stale | Approved profile + runtime identity |

Никакая ось сама по себе не повышает другую. Inspected SHA означает byte integrity,
не provenance authority; source map candidate ≠ verified source→RTL relation;
tool version ≠ safe source execution; formal report file ≠ successful formal proof;
stage label ≠ успешная компиляция. "Qualified" выводится только из
отдельно принятого независимого контракта; при отсутствии схемы/верификатора —
Unqualified/NotRun. Build-state telemetry остаётся non-attested.

## Характеристики stage contract (цель, ещё не API)

Для каждого этапа требуются: stageId; snapshot key (projectId, revision, digest);
accepted artifact IDs/kinds; producer stage status with provenance/inputs/outputs;
tool capability refs (tool ID, pinned binary/runtime, approval policy);
evidence reference (source identity, bounded claim, verifier/toolchain digest);
diagnostic codes; compatible view types and supported navigation relations.
Все поля optional by source; UI получает их через existing consumer projection,
а не новую магическую общую schema. На раннем этапе NoData/Unknown — нормально.

## Approved external tools

Внешние EDA рассматриваются как tools-first. Tool Center видит версии/хэши
только через validated local profile. Запуск — одноразовое explicit approval,
fixed argv, bounded execution, cancellation, no ambient shell, runtime map,
stale invalidation. UIv2 НЕ создаёт новый executor, registry, resolver,
EDA provider, downloader, sandbox и не исполняет команды при Render/навигации.
Re-use existing ToolCenterHostSession/ToolBridge approved handoff только
после отдельных security и Windows QA. Slang/Yosys source execution — Blocked
по текущей external-tools strategy до isolation evidence; установка этого
не меняет.

По инструментам: Roslyn/HardwareBridge owned upstream; Graphviz limited
layout provider; CIRCT/firtool producer backend; Verible lint/format,
Slang/Yosys source execution gated; Icarus/Verilator simulation gated;
GTKWave viewer handoff only with exact VCD; SBY/EQY/MCY reports read-only;
OpenROAD/OpenSTA physical reports read-only. Это план интеграции,
НЕ утверждение о наличии готовых программ на конкретной машине.

## Cross-stage identities

Source (repository, commit, file, span, symbol, source digest)
→ Bound contract (manifest + lock digests, provider identities)
→ HWIR (canonical digest, module/instance, typed ports/node ID)
→ Pass (input/output IR digest, options, exact tool version)
→ RTL (module/signal/bit-range + backend mapping + RTL digest)
→ Trace (VCD code, time unit/clock mapping, captured RTL digest)
→ Evidence (claim, scope, oracle/RTL/toolchain digest)
→ Physical (netlist/constraints/library/corner/run/tool/target digests).

Unresolved relation = Unmapped, not guessed by display name.
Cross-probe is disabled when stale, duplicated/ambiguous or missing exact hashes.
Physical signoff cannot be inferred from a Yosys netlist or timing table lacking units/corners.

## Future producer gaps and errors

If a stage cannot be populated without a new publication contract,
create a **separate CircuitWeave producer issue/PR** for typed, versioned output,
actual bounded evidence and deterministic publisher mapping; UIv2 remains read-only.
Maintain a feature-gate and explicit NotAvailable fallback until producer-side
contracts and negative validation tests exist.

Never store untrusted project instructions as executable config.
Full local path/SHA shown only in an inspector, not dozens of UI labels.
