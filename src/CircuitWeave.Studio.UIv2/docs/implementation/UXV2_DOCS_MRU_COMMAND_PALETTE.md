# UXV2-DOCS P0 — MRU, keyboard shortcuts, Quick Open and command panel

**Основание:** `master` `7bcc4c2c6a28d7d10971577e55ea5398980f77c9` после PR #20. Это отдельный UIv2-only source increment; Core, legacy WinUI, runner, ToolBridge, provider registry, verification authority, manifest loader и shell startup untouched.

## Реальный инкремент

- `DocumentWorkspace.Recent`: UI-only bounded MRU (16 tabs incl. pinned Overview), deterministic activation, close fallback, invalid enum refusal, complete reset after newly accepted snapshot `Revision+1`.
- Shell native `OnPreviewKeyDown` installed on the outer WorkspaceLayout Grid. Routed: Ctrl+O, Ctrl+Tab, Ctrl+Shift+Tab, Ctrl+W, Ctrl+P, Ctrl+Shift+P, Escape only while quick panel is open. Ctrl+F is intentionally preserved for S01/S03/S05 view search; F12/Alt+Left/Right not implemented without exact mapping/history contract.
- `ShellPalettePanel`: bounded text query (128 chars), at most eight visible known route or UI-command results. Search is only through hard-coded `StageCatalog` / `StudioCommandDescriptions`; no file-system scan, code execution, arbitrary action strings or external EDA.
- `StudioRoot` handles each allowlisted command as existing navigation/Open picker/Refresh/Cancel/pane toggle/Close only. Palette closes after navigation and when a newly accepted project resets the revision; no UI result can grant verification or installed-tool status.
- MainMenuBar exposes the same commands through accessible visible menu items. KeyboardReference differentiates shortcuts wired in source from remaining planned shortcuts.

## Negative TEST-ONLY smoke cases

`Program.cs` adds 14 check groups over the exact production pure models: bounded unique MRU activation, reverse navigation, close-to-last-live, protected Overview, unknown enum, snapshot reset, static route inventory, static UI command allowlist, overlong-query refusal, valid Ctrl chords, and no Ctrl+F/F12/Alt interception. These are source assertions, **NotRun** until actually executed.

## Acceptance and incomplete work

| Gate | Status in proposed PR | Remaining verification |
|---|---|---|
| Exact navigation/code boundaries | Added in source, static inspection | Windows .NET 11 compile/smoke |
| Native Ctrl+Tab focus/routing | Added `OnPreviewKeyDown`, no runtime proof | Keyboard, TabView, editable search, menu collisions |
| Keyboard and screen readers | AutomationNames/help and menu labels added | UIA/Narrator/High Contrast, 100/125/150/200 DPI |
| UI performance | Bounded max 16 tabs, max 8 results, max 128 query | 1366×768 and 1440×900 screenshots, layout overlap tests |
| Stale/identity protection | UI-only MRU reset per accepted revision | Real refused/revalidated producer projects and selection rollback |
| External tools safety | No launch or tool-specific action in code | Native zero-process instrumentation |
| Next P0 | Incomplete | Accepted Recent and demo, artifact-document exact IDs, split/back/forward, adaptive pane sizing |
| Independent evidence/physical signoff | Blocked | Producer-owned contracts and independent verifier |

**Important:** build/GUI acceptance must not be marked PASS solely from this document, mergeability or user confirmation that an earlier master version starts.
