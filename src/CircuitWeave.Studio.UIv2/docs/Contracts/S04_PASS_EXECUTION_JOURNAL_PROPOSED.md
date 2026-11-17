# S04 proposed consumer contract — admitted deterministic pass journal v1

> **PROPOSAL ONLY / NOT AN IMPLEMENTED OR ACCEPTED SCHEMA.**
> Owner of the **producer** is CircuitWeave/Core P09 + provenance/publisher; owner of
> **admission** is Studio.Contracts + Studio.Integration/StudioWorkspaceLoader.
> UIv2 must **not** parse this file or arbitrary JSON sidecars. There is currently
> no `StudioWorkspaceSession.PassExecutionJournal`; the S04 UI does not infer one.

## Provenance categories (separate authorities)

| Source | Available today | What it does **not** establish |
|---|---|---|
| P09 `HardwarePassPlan.Waves` | Planner modes, pass IDs, wave, module IDs | Execution, output bytes, canonical transitions, measured duration |
| P09 `HardwareModulePassExecutionRecord` | PassId, Wave, ModuleId, CacheHit for a successful candidate run | Immutable per-pass input/output, module specialization, target/tool digests, equivalence |
| P09 cache entry | Qualified codec-dependent module input/output digests (optional) | Published manifest artifact pair; cache is disabled by default |
| EXT16 `ExternalOptimizationCandidate` | Candidate input/output text SHA, tool pin/audit and cache hit | Accepted HWIR, canonical MLIR pass result, source closure or semantic preservation |
| `StudioWorkspaceSession.Artifacts` | Manifest-inspected ID, kind, actual SHA/size, declared SHA/size, path | Meaning of an optimization step |
| `StudioWorkspaceSession.MlirPreviews` | Up to eight loader-inspected UTF-8 MLIR previews ≤1 MB each, or unavailable reason | Execution chronology or linked transitions |
| BuildState and sidecar receipts | Non-attested telemetry | Pass journal or independent verification evidence |

## Proposed typed DTOs (producer emits; Studio Integration admits)

The name `cwstudio.pass-execution-journal/v1` is **provisional**; it MUST become
normative only through a separate versioned contract review and producer change.

```csharp
// Illustrative DTO design, not an existing API or arbitrary pass-JSON reader.
record ProposedPassJournalV1(
    string SchemaVersion,                 // exact allowlisted version
    string RunId,                         // stable unique producer run ID
    string ProjectId, string PublicationRevision, string SnapshotSha256,
    string StageId,                       // explicit optimization stage ID
    string DesignId, string TopId, string SpecializationSha256,
    string CanonicalIrCodecId, string CanonicalIrCodecVersion,
    string SourceSha256, string BindingsLockSha256, string TargetSha256,
    string ToolchainSha256, string PolicySha256,
    string ExecutionStatus,               // NotRun/Completed/Failed/Blocked/Interrupted/Unknown
    string AuditArtifactId, string AuditSha256,
    int DeclaredStepCount, int MaxSteps, bool StepSetComplete,
    IReadOnlyList<ProposedPassStepV1> Steps);

record ProposedPassArtifactV1(
    string ArtifactId, string Kind, string MediaType, string CodecVersion,
    string CanonicalSha256, string InspectedSha256, long ByteLength);

record ProposedModuleSpecializationV1(
    string ModuleDefinitionId, string SpecializationId,
    string ParametersSha256, string ContractSha256, string TargetSha256);

record ProposedPassStepV1(
    string StepId, string PassId, string PassVersion, string StageId,
    ProposedModuleSpecializationV1 Module,
    string DependencyMode,               // FullyParallel/BottomUp/Serial
    int Wave, int OrderWithinWave,
    IReadOnlyList<string> DependencyStepIds,
    IReadOnlyList<string> RequiredChildSpecializationIds,
    IReadOnlyList<string> CompletedBarrierStepIds,
    ProposedPassArtifactV1 Input, ProposedPassArtifactV1 Output,
    string OptionsSchemaVersion, string OptionsSha256,
    string ToolId, string ExecutableSha256, string VersionOutputSha256,
    string ToolPolicySha256, string ToolchainSha256, string TargetSha256,
    string Status, string? FailureCode, string? FailureReason,
    string ClockKind, string TimestampUnit, long? StartTimestamp,
    long? EndTimestamp, long? DurationTicks, int? WorkerCount,
    bool CacheHit, string? CacheEntrySha256,
    bool OutputSetComplete);
```

A source-map or stable node mapping would be a **separate published relation**
containing exact run/step, both IR version identities, canonical node IDs and
unique bidirectional correspondence. Identical text labels alone are insufficient.

## Fail-closed admission algorithm (Integration-owned)

1. Validate exact schema/version, all enum discriminants, bounded lengths and
   counts (proposal cap ≤4096 steps; ≤128 dependencies/step; max ID 256 UTF-8
   bytes). Reject duplicate run-local IDs, ambiguous artifact IDs and unbound
   module specializations; reject unsafe paths or foreign snapshot references.
2. Validate run project, accepted revision/epoch, snapshot SHA and canonical
   codec allowlist, manifest containment and all digests (64 hex SHA-256),
   sizes/media types against **inspected immutable accepted artifacts**.
   Never trust asserted JSON hashes without checking reader-admitted bytes.
3. Validate wave and within-wave order deterministically; every dependency
   must refer to an existing preceding step, forming a DAG. For BottomUp,
   explicitly verify each required specialized child completion/barrier; for
   Serial, verify declared no-overlap/order. Planner waves alone are not steps.
4. Validate tool ID, executable SHA, version-output SHA, toolchain, target and
   approved policy digest against pinned producer audit for **the exact run**.
   Any drift is Stale/Blocked, never completed.
5. Admit actual clocks/units only when declared and valid. Reject negative or
   incoherent start/end/duration; unknown timing remains unavailable and is not
   estimated from UI timestamps. CacheHit requires auditable exact cached input
   and output artifact identity, not a shortcut around all other checks.
6. For each `Completed` step, require complete input/output set, inspected
   canonical content, valid barrier/worker results, no failed dependency and
   exact matching codec and scope. On cancellation, failure or partial wave,
   quarantine incomplete outputs and retain typed diagnostics; never silently
   count them as Completed.
7. Require `DeclaredStepCount == Steps.Count`, `StepSetComplete` and
   transactionally published journal plus all referenced captures. Unknown
   version, incomplete set, dependency cycles and missing child outputs yield
   Unsupported/Blocked. Do not fall back to name matching.
8. Only then expose typed `StudioWorkspaceSession.PassExecutionJournal` (or
   reviewed equivalent) as immutable admitted data. UIv2 consumes only that
   typed field, and a standalone UI PR can add passive timeline and
   journal-proven before/after *without* runtime execution.

## Independent status axes and expected negatives

| Scenario | Artifact | Execution | Evidence | Tool |
|---|---|---|---|---|
| MLIR previews but no journal | Inspected/Unsupported | NotRun **in this UI** | Unqualified/NotRun | NotInspected |
| Planner waves only | Inspected | NotRun | Unqualified | Unknown |
| Incomplete/duplicate/cyclic journal | Quarantined | Blocked/Unsupported | Unqualified | Unknown |
| Tool SHA, policy or target drift | Stale | Blocked | Unqualified | Stale/Blocked |
| Interrupted worker, missing child barrier/output | Partial/Unavailable | Interrupted/Failed/Blocked | Unqualified | Recorded only |
| Fully admitted observed pass, no independent oracle | Inspected | Completed | **Unqualified** | Pinned/observed |

`Completed` means only execution state, **never** semantic preservation.
Area, power and frequency require their own qualified Stage 8 measurement
tuple (netlist, target, PDK, corner, constraints, units, tool and provenance).

## Integration and test handoff

The first producer PR must atomically publish a versioned journal and all
canonical immutable input/output references. Studio Integration separately
adds version admission and negative fixtures (wrong SHA/size/codec/target,
duplicate step, cycle, wrong order, missing specialized child, incomplete
barrier, missing outputs, failed worker, cache drift, stale reload). UIv2
must not add an opportunistic JSON reader or pass executor.

**Current S04 workbench deliberately uses only independent text diff and
does not call this proposed schema.** This document is an upstream dependency
contract and a review checklist, not a declaration of implemented producer data.
