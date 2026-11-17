# UX00 post-merge implementation audit and follow-up (2026-11-15)

> This is a **scoped implementation and regression follow-up**, not evidence of completed
> Windows GUI acceptance. All changes and this report live under
> `src/CircuitWeave.Studio.WinUI/**`. Published HDL/HWIR/RTL/waveforms/evidence,
> shared contracts, ToolProviders, process policy and CI projects were not modified.

## Baseline

- UX00 PR [#3](https://github.com/yuriyyak23/CircuitWeave.Studio/pull/3) is
  **merged**; merger HEAD was `b1e353366e78e95aea659c615235ba7305829f03`.
- During implementation another documentation-only PR [#4] reached
  `master` at `ec37538e9de4d4ad7b784d544adbebc14ca42471`.
  Its changes are all in UX01–UX19 and shared refactoring documentation,
  so the follow-up will be based on the new HEAD with no overlap in runtime code.
- Normative file: [UX00-design-system.md](UX00-design-system.md).
  Also checked [README.md](README.md),
  [ARCHITECTURE_GUARDS.md](ARCHITECTURE_GUARDS.md),
  [DEPENDENCY_GATES.md](DEPENDENCY_GATES.md),
  [BASELINE_PROBLEMS.md](BASELINE_PROBLEMS.md),
  [AUDIT_2026-11-15.md](AUDIT_2026-11-15.md).
- Native SDK in `CircuitWeave.Studio.WinUI.csproj` remains
  `Microsoft.UI.Reactor 0.1.0-preview.18` and
  `Microsoft.WindowsAppSDK 2.6.6-experimental`, `net11.0-windows`.
- Existing smoke target:
  `tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj`
  (read-only). Available sample manifest and structural HWIR are at
  `samples/HybridCPU/studio.project.json` and
  `samples/HybridCPU/scalar_addw.structural.hwir.json`;
  sample/concept graphs are **not** independent hardware verification.
- GitHub showed no combined check statuses and no applicable workflow runs
  for inspected initial merge HEAD. A Windows/.NET11 host is not available here.
  **Build, native GUI, Narrator, High Contrast, DPI and performance: NotRun.**

## Findings in merged PR #3 and corrections

| Finding | Severity | Scoped correction |
|---|---|---|
| Status glyph and label had duplicate UI Automation names | Medium | Glyph now decorative/hidden from UIA; one label and HelpText |
| Design tokens covered spacing but not radius, layers and states | Medium | Local extended theme/typography/radius/role/row gap tokens |
| Explorer, Inspector and HWIR did not share selection/status visuals | High | Density + node selection highlighting + NoArtifact + state in panels |
| Tool-specific views remained visually indistinguishable from proof | High | Proof-boundary banner across existing tool surfaces, no new permission |
| Yosys connectivity used frozen SlateGray/DeepSkyBlue Brush values | High | Native theme-reactive Border rails, same declared endpoints and labels |
| Data rows repeated dense Cards, without consistent Truncated notices | Medium | Bounded signal/transition/CPU/verification rows and explicit preview limits |
| Unknown stage PASS could look like verification | High | Conservative label from raw stage status, raw receipt preserved |
| Native tool navigation used mixed ad hoc symbols | Medium | Segoe Fluent Icons and accessible text, no green proof glyphs |
| WinUI RenderPanel had a local `Empty(title, detail)` helper shadowing the zero-argument Reactor `Empty()` when conditional placeholders were introduced | High | Rename helper to `MissingArtifact`; keep `Factories.Empty()`-style zero-argument placeholders unambiguous |
| Contextual controls for Explorer/HWIR/Inspector were mixed with navigation | Medium | Explicit per-view contextual pagination with original legacy fallback |
| User appearance JSON could be partially overwritten | Medium | Same-directory temporary file + overwrite move; fail-closed reader retained |
| Toolbar/header/status root rows fixed to pixels | Medium | Auto height tracks to reduce font/DPI clipping risk (GUI NotRun) |
| UX00 no-project load failure lacked prominent Error state | Medium | Error plus NoProject, previous accepted capture stays when available |
| Legacy fallback only covered Architecture | Remaining | Still a scoped pilot; other existing panels remain available |

## UX-019–UX-036 coverage (implementation status, **not** Windows acceptance)

"Implemented" means code exists for the WinUI-local behavior, not that Windows
GUI acceptance passed. "Partial" means additional surfaces/test evidence are
still missing. These rows must **not** be copied into checked normative phase
checkboxes before all acceptance gates have real evidence.

| ID | State | Change | Evidence / remaining gate |
|---|---|---|---|
| UX-019 | Implemented (code) | System/Light/Dark and fail-closed versioned persistence; atomic click-time write | `StudioAppearanceStore`, settings; Windows persistence GUI **NotRun** |
| UX-020 | Partial | OS HighContrast wins over root theme, native typed brushes, Yosys rails not concrete RGB | 100–200% DPI/HC1/HC2 visual tests **NotRun** |
| UX-021 | Implemented (code) | Local typography/spacing/radius/layer/semantic-role tokens | `StudioDesignTokens`; global migration not part of pilot |
| UX-022 | Partial | Segoe UI Variable / Cascadia Mono and unscaled density body text | Some old screen-specific font sizes remain; DPI **NotRun** |
| UX-023 | Partial | Caution/Error/Attention/Selection/Blocked/Unqualified roles; native colors | High Contrast selected/focus contrast **NotRun** |
| UX-024 | Partial | Text + Fluent glyph + HelpText, strictly non-verifying receipt classifier, shell/tool wrapper | Legacy status strings in individual external panels remain raw |
| UX-025 | Partial | Page→source→status→section→property layout in main, Explorer and Inspector | Other independent UX views not migrated |
| UX-026 | Partial | Fluent icon actions for tool navigation; named status glyphs; text expansions | Remaining legacy controls in other phases intentionally kept |
| UX-027 | Partial | Reusable source/status header accepts contextual actions | Not yet used in every view |
| UX-028 | Partial | NoProject/NoArtifact/NotRun/Blocked/Unsupported/Error/Unknown states and refused load handling | Native negative-snapshot GUI **NotRun** |
| UX-029 | Partial | Summary cards stay aggregated; artifacts, signals, timeline, CPU, verification and diagnostics use dense rows | Source-map groups and some legacy panels still use Cards |
| UX-030 | Partial | Selected rows in Architecture/Explorer, selected metadata in HWIR/Inspector | Table/graph engine integration belongs other phases |
| UX-031 | Partial | Contextual Architecture toolbar and source-aware view headers separate from shell | Some existing pages have inline previous/next actions |
| UX-032 | Partial | Trust definitions + HelpText/ToolTips; property selection/read-only affordances | All terminology glossary and UIA click-through not finished |
| UX-033 | Partial | No new animation or array-node transition; system-native animations unchanged | Reduced Motion native Windows test **NotRun** |
| UX-034 | Partial | Three density settings affect Architecture, Explorer, Inspector, HWIR and tool catalog; 40 DIP selection targets | Legacy tool-specific layout, DPI/touch checks **NotRun** |
| UX-035 | Implemented (code) | Consistent tool-boundary banner, explicit actions unchanged and still gated | Tool launch/approval security GUI test **NotRun** |
| UX-036 | Partial | Scoped loading without unmounting previous accepted session; error/stale context | Watcher/manual overlap and cancel click-through **NotRun** |

## Tested / not tested

A follow-up lexical check on the modified C# files found balanced braces/parentheses, no newly introduced `Process.Start`, and confirmed that `RenderPanel` no longer shadows zero-argument `Empty()`. This check cannot prove type correctness or native runtime behavior.

A 13-case **source-assertion audit**, executed through the authenticated GitHub
file read connection, returned 13/13 **PASS** for: OS theme handling;
no hardcoded RTL/Yosys brushes; existing WorkbenchLoadGate and reconciliation
calls; tool scope; selection identity; negative trust cases; atomic preference
write; 40-DIP design token; no new Process.Start; and retained raw stage status.
This is **static source evidence only, not compilation or rendered UI**.

| Check | Command / environment | Actual result |
|---|---|---|
| Scope diff | Compare new head to merge base; only `src/CircuitWeave.Studio.WinUI/**` | PASS (source-path audit) |
| UX00 local smoke | `dotnet run --project src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64 -- --ux00-self-test` | **NotRun** — no dotnet/Windows |
| Release build | `dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64` | **NotRun** — no dotnet/Windows |
| Existing smoke | `dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release` | **NotRun** |
| Actual GUI keyboard/Narrator/HC/DPI | 100/125/150/200%, Light/Dark/System/HC1/HC2, narrator | **NotRun** |
| Negative cases | empty, no manifest, corrupt digest, ambiguous, stale, blocked, native source restriction | **NotRun** GUI |
| Perf | 10/100/884/10k nodes; p95, RSS, recycling, 200% DPI | **NotRun** |

### Required Windows checklist before merge

1. Compile Release on a WinUI-capable Windows 11 / .NET 11 host. Repair any
   preview.18 overload errors **only inside WinUI**; no dependency bump.
2. Execute both test commands and capture exit codes, platform/SDK versions.
3. Start with NoProject; open the real sample manifest and then a valid
   published workspace. Compare snapshot IDs/hashes before and after
   System↔Light↔Dark, density, RU/EN and HC changes; they must be unchanged.
4. Change the source file after accepted load; test watcher/manual priority,
   refused import and Cancel. The previous accepted snapshot must survive.
5. Inspect RTL, HWIR, Explorer, Inspector, formal, Slang, Verible, Yosys,
   Waveform viewer with empty/unsupported/blocked/unqualified receipts. Native
   PASS/CompletedUnqualified must **never** show a green verified status.
6. Test keyboard, Narrator and High Contrast/Reduced Motion at all requested
   DPI levels. Confirm no clipped tool boundary, missing focus or broken
   small hit areas. Capture genuine screenshots from the host.
7. Profile large actual snapshots; confirm bounded page sizes and no
   `ListView` under unbounded ScrollView; keep legacy content fallback until QA.

## Architecture, security and rollback

- Only WinUI Reactor components and local UI preferences changed. No new
  parser, compiler, EDA executor, verification authority, invented edges,
  artifact rewrites, native tool pins, sandbox bypass, user approval bypass
  or physical GUI handoff implementation.
- `StudioWorkspaceSession` ownership, immutable snapshots, exact node identity
  and `WorkbenchLoadGate` remain external and unchanged.
- `StudioWorkbench` retains Settings → legacy content toggle for
  Architecture; the existing views and raw native receipts are accessible.
- Full rollback: revert this PR. UI preferences under LocalAppData are
  user-only and never part of any published hardware artifact.
- **Not ready to merge until Windows Release build, original smoke suite and
  native GUI/accessibility acceptance have run and any failures are fixed.**
