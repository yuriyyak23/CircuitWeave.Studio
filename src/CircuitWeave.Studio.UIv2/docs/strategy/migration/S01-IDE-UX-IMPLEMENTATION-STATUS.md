# S01 source workspace modernization: partial implementation

This change is an incremental, unvalidated first slice of PLAN_S01-SOURCES-UX-MODERNIZATION. It does not constitute Stage 01 acceptance.

## Implemented in this slice

- Display-only source tree labels remove Roslyn global qualifiers and shorten parent-qualified names; exact selection keys and producer IDs remain unchanged.
- Source documents use a native TabView, keep the existing four-document bound and support a bounded in-memory MRU and reopening a closed document after exact identity validation.
- Code line numbers are text rather than buttons. Existing bounded windows, syntax rendering and truncation disclosures remain in effect.
- The global source inspector groups technical identity/provenance in expandable sections and distinguishes unpublished dependency rows from zero. Source facts are memoized by selection and revision.
- Smoke fixtures cover distinct identities sharing a display name and exact lookups.

## Not implemented / blocked

The virtualized outline still uses button-based rows; no native tree semantics or resize implementation is claimed. The code viewer still uses bounded windows and does not provide continuous scrolling, multiline range selection or full editor features. Tabs, source inspector and layout require Windows UI, accessibility and interaction validation; tab tooltips and pinning are not implemented. Syntax-only outline, local draft origin mapping, comprehensive localization, and integration of remaining toolbar and hardware-source workflow requirements remain open. The existing built-in facts pane and global inspector can still duplicate details.

## Validation status

NotRun: .NET build, smoke, security and consumer tests, Windows x64 UI build, NativeE2E, accessibility, DPI, performance measurements, and screenshots. The execution environment is Linux without dotnet; source edits were assembled using the GitHub connector without a full checkout. Complete the strategy acceptance matrix on a Windows host before treating this as ready for merge.
