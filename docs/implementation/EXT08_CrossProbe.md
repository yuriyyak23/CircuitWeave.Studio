# EXT08 — exact source and selection projection

The mappers project exact, read-only candidate relations. The source map
uses `cwstudio.sourcemap/v1` and `cwstudio.snapshot-index/v1` structural
metadata. `SourceIdentityDigest` is an opaque identifier and `RtlSignal`
is a display hint. For accepted producer publication profiles, see
[producer bundle compatibility](EXT08_ProducerBundleProbe.md).

## Implemented

1. `ExactExternalSourceReferenceMapper` implements the pre-existing `IExternalSourceReferenceMapper`. An external location carries exact snapshot digest, source-set digest, **opaque** file ID, line, column and qualified method symbol. The host supplies an explicit file-ID→repository/commit/relative-path/independent file-SHA pin table. The mapper uses the existing immutable `SourceExplorerIndex`; it declines ambiguous path:line, duplicate file IDs or aliases, missing overload identity, foreign path, stale snapshot, and mismatched commit/column. It then calls the already-secure `TrustedSourceCheckout.ResolveAsync` and only returns the index's opaque source identity after actual local file bytes and Git HEAD pass its checks. The selected root is user-approved; metadata cannot select it. A returned identity remains **UNQUALIFIED**.
2. `ExactExternalSelectionMapper` implements the pre-existing `IExternalSelectionMapper`. It copies a bounded set of host-admitted anchors and explicit candidate relation records. Every anchor must match a full lowercase SHA-256 snapshot/artifact pin, exact representation kind and selection ID; every relation must match the independently admitted producer-mapping digest and the **same explicit semantic scope digest** on both endpoints. Only `source-to-net`, `net-to-signal`, and `witness-to-signal` in their stated direction are recognized. A direction is **single hop**, not an inferred transitive relation. Unknown/duplicate from/to, missing provenance, foreign artifacts, context mismatch and unrecognized directions return an empty list. There is no name-based RTL/Yosys/VCD join.
3. Own offline `net11.0` smoke executable, source-map JSON fixture, for the executable regression suite. The fixture hashes real local UTF-8 source bytes and uses the existing checkout. Other graph/snapshot metadata is an **accepted-shaped test fixture**; it does not attest a real compiler run.

## Explicit trust boundary / blockers

- `IExternalSelectionMapper` receives caller-supplied **host-admitted** selections and relations. It does not read/validate a producer cross-representation file and **cannot authenticate** the asserted mapping provenance. A future integration must identify and verify a documented, versioned producer mapping, artifact SHA-256, snapshot association, net bit/hierarchy identity, trace signal ID and clock/timebase provenance *before constructing* this index. An untrusted JSON `MappingProvenanceDigest` cannot be its own authority.
- No such documented pinned source→Yosys→VCD/formal witness mapping was found in the reviewed current provider scaffold/producer plan. Thus **real source→net, net→signal, formal witness→signal and source→waveform are NOT QUALIFIED / NO MAPPING**. Test-only explicit relation inputs exercise defensive projection semantics, **not** a producer interoperability claim. Never present the synthetic two-hop example as a real waveform link.
- The source-index and selection-index modules have no runtime registration/DI/UI binding in this implementation. Do **not** pass externally authored anchor sets as admitted anchors, and do not promote returned data to `VerifiedEvidence`. `GraphNavigationIndex` and `SnapshotMetadataIndex` remain owned by existing projects; the isolated test calls them directly and uses the resulting identifiers. No second executor, global schema, waveform engine, parser or WebView2 bridge is introduced.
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

## Validation

~~~powershell
dotnet run --project tests/CircuitWeave.Studio.EXT08.CrossProbe -c Release
~~~

This executable regression suite covers exact matches, source binding,
immutable selections and missing, stale, ambiguous or malformed relations.
The synthetic relation input exercises the mapping rules. Real source-to-waveform
provenance remains unqualified.
