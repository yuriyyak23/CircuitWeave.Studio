# EXT14 — Graphviz action in UIv2

Date: 2026-11-23  
Studio HEAD: `6dc41b37c8da8bd64cc55be836bc911a641af86a` (working tree dirty; this iteration and prior local edits are not committed).  
Core HEAD: `23c01bf5baeb1377a1317e2523a25f96713a1c75` (read-only).  
HardwareBridge HEAD: `2be1784125193911ea635cbf4ce0661b0b4a4bda` (read-only; permitted subtree was not changed).

## Change

UIv2's HWIR page now has an explicit `Run pinned Graphviz once` action. It is enabled only when a workspace is current, the profile is configured, the Graphviz executable pin is unique and SHA-inspected, and the action is idle. Opening a project, loading or inspecting a profile, and rendering the page do not start a process. The action passes the exact accepted graph to `GraphvizApprovedHost`; cancellation is bound to workspace/profile changes and page cleanup. The HWIR component key includes a digest over executable path/version/SHA and Graphviz runtime directory/identity, so a changed profile tears down the active action and drops any previous candidate.

Only a sanitizer-approved candidate is displayed as a result. Raw Graphviz output SHA and sanitized display-markup SHA are distinct: the provider now exposes `DisplaySvgSha256` for the exact safe markup. The UI calls the sanitizer again before save and verifies that digest before writing. The file picker saves SVG only; it does not launch a viewer. Status labels explicitly say visualization-only and not evidence. No WebView2 was added and no trust or hardware status is promoted.

## Verification

- `dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke/CircuitWeave.Studio.UIv2.Smoke.csproj --no-restore` — PASS, 1,044 contract checks (includes Graphviz readiness and profile-identity invalidation gates; Windows GUI not exercised).
- `dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore` — PASS, 0 errors; existing analyzer/nullable warnings remain.
- `dotnet run --project tests/CircuitWeave.Studio.GraphLayout.Smoke/CircuitWeave.Studio.GraphLayout.Smoke.csproj --no-restore` — PASS; sanitizer/provider fixture only, no hardware verification.
- `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore` — PASS, 259 assertions; fake/native fixtures only, no EDA executable launched.
- Regression: the raw Graphviz output digest differs from the normalized display markup digest; the GraphLayout smoke now checks the exact sanitized-markup SHA independently.
- An initial attempted GraphLayouts smoke path did not exist; the actual project is `CircuitWeave.Studio.GraphLayout.Smoke` and the corrected command passed.

## NotRun / blocked

- Real Graphviz render, because no installation was explicitly selected and SHA-inspected during this iteration.
- Native UIA/Narrator, keyboard/focus, High Contrast and DPI acceptance.
- S08 physical design remains blocked on reviewed Core-owned bounded publication/input bindings and a reviewed handle-pinned broker with isolation, quotas, cancellation and cleanup. No OpenROAD/STA/DRC/LVS process was launched. See [External Tools queue](../roadmap/External_Tools_Integration_Queue.md) and [UI technical debt](../technical-debt/TODO.md).
