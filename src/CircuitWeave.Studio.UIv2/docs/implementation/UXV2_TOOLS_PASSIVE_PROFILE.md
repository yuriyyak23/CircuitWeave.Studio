# UXV2-TOOLS · Passive external-tool profile inspector (Draft PR)

Scope: UIv2 read-only machine-local setup state, **not** executable-host authorization.
Current source baseline: `master` on 18 November 2026; change isolated to UIv2 and its existing smoke project.

## Actual class and wiring map

| Old reference | UIv2 implementation | Boundary |
|---|---|---|
| `WinUI/Program.cs` startup `ExternalToolStartupSettingsLoader` | `UIv2/Program.cs` optional `--external-tools-profile`; `StudioRoot.LoadToolsAsync` | `LoadForInspectionAsync` only, no scaffold/recovery/process |
| `ToolCenterProjection` | `Tooling/PassiveToolProfile.cs`, `Tooling/ToolReadiness.cs` | Typed `ExternalToolStartupSettings` and `ExternalToolProfile`; no second parser |
| `ToolCenterPanel`, `InstallationReportPanel` | `Views/ToolCenterWorkspacePage.cs` | Profile, report, downloaded metadata and installation-root roles; explicit SHA button |
| `ToolCenterHostSession` (internal) | **No replacement** | Approval/Run: `Blocked / host adapter unavailable`; no `ApprovedToolRegistry` |
| Native old picker | `ProjectPicker.PickToolProfileAsync` | Operator selects absolute JSON, no profile writing |
| Old action/router | `MainMenuBar` → `WorkbenchView.Tools` → `WorkspaceRouter` → `ToolCenterPageProps` | Shared utility document; existing shell, no duplicate command palette |

`CircuitWeave.Studio.UIv2.csproj` adds the existing public `ToolProviders` ProjectReference. The same existing assembly is linked from the UIv2 Smoke project, not copied. The old WinUI `internal` classes are **not** imported.

## User flow

1. Startup from `StudioRoot` performs bounded `ExternalToolStartupSettingsLoader.LoadForInspectionAsync(AppContext.BaseDirectory, overridePath, token)`. The default path is the existing local profile hint. Missing/malformed profiles yield `NotFound` or `Blocked`; no checkout is needed and no script is invoked.
2. Tools menu → Tool Center shows profile file, declared installation report, inferred installed root and optional download report **as distinct concepts**. `Configured` is not `Inspected`, `HostAvailable` or approval. A per-tool `Details` view shows declared ID/version/path/SHA and up to 16 runtime pins from the typed profile, explicitly not full DLL loader closure.
3. `Choose profile JSON…` calls a Windows picker, then the shared loader; `Refresh` cancels old tasks and marks prior status `Stale` while reloading. `Inspect SHA` explicitly invokes `DeclaredExecutableInspector.InspectPinnedAsync`; a wrong SHA, invalid PE or denied file produces `Blocked`. Superseded or cancelled results do not update the active profile. `Cancel inspection` never produces an approval.

Setup guidance uses `ExternalToolSetupGuidance.BuildMessage` outside Render and references `docs/architecture/EXTERNAL_TOOL_SETUP.md`. For a source checkout, **first** run `eng/external-tools/Install-ExternalTools.ps1 -Profile core` (plan-only), then use `-Install` only via an explicit operator command outside UIv2. `New-ExternalToolProfile.ps1 -OutputPath <selected local profile>` hashes installation files but does not run EDA. A published app without a checkout shows unavailable scripts; the UI never tries PowerShell.

## Gate status / deliberately open

- Supported: passive profile/schema/report read, typed pin visibility, explicit bounded executable hash inspection, stale/cancel refusal. The loader performs available typed runtime checks and reports missing/mismatched runtime files; UI does not invent version execution results.
- Blocked: `HostAvailable`, Approved/Run, one-use consent, GTKWave file handoff, Graphviz render, Verible lint/format, Yosys/Slang HDL execution, CIRCT backend, installer/profile writer, change of installation root independent of profile. Security owner must provide a **separate** reviewed approved-host adapter, not an UIv2 clone of the old internal host. A full Setup Wizard/folder chooser and persisted path preference belong to UXV2-SETTINGS-SETUP.
- Profile/installation/download reports are machine-local setup hints and never `StudioWorkspaceSession` artifact evidence. The only project loader remains `ReadOnlyProjectGateway` → `StudioWorkspaceLoader`. No tool profile state promotes producer `PASS` or `Unqualified` to `Verified`.

## Minimal verification

`tests/CircuitWeave.Studio.UIv2.Smoke/ToolProfileSmoke.cs` contains exactly three **TEST-ONLY pure assertions**: no-profile → `NotFound` and no run authority; wrong executable SHA → `Blocked`; stale/superseded inspection cannot promote and approval remains `NotRun`. The real `InspectPinnedAsync` and cancellation are wired to the existing UIv2 load gate, not to a new host.

- Source/smoke authored: **yes**. Local Windows/.NET 11 build: **NotRun** (environment unavailable).
- GitHub Actions first PR-head run [`UIv2 Windows build and smoke` #44202331978](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202331978): workflow **Failure**, job `build` **Failure**, but job API returns **zero steps** and log download returns **404 BlobNotFound**. Therefore compilation/smoke **NotRun / Infrastructure Unknown**; no evidence of a compiler error.
- First PR-head [`External tools no-EDA validation` #44202332025](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202332025): workflow **Failure**, `Windows contracts and static WinUI build` job **Failure**, **zero steps** and **404 BlobNotFound** logs. Same classification: **Infrastructure Unknown / tests NotRun**. Later pushes may retrigger jobs; these are the verifiable first-run observations, not a claim about future runs.
- Latest observed PR-head runs after review amendments: [UIv2 #44202722511](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202722511) and [external tools #44202722555](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202722555) both **Failure with zero steps**; corresponding job logs also **404 BlobNotFound**. **Infrastructure Unknown / build and smoke NotRun**, not demonstrated C# build failure.
- Deferred acceptance on real Windows: keyboard/focus, UIA/Narrator, High Contrast, DPI and no-spontaneous-process instrumentation. Do not treat these as completed.
