# Actual8080 external simulation receipt request

**Status:** Proposed v1 · **Owner requested:** Actual8080/Core producer (simulation evidence owner), with Studio Integration as reader consumer · **Purpose:** request a minimal immutable envelope for importing an already completed external simulation/comparison into Studio. This is a schema request only. No writer or Studio reader is implemented by this document. It grants no Host admission, lease, publication, CAS, verification, or other authority.

## Compatibility boundary

The receipt is separate from `cwstudio.project/v1`, the packed CandidateOnly reader, `cwstudio.retire-trace/v1`, and the six-document `applied-run/v2` publication contract. It may be referenced as a manifest-pinned candidate evidence artifact only after an explicit Studio reader is implemented and reviewed. It must not be used to infer missing authority or promote an external/provider-reported outcome to independent verification.

Proposed schema identifier: `actual8080.external-simulation-receipt/v1`.

The producer must deliver the receipt as immutable UTF-8 JSON with no duplicate or unknown properties, and deliver every referenced artifact as immutable bytes. The consumer must pin the receipt and each artifact by exact byte length and SHA-256, reject path traversal/reparse points, and bind it to one selected wholeCPU workspace and one compile invocation/attempt. A new compile, RTL, ROM, input, or tool configuration requires a new receipt and fresh pins. Missing values are not represented by guessed defaults: if a required fact is unavailable, the producer must not issue an admissible receipt.

## Proposed exact fields

All fields below are required in v1. Strings are bounded UTF-8 values; IDs are nonempty and <=256 bytes, human-readable labels <=1024 bytes. SHA values are lowercase 64-character SHA-256 hex except `rom.sha1`, which is lowercase 40-character SHA-1 hex when the supplied ROM is historically identified by SHA-1; the ROM must also include its raw-byte SHA-256. Integers are nonnegative and checked against artifact byte lengths. Proposed envelope caps: receipt <=64 KiB, JSON depth <=16, <=32 artifact references, <=8 tool rows, path <=256 UTF-8 bytes, each referenced artifact <=32 MiB and aggregate referenced bytes <=128 MiB. Any stricter existing consumer cap wins: for example, the existing retire-trace reader is capped at 16 MiB, and the workspace VCD full timeline path is only attempted at <=32 MiB. These are proposed wire bounds, not an implemented reader or producer guarantee.

```json
{
  "schema": "actual8080.external-simulation-receipt/v1",
  "receiptId": "producer-assigned immutable ID",
  "sourceCompile": {
    "projectId": "Studio project ID",
    "compileInvocationId": "Host/Core compile invocation ID",
    "attemptId": "Host/Core compile attempt ID",
    "rtlArtifactId": "manifest artifact ID",
    "rtlSha256": "64 lowercase hex"
  },
  "externalRun": {
    "runId": "producer-assigned immutable external run ID",
    "startedUtc": "RFC3339 UTC timestamp",
    "completedUtc": "RFC3339 UTC timestamp",
    "status": "Completed | Failed | Incomplete",
    "disposition": "CandidateOnly",
    "outcomeKind": "ProviderReportedSimulation | ProviderReportedComparison"
  },
  "inputs": {
    "rom": {"artifactId": "ID or explicit external ID", "byteLength": 0, "sha256": "64 lowercase hex", "sha1": "40 lowercase hex or null"},
    "sourceModel": {"identity": "exact model/build identity", "artifactId": "ID or external ID", "byteLength": 0, "sha256": "64 lowercase hex"},
    "initialState": {"artifactId": "ID or external ID", "byteLength": 0, "sha256": "64 lowercase hex"},
    "inputStream": {"artifactId": "ID or external ID", "byteLength": 0, "sha256": "64 lowercase hex", "format": "bounded format/version"},
    "configuration": {"artifactId": "ID or external ID", "byteLength": 0, "sha256": "64 lowercase hex", "format": "bounded format/version"}
  },
  "tools": [
    {"role": "simulator | reference | harness", "name": "exact identity", "version": "exact version/build", "executableSha256": "64 lowercase hex", "configArtifactId": "ID or none"}
  ],
  "artifacts": [
    {"role": "inputPins | outputWaveform | comparisonReport | eventRows | transferLog | toolLog", "artifactId": "unique ID", "relativePath": "safe workspace relative path", "mediaType": "bounded MIME type", "byteLength": 0, "sha256": "64 lowercase hex"}
  ],
  "measurement": {
    "timeUnit": "exact unit or null when no time axis",
    "timeScale": "exact VCD timescale or null",
    "scope": "precise bounded run scope",
    "coverage": "precise counts/bounds with units",
    "comparisonBasis": "which observations were compared and how",
    "limitations": ["explicit untested/unproven properties"]
  },
  "semanticVerification": "NotRun",
  "independentVerification": "NotRun"
}
```

Rules:

- `sourceCompile` must identify the exact immutable source compile result and exact RTL bytes. `projectId`, invocation and attempt must all resolve to the selected workspace/attempt; matching RTL SHA alone is insufficient.
- `inputs` must identify bytes, not just filenames. Any externally supplied input remains explicit external input, not a Studio manifest member by implication. At least one `tools` row identifies the simulator and exact version; comparison receipts identify each reference/model and harness separately. Every tool executable must have an exact SHA-256 pin; if the producer cannot supply it, the producer must return Blocked or a versioned counterproposal. No null, wildcard, or deferred identity field is admitted.
- Every artifact referenced by `artifacts` has exact bytes, safe relative path, unique role/ID, length and SHA-256. The receipt itself is separately pinned by its containing Studio manifest. Inputs can also appear in `artifacts` when their exact workspace path and bytes are available; duplicate IDs are forbidden.
- `status` and `outcomeKind` are producer-reported facts. `CandidateOnly` is mandatory. `semanticVerification` and `independentVerification` must both be `NotRun` in this contract. A comparison outcome can report the compared observations and mismatch count without claiming CPU equivalence.
- `measurement` states the time unit and scale when applicable, bounded extent, comparison basis, and uncovered behavior. No report may imply untested IRQ, waits, aliases, wraparound, or other unobserved variants.
- The receipt contains no authority, approval, lease, claim, ticket, generation, ledger, admission, or publication fields. Unknown fields are rejected, not ignored.

## Current raw evidence vs requested missing contract

Observed files and byte lengths/SHA-256 are in [the consumer audit](../../artifacts/studio-turnmon-consumer-audit.md) and producer `C:\Users\Yuriy\Desktop\CW-S2\turnmon-retirement\matched-io\inventory.json`. `summary.txt` states TURNMON / MAME 0.285 al8800bt, ROM SHA-1 `125c76216954b681721fff84a3aca05094b21a28`, Yosys 0.70+368, and RTL SHA-256 `0ce2b24a099bec7d59a2515140e2efa55ad032c75a0f75602dec90c5567b91ae`; it reports 512 instruction boundaries through 2121 edges and explicitly limits MAME as an architectural/instruction reference rather than electrical bus oracle. `replay.ys` records the Yosys commands and names `pins.vcd` and `actual8080_clocked_execute`.

SDK4/Host06 evidence elsewhere records compile invocation `baecc422-2fe7-4c7a-be93-1f2cd57e35b7`, attempt `47b54739-1964-4827-92b2-e53076dfb4fe`, project `transition-5c0b2341f105dff6f4f984e3`, and the same RTL SHA. This is **available candidate linkage only**: current raw matched-I/O files do not themselves bind to those Host IDs, and equal RTL bytes do not prove this run consumed that compile attempt. Producer must confirm exact lineage or provide the actual invocation/attempt/project IDs that produced the RTL.

Not present in the inspected raw inventory/summary as a complete receipt: external run ID and start/completion timestamps; exact initial-state bytes/pin configuration and input-stream bytes/pin sequence digest; ROM raw SHA-256 (only SHA-1 stated); exact clock/time unit and VCD timescale; immutable source-model identity/artifact hash; executable hashes for simulator/reference/harness; a strict role-to-path artifact manifest and receipt digest; and machine-readable scope/limitations/status binding. `inventory.json` hashes output files but is not this lineage receipt. Owners: Actual8080/Core simulation producer for run/input/model/tool/outcome facts; Studio Integration for the future manifest-bound reader and bounded display projection.

## Required producer response

Return either (a) this v1 contract populated from the original captured bytes with all linkage confirmed, or (b) a versioned counterproposal naming each field/bound/compatibility difference and the exact missing source input. Until the producer and Studio agree the immutable wire contract and the reader is implemented, retain Studio Simulation and Independent Verification as `NotRun`; no writer activation or `Integrated` status is requested.



