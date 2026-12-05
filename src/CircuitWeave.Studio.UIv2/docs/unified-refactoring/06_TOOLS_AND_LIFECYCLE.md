# 06 — Инструменты, операции и безопасность (U1–U8)

[SECURITY](../SECURITY.md) · [Core policy](https://github.com/yuriyyak23/CircuitWeave/blob/8292c0664369d351c3c26be2097440f3ab47f00b/docs/roadmap/unified-refactoring/01_POLICY.md) · [threat model](../../../../docs/roadmap/external-tools-isolation-evidence/THREAT_MODEL.md) · [Tool Center passive](../implementation/UXV2_TOOLS_PASSIVE_PROFILE.md).

## UI-TOOL — reuse providers

UIv2 [ToolRouteCatalog](../../Integrations/ToolRouteCatalog.cs), [ToolCenterWorkspacePage](../../Views/ToolCenterWorkspacePage.cs), [ToolReadiness](../../Tooling/ToolReadiness.cs), [PassiveSetupInspection](../../Settings/PassiveSetupInspection.cs), existing [ToolProviders](../../../CircuitWeave.Studio.ToolProviders), [Integration](../../../CircuitWeave.Studio.Integration). Single inventory/route authority. Existing Graphviz layout, Verible preview/lint, Icarus compile-only and GTKWave handoff do not establish proof; report-only physical and actual WSL experiments separated. Discover supported capability/tool version, actual dependency identity, execution scope, missing prerequisites. Do not equate discovered tool, installed file, descriptor or UI display with verified capability.

Separate read-only inspect from execution. Opening a tab, picker, menu, preview, Render, watcher or recent project starts zero external EDA. Explicit user action through approved revision-bound one-use preview/host grant, actual argv and inputs, exact scope and limits; no arbitrary shell script from publication. P automated actual pins reduce administrative repeats, not security consent. E lock before run; Q independently approved profile/attestation. ToolProviders own launch/isolation, UI only requests and renders facts. Missing safe route = Blocked/NotRun action. No unapproved installer, arbitrary project assembly, untrusted script execution, silent software fallback.

## UI-LIFE — common operation model

Refactor repeated handlers/ProjectLoadGate use only after baseline tests; preserve tool-specific gates and concurrency policy. Logical states Starting → Running → Cancelling → CleaningUp → terminal (Succeeded/Refused/Failed/Cancelled/Timeout/Blocked as appropriate). Pending approval may be separate pre-run state. Terminal success = actual scoped action completion, not qualification. Real progress telemetry, otherwise indeterminate; duration and logs, bounded output/truncation visible. Cancellation idempotent, stop process tree and retain operation gate until cleanup is confirmed. Cleanup failure visible, no success or overlapping unsafe rerun. Reject stale callback by run/revision identity, dispatch UI commit once; after loader commit late cancellation cannot delete accepted publication. Close/exit/unload cancels and safely drains operations, no orphan callbacks.

Apply from first U2/U3 capture/generator/producer/native action, not postpone until U7. Staged lifecycle across all actions: load, restore/capture, generator, produce, simulation/formal, Graphviz/Verible/Icarus/GTKWave, synthesis/P&R/STA. Separate user refusal from process failure and unavailability; expose reason, owner, retry conditions and actual exit, not exception dump as only UX. Keep previous valid workspace on failed/cancelled/stale publication. Logging sanitize secrets and paths when exporting; keep immutable receipt identities.

### Начальный срез UI-LIFE (U1)

The existing ProjectLoadGate now requires the exact originating cancellation token and epoch, not just an equal epoch. StudioRoot disposes the Icarus gate on unmount alongside the other 16 gates. This is UI-thread operation ownership and a cancellation request, not evidence that the external process has drained; provider isolation/cleanup and operation lifetime gates remain unchanged. Smoke covers default/foreign tickets, supersession, cancellation, restart, disposal and independence of gates. Native shutdown and actual process cleanup: NotRun.

### UI-STATE-02 / UI-LIFE

Physical OpenROAD/OpenSTA/power/nextpnr callbacks (including catch/finally) apply only for the current typed ticket at UI dispatcher delivery. Cancellation callers already own the immediate UI reset; obsolete completions cannot clear a replacement's Running flag or publish a stale result. OpenROAD completion no longer clears OpenSTA's flag. Shared invalidation includes OpenSTA result and root switches. RTL endpoint validation uses a separate cancellable ticket so a superseded navigation cannot mutate documents. Actual process-tree drain and no-overlap until cleanup remain separate open UI-LIFE work; no native proof here.

### UI-STATE-05 — physical experiment lane

All five physical experiments share one lane and one operation snapshot, not five independent running flags. It is separate from accepted workspace and presentation. User cancellation is idempotent and keeps the modal/busy ownership until the provider returns; context invalidation cancels and suppresses stale results. CleaningUp is UI finalization after provider task return (the provider's awaited cleanup runs before return, not observable live telemetry). Typed CleanupUnconfirmed takes precedence over cancellation and prevents any further physical run in this Studio session; inspect host cleanup independently. WslCgroupProcessRunner throws a typed refusal when its existing cleanup confirmation fails; the four physical providers preserve it as a non-success status, and private stage/lease cleanup exceptions are not swallowed. Existing approved paths, pins, limits and process isolation remain unchanged. Other provider routes and close/exit drain are not yet migrated; no actual OS isolation/cleanup claim.

## Security / integrity tests

- All modes: approved action digest, verified bytes/path/roles, bounded size/time/CPU/RSS/disk/output, protected read-only inputs/Golden, safe staging, OS isolation (WSL alone not sandbox), process-tree/network/filesystem restrictions per threat model, TOCTOU and dependency checks, no arbitrary assembly load or shell.
- Host absence, denied permission, unsafe path/symlink, changed inputs after preview, malicious manifest/script, invalid one-use grant/replay, output flood, cancellation, timeout, child process, cleanup failure and stale result. Preserve current host/security tests and external tool action policy. Actual native hostile tests required before enabling route.
- UI tests: opening project/stage/tab/tool center launches zero processes; permission dialog cancel; double click duplicate action; progress unknown; cleanup lock stays; no false terminal result; target scope exact. Non-WinUI tests do not establish OS isolation or native UI.
- Portable clean-host deployment, WSL/cgroup/custody and Q signed runtime provenance are separate U8 prerequisites; P does not grant unsafe launch if missing. Current historical retained replay is not fresh capture. Document unavailable capabilities and do independent UI work.

See [07](07_EXECUTION_AND_ACCEPTANCE.md) for phase tests and release.
