# Hardware source export: bounded local draft (ADR)

Status: partial implementation; not release-ready; no compiler or Windows acceptance.

## Decision and audit
- Existing ImportTemplateWorkflow and ImportTemplatePage produce a single-file syntax-only authoring JSON. Keep them unchanged.
- SolutionOutline provides passive browsing, not evaluated compiler inputs. SourceSymbolFacts and SourceAdmissionProjection consume accepted producer facts, not local discovery.
- CompilerBoundary is display-only; StudioSolutionFile requires a publication. Do not weaken either.
- New headless SourceExport library creates local C# draft files with selected top-level types, advisory Roslyn dependencies and a deterministic Studio-owned draft manifest. No producer schema/receipt is impersonated.
- Core at 8022bce4a6cfe89dda807630070c73094d893958 has a bounded PinnedRoslynCandidateInputs contract and explicit pipeline qualified-candidate command requiring independent verifier/capture. No universal class-to-RTL adapter established. Handoff remains Blocked.

## Usage
File > Import C# Solution / Project (draft) or Project > Export Hardware Sources (draft). Choose an input, select types in the native multiple-selection list, review dependencies and output names, choose an existing separate local directory, explicitly export. The final directory contains source files and export-manifest.json. An identical export refuses overwrite. Nothing is executed or automatically opened as a publication.

## Threat model and limitations
Passive XML parsing prohibits DTD; no MSBuild evaluation, restore, generator, analyzer, emit, or execution. Inventory is bounded and refuses reparse points and outside-root references. Host metadata is advisory; project conditions, linked sources, custom imports, implicit/global usings across projects, generated files, configuration and actual target references are not evaluated. All exports are Incomplete / ExportedDraft; conditional compilation and extraction of mixed files with directives are refused. Nested declarations remain with their outer type. Exact method selection, full semantic closure, post-extraction semantic replay, hardware effect analysis, project regeneration, selection reapply, cross-project qualification, and producer handoff are open. No claim that a draft compiles. Flat hash-based names preserve origin via the manifest, not relative folder structure.

Writer checks source fingerprints twice, uses a new staging directory, CreateNew, verifies source outputs, writes manifest last, and moves without overwrite. Assumes a private user-controlled fixed local destination; path-based checks do not defeat concurrent malicious reparse replacement, hardlink identity or all TOCTOU. Failure retains the explicitly named staging directory rather than recursively deleting an untrusted path. No strict sandbox guarantee. Do not use with adversarial concurrent filesystem mutation. Actual directory inventory can change after scan; fingerprints cover captured files only.

UI: native owner-bound dialogs launched from existing Reactor menu. Not the final seven-step document, hierarchy, inspector, progress/cancel or localization acceptance. No background compiler execution.

## Verification
Headless smoke project adds SLN/SLNX/CSPROJ discovery, partial/mixed-file selection, cross-project helper dependency, deterministic plan, real export, hostile target sentinel, changed input, occupied destination and DTD refusal tests. Tests and Windows UI are NotRun until CI evidence exists. Remaining Z01–Z18 requirements stay open; no HWIR, RTL or verification claimed.
