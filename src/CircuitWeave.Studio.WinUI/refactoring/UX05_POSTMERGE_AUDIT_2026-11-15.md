# UX05 post-merge audit and remediation — 2026-11-15

> **Not an acceptance sign-off.** This report audits merged PR #17 and provides a scoped corrective patch against the current Studio master. Neither Windows GUI nor .NET 11 was available in the execution environment. This PR must remain a **draft** until Windows Release build and manual evidence gates have been completed.

## Repository baseline and inspected contracts

- Repository: `yuriyyak23/CircuitWeave.Studio`. PR #17 merged at `9b8e4d0dd450b11ae3cca28246eced72ff63c09c` on 2026-11-15.
- Initial audited master HEAD: `ddbcb93bd3777a05c479cff96f1c7abbf34de625`; new corrective PR branch point, after concurrent merges: `abbea2646ebabce1d4becd3e7bbf04d44eae3319`. Concurrent UX14 appearance changes in CodeDocumentView/CodeWorkbench and WorkbenchContent are preserved.
- Normative documents inspected from master: `refactoring/UX05-source-rtl-viewer.md`, `README.md`, `ARCHITECTURE_GUARDS.md`, `DEPENDENCY_GATES.md`, `BASELINE_PROBLEMS.md`, `AUDIT_2026-11-15.md`.
- Inspected APIs read-only: `StudioWorkspaceSession`, `StudioRtlPreview`, `StudioMlirPreview`, `StudioSourceInventory`, `StudioImportedSourceMapping`, `StudioSourceLocation`; code review covered the current `WorkbenchContent`, `CodeViewerModel`, `CodeDocumentView`, `CodeWorkbench`, `StudioWorkbench`, `WorkbenchNavigation`, `SystemVerilogCodeView`, `UX05.Smoke`.
- CI: the merge SHA returned zero GitHub Actions workflow runs and zero combined commit statuses. No Windows build evidence available. Current execution host is Linux x86_64 with no `dotnet`, `csc`, `mono` or Windows App SDK.

## Correctness defects found in merged UX05

1. **Decoded text correctness (UX-111/120).** Copying a single displayed prefix of an overlong source line appended its original EOL after *omitted non-displayed characters*. Copying across that prefix and the next line could falsely represent a noncontiguous fragment as a contiguous original string.
2. **Preview limits (UX-120).** A line truncated at the global character boundary could appear non-partial if its local visible prefix was shorter than 2,048 units. Reaching the 4,096-line limit immediately after a final newline also omitted the terminal empty decoded line without marking Partial. The header said “complete preview” even though upstream publication completeness was not attested.
3. **Search/symbol navigation (UX-104/109).** The bounded model stored 80 search matches and 64 lexical markers, but only the first ten hits and eight markers could be navigated from UI. The others were unreachable.
4. **Exact locations (UX-103/110/112).** A published C# line could be offered despite a column beyond the displayed line, stale retained snapshot, or ambiguous case-colliding captured paths. Metadata could display a malformed producer SHA as a valid SHA-256. This did not create an authorized RTL cross-probe but still needed fail-closed local navigation.
5. **Preferences/readability (UX-114/115/117).** The new viewer used a hardcoded code font/size rather than Studio's existing appearance settings; published diagnostic strings were not bounded individually. Empty diagnostics used the ambiguous “NOT RUN” wording rather than distinguishing absence of published messages from a successful check.

## Changes in this corrective PR

- `Components/CodeViewerModel.cs`: exact captured UTF-16 length, per-line capture boundary marker, terminal empty-line limit detection, contiguous display-copy rules. Single partial line copies its **visible prefix without distant EOL**; multi-line ranges containing a partial line are refused. Local published point validity checks line/column in the displayed projection; invalid SHA and ambiguous paths do not activate navigation. `stale` is a fail-closed model input.
- `Components/CodeDocumentView.cs`: explicit copy refusals/reasons and exact prefix status, pages for all 80/64 bounded search/marker entries, display of exact capture limits, published column checks, font/size from workspace preferences and optional local font overrides.
- `Components/CodeWorkbench.cs`: retain the already-merged `StudioAppearance` binding, pass stale identity gate through, cap diagnostic string previews to 2,048 decoded units, say No Artifact when no decoded file is published instead of equating missing data to a completed tool check.
- `Components/WorkbenchContent.cs`: current master already passes `StudioAppearance` (concurrent UI changes); it is intentionally **not modified** in this corrective branch. Legacy RTL/MLIR fallback unchanged.
- `UX05.Smoke/Program.cs`: added bounded-copy, capture-limit, terminal EOL, stale/foreign/ambiguous source path, bad digest and out-of-view column regression assertions. This is a *test source contribution*, not an executed PASS.

No schema, importer, ToolProvider, compiler, external tool, `StudioWorkbench.cs`, `WorkbenchContent.cs` or other project was changed. The first, unpublished correction branch was abandoned when 68 concurrent master commits appeared; this rebased branch contains the reconciled changes only.

## Matrix — normative 19 UX tasks

“Implemented” = code-level implementation inspected, **not** GUI-certified. All runtime checks below are **NotRun** until executed on Windows.

| ID | Status | Evidence / test |
|---|---|---|
| UX-102 | Implemented in code | Separate 1-based line-number controls; mixed-EOL smoke authored |
| UX-103 | Partial | Active decoded line and published local C# coordinate, no published exact end span for active range; out-of-view column test |
| UX-104 | Implemented in code | Bounded local search, all 80 matches paged in UI; smoke query limit test |
| UX-105 | Implemented in code | Bounded Go To Line and explicit invalid/partial status; smoke bounds test |
| UX-106 | Implemented in code | Case-insensitive search highlight on visible decoded text; GUI verification NotRun |
| UX-107 | Partial | Conservative UI-only SV lexical module/function/always folding; not a semantic parser or general C#/MLIR folding; smoke fold test |
| UX-108 | Implemented in code | Segment overview with up to twelve jump stops; actual scrolling NotRun |
| UX-109 | Partial | Bounded textual markers now all reachable by pages; not verified source declarations; GUI NotRun |
| UX-110 | Partial | Digest- and capture-path-gated local C# published source points with in-view column bounds, stale blocked; no semantic Go Definition; negative smoke authored |
| UX-111 | Implemented in code | Contiguous decoded display-range copy; preserves actual EOLs for complete lines, does not invent EOL for partial prefix; multiple partial lines refused; smoke authored |
| UX-112 | Blocked outside WinUI | No exact published RTL line span/digest-scoped source→RTL mapping in current `StudioImportedSourceMapping`; disabled |
| UX-113 | Implemented in code | Separate read-only MLIR via `MlirPreviews`; actual Windows MLIR dataset NotRun |
| UX-114 | Partial | Adaptive theme tokens; High Contrast forces no lexical color; real theme/HC QA NotRun |
| UX-115 | Implemented in code | Existing `StudioAppearance` font/size honored, local bounded overrides and spacing |
| UX-116 | Implemented in code | Native no-wrap horizontal ScrollView; actual GUI/keyboard/Narrator/DPI NotRun |
| UX-117 | Partial / upstream blocked | Bounded raw diagnostics panel, source links explicitly disabled because diagnostics are untyped strings |
| UX-118 | Implemented in code | Two *published texts in one accepted workspace*, bounded ordinal side-by-side visual line diff; not semantic equivalence or a two-session comparison |
| UX-119 | Partial | Artifact path, bytes, provenance, syntactically valid SHA-256 where available; data validity/manifest trust remains upstream |
| UX-120 | Implemented in code | Exact local caps and Partial/Truncated flags including terminal empty line, preserved immutable source; smoke authored |

**Completion verdict:** phase is **not fully closed**: UX-103/107/109/110/112/114/117/119 remain partial or upstream-blocked, and Windows acceptance is missing for all UX IDs. No invented exact cross-probe or false verification promotion.

## Environment and reproducible test plan

| Gate | Status | Evidence |
|---|---|---|
| PR #17 merged, current master inspected | PASS | GitHub branch/PR metadata |
| New branch created from master `abbea2646ebabce1d4becd3e7bbf04d44eae3319` | PASS | GitHub branch response |
| Static architecture/scope checks | PASS (static only) | 16 model/UI/source checks inspected; no launch, mutable publication or out-of-scope write |
| Windows .NET 11 Release `win-x64` | NotRun | `dotnet` absent on Linux host |
| Pure model UX05.Smoke | NotRun | Test cases authored, not executed |
| Existing Workbench and RTL smoke | NotRun | No .NET SDK |
| WinUI click-through/keyboard/Narrator | NotRun | No Windows host |
| High Contrast, Light/Dark, DPI 100–200% | NotRun | No Windows host |
| Large published RTL/MLIR, p95 UI latency/RSS | NotRun | No fixture/GUI host, no fabricated metrics |
| Screenshots | NotRun | None captured |

Run on a compatible Windows 11 .NET 11 host:

```powershell
dotnet build src/CircuitWeave.Studio.WinUI/CircuitWeave.Studio.WinUI.csproj -c Release -r win-x64
dotnet run --project src/CircuitWeave.Studio.WinUI/UX05.Smoke/UX05.Smoke.csproj -c Release
dotnet run --project tests/CircuitWeave.Studio.Workbench.Smoke/CircuitWeave.Studio.Workbench.Smoke.csproj -c Release
dotnet run --project tests/CircuitWeave.Studio.RtlSource.Smoke/CircuitWeave.Studio.RtlSource.Smoke.csproj -c Release
```

Manual Windows negative scenarios: empty/null/corrupt/mismatched SHA; exact path with duplicate case identity; stale retained accepted snapshot and manual-vs-watcher load; invalid line/column; LF/CRLF/mixed newline with long X/Z SystemVerilog and MLIR; missing/incomplete declaration spans; side-by-side differing digest; byte-identical export never claimed; 10/100/884/10k source lines; visible keyboard focus and Narrator; actual horizontal scroll and High Contrast; no tool process auto-start. Record p95 scrolling latency, realized elements and RSS only after actual measurement.

## Security, risks, rollback

All changes remain **UI-only**. No `Process.Start`, file I/O, Roslyn/Slang/Yosys invocation, new LSP, editor mutation, source map inference, source execution, verification authority or bypass of pins/sandbox/consent. Decoded text is not original file bytes/BOM/encoding. The existing legacy preview remains selectable; rollback is reverting this PR in WinUI only. No data migration, producer/Contracts edits, new artifact writes or CLI change required.

**Open risks:** Windows compile of new Reactor fluents remains unverified; native horizontal scroll/clipboard selection/Narrator/DPI and large-preview performance require actual host. Do not merge on this report alone.
