# Studio technical debt / TODO

This list tracks UIv2 native acceptance and usability work.

Local recheck on 2026-11-23 against Studio HEAD `6dc41b3` with working-tree changes. Release x64 UIv2 build passed (83 warnings, 0 errors). UIv2 smoke passed 1,048 checks. GraphLayout smoke and EXT13 Physical passed (45 Physical assertions). These runs covered contracts and fixtures. Native acceptance remains open for TD-01 through TD-04. The current external-tools profile contains a Graphviz limits section but no Graphviz executable pin.

## UIV2-TD-01 · Split layout at narrow widths

- **State:** Implementation complete. Native acceptance remains open.
- **Observed:** With a Physical Design document and Project Overview in split mode, resizing the window to about 708 DIP leaves the two document columns active and clips both views. The narrow-window toolbar is visible, but the split content does not reflow to a single active document.
- **Next:** Verify the 760 DIP document-host breakpoint in both directions. Below it, the active document fills the host. At or above it, the secondary document returns from the retained workspace selection. View-local state and focus restoration still require native verification.
- **Acceptance:** 100%, 125%, 150%, 200% DPI; resize across breakpoint both directions; keyboard-only split/close/restore; UIA focus/selected state; High Contrast; no focus loss or clipped content. Full matrix remains `NotRun`.

## UIV2-TD-02 · Stage navigation focus and UIA parity

- **State:** CUA visual-focus/UIA-summary mismatch observed again on 2026-11-23; product attribution unresolved.
- **Observed:** With the latest available MultiplyWord publication in UIv2, Tab moved the visible outline from the File menu to Hide Project Explorer while the computer-use UIA summary continued reporting the root pane. In HWIR, the visible outline moved to `04 Optimization` while the summary still reported the HWIR search field. On the Physical Design page, the UIA summary remained at the root pane across two Tab presses while the visible outline moved first to the upper-right split-document control, then to the Overview subpage combo box. Stage activation opened Physical Design/HWIR as requested. Earlier QA observations also showed that this adapter's focused-element summary can differ from Windows `AutomationElement.FocusedElement`; these observations alone do not prove a product focus defect.
- **Next:** Compare the visible target against an independent Windows `AutomationElement.FocusedElement` query and Narrator output before changing tab order, focus behavior or AutomationProperties.
- **Acceptance:** Keyboard traversal, Enter/Space, Narrator announcement, UIA selected/focused values, and native smoke across both directions. Narrator and full UIA acceptance remain `NotRun`.

## UIV2-TD-03 · Graphviz approved action wiring

- **State:** UIv2 now exposes `Run pinned Graphviz once` only for a current publication and inspected exact executable/runtime pins. The button is the sole UI route to `GraphvizApprovedHost`; cancellation follows project/profile/stale/unmount gates, and the HWIR component key binds exact executable/runtime identity so profile changes clear prior candidates. Raw output SHA and sanitized display-markup SHA remain distinct. A candidate is labeled visualization-only and can be saved only after repeat sanitization and display-markup digest verification. The passive Tool Center remains passive.
- **Next:** Run an explicitly approved real pinned Graphviz render when a trusted installation/profile is available; complete native UIA/Narrator, High Contrast, keyboard/focus, DPI, timeout/cancel and process cleanup acceptance. Preserve the current WebView2 policy.
- **Acceptance:** positive fixed `-V`/`-Tsvg` host run only after the user action; refusal without consent and for stale profile/workspace, changed executable/runtime, malformed/oversized SVG, timeout/cancel; cleanup and process-tree evidence; explicit native UIA/Narrator acceptance. Host-wrapper and sanitizer tests passed; real Graphviz render remains `NotRun`. Native UI acceptance is partial: the action was observed disabled because no local Graphviz pin was available; its enabled path, Narrator and High Contrast remain `NotRun`.

## UIV2-TD-04 · Physical Design inspector text clipping

- **State:** Empty inspector and prerequisite-detail wrapping fixed and spot-checked natively at 1426×746 pixels; full responsive/DPI/native acceptance remains open.
- **Observed:** In the Physical Design page at the captured window size 1426×746 pixels, the right-side inspector clipped long Russian text at its right edge instead of wrapping within the visible panel. A repeat on the latest available publication showed the same clipping. Windows display scale was not measured; no DPI-specific claim is made.
- **Implemented:** Physical report and candidate inspector rows now use a constrained label/value grid with wrapping; bounded report text wraps inside the existing vertical scroll area. Shared chrome and evidence values are unchanged.
- **Native spot check:** The root launcher opened the exact clean-baseline MultiplyWord publication (SHA-256 `441e9fb32d358b36d353cf225b2e08c6ea82b328e9da7f7dd6443d622212581a`). At 1426×746, both empty-inspector messages and the long Signoff evidence prerequisite recommendation wrapped fully. Scale was not measured. The publication had no physical report candidates, so selected report/candidate rows were not exercised. No EDA executable process matched the post-check snapshot.
- **Next:** Inspect selected report and candidate details with long IDs/digests; verify at narrow/default/wide windows and 100/125/150/200% DPI. Record keyboard focus, UIA/Narrator and High Contrast separately.
- **Acceptance:** The empty state and prerequisite recommendation pass one native screen-size spot check. Selected report/candidate content, responsive sizes, DPI, keyboard, UIA/Narrator and High Contrast remain `NotRun`.

## UIV2-TD-05 · GTKWave handoff in UIv2 Simulation

- **State:** UIv2 explicit preview/open path implemented; native interaction acceptance remains `NotRun`.
- **Implemented:** Simulation exposes a prepare-only preview and a separate **Open in GTKWave…** action. Preview selection is bound to the current session object, revision, admitted artifact ID/SHA, and GTKWave executable/runtime identity; stale, profile, revision and unmount changes clear/cancel it. The open callback rechecks the unique current artifact and delegates to the existing `GtkWaveApprovedHandoff`; embedded VCD rendering remains available and no project metadata can select a tool.
- **Next:** Run native keyboard/focus/UIA/Narrator/High Contrast/DPI checks; observe no launch on open/preview and confirm the explicit action, cancellation, runtime replacement, process-tree cleanup and VCD fallback. Keep real EDA launch `NotRun` until a user deliberately activates the action in a native session.
- **Acceptance:** Hermetic policy and host checks pass; native interaction, process cleanup with the installed executable, Narrator/UIA and DPI remain `NotRun`. Missing/ambiguous/stale trace and changed pins remain fail-closed in admission/policy; host regression covers exact preview bytes, refused consent, version mismatch, cancellation/timeout/output overflow and replaced bytes.
