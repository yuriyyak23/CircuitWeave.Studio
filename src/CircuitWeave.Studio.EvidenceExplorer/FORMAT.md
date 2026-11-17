# S14 — read-only evidence metadata explorer

This package does not verify a CPU or independently validate Golden-to-RTL equivalence. It imports a **local inspection adapter** named `cwstudio.evidence-metadata/v1`, which is **not** a producer-owned proof/attestation contract. An upstream signed schema and trust policy require a separate reviewed integration PR.

## Input adapter

The byte-bounded UTF-8 JSON object has these **case-sensitive** keys:

- `schemaVersion` (exactly `cwstudio.evidence-metadata/v1`); `reportId`, `declaredStatus`, `createdUtc` (UTC).
- `scope`: `design`, `target`, `smtContext`, `oracle`, `properties` (nonempty unique list), `cycleStart`, `cycleEnd` (inclusive, ordered, signed 64-bit).
- `provenance`: `sourceDigest`, `bindingsLockDigest`, `hwirDigest`, `rtlDigest`, `targetDigest`, `toolchainDigest`, `evidenceDigest` (each 64 hex characters).
- `toolchain`: `name`, `expiresUtc` (UTC).
- Optional `claimedSignature`: `signer`, `signature`. This is intentionally **never cryptographically checked or trusted**.

Unknown schemas, unknown/duplicate keys (including inside `toolchain`), invalid types, oversized JSON, invalid bounds and unsupported structure are rejected. Timestamps must use strict ISO-8601 UTC (`yyyy-MM-ddTHH:mm:ss[.fraction]Z`); offsets and date-only forms are rejected. Local declared statuses accepted for display are `Passed`, `Verified`, `Unqualified`, `Failed`, `Blocked`, `NotRun` and `Unknown` (case-insensitive). Negative statuses block the audit; positive statuses remain claims only. The reader never resolves paths, opens artifact references, launches commands, loads an assembly, executes a plugin or invokes a verifier.

## Model / trust interpretation

`Inspect(ReadOnlyMemory<byte>, EvidenceInspectionContext, CancellationToken)` and bounded `InspectAsync(Stream, ...)` return an immutable-looking display projection: exact declared scope and timestamps, seven fixed provenance nodes with explicit missing/mismatched/invalid states, six stable directed links, and ordered actionable diagnostics. `EvidenceInspectionContext` is selected by the **caller**, not copied from the report, to compare expected target, SMT context and artifact digests. The caller **must independently supply all seven digest anchors** (including the digest of the separate upstream evidence artifact via `EvidenceDigest`), `ExpectedDesign`, `ExpectedOracle`, a nonempty `ExpectedProperties` set and `ExpectedCycleStart`/`ExpectedCycleEnd`, in addition to target/SMT. Missing/malformed anchors are explicitly `Unanchored` and **Blocked**, even if report JSON is otherwise well formed. Design/oracle, set-of-properties and exact cycle interval mismatches also block. The `EvidenceDigest` anchor refers to an upstream evidence **artifact**, not a digest of this self-describing JSON report; no self-hashing is attempted. Matching digest strings are only metadata agreement: this explorer does not open or hash referenced artifacts. The caller must supply independently checked byte-integrity anchors; even their equality is never a hardware proof.

The disposition is `NotRun` (no report), `Blocked` (missing/inconsistent/unsupported/unanchored data, or a declared negative verdict) or `Unqualified` (well-formed, anchored metadata, but no independent authority). The document trust level is **always `StudioDocumentTrust.Untrusted`**, including for `PASSED`, `Verified`, matching SHA-256, `claimedSignature`, or a valid oracle *identifier*. No code in this package can return `VerifiedEvidence`.

The caller must not treat an oracle *label* or toolchain expiry *claim* as authenticated. This adapter audits declared metadata; it does not provide independently validated proof, a cryptographic signature API or a trust-upgrading SPI.

## Bounded use and gates

Maximum report size 256 KiB; depth 16; maximum string 4096 characters; maximum 128 scope properties; cancelable parsing and streaming reads; no external processes or native dependencies.

```sh
dotnet restore CircuitWeave.Studio.Core.slnx
dotnet build CircuitWeave.Studio.Core.slnx --no-restore -c Release
dotnet run --project tests/CircuitWeave.Studio.Smoke -c Release
dotnet restore tests/CircuitWeave.Studio.EvidenceExplorer.Smoke/CircuitWeave.Studio.EvidenceExplorer.Smoke.csproj
dotnet run --project tests/CircuitWeave.Studio.EvidenceExplorer.Smoke -c Release
```

Deferred: I05 UI wiring and policy gate, source-to-RTL attested mapping CW-STUDIO-04, independent evidence authority and attestation CW-STUDIO-05, independent oracle/traces CW-STUDIO-07. No updates outside the S14-exclusive paths.
