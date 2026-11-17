# UX11 — implementation evidence (WinUI-only)

Base master SHA: ec37538e9de4d4ad7b784d544adbebc14ca42471. All source edits are confined to src/CircuitWeave.Studio.WinUI/. This is a **bounded partial implementation**, not completion of UX11.

## Baseline / architecture

Read: refactoring/UX11-tool-center.md, README.md, ARCHITECTURE_GUARDS.md, DEPENDENCY_GATES.md, BASELINE_PROBLEMS.md and AUDIT_2026-11-15.md at the base SHA. Existing StudioWorkbench uses an untrusted startup installation/profile/download inventory and separate legacy tool panels; it does not create a per-workspace ApprovedCapabilityPanelSession. Public ToolProviders contracts have approved host-only registry and one-use consent, but profile and installation reports are not approvals.

ToolCenterProjection.cs maps the host-loaded startup data and optional explicitly selected passive PE/SHA inspection into unqualified categories. It does not create an executor, registry or evidence authority. ToolCenterPanel.cs provides Reactor search, group/status filters, safe paged cards, passive inspection with cancellation, pinned DLL details and documentation paths. All Run actions within Center are disabled. Legacy tool workflows remain available via their existing callbacks and unchanged props. The new catalog is keyed by the accepted workspace revision. ToolCenterSmoke.cs supplies no-GUI negative semantic checks via the --ux11-self-test entrypoint in Program.cs.

Inspected binary means exact selected bytes read via DeclaredExecutableInspector, not runtime version inspected, qualified provider, loaded dependencies, sandbox authorization or verification. Reported installation and downloader metadata never establish an installed executable. Available stays empty until a real trusted host inspection session is wired.

## UX-ID matrix

| ID | Status | Evidence / missing gate |
| --- | --- | --- |
| UX-189 | partial | Trust-stage filters; no host runtime receipts, so no Available classification. Empty/profile/mismatch smoke. |
| UX-190 | implemented | Text search for tool, capability and operation in ToolCenterProjection.Matches. Search smoke. |
| UX-191 | implemented | HDL, Verification, Physical, Viewers, IP and CSR category selectors. Filter smoke. |
| UX-192 | implemented | Different labels for source-only, download metadata, untrusted installed-report, configured pin and inspected PE. Negative smoke. |
| UX-193 | implemented | Capability cards with purpose, operation, constraints, prerequisites, inspect and workflow route. GUI NotRun. |
| UX-194 | implemented | Path, SHA and version moved to opt-in Advanced Details; pin validation unchanged. |
| UX-195 | partial | Profile-backed runtime pin viewer, no newly inspected DLL load identity. |
| UX-196 | implemented | Expandable sorted DLL pin inventory, 16 rows per page, stable keys. Ordering smoke. |
| UX-197 | partial | Global configuration and inspection failure text; no separate historical diagnostics screen. |
| UX-198 | partial | Passive Inspect is separate from disabled Center Run; trusted legacy workflows continue unchanged. |
| UX-199 | blocked | No trusted one-use approval session tied to accepted workspace currently integrated in Workbench. Disabled Center Run. |
| UX-200 | partial | Known fixed Graphviz -V/-Tsvg and CIRCT --version documented as unwired; other argv host-owned; no shell editor. |
| UX-201 | blocked | Tool Center has no bound ToolExecutionReceipt stream, so no fabricated elapsed/output/status. |
| UX-202 | partial | Cancel passive inspect with previous observation retained; run cancellation remains legacy-only. |
| UX-203 | implemented | Blocked/setup/source/report prerequisites explained with disabled Run. |
| UX-204 | partial | In-context documentation and local profile help paths; clickable document deeplinks not implemented. |
| UX-205 | implemented | Read-only known capabilities shown with null startup; empty smoke. |
| UX-206 | blocked | No recent execution receipts via current bound WinUI API; no fake history. |
| UX-207 | implemented | Explicit warning that matching pins, exit code 0 and CompletedUnqualified are NOT HDL proof. |

## Tests and validation

These commands are prescribed but **NotRun** in the authoring container: no dotnet SDK, Windows host or EDA binaries available.

- Release build: dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
- UX11 semantic smoke: dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux11-self-test
- Existing Workbench smoke: run the actual Workbench.Smoke project on a compatible Windows host; exact project path must be confirmed before invoking.
- Windows GUI, keyboard, Narrator, High Contrast, 100/150/200% DPI, native UI Automation and actual p95/RSS/large-snapshot profiles: **NotRun**.
- Runtime approved process/AppContainer/consent tests: **NotRun**; the Center never calls the runner, so no isolation qualification is claimed.
- Compile and native click-through remain acceptance blockers. Do not mark the phase completed.

## Security, limits and rollback

No changes to ToolProviders, Contracts, other Studio projects, CI, external repositories, immutable publications or tool pins. No Process.Start, arbitrary argv or IO in Render. No verification promotion, no Slang/Yosys source execution permission, and no Physical GUI Handoff. Tool-result linkage is never derived from similar names or unvalidated digests.

List rows are bounded to 12 cards per page, DLL hashes to 16 per page and stable keys; real ListView virtualization awaits compatible Reactor preview.18 compile/runtime QA. Old inventory and original specialized panels remain intact. To roll back, route Tools to catalog-legacy (or revert the small Workbench routing replacement), then remove the new Tool Center files, smoke entrypoint and this evidence file. Project data and native approval state require no migration.

## Follow-up integration status (2026-11-15)

The sections above are the historical UX11 implementation baseline; their
Graphviz-only / disabled-Run state is superseded by the follow-up below. After
checking that backend-only work could not make other tools available from the
modernized Studio UI, the roadmap records the minimal exception authorizing
`src/CircuitWeave.Studio.WinUI` Tool Center wiring. One shared host registry/bridge now exposes
fixed version actions for Graphviz, CIRCT/firtool, Yosys, Slang, Verible
lint/formatter, and vvp, with inspect/approve/run/revoke bound to one selected
capability and the accepted workspace revision. Icarus is inventory-only;
GTKWave remains on its dedicated opaque-preview handoff. The active profile was
extended with Icarus/vvp only after preserving prior pins and runtime identities.
ToolProviders smoke (212 assertions), UX11 projection self-test, startup
validation, and the Release solution build pass. At the time this status was
written, no EDA version action or GUI consent action had been run. A later
2026-11-15 fixed-action refresh recorded actual matching CIRCT/firtool, Yosys,
Slang, Verible and vvp version outputs in `docs/roadmap/External_Tools_Integration_Queue.md`.
Native keyboard/accessibility and interactive stale/refusal/cancel flows remain
open; version observations do not constitute isolation evidence or qualify
source execution.

2026-11-15 search control follow-up: Tool Center Clear is disabled for an empty
query and has the `Clear tool search` AutomationName. UX11 smoke checks the
active/empty/null query rule and accessible label. `dotnet build
src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release --no-restore`
completed with 0 errors (147 existing warnings); `--ux11-self-test` passed.
Native UIA tree, keyboard focus, and Narrator announcement remain NotRun.

2026-11-15 accessibility follow-up: Tool Center exposes its filtered result
count and current page through a named summary; Previous/Next controls include
the current page context, including the empty 1/1 state. GTKWave Cancel now has
a purpose-specific AutomationName for runtime inspection, preview, indexing
and handoff cancellation. Integrated Release solution build passed with 0
errors/147 warnings and `--ux11-self-test` passed. Native UIA tree, keyboard
focus and Narrator announcements remain NotRun.

Tool Center's pinned dependency inventory also exposes file count and current
page as a named summary, and Previous/Next include page context. UX11 covers a
second page and the empty 1/1 state; native UIA/Narrator remains NotRun.

2026-11-15 local reader-state follow-up: FuseSoC, PeakRDL and SystemRDL use a
shared UI projection for disabled blank/busy Read states, explicit NotRun
prompts and generic access-denied/file-I/O/picker Blocked text with no
absolute-path echo. UX11 covers these projections. This does not simulate an OS
ACL or native rendered WinUI click-through.
