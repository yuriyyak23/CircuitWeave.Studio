# UI/UX target specification — classic Windows IDE

## Information architecture

Use the classic desktop menu and document tabs as primary navigation.
The start tab is a large, scan-friendly pipeline dashboard, not a help log.
Each stage tile shows **data presence, tool readiness and evidence separately**,
when trustworthy sources exist.

## Layout

MenuBar → one toolbar → one document TabView → optional Explorer / Inspector
→ optional bottom Output → compact status bar. Navigation levels must not be
duplicated. Advanced actions belong in native contextual menus.

Visual priorities: diagrams, code or waveform data first; metadata in inspector.
Avoid repeating long SHAs, absolute paths and disclaimers in the main viewport.
The main content must remain visible at 1440×900 before scrolling.

## Per-view expectations

- Sources: grouped source inventory, code/document tabs, exact source identities.
- Bindings: manifest table, bound/blocked state, IP provenance.
- HWIR: actual graph first, hierarchy/table alternatives, exact nodes and edges.
- Optimization: producer-reported pass sequence and immutable before/after snapshots.
- RTL: line-numbered source editor, diagnostics, cross-probe only with exact mapping.
- Simulation: signal tree + synchronized timing ruler, cursor/markers, indexed viewport.
- Verification: reports/evidence table, qualification separate from tool output.
- Physical: native read-only timing/PPA tables only from published reports.

## Empty state

Show NoProject, NoArtifact, NotRun, Unsupported, Blocked, Stale, Unqualified
distinctly; each has a short reason and a valid action. Do not render fake
signals or zero-valued PPA charts. Use UI-appropriate text/spacing/density
with native Windows theme/High Contrast and restrained semantic badges.

## Current implementation versus target

The initial UIv2 implementation is a working **foundation**: native MenuBar,
TabView, dashboard, basic lists and read-only samples from admitted sessions.
Native timing canvas, full graph viewer, cross-probe, dock/resize, shortcut
dispatch and UIA/Narrator certification remain explicitly outstanding.

