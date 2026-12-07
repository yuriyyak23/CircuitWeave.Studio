# 06 — F5: Native acceptance и независимое включение режимов

[Shared pipeline](02_SHARED_MODE_PIPELINE.md) · [P](03_PROTOTYPE.md) · [E](04_ENGINEERING.md) · [Q](05_QUALIFICATION.md). V2-NATIVE-01 / NATIVE-P / LIFE-01–03 / UX1/2 / ACCEPT-01.

F5 is applied per mode, not a global end-of-project phase. **Entry:** applicable mode-specific managed/real-producer gates and approved Windows host. **Exit:** actual native UI acceptance + auditable capability release decision for exact supported scope; no merge or deployment automatically authorized by this plan.

## F5.1 — Native protocol and UX

Use existing [NativeE2E harness](../../../../tests/CircuitWeave.Studio.UIv2.NativeE2E/Program.cs) and [strategy acceptance](../strategy/ACCEPTANCE.md); inspect actual usage/host prerequisites before running. Record apphost binary SHA, Studio/Core/HB SHA, SDK, tool profile hashes, OS/build, DPI, locale, fixture or real capture identity, commands/exit, UIA events and screenshots. Harness compilation is not GUI acceptance. Run real project-button for P, lock/replay/compare for E, authorized evidence and target scope for Q. No synthetic/retained run substituted for real acceptance.

Test keyboard-only, focus, EN/RU, resize/high DPI, accessible labels (not color only); settings shows requested preference and independent capability; wizard and approval preview show actual command scope, mode, target, profile and reasons; mode/status bar follows accepted session, not preference. Explicit confirmation for new run. Unsupported mode disabled with reason and retry; invalid persisted value asks explicit selection. Existing workspace remains browsable read-only on refusal; no tool launch merely by changing mode, opening settings or loading evidence.

## F5.2 — Stage matrix on a same-run snapshot

| Stage | Prototype | Engineering | Qualification |
|---|---|---|---|
| Sources | captured files and exact root, origin gaps | lock and replay identity, diffs | approved origin/closure scope |
| Bindings | typed binding facts, unknown explicit | pinned bindings/intent changes | independent applicable bindings evidence |
| HWIR | canonical graph only if accepted, raw candidate separate | lock-bound graph and comparison | exact proof subject and scope |
| Optimization | actual MLIR/journal if supplied, no inference | actual schedule/variant metrics if capability | applicable transformation evidence |
| RTL | real exact artifact/top or NotRun | scoped comparison/replay | exact independent RTL subject, mapping when required |
| Simulation | actual waveform/report or NotRun | approved scenario/replay evidence | independent applicable scenario obligation |
| Verification | CandidateOnly, explicit limitations | replay not proof | authority, obligations, residual gaps |
| Physical | actual experiment only | comparable target/metric scope if supplied | independent FPGA/ASIC scope gates |

For full initial P acceptance S01/S03/S05 actual same-run artifacts required; other stages honest partial/unavailable where optional. Never create placeholders that look like valid artifacts; no inferred execution model from mode.

## F5.3 — Lifecycle and adversarial native cases

A accepted → B preparation fails/refused/cancelled → A retained; changed current observed bytes marks A stale per existing state rules. A → B valid commit then late cancel → B stays accepted; B superseded by C cannot overwrite C. Test rapid mode switch during run (draft only), invalid version/tool/profile, denied approvals, pending picker and shutdown, repeated cancel, dispatcher reentrancy/enqueue failure, provider crash/timeout/child/output limits, cleanup failure quarantine, reload generation/watcher opt-in, restart and historical inspection. Verify no second runner, no detached owned process or new launch after shutdown, no auto downgrade, no unrelated operation cancelled by Cancel Load. Actual host isolation tests separate from UIA.

## F5.4 — Rollout and rollback

Default: legacy behavior unchanged and unsupported new route blocked; no default mode change until separate D-008 decision. Capability per mode/profile/target/version is disabled unless accepted; explicit opt-in after approval. Release gate verifies exact negotiated producer and consumer, applicable host/security/lifecycle, mode-specific native evidence, docs/QA. Prototype first; independently approve E replay and each Q scope. Keep a revocable per-capability launch gate and bounded diagnostics, not a global trust switch. Do not advertise all six execution models.

On regression withdraw only affected capability, cancel/drain pending owned operations, refuse new starts, preserve last committed snapshots and evidence. No auto fallback; user may explicitly choose legacy or another independently available mode for a new run. Revert specific implementation PR if needed; revalidate compatibility before reopening. Do not modify previous receipt, hashes or status to make rollback green. For release candidate, F0 packaging and actual clean-host distribution/signing requirements also apply. Record rollback test receipt and reopen criterion.

**Acceptance:** exact native UI flow and mode-specific evidence, supported scope, release owner sign-off; failure/NotRun means no user-facing production activation of that scope.

## F5.5 — QA lane: параллельная подготовка и измерения

QA owns tests/CircuitWeave.Studio.UIv2.NativeE2E and native acceptance scenarios, not product UI or common workflow/project registration (BASE). Start independently with already accepted LegacyStrict fixtures and negative blocked-mode checks, scenario definitions for P/E/Q, UIA selectors and accessibility assertions, exact host prerequisites, bounded test data and documented measurement protocol. Test cold/warm view/open, large source/HWIR/RTL/waveform/evidence, repeated reload and cancellation; record time, memory, artifact sizes, UI responsiveness against existing EXT11/ViewportBudget targets, no invented numbers/thresholds. Preserve existing baseline behavior. New mode positive scenarios attach to actual approved capability only. QA does not own feature switches; SHELL integrates rollout control, CONTRACT validates capability and release owner decides. Publish QA-found defects as scoped requests to owner. No fixing product/shared files in QA PR.

GitHub-only: inspect harness/workflows/logs, add test code via PR; actual Windows UIA, EDA, clean install, benchmark and hardware gates are NotRun if no exact-head authorized execution evidence. Don't install/run tools, dispatch ad hoc privileged workflows or fabricate screenshots. Separate compiled harness, fixture UI, live approved producer UI and hardware acceptance. F5-P/E/Q each get their own evidence/rollback decision, no global dependency.
