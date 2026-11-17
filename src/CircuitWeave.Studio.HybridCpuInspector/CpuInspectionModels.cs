using System.Collections.Immutable;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.HybridCpuInspector;

/// <summary>ConceptualExample never contains clocked hardware activity. ImportedTrace
/// contains only source-tagged probe observations, not verified Golden/RTL evidence.</summary>
public enum CpuInspectionMode { ConceptualExample, ImportedTrace }

public enum CpuLaneType { Alu, Lsu, DmaMatrixTile, BranchSystem }
public enum CpuProbeKind { Issue, Scheduler, Srf, Lsu, DmaMatrixTile, BranchSystem, Trap, Retire }

public sealed record CpuSmtContext(int ContextId, string? SourceTag);
public sealed record CpuIssueLane(int LaneId, CpuLaneType DeclaredType, bool HardPinned, string? SourceTag);

/// <summary>Byte identity from a caller-selected artifact; NEVER verification of the CPU.</summary>
public sealed record CpuProbeArtifact(
    string ArtifactId, string SnapshotId, string ProbeSetId, string Sha256, long ByteLength);

/// <summary>Explicit probe identity for an individual observation, not an evidence attestation.</summary>
public sealed record CpuProbeProvenance(CpuProbeArtifact Artifact, string SourceTag, string SignalId);

/// <summary>All optional payload fields are accepted only for their corresponding probe kind.
/// Missing values remain missing rather than being synthesized from a conceptual topology.</summary>
public sealed record CpuProbeObservation(
    CpuProbeKind Kind, int ContextId, int LaneId, CpuLaneType DeclaredLaneType,
    long Cycle, long Timestamp, CpuProbeProvenance Provenance,
    string? State = null, string? Operation = null,
    string? RegisterName = null, string? RegisterValue = null,
    string? TrapCode = null, long? RetireSequence = null);

/// <summary>Deeply immutable, read-only inspection output. No executable/provider hooks.</summary>
public sealed class CpuInspectionSnapshot
{
    // Keep snapshot construction inside the library: consumers cannot promote an
    // arbitrary conceptual example to an ImportedTrace by using record `with`.
    internal CpuInspectionSnapshot(
        CpuInspectionMode mode, string title, string? snapshotId,
        ImmutableArray<CpuSmtContext> contexts, ImmutableArray<CpuIssueLane> lanes,
        ImmutableArray<CpuProbeObservation> observations, CpuProbeArtifact? sourceArtifact)
    {
        Mode = mode;
        Title = title;
        SnapshotId = snapshotId;
        Contexts = contexts;
        Lanes = lanes;
        Observations = observations;
        SourceArtifact = sourceArtifact;
    }

    public CpuInspectionMode Mode { get; }
    public string Title { get; }
    public string? SnapshotId { get; }
    public ImmutableArray<CpuSmtContext> Contexts { get; }
    public ImmutableArray<CpuIssueLane> Lanes { get; }
    public ImmutableArray<CpuProbeObservation> Observations { get; }
    public CpuProbeArtifact? SourceArtifact { get; }

    // The Studio data viewer can never assert qualified independent evidence.
    public StudioEvidenceStatus EvidenceStatus => StudioEvidenceStatus.NotRun;
    public StudioDocumentTrust Trust => Mode == CpuInspectionMode.ImportedTrace
        ? StudioDocumentTrust.StructuralOnly : StudioDocumentTrust.Untrusted;
    public string EvidenceLabel => Mode == CpuInspectionMode.ImportedTrace
        ? "UNQUALIFIED — NOT RUN" : "NOT EXTRACTED / NOT VERIFIED";
}

public static class CpuInspectorConceptualExample
{
    /// <summary>The eight conceptual lane labels are not observed hardware facts.
    /// In particular, lane 6 is NOT hard-pinned without a source artifact.</summary>
    public static CpuInspectionSnapshot Create() => new(
        CpuInspectionMode.ConceptualExample,
        "HybridCPU-v2 conceptual topology (no probes)", null,
        Enumerable.Range(0, 4).Select(i => new CpuSmtContext(i, null)).ToImmutableArray(),
        Enumerable.Range(0, 8)
            .Select(i => new CpuIssueLane(i, CpuInspectorTopology.ExpectedLaneType(i), false, null))
            .ToImmutableArray(),
        ImmutableArray<CpuProbeObservation>.Empty,
        null);
}

public static class CpuInspectorTopology
{
    public static CpuLaneType ExpectedLaneType(int laneId) => laneId switch
    {
        >= 0 and <= 3 => CpuLaneType.Alu,
        4 or 5 => CpuLaneType.Lsu,
        6 => CpuLaneType.DmaMatrixTile,
        7 => CpuLaneType.BranchSystem,
        _ => throw new ArgumentOutOfRangeException(nameof(laneId))
    };
}
