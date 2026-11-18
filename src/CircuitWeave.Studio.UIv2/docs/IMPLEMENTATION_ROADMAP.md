# Incremental UIv2 roadmap (not a completion checklist)

> **Историческая последовательность UI-00…UI-04, не текущий completion status.** После merge PR #39–#48 (18.11.2026) фактическую реализацию в исходниках и оставшиеся gates см. в [post-merge PHASE_PROGRESS](strategy/PHASE_PROGRESS.md), [20 независимых задачах](strategy/migration/OPEN_ITERATION_REGISTER_2026-11-18.md) и [общем исполнительном промпте](strategy/migration/prompts/PROMPT_CONTINUE_INDEPENDENT_ITERATIONS.md). Старые `[ ]` ниже — целевые критерии, многие частично реализованы в коде, но native QA NotRun.

## Phase UI-00 — project scaffold (this PR)

- [x] Standalone WinExe, solution, directory boundaries and documentation.
- [x] Real native Reactor MenuBar and TabView.
- [x] Eight-stage visual Project Overview.
- [x] Reuse validated StudioWorkspaceLoader; cancel/retain on failure.
- [x] Read-only basic stage views, Explorer/Inspector/Output.
- [x] Pure smoke contracts (navigation/trust/selection) added.
- [ ] Windows .NET 11 Release build, F5, native UI screenshot and UIA evidence.

## UI-01 — native IDE shell acceptance

- [ ] Native keyboard accelerators and native MenuBar focus behavior.
- [ ] Resizable splitters, compact layout at 1366×768, pane preference persistence.
- [ ] Stable multi-document identity per project, artifact hash, revision; MRU and compare.
- [ ] DPI 100/125/150/200%, High Contrast, Narrator, touch targets, restore/focus.

## UI-02 — content-first engineering views

- [ ] Actual responsive HWIR canvas and Graphviz-backed layout.
- [ ] Proper read-only SystemVerilog code viewer with line numbers, search, large-file budget.
- [ ] Visible indexed VCD timing canvas/signal tree; measure 100k-event limitations.
- [ ] Exact published source map cross-probe and object selection.
- [ ] Read-only CPU retire/probe views with no synthetic state.

## UI-03 — evidence/physical/tool integrations

- [ ] Evidence dashboard with independent validation status and source digest.
- [ ] Physical timing/PPA reports only when structurally admitted.
- [ ] Explicit approved tool viewer handoff through **existing** ToolCenterHostSession.
- [ ] FileWatcher with epochs; never allow stale completion to replace an accepted revision.
- [ ] Compare two validated snapshots with exact identity, no cross-version name joins.

## UI-04 — QA and release

- [ ] Native screenshot baselines for 1440×900 and 1366×768.
- [ ] Full mouse/keyboard/UIA/Narrator workflow, picker cancel/ACL, stale digest negatives.
- [ ] Performance p95, RSS and scrolling, fixed viewport virtualization.
- [ ] Windows CI, packaging, release and backwards-compatible coexistence.

No phase may reimplement compiler ownership or upgrade a producer receipt into proof.

