# S01 Stage II — implementation, contracts, and release ledger

**Status:** code implemented for review; Windows .NET 11 compilation, native GUI checks and genuine accepted HybridCPU publication tests remain **NotRun**. This document is not hardware verification evidence.

## Ground truth and architecture

Base master: ee0f999c6f9a449fb2e30d9985c6a9fd9a938757 (parent f930f05a5b777b9a62eb1b6b228f4a473823f4f1). Previous merged S01 PR #10 is retained. Workstreams A–E were reviewed **sequentially** (no autonomous subagent facility available); shared shell files are changed by one integrator only.

- StudioWorkspaceSession / StudioSourceInventory / StudioSourceInventoryMember / StudioCapturedSourceFile / StudioImportedSourceMap / StudioImportedSourceMapping / StudioBridgeProvenance / StudioObservedDependency: src/CircuitWeave.Studio.Integration/StudioWorkspaceSession.cs.
- StudioWorkspaceLoader: src/CircuitWeave.Studio.Integration/WorkspaceReload/StudioWorkspaceLoader.cs. The single accepted import validates studio.project.json, path containment, manifest SHA-256, size, pinned private copy, pointer stability, versioned SourceInventory and CapturedSources, raw byte hashes and strict UTF-8. Invalid ordinary source UTF-8 produces absent decoded text. Its decoding explicitly strips BOM. Invalid generated source UTF-8 is rejected.
- SourceInventory.Symbols includes assembly, full type symbol, declarations, optional overload-aware Members.Id, locations, optional BlockingReason and ProducerStageStatus (observation only). No method body span, CFG, effect closure, Roslyn diagnostic range or semantic admission result is published.
- SourceDependencies uses assembly|type|memberId keys and returns source-only observed dependency edges, not verification.
- BridgeProvenance reports publication-wide SnapshotDigest, OriginalSourceSha256, MetadataSha256, HwirSha256, BaseCommit (optional) and SourceCaptureSha256 (optional). Status candidateUnqualified. **Not member-specific**.
- SourceMap supplies GraphNodeId, Assembly, SourceIdentityDigest, Source.Repository/Commit/RelativePath/Line/Column/Symbol, optional HwirNodeId/RtlSignal. Source.Symbol is not proven equal to full overloaded Member.Id. SourceIdentityDigest is not defined as CapturedSourceFile.Sha256. Therefore S01-C-MEMBER-RELATION-UNPUBLISHED keeps Open HWIR blocked even with a legacy ExactPublished graph/source-map row.

New SourceDocumentIdentity (cwstudio.uiv2.source-document/v1) binds project and accepted revision, each inspected container artifact ID/SHA, exact path, original file SHA/byte length, assembly/full type/member/location. SourceDocumentModel.DecodedTextSha256 hashes the decoded UI text and is never equated with original raw SHA or publication-wide BridgeProvenance. SourceComparisonPin holds two separately accepted in-memory sides; there is no fallback to live file reads, compiler, EDA or other executable tools.

## Legacy assessment

| File | Choice | Rationale |
|---|---|---|
| CodeViewerModel.cs | Adapt pure projection | bounded lines, partial, EOL, search, safe range-copy; now separate decoded digest and source scopes |
| CodeDocumentView.cs | Adapt editor UX only | line gutter, selected local line, bounded find, font zoom, clipboard; no second WinUI shell |
| CodeWorkbench.cs | Reject direct transplant | duplicates S01–S08 router / TabView; legacy reader and artifact selections are not a source-map authority |
| TraceabilityProjection.cs | Reuse trust lesson, not relation | ExactPublished validates source-map-to-graph, not Roslyn Member.Id-to-node inverse |
| TraceabilityExplorer.cs | Adapt revision/pinned-snapshot principles | no name-only relation, no self-hosted runner, no implicit acceptance of source |

## User-visible before / after

Before: 120-line preview, next-only search, source tree, no pinned compare or explicit decoded/original digest identity. After: native read-only content-first code workspace with virtualized tree and code, optional file grouping, published-blocker filter, exact assembly/type/overload/location selection, previous/next/all-hits literal find, F3/Shift+F3, Ctrl+F focus, line go, font zoom, copied displayed decoded source with EOL and partial-line rules, two separately accepted pinned revisions and bounded line change comparison. Search capped at 256 matches, diff at 160 rows / 12k compared lines per side, original captured text at loader's 2 MiB max. Inspector retains source-only producer facts and global shell. A user can still navigate manually to HWIR stage; automatic cross-probe remains blocked with reason code. Source-specific true Roslyn admission diagnostics, lexer coloring (not proof), source file tabs/split, UIA validated focus and native measured performance remain missing.

## Security, negative fixtures and QA

SourceEditorS01Checks in the existing UIv2 pure smoke covers exact overloaded identities, wrong assembly, missing source, inspected artifact sha/size, stale revision, duplicated overload and path, original vs decoded digest, EOL and copy, Unicode/BOM, huge/truncated line, bounded search, next/previous, cancelled operations, two accepted revisions and refusal of same-revision, cross-project or overload-only comparisons. Synthetic fixtures are TEST-ONLY and cannot establish produced hardware. Existing loader integrity/security QA must also be run on genuine source publication. Re-open failure must retain previous accepted snapshot; fresh successful revision must invalidate selection while retaining only an explicit same-project baseline pin.

Recommended Windows x64 commands (solution path relative to repository root):
~~~powershell
dotnet restore CircuitWeave.Studio.UIv2.slnx
dotnet build CircuitWeave.Studio.UIv2.slnx -c Release -p:Platform=x64 --no-restore
dotnet run --project tests/CircuitWeave.Studio.UIv2.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.WorkspaceReload.Smoke -c Release
dotnet run --project tests/CircuitWeave.Studio.WorkspaceSecurity.Smoke -c Release
dotnet run --project src/CircuitWeave.Studio.UIv2 -c Release -- --project C:\accepted\HybridCPU\studio.project.json
~~~

Windows checklist still mandatory: accepted HybridCPU captured C# overload inspection (assembly+type+member), modify outside copy after pin, wrong raw SHA/length and schema, inventory-only/no-text/invalid UTF-8, stale reopen/cancel, 1000 and 25000 symbols/huge file, keyboard/clipboard/focus, source-only no-EDA assertion, Light/Dark/High Contrast, 1366x768 and 1440x900, DPI 100/125/150/200, UIA/Narrator, measured UI action p95/RSS and before/after screenshots. No measurements or screenshot baselines were generated in this authoring environment.

## Task ledger

| # | Requested behavior | Disposition |
|---|---|---|
| 1 | typed source identity / raw vs decoded vs bridge provenance | **Completed UI-only**; member-specific commit requires producer |
| 2 | real read-only editor, search and copying | **Partial**; WinUI composition added, lexer omitted, native keyboard/UIA not yet measured |
| 3 | outline/overloads, file groups, blocking filters | **Completed UI-only**; admission enum still upstream |
| 4 | Roslyn facts Inspector | **Partial**; existing published observations visible, exact method Roslyn diagnostics unavailable |
| 5 | exact HWIR cross-probe | **Blocked producer**; current SourceMap lacks typed digest-bound full member relation |
| 6 | two accepted source versions bounded diff | **Completed local-only**; no artifact-specific TabView |
| 7 | selection, go, clipboard, focus/revision | **Partial**; native acceptance NotRun and full artifact-tab focus needs shell enhancement |
| 8 | negative scenarios | **Partial**; pure smoke authored, loader on real mutation and Windows QA NotRun |
| 9 | native performance/accessibility | **NotRun**; need Windows host, accepted sample and measurements |

## Producer-only contracts (NOT added here)

Per-member RoslynAdmission/v1: version/schema, project and inventory digest, assembly identity, full type/member IDs, raw captured file SHA, exact start/end span, compiler/toolchain identity, typed effects/CFG summary, admitted/rejected/unknown/not-run, bounded diagnostics with typed severity/code/message/range and scope digest, explicit candidate/evidence disposition.

SourceMemberHwirRelation/v1: project/snapshot/revision, inventory/capture artifact IDs and SHAs, assembly identity, full overloaded member ID, raw source file SHA and documented SourceIdentityDigest derivation/domain, source span, canonical HWIR artifact ID/SHA/domain digest, unique module/node IDs, scope/multiplicity/status, inverse uniqueness validation and independently accepted artifact references. Extend producer + existing Studio contracts/loader in separate PR before enabling exact one-way jump. No name match, syntax success, tool receipt or manifest digest becomes Verified.

## Draft PR evidence categories

- **Build:** NotRun — no .NET 11 SDK and Windows host available in the authoring environment. Check GitHub Actions jobs separately.
- **Smoke:** NotRun until actual .NET 11 execution.
- **Windows GUI:** NotRun. No genuine accepted HybridCPU bundle, screenshot, UIA/Narrator or p95 evidence.
- **Security/tool:** code paths passive; native zero-process launch instrumentation NotRun.
- **Evidence:** No independent verification performed, trust remains Unknown/Unqualified/NotRun.
- **Open gaps:** producer contracts above, source-specific document tabs, native acceptance and measured performance.

Do not mark S01 fully Done, do not merge Draft PR automatically.

## Observed Draft PR #13 GitHub Actions result (17 November 2026)

After creating the Draft PR, GitHub reported two failed runs:
- UIv2 Windows build and smoke: https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44144630578
- External tools no-EDA validation: https://github.com/yuriyyak23/CircuitWeave.Studio/actions/runs/44144630844

A later push also produced failed runs 44144866130 and 44144866196. For the inspected job IDs 134256288588 and 134256290146, the GitHub jobs endpoint returned **zero steps**; decoded job log download returned HTTP 404 BlobNotFound. No compiler diagnostic, smoke assertion, or failed test step was available. Thus root cause is **unknown / CI evidence blocked**, not a confirmed compilation failure. Build / Smoke / native QA remain **NotRun as verifiable executions**; GitHub workflow conclusions alone must not be translated into a compiler result. Re-run on an available Windows 11 x64 host and inspect step logs.
