# Низкодетальные wireframes: 8 рабочих областей

Макеты показывают контентные зоны, не реальные пользовательские данные.

## Project Overview

    PROJECT [HybridCPU ▾] Snapshot [rev 5 ▾] [Open…] [Refresh]
    Pipeline: 01 Source — 02 Bindings — 03 HWIR — 04 Passes ...
    + Sources ------+ Bindings -----+ HWIR -------+ Opt --------+
    | artifact state| artifact state| nodes count | pass history|
    | exec state    | exec state    | exec state  | exec state  |
    | evidence      | evidence      | evidence    | evidence    |
    + RTL ----------+ Simulation ---+ Verification + Physical ---+
    | candidate RTL | VCD & traces  | formal scope | report set  |
    | next action   | next action   | next action  | next action |
    Recent publications | Missing prerequisites | Diagnostics

Never render a single aggregate green PASS.

## S01 — Sources

    Source Explorer | ClockedCpuExecute.cs [read-only]              | Symbol Inspector
    assembly/type   |  1 using ...                       | exact source
    methods         | 18 public static ...              | Roslyn facts
    diagnostics     | 19 ...                            | HWIR link
    ------------------------------------------------------------
    Problems / source admission & unsupported patterns

## S02 — Bindings & IP

    Filters (Blocked/Proposed/Qualified) [Search]
    Source Symbol | Target | Ports | Clock | Lock | Reason | Evidence
    ---------------------------------------------------------------
    Dependency graph of selected binding | Inspector of qualification

## S03 — HWIR

    Module tree  | [Graph / Hierarchy / Table] [Fit] [+] [-] | Inspector
    Definition   |    inputs → operations → registers → out | typed port
    Instance     |    real published graph edges only       | source map
    ---------------------------------------------------------------
    Diagnostics, missing edges, source mapping status

## S04 — Optimization

    Pass waves    | Before/After diff viewer | exact input/output hashes
    selected pass | immutable IR/MLIR         | pass diagnostics
    --------------------------------------------------------------
    Only observed pass steps, no speculative improvement indicators

## S05 — SystemVerilog

    Module tree | RTL editor with line numbers                | Inspector
    files/nets  | module foo (...)                            | mapping
    --------------------------------------------------------------
    Lint diagnostics / netlist viewer (when published)

## S06 — Simulation

    Signal tree | 0       10       20       30   | Signal inspector
    clk         | ┌───┐    ┌────┐     ┌───┐       | exact VCD code
    reset       | ───────┐                       | value at cursor
    result      | ===01==x===0A==x===00===      | timebase/unit
    --------------------------------------------------------------
    Events | Retire | First mismatch | External viewer

## S07 — Verification

    Method tree | Claim | Scope | Status | Evidence | Assumptions
    Golden/RTL  | addw  | ...   | NotRun | none     | unavailable
    Formal      | ...   | ...   | ...    | ...      | ...
    --------------------------------------------------------------
    Counterexample / waveform/RTL links only with exact scope

## S08 — Physical Design

    Target / corner / constraints scope
    Overview | Timing | Area | Power | Placement | Routing | DRC/LVS
    --------------------------------------------------------------
    Actual STA table or "No admitted report for selected corner"
    Critical paths / units / library / PDK / tool version
    --------------------------------------------------------------
    Report inventory + prerequisites; no fabricated graphs

## Shared behavior

- Every view has only 1–3 contextual primary actions.
- No placeholder chart with invented measured data.
- Inspector and Output collapse; all documents are read-only.
- Fallback tables/outline for graph, waveform and physical data.
- Every navigation link carries exact project revision + artifact identity.
