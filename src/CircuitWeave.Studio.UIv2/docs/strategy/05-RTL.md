# S05 · SystemVerilog (RTL & Netlist) — стратегия

**Цель.** Сделать RTL самостоятельным read-only документом с точным
происхождением и понятной семантикой candidate/accepted. Инженер
должен видеть реальные HDL исходники, модульную иерархию, diagnostics,
netlist и границы source→RTL mapping, а не набор digest status labels.

## Inputs / producers

UIv2: StudioWorkspaceSession.RtlText, RtlArtifactPath, RtlPreviews,
published SystemVerilog artifact inspection and candidate mapping.
Core: CIRCT/firtool backend (if actual output exists), module naming
mapping, toolchain digest and deterministic result binding.
Studio P5: bounded Yosys JSON netlist read-only inspector and
optional external netlistsvg/ROHD viewers (separate adoption PoC).

## Экран

Центр: read-only line-numbered RTL code editor with search, find
module/signal, folds where admitted syntax model exists, diagnostics
annotations, error navigation. Слева RTL module hierarchy / ports /
instances / nets; справа Inspector конкретного signal or module:
declaration, width, source identity, HwirNodeId, bit slice and exact
mapping scope (if published and qualified). Bottom Problems/Lint,
external Yosys netlist viewer link, transport summary.

User modes: Code | Netlist (only if accepted read-only netlist is
available) | Diff (two exact immutable RTL artifacts). Do not render
a fake schematic by parsing arbitrary RTL with a homegrown universal
SV parser. No clickable "source→RTL" if only matching module names.

## Workflow

1. Open admitted SV artifact (one tab per exact id/digest/revision);
2. inspect module/signal and search usages within bounded text;
3. review compiler diagnostics + candidate provenance;
4. optional Verible lint/format only via existing approved pinned
   capability and explicit consent; never modify source without an
   explicitly separate user-intended output workflow;
5. open netlist JSON/Graphviz/SVG only via accepted artifact and
   secure external/readonly presentation;
6. from an RTL signal, navigate HWIR/source only when exact mapping
   exists; otherwise expose a precise Unmapped reason.

## Runtime and evidence policy

Actual CIRCT backend result alone = generated candidate RTL.
Syntax valid, lint success, Yosys process exit 0 and rendered
schematic do not imply equivalence. Slang/Yosys source execution
remains blocked by external isolation plan until separately
qualified. No arbitrary source-driven process, plugin or network
request. WebView2/CSP and bounded netlist readers remain in their owners.

## Negative test cases

Missing RTL, malformed/binary/oversized text, invalid/unexpected UTF-8,
unqualified mapping, duplicated symbols, wrong bit width, stale tool pin,
untrusted SVG, changed source digest, same module name from different
projects, invalid compiler target and missing formal evidence. The
tab always labels data Candidate/Unqualified unless separately admitted
higher authority. No background syntax highlighting/parser may
freeze UI or mutate the accepted publication.

## Phases & acceptance

**S05-A** code editor+search/line numbers, **S05-B** module/signal
navigation and diagnostics, **S05-C** exact cross-probe and safe netlist
handoff, **S05-D** QA. DoD: engineer can locate module/signal in ≤3
navigation actions, report provenance and mapping status, and
understand that visible RTL is not accepted hardware. Real netlist
visualization does not require a new Studio synthesis engine.
Core P00/P08/P13 + Studio P5 are dependencies.
