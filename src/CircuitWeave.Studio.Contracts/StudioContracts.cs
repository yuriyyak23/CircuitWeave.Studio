namespace CircuitWeave.Studio.Contracts;

public static class StudioContractVersions
{
    public const string Graph = "cwstudio.graph/v1";
    public const string GraphV2 = "cwstudio.graph/v2";
    public const string Project = "cwstudio.project/v1";
    public const string SourceMap = "cwstudio.sourcemap/v1";
    public const string TraceCatalog = "cwstudio.tracecatalog/v1";
}

public enum StudioArtifactKind
{
    HardwareIr, HardwareBindings, Mlir, SystemVerilog,
    YosysNetlist, SvgDiagram, DotGraph, VcdWaveform, FstWaveform,
    RetireTrace, VerificationReport, SourceMap, ToolchainLock, SourceInventory, BridgeProvenance, CapturedSources, SourceDependencies, CandidateRunProvenance, StructuralGraph
}
public enum StudioGraphNodeKind
{
    Module, Instance, InputPort, OutputPort, Operation, Register,
    Memory, Channel, IpBlock, ClockDomain, Unknown
}
public enum StudioGraphEdgeKind { Instantiates, Drives, Data, Clock, Reset, Protocol, Unknown }
public enum StudioEvidenceStatus { NotRun, Blocked, Failed, Passed, Unknown }
public enum StudioDocumentTrust { Untrusted, StructuralOnly, ProvenanceValidated, VerifiedEvidence }

public sealed record StudioArtifactReference(
    string Id, StudioArtifactKind Kind, string RelativePath,
    string? Sha256 = null, long? ByteLength = null, string? MediaType = null);

public sealed record StudioSourceLocation(
    string Repository, string Commit, string RelativePath,
    int? Line = null, int? Column = null, string? Symbol = null);

public sealed record StudioProvenance(
    string? SourceDigest, string? BindingsLockDigest,
    string? HwirDigest, string? RtlDigest,
    string? ToolchainDigest, string? VerificationDigest);

public sealed record StudioGraphNode(
    string Id, string DisplayName, StudioGraphNodeKind Kind,
    string? ModuleId = null, string? Width = null,
    StudioSourceLocation? Source = null,
    IReadOnlyDictionary<string, string>? Properties = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, string>? DeclaredClockAndReset { get; init; }
}

public sealed record StudioGraphEdge(
    string Id, string FromId, string ToId,
    StudioGraphEdgeKind Kind, string? Label = null);

public sealed record StudioHierarchyInstance(string InstancePathId, string? ParentInstancePathId,
    string ModuleId, string? InstanceId, string? IpBindingId);
public sealed record StudioHierarchyPortBinding(string ParentInstancePathId, string InstancePathId,
    string PortId, string ParentSignalId, string Disposition, string? Direction, int? Width,
    string? Signedness, bool? FourState, string? SignalKind);
public sealed record StudioHierarchyChannel(string InstancePathId, string LogicalNodeId,
    string ValidSignalId, string ReadySignalId, string ClockDomain, int PayloadWidth,
    string Signedness, bool FourState);
public sealed record StudioHierarchy(string Scope, string TopInstancePathId,
    IReadOnlyList<StudioHierarchyInstance> Instances, IReadOnlyList<StudioHierarchyPortBinding> PortBindings,
    IReadOnlyList<StudioHierarchyChannel> Channels);

public sealed record StudioGraphSnapshot(
    string SchemaVersion, string SnapshotId, string TopModuleId,
    string Title, IReadOnlyList<StudioGraphNode> Nodes,
    IReadOnlyList<StudioGraphEdge> Edges,
    StudioProvenance? Provenance = null,
    StudioDocumentTrust Trust = StudioDocumentTrust.Untrusted,
    string? Notice = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StudioHierarchy? Hierarchy { get; init; }
}

public sealed record StudioVerificationItem(
    string Stage, StudioEvidenceStatus Status, string? EvidenceDigest,
    string? Reason = null);

public sealed record StudioVerificationSummary(
    IReadOnlyList<StudioVerificationItem> Stages,
    string? GoldenSourceDigest, string? CandidateRtlDigest);

public sealed record StudioProjectManifest(
    string SchemaVersion, string ProjectId, string Title,
    IReadOnlyList<StudioArtifactReference> Artifacts,
    string? DefaultGraphArtifactId = null);

/// <summary>
/// Read-only, byte-bound summary for the synthetic ALU8080 sample experiment.
/// These fields describe inspected bundle contents and never raise graph trust.
/// </summary>
public sealed record StudioSyntheticAluExperiment(
    string Scope, string Qualification, string Admission,
    string RequestedMode, string EffectiveMode,
    string SourceToRtl, string ActualOpsAdc,
    string RunId, string Top, string RequestSha256, string ValidatorDigest,
    string Checks, IReadOnlyList<string> ArtifactPaths,
    int VerifiedArtifactCount, int DeclaredArtifactCount,
    string ManifestSha256);

public sealed record StudioSelection(string? NodeId, string? SignalId, string? SourcePath);
