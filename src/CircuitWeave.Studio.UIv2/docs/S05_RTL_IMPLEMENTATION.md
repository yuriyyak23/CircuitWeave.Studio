# S05 RTL workspace — first bounded slice (Draft, 2026-11-17)

> **Исторический baseline:** это отчёт первой итерации, а не текущее
> состояние S05. Сводка последующих изменений и незакрытых QA-гейтов:
> [Phase II](S05_RTL_PHASE_II.md) (merged PR #12),
> [Phase III](S05_RTL_PHASE_III.md) (merged PR #22),
> [Phase IV](S05_RTL_PHASE_IV.md) (proposed full-preview indexed editor),
> [актуализированная стратегия S05](strategy/05-RTL.md).
> Ни один из отчётов сам по себе не подтверждает Windows native acceptance.


## Ownership and baseline

Only `CircuitWeave.Studio` is changed. Base: `master`. The standalone .NET 11 / WinUI 3 / Microsoft.UI.Reactor 0.1.0-preview.18 / Windows App SDK 2.6.6-experimental UIv2 remains parallel to the existing WinUI application. This document records **implementation in this branch, not native validation**.

Actual baseline: `Views/RtlWorkspacePage.cs` originally displayed the first 12,000 characters of `StudioWorkspaceSession.RtlText` with no line numbers/search. `DocumentWorkspace` still owns one stage tab by `WorkbenchView` and does not create artifact-specific shell tabs. `StudioWorkspaceLoader` in `Integration/WorkspaceReload` already admits private pinned artifact copies and supplies strict UTF-8 `RtlPreviews` for at most eight RTL artifacts, each limited to 1 MB of decoded bytes. The old `RtlText` path is read with replacement fallback and is **not used** for the new exact document. `RtlMappingCandidates` has no independent attestation.

## Delivered in this branch (implementation, not validated UI)

- `Rtl/RtlWorkspaceProjection.cs`: pure, read-only selection over the existing accepted `StudioWorkspaceSession`. Requires unique manifest/inspection/preview artifact identity, declared and observed SHA-256/byte size, matching pinned path and one non-ambiguous decoded preview. Refuses missing, ambiguous, invalid and mismatched inputs instead of displaying an unbound candidate as exact data. No file I/O.
- `RtlTextProjection`: bounded 65,536 UTF-16-unit capture; at most 4,096 lines, 512 visible units per line, 36 per page and 80 literal search hits. Reports truncated preview and partial lines. Search, line paging and go-to-line are local projections only; no HDL syntax model is inferred.
- `RtlDocumentIdentity` gains view-kind-aware exact comparison. `RtlWorkspacePage` receives the accepted UI revision; changing project/revision/artifact discards prior search, cursor and page in the rendered selection even if names repeat.
- Native Reactor workspace: compact candidate label, left exact artifact selector and search hits, center line-numbered read-only code rows with search/goto/page copy, right inspector for actual artifact digest, revision, mapping limitations and project-wide diagnostics. The central viewport uses star sizing. Copy is explicit and prepends a **CANDIDATE / UNQUALIFIED** label; it is not an export of original bytes.
- `Code | Netlist | Diff` UI modes have *honest blockers*: no schematic from a mere Yosys manifest item, no comparison without separately pinned immutable sides. No tools run, no RTL is modified, and source/HWIR jumps remain blocked because there is no independently admitted exact RTL mapping.
- Pure smoke assertions added for exact project/revision/artifact/view identity, wrong digest/size, missing preview, ambiguous preview, invalid decode, truncated text, search and line bounds.

## Deliberate gaps / follow-up slices

1. **S05-A2** — native code editor evaluation and QA: selectable large-file text / real virtualization, theme and High Contrast, Ctrl+F, keyboard focus, UIA/Narrator and 1366×768/1440×900 DPI screenshots. The current bounded button-row surface is a safe first slice, not a qualified native code-editor replacement.
2. **S05-B** — structured module/port/signal tree and target diagnostics **only** after a separately admitted bounded producer/consumer RTL structure and exact coordinate contract. Until then, text search is lexical and project-wide diagnostics are not clickable. No regex symbol parser should become an HDL authority.
3. **S05-C1** — bind the existing Studio validated Yosys JSON consumer to the exact selected inspected artifact (typed schema, size/digest, stale/cancel), then build a read-only graph/table. Do not synthesize on view change.
4. **S05-C2** — two-sided immutable RTL diff with independent digest/project/revision selection and safe display of differences; no name-based comparison.
5. **S05-C3** — explicit Verible lint/format handoff **only after** UIv2 has a reviewed way to reuse the existing modern WinUI `ToolCenterHostSession` / approved one-use consent and immutable input binding. No new runner or approval UI is introduced here. Slang/Yosys source execution remains Blocked pending independent isolation evidence.
6. **S05-D** — artifact-specific shell TabView tabs (project ID + revision + artifact ID + SHA + view kind), full request-epoch cancellation (not used in this synchronous bounded slice), performance measurements including p95 and native GUI/accessibility tests.

**Separate upstream CircuitWeave dependency (not included in this PR):** publish typed RTL declaration/module/port/signal and line/column diagnostic coordinates with immutable RTL digest, plus independently qualified exact HWIR/source mappings including instance path, slice and disambiguation. Current `rtl-mapping-candidate.json` is candidate-only; it does **not** satisfy the independent mapping gate.

## Verification matrix

| Gate | Status as of authoring | Reason |
| --- | --- | --- |
| Static source inventory | Inspected | Read master UIv2/Integration/Contracts/strategy and upstream proof/ToolBridge docs |
| Windows x64 restore/build | **FAIL (GitHub Actions), NotRun locally** | PR CI run 44101692162 failed; job steps and logs unavailable, root cause unknown; local runtime has no .NET SDK |
| Portable S05 contract smoke | **NotRun / CI execution unconfirmed** | Test source added; workflow failure does not prove tests ran |
| UI 1440×900 / 1366×768 / DPI / High Contrast | **NotRun** | No Windows GUI runner |
| Keyboard / UI Automation / Narrator | **NotRun** | No interactive Windows host |
| Large-data p95 / memory | **NotRun** | No named Windows benchmark host |
| External Verible lint/format | **Blocked** | No UIv2 approved host, runtime pin or separate user consent |
| Slang/Yosys source execution | **Blocked** | Isolation-evidence gate not passed |
| Independent hardware verification | **NotRun / Unqualified** | No independent verifier / exact mapping authority in UIv2 |
| CI status | **FAIL** | UIv2 run 44101692162 and no-EDA run 44101691919 failed; GitHub job metadata has no steps/logs, log fetch returns BlobNotFound |

## Reproduce on Windows 11 x64

From repository root, with `global.json` .NET SDK `11.0.100`, Visual Studio Windows/WinUI workload and Windows SDK compatible with `net11.0-windows10.0.22621.0`:

```powershell
dotnet restore src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -- --project C:\\path\\to\\studio.project.json
```

The repository CI workflow also builds the root `CircuitWeave.Studio.UIv2.slnx`. Native tests must use a genuinely admitted publication; synthetic fixtures in Smoke are **test-only**, not independent hardware evidence.


## Functional phase II follow-up

The next additive S05 implementation and evidence ledger is documented in
[S05_RTL_PHASE_II.md](S05_RTL_PHASE_II.md). It adds a native read-only selectable
RTL code surface, separately digest-bound inspection of already published Yosys
netlist JSON, and bounded textual two-document diff. This does **not** close
upstream RTL structure/coordinate or exact cross-probe gaps, complete cross-revision
shell tabs, or certify Windows GUI acceptance.
