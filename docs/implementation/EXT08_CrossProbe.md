# EXT08 — exact source/selection projection (scoped, read-only)

> **Current reading guide (2026-11-16):** Cross-representation mappings remain candidate observations and do not establish source-to-RTL or hardware equivalence. The dated baseline below is historical; current producer compatibility is tracked in EXT08_ProducerBundleProbe.md.
> Current adoption and pending acceptance: [roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md) and [integration queue](../roadmap/External_Tools_Integration_Queue.md). Dated entries below retain their historical scope.

**Historical status (2026-11-11):** candidate implementation + isolated smoke; **NOT** verification and **NOT** an operational source→waveform product feature. No external producer currently supplies an approved cross-representation relation manifest in this package. In its absence the mapper returns **no mapping**. This document must not be interpreted as an EDA PASS.

## Scope and inspected baseline

- Base: CircuitWeave-Studio `main` at `0cd294196861c8ca58afab57adacd3f81d2e3956` (merged [#42](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/42), [#43](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/43)).
- Read before edit: `Integration/External/CrossProbeContracts.cs`; `SourceNavigation/TrustedSourceCheckout.cs`; `SourceExplorerIndex`, `GraphNavigationIndex`, `SnapshotMetadataIndex`, `StudioWorkspaceLoader`.
- Source contract: `cwstudio.sourcemap/v1` and `cwstudio.snapshot-index/v1` **candidate/structural** metadata. `SourceIdentityDigest` is an opaque identity, **not** SHA-256 of the source file. `RtlSignal` is a candidate hint, never a join key.
- Normative context: [Studio external-tools roadmap](../roadmap/External_Tools_Adoption_2026-11-10.md), [provider declaration scaffold](../../src/CircuitWeave.Studio.Integration/External/README.md), [producer adoption plan](https://github.com/yuriyyak23/CircuitWeave/blob/main/docs/roadmap/09_External_Tool_Adoption_2026-11-10.md) (read only).

## Implemented

1. `ExactExternalSourceReferenceMapper` implements the pre-existing `IExternalSourceReferenceMapper`. An external location carries exact snapshot digest, source-set digest, **opaque** file ID, line, column and qualified method symbol. The host supplies an explicit file-ID→repository/commit/relative-path/independent file-SHA pin table. The mapper uses the existing immutable `SourceExplorerIndex`; it declines ambiguous path:line, duplicate file IDs or aliases, missing overload identity, foreign path, stale snapshot, and mismatched commit/column. It then calls the already-secure `TrustedSourceCheckout.ResolveAsync` and only returns the index's opaque source identity after actual local file bytes and Git HEAD pass its checks. The selected root is user-approved; metadata cannot select it. A returned identity remains **UNQUALIFIED**.
2. `ExactExternalSelectionMapper` implements the pre-existing `IExternalSelectionMapper`. It copies a bounded set of host-admitted anchors and explicit candidate relation records. Every anchor must match a full lowercase SHA-256 snapshot/artifact pin, exact representation kind and selection ID; every relation must match the independently admitted producer-mapping digest and the **same explicit semantic scope digest** on both endpoints. Only `source-to-net`, `net-to-signal`, and `witness-to-signal` in their stated direction are recognized. A direction is **single hop**, not an inferred transitive relation. Unknown/duplicate from/to, missing provenance, foreign artifacts, context mismatch and unrecognized directions return an empty list. There is no name-based RTL/Yosys/VCD join.
3. Own offline `net11.0` smoke executable, source-map JSON fixture, and independently triggered Ubuntu/Windows workflow. The fixture hashes real local UTF-8 source bytes and uses the existing checkout. Other graph/snapshot metadata is an **accepted-shaped test fixture**; it does not attest a real compiler run.

## Explicit trust boundary / blockers

- `IExternalSelectionMapper` receives caller-supplied **host-admitted** selections and relations. It does not read/validate a producer cross-representation file and **cannot authenticate** the asserted mapping provenance. A future integration must identify and verify a documented, versioned producer mapping, artifact SHA-256, snapshot association, net bit/hierarchy identity, trace signal ID and clock/timebase provenance *before constructing* this index. An untrusted JSON `MappingProvenanceDigest` cannot be its own authority.
- No such documented pinned source→Yosys→VCD/formal witness mapping was found in the reviewed current provider scaffold/producer plan. Thus **real source→net, net→signal, formal witness→signal and source→waveform are NOT QUALIFIED / NO MAPPING**. Test-only explicit relation inputs exercise defensive projection semantics, **not** a producer interoperability claim. Never present the synthetic two-hop example as a real waveform link.
- The source-index and selection-index modules have no runtime registration/DI/UI binding here, by design: extending the existing host wiring would touch modules outside this PR's allowlist. Do **not** pass externally authored anchor sets as admitted anchors, and do not promote returned data to `VerifiedEvidence`. `GraphNavigationIndex` and `SnapshotMetadataIndex` remain owned by existing projects; the isolated test calls them directly and uses the resulting identifiers. No second executor, global schema, waveform engine, parser or WebView2 bridge is introduced.
- No automatic network, Git, PATH lookup, URI handler, shell, sidecar, script or native process is invoked when opening a project. All files are local, read-only and explicitly selected/pinned; `TrustedSourceCheckout` owns final reparse/escape/race protections. Source checkout `.git/HEAD` is a consistency check, **not** provenance authority.
- Bounds: max 100,000 anchors, 100,000 relations, 100,000 file bindings; SHA-256 is 64 lowercase hex; selection ≤1,024 characters, opaque file ID ≤512; all file paths pass the existing `SourceExplorerIndex.IsSafeRelativePath` plus actual checkout confinement. Cancellation before/within read. RAM proportional to bounded input; no unbounded graph traversal or tool invocation.

## Supported / rejected matrix

| Scenario | Result |
| --- | --- |
| Exact source-map v1 + distinct opaque file ID + line/column + qualified symbol + selected checkout + independent file SHA | Opaque source identity, **UNQUALIFIED** |
| Offline explicit source→net / net→signal / witness→signal fixture with identical snapshot, pinned admitted endpoints, exact provenance & context | One **candidate relation** per requested hop |
| Duplicate or aliased file, ambiguous source line, unapproved file, stale file/commit/snapshot/source set | **No source ID** |
| Missing mapping, stale artifact/snapshot, duplicate or forked net, wrong relation kind/provenance, missing or mismatched clock/timebase | **No relation** |
| Same RTL/net/waveform display name, candidate `RtlSignal`, external PASS or unverified formal status | **Never inferred / never Verified** |
| Real source→waveform with currently documented producer artifacts | **No mapping / NOT QUALIFIED** |

## Tool, OS, commands and evidence

| Tool/platform | Pin | Run/qualification |
| --- | --- | --- |
| .NET SDK / C# | Current `global.json`: `11.0.100`, `rollForward: disable`; target `net11.0`, language `15.0` | Local Windows SDK rechecked in the 2026-11-14 checkpoint; historical CI run status is separate |
| Actions checkout | v4.3.0 commit `08eba0b27e820071cde6df949e0beb9ba4906955` | pinned workflow |
| Actions setup-dotnet | v4.3.1 commit `67a3573c9a986a3f9c594539f4ab511d57bb3ce9` | pinned workflow |
| Local analysis container | Linux, `dotnet` absent | `dotnet --info`, `dotnet build … -c Release`, `dotnet test … -c Release`: each exit **127**, NOT RUN / NOT PASS |
| CI `ubuntu-latest`, `windows-latest` | SDK from repository global.json | GitHub run [42911112691](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911112691): **failure**, both jobs report **zero steps**, job logs unavailable (404). **BLOCKED / no compilation or assertions proven**. Existing S04/S18/core workflows on same PR likewise failed before recorded steps; root cause not established. |
| Native EDA / Yosys / waveform / formal | No native binary selected or allowed for EXT08 | **NOT RUN**. No executable version/SHA claim |

CI command contract (run from repository root, no implicit EDA binaries):

```sh
dotnet --info
dotnet restore tests/CircuitWeave.Studio.EXT08.CrossProbe/CircuitWeave.Studio.EXT08.CrossProbe.csproj
dotnet build tests/CircuitWeave.Studio.EXT08.CrossProbe/CircuitWeave.Studio.EXT08.CrossProbe.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.EXT08.CrossProbe/CircuitWeave.Studio.EXT08.CrossProbe.csproj --no-build --no-restore -c Release
```

This is an executable smoke test with explicit assertions and failing nonzero exit, not an xUnit/MSTest project. `dotnet test` **does not establish** whether smoke assertions passed; run `dotnet run`. On Linux CI prints SHA-256 of the built EXT08 DLL and the fixture using `sha256sum`; Windows uses `Get-FileHash -Algorithm SHA256`. A source file SHA is computed from actual test bytes. Build outputs have no preclaimed digest; compare printed values from the respective execution. A zero build exit alone cannot qualify EDA behavior.

## Threat model, permissions, license / SBOM / NOTICE

- Attacker-controlled fields: external file IDs, source-map metadata, source links, names, relation records, fake provenance/clock scopes, stale SHA-256 pins, duplicate names, foreign paths and test/tool artifacts. Defences: exact source and snapshot identity, independent file digest/HEAD, safe-path checks, whitelist of direction/kinds, bounded immutable copies and fail-closed ambiguity.
- GitHub workflow permissions: `contents: read`; no secrets or networked EDA invocations; no submodule/tool install. Project write access remains required only to create this review branch/PR.
- Repository [LICENSE](../../LICENSE): GNU GPL v3; source addition tagged **SPDX: GPL-3.0-only** on a conservative repo-license basis, with no separate new licensing grant. Redistribution/commercial integration needs GPL compliance review. The NOTICE inventory for this scoped change has **no third-party source copied**, no external viewer/native runtime and no new NuGet package: only existing Studio project references + .NET SDK; `actions/checkout` and `actions/setup-dotnet` are build-time CI dependencies pinned above. **SBOM (scoped source inventory):** two new production .cs files, one EXT08 smoke .cs, own .csproj, JSON fixture, CI YAML and this document. Full application transitive/package SBOM and external binary license audit are **NOT RUN** and must not be inferred from this scoped inventory.

## Observed CI result (recorded after PR creation)

- `ext-st08-crossprobe` Actions run **42911112691**: **failure**. Windows job **130161702408** and Ubuntu job **130161703018** both have empty step summaries and no downloadable job logs (GitHub log endpoint returns 404 BlobNotFound). Treat as **CI runner/startup blocker, cause unknown**, not an application assertion result.
- Parallel existing workflows `studio-net11` **42911112765**, `studio-qa-s04-source` **42911112624**, `studio-qa-s18-index` **42911113216** also finished **failure** with no job steps. The pattern suggests pre-execution environment issues, but does **not prove** a specific billing/runner/policy cause. No PASS claims.

## Post-merge audit of PR #45 (2026-11-11)

**Reviewed base:** `main` `bfdee9cb56144db1c0d786f54dcd88991a8eaf49` (contains [merged PR #45](https://github.com/yuriyyak23/CircuitWeave-Studio/pull/45), merge commit `24ec52af5b5888d4f01b49ce1c9ae71e29c1013a`). No non-allowlisted modules changed.

Audit identified **four fail-closed gaps** and one reproducibility hardening need:

1. **Portable path collisions:** two source file bindings differing only by case (`src/Block.cs` / `src/block.cs`) could both be accepted, despite aliasing the same path on Windows. Likewise the existing source index intentionally performs case-sensitive lookup, so case-variant graph origins on the same line could each look unique while aliasing a single Windows source file. EXT08 now groups file bindings and source-origin locations by conservative invariant-uppercase normalized paths before resolving; ambiguous aliases return **null**. This may reject case-distinct Linux files intentionally: no platform-dependent false positive linkage.
2. **Malformed duplicate file metadata:** file-ID collisions with a missing repository/path, and path collisions with an empty file-ID, were filtered before duplicate counting. The valid-looking peer could still resolve. Each available identity is now counted *independently before validation*; any collision refuses the binding.
3. **Malformed relation-record collisions:** incoming candidates were counted by declared relation kind, allowing an unknown-kind source→same-net claim to be ignored; relations missing a from/to endpoint were discarded, allowing a known peer to look unique. The projection now detects reverse collisions by source representation + target (not attacker-provided relation-kind string), counts all present outgoing sources even with a null target, and poisons targets whose incoming origin is unknown. A valid net→signal and a valid witness→signal may still independently point to the same signal.
4. **Untrusted collection counts:** both mappers used `IReadOnlyCollection.Count` to check 100k limits, then `ToArray()` to copy. A hostile custom collection with an understated count could enumerate arbitrarily many items and exhaust memory before indexing. Both constructors now count actual yielded items during bounded copy, cancelling/throwing before accepting more than 100k, independently of claimed `Count`.
5. **SDK reproducibility:** the EXT08 workflow previously allowed `global.json`'s `rollForward: latestPatch` without checking selected runtime version. CI now aborts when `dotnet --version` differs from the repository SDK pin; the selected SDK and output DLL/fixture hashes are printed only after actual execution.

### Added targeted negative regressions

The isolated EXT08 smoke now covers case-folded file ID/path collisions, case-folded source-map graph location collisions, incomplete duplicate file metadata, unknown relation-kind collision on a Yosys net, null-from target collision, null-to source collision, three underreported-Count (>100k) collections, and the existing positive/negative source checkout and explicit relation cases. At the original audit point these were **test cases added, not test results**; see the current Windows rerun below.

### Exact local commands/results in audit environment

| Command (inside audit container) | Result |
| --- | --- |
| `dotnet --info` | exit **127**, `dotnet: command not found` |
| `dotnet build tests/CircuitWeave.Studio.EXT08.CrossProbe/CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release` | exit **127**, no compilation |
| `dotnet test tests/CircuitWeave.Studio.EXT08.CrossProbe/CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release` | exit **127**, no test discovery |
| `dotnet run --project tests/CircuitWeave.Studio.EXT08.CrossProbe/CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release --no-build --no-restore` | **NOT RUN**, no SDK/build |
| Native EDA tools | **NOT RUN**, no EDA binary selected or invoked |

The previous EXT08 runner attempts, including [42911955216](https://github.com/yuriyyak23/CircuitWeave-Studio/actions/runs/42911955216), completed as **failure with zero job steps** and no available logs; this does **not** prove an EXT08 assertion failed. Record any new PR CI run's actual exit codes and artifact digests before qualification. At that historical audit point, the patch remained an **uncompiled review candidate**. This statement is superseded by local Windows verification below; CI remains unresolved.

**Boundaries unchanged:** no producer-authenticated source→Yosys/net→waveform mapping schema exists in this package, so no real source→waveform relation is qualified; typed admitted candidate relations are not verification evidence. No scripts, native tool execution, PATH discovery, new NuGet packages, network bridge, source path opening from tool data, or changes to trust authority. SPDX/NOTICE/SBOM remain as described above; the audit adds only edits to two C# production files, EXT08 own smoke/workflow and this documentation.

### Current local Windows verification (2026-11-14)

The previous “no SDK / uncompiled review candidate” result above is historical and applies only to the audit container. The current Studio Windows workspace has .NET SDK `11.0.100`, matching `global.json`.

| Command | Result |
| --- | --- |
| `dotnet build tests\CircuitWeave.Studio.EXT08.CrossProbe\CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release --no-restore --nologo -v minimal` | exit 0; 0 warnings, 0 errors |
| `dotnet run --project tests\CircuitWeave.Studio.EXT08.CrossProbe\CircuitWeave.Studio.EXT08.CrossProbe.csproj -c Release --no-build --no-restore` | exit 0; 40 positive/negative checks passed, including actual local UTF-8 source bytes + independent SHA, trusted checkout/HEAD, ambiguous and stale mapping refusal, bounded collections and cancellation |
| Native EDA binaries | not invoked |

This establishes compilation and the isolated managed contract smoke only. Source identities remain **UNQUALIFIED**; producer-authenticated source→Yosys→VCD/formal relation and real source→waveform mapping remain **NOT RUN / NO PRODUCER MAPPING**. The old Actions run still has no steps, so CI is not verified.
