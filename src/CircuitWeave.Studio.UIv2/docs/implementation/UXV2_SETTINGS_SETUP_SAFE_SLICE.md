# UXV2-SETTINGS-SETUP / WELCOME — bounded UI-only Draft PR slice

**Source baseline:** master 9eb44128f424d20407b4cd28d3354aa823e598ab (18 Nov 2026).
**Scope:** src/CircuitWeave.Studio.UIv2/** and existing UIv2 Smoke only.
**Priority:** P0 Settings access / safe first-run; P1 passive tools and recent.
**Status:** implemented in PR source, Windows/native acceptance **NotRun** until CI steps and a native runner confirm it.

## Exact old-reference → new wiring

| Old internal reference | UIv2 replacement / actual connection |
|---|---|
| StudioAppearanceStore / StudioDesignSystem | Settings/UiPreferenceStore.cs (versioned bounded preferences: language, System/Light/Dark, density, reduced-motion hint); one startup Load in Program; state in StudioRoot. No reference to old WinUI assembly |
| OnboardingPanel / OnboardingGuide / OnboardingRecentStore | Settings/SettingsSetupPage.cs, ProjectOverviewPage NoProject action, UiPreferenceStore.Recent (max 6), StudioRoot.OpenAsync success-only RememberAccepted; reopen through ReadOnlyProjectGateway → StudioWorkspaceLoader |
| ShellLayoutState, StudioWorkbench | existing DocumentWorkspace, MainMenuBar, CommandPaletteIndex, ShellPalettePanel, WorkspaceRouter, StudioRoot. New WorkbenchView.Settings is one utility tab, not new navigation/TabView |
| InstallationReportPanel / ToolCenterProjection | Settings/PassiveSetupInspection.cs; shared ExternalToolStartupSettingsLoader.LoadForInspectionAsync (internally ExternalToolProfileReader.ReadAsync and typed report readers), shared ExternalToolSetupDiagnostics and ExternalToolSetupGuidance; ToolCenterWorkspacePage displays same immutable inspection result |

### Route and state

- **Menu:** File/View/Tools/Help → Settings & Setup; Overview NoProject → Settings; Command Palette → OpenSettings → StudioRoot.BeginSettings → DocumentWorkspace.Settings → WorkspaceRouter → SettingsSetupPage.
- **State:** Program reads one bounded user-local UI preference once, StudioRoot stages wizardDraft; Back changes only step; Cancel/closing Settings discards draft. Finish writes UI-only settings atomically, never the publication, local profile or installation report. No disk access from Render.
- **Appearance:** language changes UI menu/wizard after Finish, previews inside wizard before Finish; theme RequestedTheme updated on Reactor root; density currently changes wizard layout spacing; reduced motion is stored, no custom animation is introduced. Localization of existing S01–S08 body text is not claimed complete.
- **Pickers:** existing ProjectPicker continues to choose studio.project.json and now offers *explicit* WinAppSDK file pickers for external-tools.local.json and installation-report.json plus folder picker for an install root. Any cancellation leaves the current hint untouched. Recent reopen is not a shortcut around the loader.
- **Shared tool integration:** UIv2.csproj adds an existing ToolProviders ProjectReference; verified direct dependencies Contracts, RtlSource, WaveformViewers, Export → Model, no UIv2 reference or cycle. No external runner/registry is imported.
- **Diagnostics:** Downloaded report count, installation declarations, pins configured and passive profile inspected are displayed separately; **Approved is always NO**. Profile/report errors map to Blocked, no inference of runtime SHA inspection or launch permission.
- **Scripts:** shared guidance is shown only for a checkout with both eng/external-tools/Install-ExternalTools.ps1 and New-ExternalToolProfile.ps1. The audited master contains **New-ExternalToolProfile.ps1 but no Install-ExternalTools.ps1**. Therefore the actual checkout is currently **scripts unavailable here**; no bogus command or implicit download/install. If both exist in a subsequent checkout and a root is explicitly chosen, a copy-only pin generation command is available; Clipboard has no execute behavior.

## Three targeted assertions (existing UIv2 Smoke)

1. Invalid/missing preferences yield safe defaults; passive setup NotRun is not Approved.
2. UI language Russian is bounded and does not change captured SystemVerilog bytes.
3. Six-entry recent is bounded and duplicate-free; refused/cancel never calls RememberAccepted or advances the accepted snapshot.

These are **source assertions, not a PASS claim**. Native Windows build, UIA/Narrator, keyboard focus, High Contrast, DPI/1366×768/1440×900 and zero-child-process observation remain separate acceptance checks. If CI jobs have no started steps or logs, record Infrastructure/Unknown, not a compiler verdict.

## Open items / blocked gates

- Selected report and install-root are deliberately **hints**; the shared profile decides the report used for validation. Add a supported typed report-selection API only if ToolProviders owner approves, not by adding an independent JSON parser.
- Provider-level runtime identity (binary hashes, typed DLL closure, host availability) and one-use execution approval are outside this PR. Inspected here means only a schema/paths/declarations inspection, **not Ready/Verified/Approved**.
- Full shell and stage-content English/Русский localization, global density/reduced-motion application, real Windows native keyboard/UIA/Narrator/High Contrast/DPI, and symlink/ACL adversarial native tests are follow-up acceptance.
- Optional guided tasks, watcher, bundled demonstration, installation operator workflow and external tool launch remain unavailable or outside scope. The existing accepted session cannot be replaced on wizard Cancel, refused Recent or canceled project picker.

## Manual check for a Windows reviewer (deferred)

Open NoProject → Settings via File/Help or Overview → choose Russian/density/theme → Cancel → reopen: nothing persisted; repeat and Finish → restart: UI settings retained. Pick explicit local profile/report/root → Inspect → inspect counts and Blocked guidance, no tool process; current repo lacks installer. Open valid publication → Recent → choose missing or wrong-SHA publication → accepted snapshot remains present; re-open correct one to validate. Verify keyboard focus, screen reader, High Contrast and DPI separately.

## GitHub Actions observed on PR #48 — infrastructure, not compiler evidence

At initial PR head 17a34148e0ce62336b4a6c63e2e79738223bb4d3:
- [UIv2 Windows build and smoke, run 44202749710](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202749710) reported workflow **failure**, job 134460780920 **steps=[]**, job log endpoint 404 BlobNotFound. **Build/Smoke: NotRun, Infrastructure/Unknown**.
- [External tools no-EDA validation, run 44202749692](https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44202749692) reported workflow **failure**, job 134460781391 **steps=[]**, job log endpoint 404 BlobNotFound. **Validation: NotRun, Infrastructure/Unknown**.

The GitHub workflow conclusion=failure does not demonstrate source/build/test failure when there are no started steps and no logs. Follow-up pushes may create new runs; each must be assessed independently. Native Windows/accessibility gates remain NotRun.
