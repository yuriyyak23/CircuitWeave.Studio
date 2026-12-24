# Packed publication reader proposal

Status: **Proposed**. This document proposes a reader contract; it does not declare `ReaderReady`, activate a writer, grant publication authority, or claim runtime acceptance.

## Ownership and relationship to existing proposals

This proposal is the Studio reader response to Core/HB proposal `local-packed-host-admission-material-20261225-01`, v1. The Core/HB proposal remains `Proposed`. This document does not accept or activate its writer shape. Core/HB must explicitly agree to this reader contract, the Host join, and the authority handoff before either side implements the publication route.

Studio owns the reader implementation in Integration and the Host delivery/caller in ToolProviders. Core/HB owns packed-stage production, Local store admission, lease lifecycle, and publication CAS. The current Core/HB and Studio HEADs and local changes must be recorded in the handoff when the proposal is accepted; hashes in historical entries are not current pins.

## Versioning decision

Keep `applied-run/v2` draft 1 immutable. Its six documents remain exactly `policy`, `session`, `execution`, `result`, `manifest`, and `commit`, with their present exact field sets and refusal behavior. Do not make `packedTransition` an optional v2 field.

For packed publication, introduce a separate `applied-run/v3` contract with six documents and six distinct schema identifiers:

| Document | Exact schema identifier |
|---|---|
| policy | `circuitweave.applied-run/v3/policy` |
| session | `circuitweave.applied-run/v3/session` |
| execution | `circuitweave.applied-run/v3/execution` |
| result | `circuitweave.applied-run/v3/result` |
| manifest | `circuitweave.applied-run/v3/manifest` |
| commit | `circuitweave.applied-run/v3/commit` |

The v3 reader is selected only when the independently supplied Host delivery declares contract `circuitweave.applied-run/v3` and all six documents carry the matching exact schema. A v2 delivery always goes to the existing draft-1 reader. Unknown versions, mixed v2/v3 documents, or a v3 contract declaration with any other schema refuse. No version inference from payload fields is permitted.

## Exact v3 result shape

The v3 envelope has these exact top-level fields (the `schema` value is the v3 identifier from the table above):

| Document | Exact fields |
|---|---|
| `policy` | `schema`, `mode`, `profile`, `requirementsVersion`, `providerIds`, `requiredChecks`, `declaredObservations` |
| `session` | `schema`, `invocationId`, `attemptId`, `requestSha256`, `snapshotSha256`, `semanticProfile`, `producerImageSha256`, `producerSourceSnapshotSha256`, `runtimeInventorySha256`, `predecessorManifestSha256`, `deadlineUtc`, `policySha256`, `requested` |
| `execution` | `schema`, `sessionSha256`, `runtimeInventorySha256`, `compilationSha256`, `isolationReceiptSha256`, `checks` |
| `result` | `schema`, `executionSha256`, `applied`, `authority`, `compilation`, `verification`, `publication`, `evidence`, `qualification`, `packedTransition` |
| `manifest` | `schema`, `sessionSha256`, `policySha256`, `executionSha256`, `resultSha256`, `runtimeInventorySha256`, `designSetSha256` |
| `commit` | `schema`, `attemptId`, `claimId`, `predecessorManifestSha256`, `manifestSha256`, `generation`, `ledgerSha256` |

`requested` and `applied` each have exactly `mode`, `profile`, `requirementsVersion`, and `providerIds`. Each `checks` row has exactly `id`, `outcome`, and nullable `reasonCode`. In v3 only, `result` has the required `packedTransition` field. Its complete permitted shape is:

```json
{
  "schema": "circuitweave.applied-run/v3/result",
  "executionSha256": "<lowercase-sha256>",
  "applied": {
    "mode": "<existing enum>",
    "profile": "<bounded identifier>",
    "requirementsVersion": "<bounded identifier>",
    "providerIds": ["<bounded identifier>"]
  },
  "authority": "Local",
  "compilation": "CandidateOnly",
  "verification": "Passed",
  "publication": "PendingCommit",
  "evidence": "Complete|Incomplete",
  "qualification": "NotRequested|NotRun",
  "packedTransition": {
    "schema": "circuitweave.packed-transition-publication/v1",
    "stageStatus": "CandidateOnly",
    "method": "<bounded exact method identity>",
    "profile": "hwp-packed-transition-v1",
    "captureManifestSha256": "<lowercase-sha256>",
    "stageReceiptSha256": "<lowercase-sha256>",
    "hwir": {
      "path": "<normalized relative path>",
      "bytes": 1,
      "sha256": "<lowercase-sha256>"
    },
    "rtl": {
      "path": "<normalized relative path>",
      "bytes": 1,
      "sha256": "<lowercase-sha256>"
    }
  }
}
```

`profile` identifies the Host compilation profile, distinct from the companion's schema version. `verification: Passed` retains the existing admission/policy-check meaning and must not be presented as independent CPU semantic verification. Independent semantic, supplier, DRC and G5 outcomes require their own evidence.

All six document shapes are exact: reject unknown, duplicate, or missing properties, wrong JSON types, noncanonical schema strings, and unsupported enum values. In v3, `packedTransition` is required exactly once in `result`; it is not legal in another document. Preserve the listed v2 relationships: `manifest` pins the raw SHA-256 of session, policy, execution, result, runtime inventory, and design set; `commit` pins attempt, claim, predecessor, manifest raw SHA-256, ledger SHA-256, and positive generation. Packed receipt and artifact hashes are joined through `packedTransition` and independently supplied Host ExpectedContext; the Host-owned outer publication bundle manifest pins the exact document and artifact inventory. The final field spelling and placement are subject to Core/HB agreement before implementation.

`path` is relative to the admitted workspace root, uses `/` separators, is nonempty, and may not be rooted, contain `.` or `..` segments, a drive prefix, or alternate data stream syntax. The reader opens only through the already admitted workspace handle, verifies containment, copies bytes while the Host lease is held, and hashes the copied bytes. It does not trust a path, length, or digest supplied by the stage itself as an expected value.

## Bounds

The following are proposed hard limits, not permissions to enlarge a downstream limit. A smaller existing producer, workspace, or API bound wins. Any change requires a versioned amendment agreed by Core/HB and Studio.

| Input | Proposed maximum |
|---|---:|
| Each of six v3 JSON documents | 65,536 bytes |
| JSON nesting depth | 16 |
| Check rows in `execution` | 128 |
| Identifier/string fields | 256 UTF-8 bytes unless a stricter existing field limit applies |
| Packed stage receipt raw bytes | 65,536 bytes |
| Packed context raw bytes | 12 MiB |
| Companion raw bytes | 65,536 bytes |
| HWIR raw bytes | 8 MiB |
| RTL raw bytes | 16 MiB |
| Aggregate packed raw bytes (receipt, context, companion, HWIR, RTL) | 36 MiB |

The aggregate is the sum of actual copied raw bytes, with checked arithmetic. The snapshot request retains its existing independent snapshot bound and is not constrained by the RTL limit. Oversize, overflow, or inaccessible artifact is a typed bounded refusal before the consumer sees success.

## Independent Host ExpectedContext

The v3 reader accepts a separate immutable ExpectedContext delivered by the trusted Host. It must not be constructed by parsing the six documents, packed stage receipt, companion, HWIR, or RTL. It includes all existing draft-1 expected values plus these packed-specific pins and authority values:

| Host-owned value | Reader check |
|---|---|
| Contract version and selected attempt | Exact v3, invocation ID, attempt ID, original claim ID, requested policy/profile, and live deadline |
| Request/capture lineage | Host intent request SHA; capture manifest SHA; snapshot-request SHA; Local snapshot SHA; semantic snapshot/context SHA; nullable policy SHA and producer provenance SHA exactly as independently pinned, including null-vs-present |
| Producer/compilation | Producer image and source snapshot SHA; runtime inventory SHA; companion SHA; compiler invocation/stage receipt SHA; selected method and profile |
| Artifacts | Independently observed normalized path, byte length, and raw SHA-256 for stage receipt, HWIR, and RTL; stage `manifestSha256` must equal the Host capture manifest SHA |
| Workspace binding | Admitted workspace manifest SHA and the outer publication bundle manifest SHA, each raw SHA-256 and separately identified |
| Admission | Local authority scope, original predecessor manifest SHA (nullable only when Host says null), admitted lease ID, admission receipt SHA, and exact admitted ledger revision |
| Commit | Commit-confirmed flag, original claim, ledger SHA, positive generation, commit manifest SHA, and still-live lease/deadline |

The Host obtains pre-admission identity from its live `LocalPublicationScope`. It adds lease/admission values only after actual same-attempt Local store admission. It obtains commit values only after the single successful publication CAS and validates them against its live authority state. No producer payload can set authority, claim, deadline, lease, predecessor, ledger, generation, commit status, or ExpectedContext values.

The reader checks every document and artifact against these independent Host values and checks all internal document-to-document joins. A matching self-reported digest is insufficient. The caller revalidates the original Host lease before read, after every awaited delivery callback, and at the consumer commit boundary; it checks cancellation and deadline at those same boundaries. It emits accepted-publication success only after the whole Host operation and Studio consumer callback return successfully.

## Refusal and compatibility semantics

All refusals are fail-closed and bounded. At minimum the adapter exposes stable categories `DeliveryUnavailable`, `UnsupportedContractVersion`, `SchemaMismatch`, `DocumentTooLarge`, `ArtifactTooLarge`, `InvalidPath`, `DigestMismatch`, `PinMismatch`, `AttemptMismatch`, `LeaseRevoked`, `Expired`, `DuplicateClaim`, `CommitNotConfirmed`, `ReaderRejected`, and `ConsumerRejected`. Detailed local exceptions may be retained for diagnostics, but producer-supplied text is not surfaced as a trusted refusal code.

Any refusal yields no accepted publication object and no success status. Compilation remains `CandidateOnly`; verification/publication remain `NotRun` at the consumer when their required authority/commit inputs are absent. A candidate stage cannot be upgraded to admitted, committed, semantically verified, or qualified by the reader. A Host refusal before admission creates no lease; a post-admission refusal requires Host cleanup of the exact lease identity; an unknown CAS acknowledgement is reconciled against the original attempt/manifest/claim and never retried as another CAS.

Compatibility rules:

- v2 draft-1 bytes and reader behavior remain unchanged.
- LegacyStrict (no explicit mode) remains supported by the existing route.
- Explicit modes without their existing connected route keep the current typed refusal; v3 does not turn a policy request into an available route.
- Existing ordinary Local and ExtendedLocal evidence remains scoped to its exact attempt and pins.
- CandidateOnly packed delivery never creates admission/publication authority.
- Unknown or mixed schema versions refuse; there is no fallback from v3 to v2 or LegacyStrict.

## Agreement and missing authority inputs

This proposal requires affirmative Core/HB owner agreement on the exact contract ID/version and every field, cap, raw-byte hashing rule, path rule, refusal, and lifetime above, plus an identified Studio Integration/ToolProviders reviewer. In particular, Core/HB must confirm whether it can produce and Host can independently reopen/hash the packed stage receipt, context, companion, HWIR, and RTL from one retained attempt, and confirm the exact v3 outer-manifest representation before writer work begins.

No current input authorizes an implementation or a live positive path: there is no agreed v3 writer, no live packed Local admission/lease for the Actual8080 attempt, no admission receipt and post-admission revision, no successful same-attempt CAS or commit document, no outer bundle manifest, and no live ExpectedContext carrying those values. The separately recorded trusted producer image `b71bd269…` is unavailable at the searched locations; a current local binary hash cannot replace trusted provenance. The refusal for attempt `df6814a2-6315-4f3c-a159-0433fe4e0b9d` still lacks a specific inner reader predicate and is not publication evidence.

Until Core/HB accepts this versioned shape and supplies the Host-owned authority inputs, keep the current v2 reader and typed refusal unchanged. This proposal is **not ReaderReady**, **not WriterReady**, and **not Integrated**.
