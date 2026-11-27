# S05 SystemVerilog: UI follow-up from screenshot

Baseline for this analysis: Studio master `20af7bf30cfd1cd0f703cac1a0b6588cc08c2638`.
The screenshot shows a structural-only candidate; it is not proof of correct RTL.

## Observations

- The narrow lexical outline presents each navigation target as a separate framed button; names are truncated, the selected target is not visually apparent, and an engineer cannot efficiently scan long lists.
- Dense long provenance comments with absolute paths dominate the code viewport. The displayed RTL is read-only data; shortening or hiding text must never alter the accepted capture or silently change copy behavior.
- The toolbar, page controls and diagnostic status compete for space. More explicit filter/search scope, empty states, and access to complete text or identity are needed.
- A module/signal hierarchy, hierarchy of instances, rich ports and exact source/HWIR relations cannot be inferred from lexical text markers. Likewise, project-level Problems strings are not artifact-bound source spans.

## Scope and outstanding work

This increment improves the lexical navigation presentation and bounded local outline filtering, maintaining immutable captured text and the existing 36-line viewport and identity checks. Filtering applies only to already constructed marker previews; it does not search all RTL and does not assert semantic identity. Existing capture/index/search limits and partial-coverage indicators remain authoritative.

Remaining work includes a verified semantic hierarchy and diagnostic navigation when producer-owned, digest-bound contracts are available; robust tree keyboard/UIA semantics; artifact-aware navigation and empty/blocked states; layout, editor and footer refinement; and handling very long paths without misrepresenting source or copied text. No EDA process, filesystem rescan, new parser or cross-probe based solely on names is authorized by this UI work. Netlist, syntax, candidate and verification statuses remain distinct.

## Validation and gates

Pure projection tests and any local syntax checks do not replace a full Windows .NET 11 build and smoke run. Windows UI interaction, pointer and keyboard navigation, UI Automation/Narrator, light/dark/High Contrast themes, DPI, large RTL responsiveness and no-unsolicited-process checks remain **NotRun** until recorded independently. This increment does not declare S05 or viewer acceptance complete.

## Subsequent increment

The follow-up separates mode and search controls into horizontally scrollable rows, exposes an optional compact comment-path view, and excludes markers within continued comments, strings and directives. Compact mode disables text selection; the explicit Copy page action and search use the admitted original. The original display remains the default. These are lexical display improvements, not semantic HDL analysis. Windows validation and the remaining gates above are still required.
