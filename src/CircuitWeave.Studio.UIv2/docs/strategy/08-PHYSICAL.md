# S08 · Physical Design / Timing / PPA — стратегия

> Актуальная реализация и native acceptance ведутся в [STATUS](../../../../docs/current/STATUS.md). Эти материалы описывают дизайн и историю фаз. Stage 8 включает report previews и отдельные pinned WSL experiments с unqualified результатами. Полная физическая публикация и signoff требуют [отдельной приёмки](../../../../docs/current/BLOCKERS.md).

UIv2 presents bounded prerequisites and manifest candidates. Separately
host-pinned EXT13 reports can supply unqualified aggregate timing and area
observations. Path histograms and qualified signoff still depend on the
[producer contracts](08-PHYSICAL-CONTRACT-PROPOSAL.md). Native Windows
acceptance remains NotRun.

**Цель.** Рабочая область просмотра реальных результатов downstream
synthesis, timing analysis и физической реализации: не пустой текстовый
placeholder, но и не ложные графики при отсутствии native reports.
OpenROAD/OpenSTA — возможные внешние producers; их наличие в
каталоге НЕ означает выполненную physical flow.

## Границы этапа

В отличие от почти линейной навигационной цепочки, physical work обычно
разбивается на отдельные подпроцессы:
accepted/candidate RTL → synthesis netlist → constraints/SDC + libraries →
floorplan/placement → clock-tree → routing → extracted parasitics →
STA/PPA → DRC/LVS/signoff. Реальные возможности зависят от target
FPGA/ASIC, PDK/library/licenses, выбранного backend и published artifacts.
UIv2 не делает ASIC flow и не утверждает наличие signoff.

## Обязательный producer/report contract — ещё не реализован в UIv2

Новый контракт должен быть версионированным, привязанным к действительному
producer/runner и независимо проверенным в границах Studio contracts.
Нужны как минимум:

- project/snapshot, target technology (ASIC/FPGA), design/module/top,
  source/HWIR/RTL/netlist exact digests;
- step kind: synthesis/placement/CTS/routing/extraction/STA/power/DRC/LVS,
  explicit result state, dated tool run identity, fixed tool version/argv;
- clock/IO constraints digest, timing units, library set, PVT process/
  voltage/temperature corner, mode, die/units, parasitic model;
- numeric metrics with explicit units, definitions and coverage:
  area cells or equivalent, delay/slack, frequency only if actually
  calculated, power only from legitimate report; row-level null/unknown
  if unavailable;
- locations of reported issues and evidence: critical paths,
  endpoint/startpoint, violations, route/congestion and optional
  bounded geometry, DRC/LVS outcomes when independently qualified;
- provenance and trust classification, observed artifact digest,
  failure/refusal reason, explicit optional fields.

Without units/corner/target, show report as diagnostic/unqualified and
DISABLE comparable PPA charts. Yosys netlist != physical report;
matching netlist to RTL name does not create exact physical provenance.

## Главный экран — Physical Dashboard

Header: target/corner/mode/run selection plus separate Artifact/Execution/
Evidence states. Primary content uses tabbed subviews:
Overview | Timing | Area | Power | Placement | Routing | DRC/LVS |
Reports. Only display a tab with actual admitted report or an explicit
Unavailable explanation; never populate zero-valued curves.

- **Timing:** worst slack, path histogram, critical start/end points,
  clock domain and units, real timing path table.
- **Area:** cell summary/utilization, die/core bounds if supplied,
  exact units and selected technology.
- **Power:** dynamic/static breakdown only if actual report includes
  analysis method, activity, voltage, units and corner.
- **Placement/route:** viewport or approved external layout viewer only
  on published bounded geometry/report; no Studio-owned PnR engine.
- **DRC/LVS:** violations and signoff status ONLY from accepted report.
- **Reports:** source files, report hashes, runtime/PDK/constraint
  provenance, rejected/missing prerequisites.

Top-level available subviews are navigation, not separate pipeline
proof badges. Inspector shows corner/library/run identity for selection.

## Navigation / actions

Open exact report, choose target/corner, compare two matching reports
only with same metric meaning/units and explicit normalization,
navigate critical path to netlist/RTL only with exact accepted relation.
Export selected table/graph as UI visualization, not signoff certificate.
OpenROAD/OpenSTA pinned process invocation is outside current UIv2;
future optional provider only through existing approved host with
security review and explicit one-use consent. No push-button signoff.

## Empty/negative states

Current UIv2 PhysicalWorkspacePage correctly shows no qualified report;
StageAvailability returns no physical publication capability.
Do not "fix" this by substituting a Yosys JSON netlist or making up
positive area values. Instead show staged prerequisites:

    Synthesis netlist: unknown / available
    Timing constraints: absent / available
    Libraries & corners: absent / available
    Physical reports: no adapter yet / admitted
    Signoff evidence: NotRun / separately qualified

Wrong units, incompatible PVT corner, different target, missing SDC,
absent parasitics, stale RTL/netlist digest, non-physical graph JSON,
malformed SPEF, incomplete DRC/LVS report, negative timing with
incorrect PASS label: explicit blocked/unsupported. No numeric aggregate
from multiple incomparable corners.

## Phases / Definition of Done

**S08-A (upstream)** producer/report schema and strict negative validator;
**S08-B** read-only report inventory & timing table;
**S08-C** area/power/physical views only for real data;
**S08-D** cross-probe/compare with units/corners;
**S08-E** QA and optional approved external viewer.

Done only when a real, manifest-bound report with units/target/corner
renders verifiable rows and correct no-data fallbacks; downstream
claims never exceed the original report. Until schema arrives,
ship a helpful prerequisites dashboard, not dummy graphs or false signoff.
