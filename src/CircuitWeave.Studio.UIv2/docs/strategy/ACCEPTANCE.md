# UIv2 strategy acceptance — cross-stage gates and negative QA

> Актуальная реализация и native acceptance ведутся в [STATUS](../../../../docs/current/STATUS.md). Эти материалы описывают дизайн и историю фаз. Stage 8 включает report previews и отдельные pinned WSL experiments с unqualified результатами. Полная физическая публикация и signoff требуют [отдельной приёмки](../../../../docs/current/BLOCKERS.md).

This is the acceptance **plan**, not a completion certificate. See [PHASE_PROGRESS](PHASE_PROGRESS.md) for the current merged code vs pending UXV2-DOCS source, upstream blockers and native-QA gaps. Added smoke assertions are **NotRun** until actually executed; user's successful prior app launch is not a pass for the new branch.

## General gates for every implementation PR

- [ ] Versioned source/contract enumerated and its producer owner identified.
- [ ] Native content-first workspace: central graph/code/table/waveform visible
      at 1440×900 without initial vertical scroll when source exists.
- [ ] NoProject, NoArtifact, NotRun, Blocked, Unqualified, Unsupported,
      Stale, malformed data and user cancellation have distinct appropriate UX.
- [ ] A selected object has exact projectId/revision/artifact ID/digest, no
      text-name-based accidental cross-probe.
- [ ] Wrong SHA, size, duplicate identity, missing field and stale change
      cannot produce a successful display or a qualified claim.
- [ ] Open/switch view/project, TabView, command palette or passive inspection
      starts **zero** external EDA processes, verifiable by native instrumentation.
- [ ] Complex projection is bounded/cancellable, no unbounded UI Render work.
- [ ] WinUI native keyboard, focus, UIA/Narrator, High Contrast, DPI
      100/125/150/200% acceptance is recorded separately from build success.
- [ ] Explicit success/failure/unknown transport and proof states distinct;
      mere source/EDA version/result is never a Verified shortcut.
- [ ] Screenshot/benchmark on 1366×768 + 1440×900 and large-project fixture;
      preserve existing Studio regressions.

## UXV2-DOCS Phase II — дополнительные критерии

- [x] Исходники PR #28 разрешены без замены существующих MRU/Quick Open/Command Palette.
- [x] Синтетические негативные проверки Back/Forward, закрытия вкладок,
      project/revision и запрещённых клавиш добавлены в portable smoke.
- [ ] Эти проверки выполнены на реальном .NET 11 Windows раннере.
- [ ] UIA/Narrator, focus, DPI и zero-process instrumentation подтверждены.
- [ ] Artifact ID/SHA/view-kind tabs и split/workspace focus приняты.

[Журнал и ограничения](migration/PLAN_UXV2-DOCS.md).

## Stage-specific acceptance matrix

| Stage | Positive scenario (requires genuine data) | Mandatory negative scenario | Release gate |
|---|---|---|---|
| 01 C# | Open captured C# file, locate exact symbol, show Roslyn facts | same-name overload, missing captured source, wrong digest | No inferred HWIR relation |
| 02 Bindings | Inspect validated manifest/lock and blocked row explanation | clock/port/protocol mismatch, ambiguous or stale lock | No invented qualified IP |
| 03 HWIR | Graph of admitted nodes/edges, zoom/filter/select | dangling edge, duplicate node, stale selection, huge graph | No phantom links or self-declared semantics |
| 04 Optimization | View pass journal + before/after exact digests | no pass log, nonmatching input/output, cycle | No invented pass/area/performance |
| 05 RTL | RTL text/diagnostics and exact signal | absent RTL, malformed text, unknown source-map scope | Candidate not accepted equivalence |
| 06 Simulation | Actual VCD ticks/ruler, signal pins, cursor | missing timescale, dense/truncated view, changed VCD, sample | No invented ns/values/proof |
| 07 Verification | Evidence with independent verifier, claim, scope | producer PASS only, wrong digest, incomplete bounded proof | No UI-level Verified |
| 08 Physical | Real metric with unit/corner/lib/constraints | missing corner/units/PDK or Yosys-only netlist | No fabricated PPA/signoff |

## Required fixtures

F00 NoProject (the user's current screenshot).
F01 legitimate published source + graph (only available real producer bytes).
F02 valid RTL candidate with missing independent mapping.
F03 VCD samples separated into "bundled demo" and "published waveform".
F04 missing physical report: physical prerequisites empty-state.
F05 manifest SHA mismatch, symlink/ACL denial, stale revision.
F06 numerous graph nodes/signals for scale and responsive layout.
F07 independently qualified evidence fixture ONLY when verifier exists.
F08 physical report fixture ONLY when typed schema and units exist.

All synthetic test fixtures must be labeled test-only; their success
must never be presented as runtime hardware proof. If F07/F08 cannot
be sourced legitimately, report their acceptance as Blocked/NotRun,
not as automatic PASS.

## Workflow acceptance

Scenario A: first launch → Open Publication → read admitted source →
HWIR graph → RTL candidate → VCD observations → evidence status, with
every missing prerequisite explained and no implicit tool execution.

Scenario B: choose Physical from fresh NoProject → see prerequisites
and a usable next step, no useless report prose or zero metrics.

Scenario C: project A → select node/timestamp → project B revalidated
→ old source/HDL/signal/consent cannot apply to B; previous accepted
capture retained on load failure and labeled stale.

## Performance/accessibility target (proposed, measurable)

P95 for user action, no freeze under observed 100k-event VCD preview,
bounded off-dispatcher processing; exact thresholds set after baseline
on documented Windows hardware. Keyboard/Narrator and UIA tab/menu
focus are mandatory regardless of successful headless contract tests.
Report Windows build, GUI QA, external tool acceptance and upstream
proof gates separately.
