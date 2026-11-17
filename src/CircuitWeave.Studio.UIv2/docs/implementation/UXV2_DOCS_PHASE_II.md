# UXV2-DOCS · Stage-tab MRU, navigation history and native shortcuts — Phase II

Status: **source implementation proposed in Draft PR**; portable smoke and Windows
native build/UIA/Narrator remain **NotRun** until executed. This is a P0 iterative
slice of the UXV2-DOCS delivery-plan package, **not full UXV2-DOCS acceptance**.

Base inspected: \`yuriyyak23/CircuitWeave.Studio\`, master
\`7bcc4c2c6a28d7d10971577e55ea5398980f77c9\`. PR #20 is merged.
Code scope: \`src/CircuitWeave.Studio.UIv2/\` and UIv2 Smoke project only.
No CircuitWeave Core edits, no new importers, parsers, EDA executors or
independent verification authority.

## Source inventory and integration map

| Existing contract | Reused | Delta |
|---|---|---|
| \`StudioWorkspaceLoader\` via \`ReadOnlyProjectGateway\` | Existing SHA/size/containment admission; accepted immutable session | No change to loader or filesystem access |
| \`StudioRoot\` / \`ProjectLoadGate\` | latest-request-wins, refusal retains accepted snapshot | new accepted projectId/revision assigned to tab state only after acceptance |
| \`DocumentWorkspace\` / \`TabView\` | permanent Overview, one tab per stage/utility route, maximum 16 | bounded MRU (up to 16), Back/Forward (up to 32 each), close-active chooses recent remaining tab, tab-order cycling |
| \`WorkspaceLayout\` | single native WinUI 3/Reactor root Grid | \`OnPreviewKeyDown\` with strictly UI-only commands |
| \`MainMenuBar\` | native Window menu | same actions via menu for discoverability and keyboard fallback |
| \`ArtifactDocumentIdentity\` / stage-specific captures | SHA/revision-aware identity elsewhere in UIv2 | retained; **not** automatically converted into artifact tabs |

## Implemented UX details

- Ctrl+O opens existing validated native publication picker; no implicit file guess.
- Ctrl+W closes the active tab except permanent Overview.
- Ctrl+Tab / Ctrl+Shift+Tab cycle native TabView stage/utility tabs in
  deterministic visual order; MRU is tracked separately.
- Window menu exposes **Return to recent document**, using MRU.
- Alt+Left / Alt+Right travel backward and forward only within still-open
  stage/utility tabs. New manual navigation invalidates the forward branch.
- Closing an active tab focuses the most recently used remaining tab and evicts
  closed entries from both histories.
- Accepted publication change resets tabs/MRU/history and captures projectId +
  monotonically increasing revision; old \`StageTabKey\` never becomes current.
- \`StudioRoot\` rejects route/tab callbacks tied to an older accepted session
  or revision. Load cancellation/refusal does not fabricate a new acceptance.
- Unsupported shortcuts such as F12, Ctrl+F and Ctrl+Shift+P are **not**
  bound by this increment. Preview navigation never invokes EDA.

## Negative smoke source — synthetic UI-only fixtures

\`DocumentNavigationSmoke\` is linked into portable UIv2 Smoke, checking:
- permanent Overview, no duplicate stage tab, invalid enum rejected;
- first/last tab cycling and reverse wrapping;
- MRU order, return to recent tab and close-active MRU fallback;
- Back/Forward branching and bounded histories;
- no resurrecting closed tabs, no cross-snapshot tab keys;
- exact projectId + revision and new-snapshot reset;
- precise shortcut chords, unsupported modifiers/F12/Find fail closed.

**Important:** the tests have been *written*, not executed. A successful
connector commit or GitHub mergeability is not an execution result.

## Release ledger

| Item | Source state | Validation |
|---|---|---|
| MRU, Back/Forward, close fallback | Implemented | portable smoke NotRun |
| Native keyboard handlers and Window commands | Implemented | native Windows keyboard / focus QA NotRun |
| Stage tab key project/revision binding | Implemented | test-only negatives authored |
| Cross-revision callback guard | Implemented | native race / stale rollover QA NotRun |
| Refused/cancelled reload rollback | Existing loader/gate reused | native QA NotRun |
| Artifact SHA-bound document tabs | **NotImplemented** | needs explicit artifact tab model and exact binding |
| Two-pane split/docking/resizable panes | **NotImplemented** | UXV2-DOCS follow-up |
| Focus restoration and true MRU switcher UI | **Partial** | switching is visual-order; explicit recent-document action |
| Command palette, F12 exact definition, Ctrl+F | **NotImplemented** | exact mapping/security and native focus tests |
| DPI 100/125/150/200, 1366×768/1440×900 | **NotRun** | native WinUI host |
| UIA/Narrator/High Contrast/screen reader | **NotRun** | native WinUI host |
| Zero unexpected external processes | Code has no launcher | native instrumentation NotRun |

## Manual Windows acceptance checklist

1. Launch without project; Ctrl+O opens native picker, Cancel changes no project.
2. Open a published \`studio.project.json\`; stage tabs navigate by mouse and
   Ctrl+Tab/Shift+Tab. Switch via MRU menu; Close (Ctrl+W) keeps Overview.
3. Open three non-Overview tabs; exercise Alt+Left/Right; close a middle and
   an active tab; check that history cannot restore a closed view.
4. From project A open several tabs. Attempt refused project B or cancel:
   retain accepted A, label stale as applicable, no old evidence becomes Verified.
5. Successfully accept B, then verify all A tabs and history disappear;
   old pending callback cannot reopen A content or selection.
6. Repeat at 1366×768 and 1440×900; DPI 100/125/150/200, keyboard focus
   through native TabView, Narrator, High Contrast and no unexpected processes.

Further work must be a separate incremental PR; do **not** mark the complete
UXV2-DOCS phase or hardware execution as delivered on this source slice.

## GitHub Actions observation (current PR)

The initial commit of this PR triggered:
- [UIv2 Windows build and smoke run #44159096045](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159096045) — **failure**.
- [External tools no-EDA validation run #44159095913](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44159095913) — **failure**.

The workflow jobs returned no individual step results; log download returned
`404 BlobNotFound`. **Root cause unknown**, so no compilation/test diagnosis
is claimed. A subsequent fix removed explicit `Compile Include` for the new
smoke file to avoid duplicating the SDK default wildcard. It has not been
confirmed that this change resolves the CI failures; the latest head must be
built on a functioning Windows runner with accessible logs before merge.
