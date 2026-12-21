using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;
using System.Collections.Immutable;
using System.Collections.ObjectModel;

namespace CircuitWeave.Studio.Integration;

public enum StudioCompiledDesignCatalogKind { SourceOnly, ManifestDefault, CSharpHlsDesignIndex }
public enum StudioCatalogArtifactPinStatus { Pinned, Unpinned, Unavailable }
public enum StudioCompiledDesignStatus { StructuralPreview, CandidateHwirPublished, NeedsContract, Refused }
public enum StudioVariantCompilationOutcome { StructuralPreview, HwirOnly, HwirAndRtlCandidate, NeedsContract, Refused }
public sealed record StudioStructuralMetric(string Name, long Baseline, long Candidate)
{
    public long Delta => Candidate - Baseline;
}

public sealed record StudioVariantRelation(bool SameSemanticBasis, bool DistinctPhysicalVariant,
    bool PairForReview, string Reason);

// The manifest byte hash is the publication revision. A design ID is local to
// this exact revision, not a path, root ordinal, execution selector or cache key
// that may be reused across publications.
public sealed record StudioCompiledDesignKey(string ProjectId, string ManifestSha256, string DesignId);

/// <summary>Compiler identities of a physical implementation. The publication key remains the open target.</summary>
public sealed record StudioPhysicalVariantIdentity(string RootId, string ProfileId, string BirId,
    string? ArchitectureId, string? ScheduleId, string HwirSha256, string? RtlSha256,
    string? RequestSha256, string? SnapshotSha256, string? RuntimeIdentity, string? SemanticId,
    string? Selection)
{
    public string? HwirCheckpointSha256 { get; init; }
    public string? BirCheckpointSha256 { get; init; }
    public string? AllocationSha256 { get; init; }
    public string? LineageSha256 { get; init; }
}

// A local locator only. Every operation requires a fresh authoritative comparison.
public sealed record CSharpHlsVariantRoot(string Stage, string StageKeySha256, string ArtifactSha256);
public sealed record CSharpHlsVariantPin(string SourceProjectId, string VariantProjectId, Guid RetentionId,
    string CaptureSha256, string SnapshotSha256, string CompilerGraphSha256,
    ImmutableArray<CSharpHlsVariantRoot> Roots)
{
    public string LocatorSha256() => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
        System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(this)));

    // Both locators have already been decoded and validated. Preserve exact
    // ordered roots, including the distinction between absent and empty.
    public static bool SameLocator(CSharpHlsVariantPin? left, CSharpHlsVariantPin? right) =>
        left is null ? right is null : right is not null &&
        left.SourceProjectId == right.SourceProjectId && left.VariantProjectId == right.VariantProjectId &&
        left.RetentionId == right.RetentionId && left.CaptureSha256 == right.CaptureSha256 &&
        left.SnapshotSha256 == right.SnapshotSha256 && left.CompilerGraphSha256 == right.CompilerGraphSha256 &&
        !left.Roots.IsDefault && !right.Roots.IsDefault && left.Roots.SequenceEqual(right.Roots);

    public void Validate(string? capture, string? bir, StudioRamArchitecture architecture)
    {
        static bool Digest(string? pin) => pin is { Length: 64 } && pin.All(char.IsAsciiHexDigitLower);
        if (string.IsNullOrWhiteSpace(SourceProjectId) || string.IsNullOrWhiteSpace(VariantProjectId) ||
            SourceProjectId.Length > 128 || VariantProjectId.Length > 128 || SourceProjectId == VariantProjectId ||
            SourceProjectId.Any(char.IsControl) || VariantProjectId.Any(char.IsControl) || RetentionId == Guid.Empty ||
            !Digest(CaptureSha256) || CaptureSha256 != capture || !Digest(SnapshotSha256) || !Digest(CompilerGraphSha256) ||
            Roots.IsDefault || Roots.Length != 3 ||
            Roots.Any(x => x is not { Stage: "checkpoint" } || !Digest(x.StageKeySha256) || !Digest(x.ArtifactSha256)) ||
            Roots.Select(x => x.StageKeySha256).Distinct().Count() != 3 ||
            !Roots.Select(x => x.StageKeySha256).ToHashSet(StringComparer.Ordinal).SetEquals(
                [bir!, architecture.ArchitectureCheckpointSha256!, architecture.HwirCheckpointSha256!]))
            throw new InvalidDataException("HB catalog locator differs from the published capture or checkpoint lineage.");
    }
}

public sealed record StudioCatalogArtifact(
    string ArtifactId, StudioArtifactKind Kind, StudioCatalogArtifactPinStatus PinStatus,
    string? RawSha256, long? ByteLength, string? MediaType);

public sealed record StudioScheduledValue(string LogicalValueId, string OperationId, string HwirNode,
    int StartCycle, IReadOnlyList<string> ForwardingRegisters, string? SourceIdentity,
    string? SourcePath, int? SpanStart, int? SpanLength);
public sealed record StudioScheduleResourceAssignment(string OperationId, string? ResourceId,
    int? InstanceId, int StartCycle);
public sealed record StudioConditionalOperand(int Slot, string InputMux, string TrueInput, string FalseInput,
    StudioScheduledValue RoutingValue);
public sealed record StudioConditionalUnit(string ResourceId, int Instance, string Opcode, string TrueValue,
    string FalseValue, string SelectorValue, IReadOnlyList<StudioConditionalOperand> Operands, string ResultValue,
    StudioScheduledValue Result, long DelayPicoseconds, int ResultLatencyCycles, int OccupancyCycles,
    int IssueIntervalCycles, int Capacity);
public sealed record StudioScheduledLineage(string SemanticId, string BirId, string ArchitectureId,
    IReadOnlyList<StudioScheduledValue> Values, bool DedicatedForwarding)
{
    public FixedMappingObservation? FixedMapping { get; internal init; }
    // Null means that the producer did not export the conditional unit inventory.
    public IReadOnlyList<StudioConditionalUnit>? ConditionalUnits { get; init; }
    public IReadOnlyList<StudioScheduleResourceAssignment> ResourceAssignments { get; init; } =
        Array.Empty<StudioScheduleResourceAssignment>();
    public IReadOnlyDictionary<string, int> ResourceCapacities { get; init; } =
        new Dictionary<string, int>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, int> ResourceIssueIntervals { get; init; } =
        new Dictionary<string, int>(StringComparer.Ordinal);
    public int? InitiationIntervalCycles { get; init; }
}

public sealed record StudioCompiledDesign(
    StudioCompiledDesignKey Key, string? RootId, string? ModuleName, string? TopModuleId,
    string? ProfileId, StudioCompiledDesignStatus Status,
    StudioCatalogArtifact? Hwir, string? CanonicalHwirSha256,
    StudioCatalogArtifact? Rtl, string? RtlStatus, string? RtlMapping)
{
    public StudioScheduledLineage? Lineage { get; internal init; }
    public StudioRamArchitecture? RamArchitecture { get; internal init; }
    public StudioRamLoopWitness? RamLoop { get; internal init; }
    public StudioCSharpHlsTransactionCompletionV1? RamCompletion { get; internal init; }
    public string? RamRuntimeIdentity { get; internal init; }
    public string? RamRecordSha256 { get; internal init; }
    public string? RankedReportSha256 { get; internal init; }
    public string? RankedSummary { get; internal init; }
    public StudioRamVariantComparisonV1? PinnedRamComparison { get; internal init; }
    public string? RankingLineageSha256 { get; internal init; }
    public string? RamAllocationSha256 { get; internal init; }
    public string? RamLineageSha256 { get; internal init; }
    public string? ScheduledRequestSha256 { get; internal init; }
    public string? ScheduledSnapshotSha256 { get; internal init; }
    public string? RamBirCheckpointSha256 { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<string> RamValidatedLocalCheckpointSha256s { get; internal init; } = [];
    public CSharpHlsVariantPin? RamRetentionLocator { get; internal init; }
    public StudioRamPhysicalPins? RamPhysicalPins { get; internal init; }
    public string? RamFoldedParentReportSha256 { get; internal init; }
    public StudioRamPortMapping? PortMapping { get; internal init; }
    public string? PortScheduleSha256 { get; internal init; }
    public string? ScheduleSha256 { get; internal init; }
    public int? LatencyCycles { get; internal init; }
    public int? InitiationIntervalCycles => Lineage?.InitiationIntervalCycles;

    // Publication identities locate each side. Compiler identities establish the
    // semantic basis and distinguish implementations within that basis.
    public static StudioVariantRelation CompareVariants(StudioCompiledDesign left, StudioCompiledDesign right)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        static bool Same(string? a, string? b) => Digest(a) && Digest(b) &&
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        if (left.PhysicalVariant is not { } a || right.PhysicalVariant is not { } b)
            return new(false, false, false, "Pinned implementation unavailable");
        if (string.IsNullOrWhiteSpace(a.RootId) || a.RootId != left.RootId || b.RootId != right.RootId ||
            a.RootId != b.RootId || !Same(a.SnapshotSha256, b.SnapshotSha256) ||
            !Same(a.SemanticId, b.SemanticId) || !Same(a.BirId, b.BirId))
            return new(false, false, false, "Different or unavailable semantic/BIR identity");
        bool distinct = Digest(a.ArchitectureId) && Digest(b.ArchitectureId) &&
            Digest(a.ScheduleId) && Digest(b.ScheduleId) && Digest(a.HwirSha256) && Digest(b.HwirSha256) &&
            Digest(a.RtlSha256) && Digest(b.RtlSha256) &&
            !Same(a.ArchitectureId, b.ArchitectureId) && !Same(a.ScheduleId, b.ScheduleId) &&
            !Same(a.HwirSha256, b.HwirSha256) && !Same(a.RtlSha256, b.RtlSha256);
        if (!distinct) return new(true, false, false, "Distinct complete implementation identities unavailable");
        // The catalog currently carries no independently admitted target/tool/
        // constraint comparison contract. Equal profile names cannot establish it.
        return new(true, true, false, "PairForReview blocked · target/tool/constraints EvidenceUnavailable");
    }

    // Publication status describes the producer's output. A refused or unrun
    // RTL stage must remain visible even when the HWIR candidate is usable.
    public StudioVariantCompilationOutcome CompilationOutcome => Status switch
    {
        StudioCompiledDesignStatus.StructuralPreview => StudioVariantCompilationOutcome.StructuralPreview,
        StudioCompiledDesignStatus.NeedsContract => StudioVariantCompilationOutcome.NeedsContract,
        StudioCompiledDesignStatus.Refused => StudioVariantCompilationOutcome.Refused,
        StudioCompiledDesignStatus.CandidateHwirPublished when
            RtlStatus == "CandidateOnly" && Rtl is { PinStatus: StudioCatalogArtifactPinStatus.Pinned }
            => StudioVariantCompilationOutcome.HwirAndRtlCandidate,
        StudioCompiledDesignStatus.CandidateHwirPublished => StudioVariantCompilationOutcome.HwirOnly,
        _ => throw new InvalidDataException("Unknown compilation outcome.")
    };

    // Structural quantities are producer declarations. Missing quantities
    // remain absent; no target measurements are derived from these values.
    public static IReadOnlyList<StudioStructuralMetric> CompareStructural(
        StudioCompiledDesign baseline, StudioCompiledDesign candidate)
    {
        List<StudioStructuralMetric> metrics = [];
        if (baseline.PhysicalVariant is null || candidate.PhysicalVariant is null)
            return metrics;
        if (baseline.RamArchitecture is { } a && candidate.RamArchitecture is { } b)
        {
            if (CompiledDesignCatalog.RamComparisonBlocker(baseline, candidate) is not null)
                return metrics;
            metrics.Add(new("Operations", a.Metrics.Operations, b.Metrics.Operations));
            metrics.Add(new("Allocated FU", a.Metrics.SharedUnits, b.Metrics.SharedUnits));
            metrics.Add(new("Registered FU", a.MultiCycleUnits.Count, b.MultiCycleUnits.Count));
            metrics.Add(new("Single-use registered FU", a.MultiCycleUnits.Count(u => u.Uses.Count == 1),
                b.MultiCycleUnits.Count(u => u.Uses.Count == 1)));
            metrics.Add(new("Operand muxes", a.Metrics.OperandMuxes, b.Metrics.OperandMuxes));
            metrics.Add(new("Registers", a.Metrics.Registers, b.Metrics.Registers));
            if (a.Allocation.ChannelCapacity is { } ac && b.Allocation.ChannelCapacity is { } bc)
            {
                metrics.Add(new("Requested ADD channels", ac.Add, bc.Add));
                metrics.Add(new("Requested MUL channels", ac.Mul, bc.Mul));
            }
            if (a.MemorySchedule is { } am && b.MemorySchedule is { } bm)
                metrics.Add(new("Write ports", am.WritePorts, bm.WritePorts));
            if (baseline.RamCompletion is { } at && candidate.RamCompletion is { } bt)
            {
                metrics.Add(new("Minimum enabled edges", at.MinimumCompletionEnabledEdges, bt.MinimumCompletionEnabledEdges));
                metrics.Add(new("Maximum enabled edges", at.MaximumCompletionEnabledEdges, bt.MaximumCompletionEnabledEdges));
            }
        }
        else if (baseline.Lineage is not { } x || candidate.Lineage is not { } y ||
            baseline.RootId != candidate.RootId || baseline.ProfileId != candidate.ProfileId ||
            x.SemanticId != y.SemanticId || x.BirId != y.BirId ||
            !CompareVariants(baseline, candidate).SameSemanticBasis ||
            baseline.ScheduledRequestSha256 is not { Length: 64 } leftRequest || !leftRequest.All(char.IsAsciiHexDigit) ||
            candidate.ScheduledRequestSha256 is not { Length: 64 } rightRequest || !rightRequest.All(char.IsAsciiHexDigit) ||
            string.IsNullOrEmpty(baseline.ScheduledSnapshotSha256) ||
            baseline.ScheduledSnapshotSha256 != candidate.ScheduledSnapshotSha256)
            return metrics;
        if (baseline.LatencyCycles is { } l && candidate.LatencyCycles is { } r)
            metrics.Add(new("Declared latency cycles", l, r));
        if (baseline.InitiationIntervalCycles is { } i && candidate.InitiationIntervalCycles is { } j)
            metrics.Add(new("Declared initiation interval", i, j));
        return metrics.AsReadOnly();
    }

    public StudioPhysicalVariantIdentity? PhysicalVariant
    {
        get
        {
            if (Status != StudioCompiledDesignStatus.CandidateHwirPublished || RootId is null || ProfileId is null ||
                Hwir is not { PinStatus: StudioCatalogArtifactPinStatus.Pinned, RawSha256: { } hwir })
                return null;
            if (RamArchitecture is { } ram && RamRuntimeIdentity is { } runtime &&
                RamRecordSha256 is { Length: 64 } && RamAllocationSha256 is { Length: 64 } &&
                RamLineageSha256 is { Length: 64 })
                return new(RootId, ProfileId, ram.RamBirSha256.ToLowerInvariant(),
                    ram.ArchitectureCheckpointSha256?.ToLowerInvariant(), ScheduleSha256, hwir, Rtl?.RawSha256,
                    ram.RequestSha256, ram.SnapshotSha256, runtime, null, ram.SharedOpcode ?? "dedicated")
                    { HwirCheckpointSha256 = ram.HwirCheckpointSha256?.ToLowerInvariant(),
                      BirCheckpointSha256 = RamBirCheckpointSha256?.ToLowerInvariant(),
                      AllocationSha256 = RamAllocationSha256, LineageSha256 = RamLineageSha256 };
            return Lineage is { } scheduled
                ? new(RootId, ProfileId, scheduled.BirId, scheduled.ArchitectureId, ScheduleSha256,
                    hwir, Rtl?.RawSha256, ScheduledRequestSha256, ScheduledSnapshotSha256, null, scheduled.SemanticId, null)
                : null;
        }
    }
}

// Immutable metadata projection of one already-loaded workspace. Nothing here
// reopens files, grants execution, upgrades evidence or replaces read-at-use.
public sealed class CompiledDesignCatalog
{
    private CompiledDesignCatalog(string projectId, string manifestSha256, string manifestSchema,
        StudioCompiledDesignCatalogKind kind, string graphSnapshotId, string graphTopModuleId,
        string? designIndexSchema, string? coreSnapshotSha256, string? companionSha256,
        StudioCatalogArtifact? designIndexArtifact, StudioCompiledDesignKey? defaultDesign,
        IReadOnlyList<StudioCompiledDesign> designs, IReadOnlyList<StudioCatalogArtifact> publicationArtifacts)
    {
        ProjectId = projectId; ManifestSha256 = manifestSha256; ManifestSchema = manifestSchema;
        Kind = kind; PreviewGraphSnapshotId = graphSnapshotId; PreviewGraphTopModuleId = graphTopModuleId;
        DesignIndexSchema = designIndexSchema; CoreSnapshotSha256 = coreSnapshotSha256;
        CompanionSha256 = companionSha256; DesignIndexArtifact = designIndexArtifact;
        DefaultDesign = defaultDesign; Designs = designs; PublicationArtifacts = publicationArtifacts;
    }

    public string ProjectId { get; }
    public string ManifestSha256 { get; }
    public string ManifestSchema { get; }
    public StudioCompiledDesignCatalogKind Kind { get; }
    // The loaded default graph is a preview, not necessarily an indexed root.
    public string PreviewGraphSnapshotId { get; }
    public string PreviewGraphTopModuleId { get; }
    public string? DesignIndexSchema { get; }
    public string? CoreSnapshotSha256 { get; }
    public string? CompanionSha256 { get; }
    public StudioCatalogArtifact? DesignIndexArtifact { get; }
    public StudioCompiledDesignKey? DefaultDesign { get; }
    public IReadOnlyList<StudioCompiledDesign> Designs { get; }
    // Publication-level inventory only. No implied association with every root.
    public IReadOnlyList<StudioCatalogArtifact> PublicationArtifacts { get; }
    public bool CanAuthorizeExecution => false;
    public const string EvidenceBoundary = "Load-time metadata and byte pins only; no current file, semantic, execution, target or independent qualification claim.";

    public CompiledDesignCatalog BindRamCandidate(string manifest, string rootId,
        StudioCSharpHlsTransitionResultV1 result, StudioRamArchitecture architecture, StudioRamLoopWitness loop,
        string runtimeIdentity, string? birCheckpointSha256 = null, CSharpHlsVariantPin? retentionLocator = null,
        StudioRamPhysicalPins? physicalPins = null, string? recordSha256 = null, string? rankedReportSha256 = null, string? rankedSummary = null,
        StudioRamVariantComparisonV1? pinnedComparison = null, string? approvedRetainedConstraintsSha256 = null,
        StudioRamPortMapping? portMapping = null) =>
        BindRamCandidate(manifest, rootId, result, architecture, loop, runtimeIdentity, birCheckpointSha256,
            retentionLocator, physicalPins, recordSha256, rankedReportSha256, rankedSummary,
            pinnedComparison, approvedRetainedConstraintsSha256, portMapping, null);

    public CompiledDesignCatalog BindRamCandidate(string manifest, string rootId,
        StudioCSharpHlsTransitionResultV1 result, StudioRamArchitecture architecture, StudioRamLoopWitness loop,
        string runtimeIdentity, string? birCheckpointSha256, CSharpHlsVariantPin? retentionLocator,
        StudioRamPhysicalPins? physicalPins, string? recordSha256, string? rankedReportSha256, string? rankedSummary,
        StudioRamVariantComparisonV1? pinnedComparison, string? approvedRetainedConstraintsSha256,
        StudioRamPortMapping? portMapping, string? portScheduleSha256) =>
        BindRamCandidate(manifest, rootId, result, architecture, loop, runtimeIdentity, birCheckpointSha256,
            retentionLocator, physicalPins, recordSha256, rankedReportSha256, rankedSummary,
            pinnedComparison, approvedRetainedConstraintsSha256, portMapping, portScheduleSha256, []);

    public CompiledDesignCatalog BindRamCandidate(string manifest, string rootId,
        StudioCSharpHlsTransitionResultV1 result, StudioRamArchitecture architecture, StudioRamLoopWitness loop,
        string runtimeIdentity, string? birCheckpointSha256, CSharpHlsVariantPin? retentionLocator,
        StudioRamPhysicalPins? physicalPins, string? recordSha256, string? rankedReportSha256, string? rankedSummary,
        StudioRamVariantComparisonV1? pinnedComparison, string? approvedRetainedConstraintsSha256,
        StudioRamPortMapping? portMapping, string? portScheduleSha256, ImmutableArray<string> validatedLocalCheckpointSha256s,
        string? foldedParentReportSha256 = null)
    {
        static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        if (validatedLocalCheckpointSha256s.IsDefault || validatedLocalCheckpointSha256s.Length is not (0 or 1 or 3) ||
            validatedLocalCheckpointSha256s.Any(pin => pin is not { Length: 64 } || !pin.All(char.IsAsciiHexDigitLower)) ||
            !validatedLocalCheckpointSha256s.IsEmpty &&
                (retentionLocator is not null || !Digest(recordSha256) ||
                 !Same(validatedLocalCheckpointSha256s[0], birCheckpointSha256) ||
                 validatedLocalCheckpointSha256s.Length == 3 &&
                    (!Same(validatedLocalCheckpointSha256s[1], architecture.ArchitectureCheckpointSha256) ||
                     !Same(validatedLocalCheckpointSha256s[2], architecture.HwirCheckpointSha256) ||
                     validatedLocalCheckpointSha256s.Distinct(StringComparer.Ordinal).Count() != 3)))
            throw new InvalidDataException("Local RAM checkpoint closure differs from the admitted package.");
        if (portScheduleSha256 is not null &&
            (portScheduleSha256.Length != 64 || !portScheduleSha256.All(char.IsAsciiHexDigitLower) ||
             physicalPins is null || architecture.MemorySchedule is null ||
             portMapping?.ScheduleSha256 is { } mapped && mapped != portScheduleSha256))
            throw new InvalidDataException("RAM port schedule differs from the pinned candidate.");
        bool staged = StudioRamStagedPolicy.Parse(architecture.SharedOpcode) is not null;
        if (foldedParentReportSha256 is not null)
        {
            if (!Digest(foldedParentReportSha256) || !foldedParentReportSha256.All(char.IsAsciiHexDigitLower) ||
                staged || result.Physical is not null || physicalPins is null || !Digest(recordSha256) ||
                architecture.AllocationSchema != "circuitweave.ram-allocation/v1" ||
                architecture.LineageSchema != "circuitweave.ram-architecture-lineage/v1" ||
                architecture.MemorySchedule is not null || rankedReportSha256 is not null || portMapping is not null ||
                portScheduleSha256 is not null || retentionLocator is null && validatedLocalCheckpointSha256s.Length != 3)
                throw new InvalidDataException("A folded parent requires verified v1 publication lineage, report and checkpoint closure.");
        }
        else if (result.Physical != physicalPins || staged != (physicalPins is not null) || staged &&
            (architecture.AllocationSchema != "circuitweave.ram-allocation/v2" ||
             architecture.LineageSchema != "circuitweave.ram-architecture-lineage/v2"))
            throw new InvalidDataException("The staged catalog entry requires its exact v2 allocation and lineage.");
        if (physicalPins is not null &&
            (!Same(physicalPins.BirSha256, architecture.RamBirSha256) ||
             !Same(physicalPins.BirCheckpointSha256, birCheckpointSha256) ||
             !Same(physicalPins.ArchitectureCheckpointSha256, architecture.ArchitectureCheckpointSha256) ||
             !Same(physicalPins.HwirCheckpointSha256, architecture.HwirCheckpointSha256) ||
             !Same(physicalPins.HwirSha256, architecture.HwirSha256) ||
             physicalPins.Selection != (architecture.SharedOpcode ?? "dedicated")))
            throw new InvalidDataException("Physical plan differs from the catalog candidate.");
        if (portMapping is not null && (physicalPins is null || recordSha256 is null ||
            portMapping.SelectionId != physicalPins.Selection ||
            !Same(portMapping.ArchitectureCheckpointSha256, physicalPins.ArchitectureCheckpointSha256) ||
            !Same(portMapping.HwirCheckpointSha256, physicalPins.HwirCheckpointSha256) ||
            !Same(portMapping.HwirSha256, physicalPins.HwirSha256)))
            throw new InvalidDataException("Port mapping differs from the pinned catalog candidate.");
        if (approvedRetainedConstraintsSha256 is not null &&
            (rankedReportSha256 is not null || pinnedComparison is null || recordSha256 is null))
            throw new InvalidDataException("Retained comparison requires its approved record pin.");
        if (pinnedComparison is { } comparison &&
            (rankedReportSha256 is null && approvedRetainedConstraintsSha256 is null || physicalPins is null ||
             comparison.Schema != StudioRamVariantComparisonReaderV1.Schema ||
             comparison.Status != "CandidateOnly" || comparison.TargetMeasurements != "EvidenceUnavailable" ||
             comparison.RequestSha256 != architecture.RequestSha256 || comparison.SnapshotSha256 != architecture.SnapshotSha256 ||
             comparison.BirSha256 != architecture.RamBirSha256 || comparison.Rows.IsDefault || comparison.Rows.Length != 1 ||
             comparison.Rows[0] is not { } row || row.Selection != physicalPins.Selection ||
             row.ArchitectureCheckpointSha256 != physicalPins.ArchitectureCheckpointSha256 ||
             row.HwirCheckpointSha256 != physicalPins.HwirCheckpointSha256 || row.HwirSha256 != physicalPins.HwirSha256 ||
             row.ScheduleSha256 != result.ScheduleSha256 || row.RtlSha256 != result.RtlSha256 ||
             row.TargetEvidenceId is not null || !Digest(row.ConstraintsSha256) ||
             approvedRetainedConstraintsSha256 is not null && row.ConstraintsSha256 != approvedRetainedConstraintsSha256 ||
             !row.ConstraintsSha256.All(char.IsAsciiHexDigitLower)))
            throw new InvalidDataException("Pinned comparison differs from the admitted RAM candidate.");
        if (recordSha256 is not null && !Digest(recordSha256) ||
            string.IsNullOrWhiteSpace(runtimeIdentity) || !Digest(architecture.RequestSha256) ||
            !Digest(architecture.SnapshotSha256) || !Digest(architecture.RamBirSha256) ||
            !Same(manifest, ManifestSha256) || !Same(CoreSnapshotSha256, result.CoreSnapshotSha256) ||
            !Same(architecture.RequestSha256, result.RequestSha256) || !Same(loop.RequestSha256, result.RequestSha256) ||
            !Same(architecture.SnapshotSha256, result.CoreSnapshotSha256) || !Same(loop.SnapshotSha256, result.CoreSnapshotSha256) ||
            !Same(architecture.RtlSha256, result.RtlSha256) || !Same(loop.RtlSha256, result.RtlSha256) ||
            birCheckpointSha256 is not null && (!Digest(birCheckpointSha256) ||
                Same(birCheckpointSha256, architecture.ArchitectureCheckpointSha256) ||
                Same(birCheckpointSha256, architecture.HwirCheckpointSha256)) ||
            result.Profile != StudioCSharpHlsTransitionProfile.TransactionFsm ||
            result.EvidenceStatus != StudioCSharpHlsTransitionEvidenceStatus.ProvenancePinsMatched ||
            result.PublicationStatus != StudioCSharpHlsTransitionPublicationStatus.CandidateOnly ||
            !Same(architecture.Metrics.HwirSha256, result.HwirSha256) ||
            !Same(architecture.Metrics.BirSha256, architecture.RamBirSha256) ||
            !Same(architecture.Allocation.BirSha256, architecture.RamBirSha256) ||
            architecture.Metrics.SharedOpcode != architecture.SharedOpcode ||
            architecture.Allocation.Opcode != architecture.SharedOpcode ||
            result.TransactionCompletion is not { } completion ||
            loop.MaximumEnabledEdges != completion.MaximumCompletionEnabledEdges ||
            Designs is not [var design] || design.Key != DefaultDesign || design.RootId != rootId ||
            (design.ProfileId is not null && design.ProfileId != architecture.Profile) ||
            design.Status != StudioCompiledDesignStatus.CandidateHwirPublished ||
            design.Hwir is not { PinStatus: StudioCatalogArtifactPinStatus.Pinned } hwir ||
            !Same(hwir.RawSha256, result.HwirSha256) || !Same(architecture.HwirSha256, result.HwirSha256) ||
            !Same(loop.HwirSha256, result.HwirSha256) || !Same(architecture.RamBirSha256, loop.BirSha256) ||
            !Same(design.Rtl?.RawSha256, result.RtlSha256))
            throw new InvalidDataException("RAM candidate differs from the loaded design catalog.");
        string PinnedProvenance(string id) =>
            PublicationArtifacts.SingleOrDefault(a => a.ArtifactId == id) is
                { Kind: StudioArtifactKind.CandidateRunProvenance, PinStatus: StudioCatalogArtifactPinStatus.Pinned,
                    RawSha256: { } sha } ? sha : throw new InvalidDataException("Missing RAM publication pin for " + id);
        _ = PinnedProvenance("ram-loop-bound");
        if (PublicationArtifacts.Any(a => a.ArtifactId == "ram-ranking-lineage") != (rankedReportSha256 is not null) ||
            rankedReportSha256 is not null && (!staged || !Digest(rankedReportSha256) || recordSha256 is null))
            throw new InvalidDataException("Ranking provenance requires the matching staged catalog record and report pin.");
        return new(ProjectId, ManifestSha256, ManifestSchema, Kind, PreviewGraphSnapshotId, PreviewGraphTopModuleId,
            DesignIndexSchema, CoreSnapshotSha256, CompanionSha256, DesignIndexArtifact, DefaultDesign,
            Array.AsReadOnly(new[] { design with { ProfileId = architecture.Profile, RamArchitecture = architecture,
                RamLoop = loop, RamCompletion = completion, RamRuntimeIdentity = runtimeIdentity,
                RamBirCheckpointSha256 = birCheckpointSha256, RamRetentionLocator = retentionLocator,
                RamValidatedLocalCheckpointSha256s = validatedLocalCheckpointSha256s,
                RamRecordSha256 = recordSha256, RamPhysicalPins = physicalPins, ScheduleSha256 = result.ScheduleSha256,
                RamFoldedParentReportSha256 = foldedParentReportSha256,
                PortMapping = portMapping,
                PortScheduleSha256 = portScheduleSha256 ?? portMapping?.ScheduleSha256,
                RankedReportSha256 = rankedReportSha256, RankedSummary = rankedSummary,
                PinnedRamComparison = pinnedComparison,
                RankingLineageSha256 = rankedReportSha256 is null ? null : PinnedProvenance("ram-ranking-lineage"),
                RamAllocationSha256 = PinnedProvenance("ram-allocation"), RamLineageSha256 = PinnedProvenance("ram-architecture-lineage") } }),
            PublicationArtifacts);
    }

    // Producer allocation and schedule projections only. Values are structural
    // enabled-edge witnesses, never measured throughput or mapped area.
    public static IEnumerable<string> DescribeRamPlan(StudioCompiledDesign design)
    {
        if (design.RamArchitecture is not { } ram || design.RamRecordSha256 is null)
        {
            yield return "Allocation plan · EvidenceUnavailable";
            yield break;
        }
        foreach (StudioRamSharedUnit unit in ram.Allocation.Units)
        {
            yield return $"FU {unit.Id} · {unit.Opcode} · {unit.Width} bits · signed {unit.Signed}";
            foreach (StudioRamUnitUse use in unit.Uses)
                yield return $"{use.OriginalNode} → {unit.Id} → {use.Result} · phase {use.Phase} · {use.Left}, {use.Right} · " +
                    (unit is { Timing: not null, Uses.Count: 1 } ? "single registered use · direct operands" :
                        $"mux {use.LeftMux ?? "fallback"}, {use.RightMux ?? "fallback"}") +
                    (use.ReadyAfter is { } predecessor ? $" · issue +{use.IssueOffset} after reads · ready after {predecessor}" : "");
        }
        foreach (StudioRamMultiCycleUnit lane in ram.MultiCycleUnits)
            foreach (StudioRamMultiCycleUse window in lane.Uses)
                yield return $"{window.Result} → {lane.ResultRegister} · launch {window.Launch} · " +
                    (lane.Timing.ResultLatency == 2 ? $"issue {window.Low} · capture {window.High}" :
                        $"low {window.Low} · high {window.High}") + $" · commit {window.Commit}";
        if (ram.Allocation.UnitReservations is not { } reservations)
            yield return "FU reservations · EvidenceUnavailable";
        else foreach (StudioRamUnitReservation row in reservations)
            yield return $"{row.UnitId} · latency {row.Timing.ResultLatency} · occupancy {row.Timing.Occupancy} · II {row.Timing.IssueInterval} · capacity {row.Capacity} · issue gap {row.StructuralMinimumIntraTransactionIssueGapEnabledEdges?.ToString() ?? "Unknown"} enabled edges";
        if (ram.MemorySchedule is not { } memory)
            yield return "Memory schedule · EvidenceUnavailable";
        else
        {
            yield return $"Memory · {memory.WritePorts} write ports";
            foreach (StudioRamScheduledAccess access in memory.Accesses)
                yield return $"Bank {access.Bank} · {access.Region} · phase {access.Phase} · order {access.Order} · cycle {access.Cycle} · lane {access.Lane} · {access.Address} · {access.Data} · v{access.InputVersion} → {access.OutputVersion?.ToString() ?? "—"} · guard {access.Guard ?? "none"}";
            foreach (StudioRamMemoryDependency dependency in memory.Dependencies)
                yield return $"Access {dependency.From} → {dependency.To} · hazard {dependency.Hazard} · across iteration {dependency.AcrossIteration}";
        }
        if (design.RamLoop?.Induction is { } induction)
            yield return $"Induction · start {induction.Start} · stride {induction.Stride} · range [{induction.LowerInclusive}, {induction.ExclusiveExtent})";
        if (design.RamLoop is { } loop)
            yield return $"Loop witness · maximum {loop.MaximumIterations} iterations · {loop.MaximumEnabledEdges} enabled edges · {loop.CompareNode} → {loop.IncrementNode}";
    }
    public static bool CanCompareRam(StudioCompiledDesign left, StudioCompiledDesign right) =>
        RamComparisonBlocker(left, right) is null;

    public static bool SameTransactionInterface(StudioCSharpHlsTransactionCompletionV1? first,
        StudioCSharpHlsTransactionCompletionV1? second) =>
        first is not null && second is not null && first.Schema == second.Schema && first.Kind == second.Kind &&
        first.ClockDomain == second.ClockDomain && first.StartPolicy == second.StartPolicy &&
        first.CompletionSignal == second.CompletionSignal && first.EnableSignal == second.EnableSignal &&
        first.StallSemantics == second.StallSemantics;

    // A shared BIR alone does not establish equal initial storage or an equivalent input contract.
    public static string? RamComparisonBlocker(StudioCompiledDesign left, StudioCompiledDesign right)
    {
        if (left.PhysicalVariant is not { } a || right.PhysicalVariant is not { } b ||
            left.RamArchitecture is null || right.RamArchitecture is null)
            return "missing pinned RAM candidate";
        if (a.RootId != b.RootId) return "different root";
        if (a.ProfileId != b.ProfileId) return "different profile";
        if (a.BirId != b.BirId) return "different BIR";
        if (left.PinnedRamComparison is not null || right.PinnedRamComparison is not null)
        {
            if (left.PinnedRamComparison is not { Rows: [var leftRow] } ||
                right.PinnedRamComparison is not { Rows: [var rightRow] } ||
                !IsConstraintsPin(leftRow?.ConstraintsSha256) || !IsConstraintsPin(rightRow?.ConstraintsSha256))
                return "RAM search constraints unavailable on one or both candidates";
            if (leftRow!.ConstraintsSha256 != rightRow!.ConstraintsSha256)
                return "different RAM search constraints";
        }
        if (!string.Equals(a.SnapshotSha256, b.SnapshotSha256, StringComparison.OrdinalIgnoreCase))
            return "different snapshot";
        if (!string.Equals(a.RequestSha256, b.RequestSha256, StringComparison.OrdinalIgnoreCase))
            return "same BIR, different request without input equivalence evidence";
        if (!SameTransactionInterface(left.RamCompletion, right.RamCompletion))
            return "different transaction interface or timing contract";
        // Physical edge bounds may differ for the same bounded-variable transaction.
        if (!left.RamArchitecture.Allocation.Banks.SequenceEqual(right.RamArchitecture.Allocation.Banks))
            return "different RAM bank layout";
        return a.RuntimeIdentity == b.RuntimeIdentity ? null : "different runtime or toolchain";

        static bool IsConstraintsPin(string? pin) => pin is { Length: 64 } && pin.All(char.IsAsciiHexDigitLower);
    }

    public StudioCompiledDesign? Find(StudioCompiledDesignKey key) =>
        key.ProjectId == ProjectId && key.ManifestSha256 == ManifestSha256
            ? Designs.SingleOrDefault(d => d.Key == key) : null;

    // Project the loader's accepted data, not a new import route. The nullable
    // result preserves legacy sessions whose original manifest bytes are absent.
    public static CompiledDesignCatalog? Project(StudioWorkspaceSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Digest(session.ProjectManifestSha256)) return null;
        string manifestSha = session.ProjectManifestSha256!.ToLowerInvariant();
        StudioProjectManifest manifest = session.Project;
        if (string.IsNullOrWhiteSpace(manifest.ProjectId))
            throw new InvalidDataException("Catalog publication identity is missing.");

        Dictionary<string, StudioArtifactReference> manifestRows = UniqueById(manifest.Artifacts, a => a.Id);
        Dictionary<string, StudioArtifactInspection> inspected = UniqueById(session.Artifacts, a => a.Artifact.Id);
        Dictionary<string, StudioCatalogArtifact> artifacts = new Dictionary<string, StudioCatalogArtifact>(StringComparer.Ordinal);
        foreach (StudioArtifactReference? row in manifestRows.Values)
        {
            StudioCatalogArtifactPinStatus status = StudioCatalogArtifactPinStatus.Unavailable;
            string? sha = null;
            long? size = null;
            if (inspected.TryGetValue(row.Id, out StudioArtifactInspection? item) && item.Artifact == row)
            {
                status = StudioCatalogArtifactPinStatus.Unpinned;
                if (item.HasDeclaredDigest && Digest(row.Sha256) && Digest(item.ActualSha256) &&
                    row.ByteLength is >= 0 && row.ByteLength == item.ActualSize &&
                    string.Equals(row.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase))
                {
                    status = StudioCatalogArtifactPinStatus.Pinned;
                    sha = item.ActualSha256.ToLowerInvariant();
                    size = item.ActualSize;
                }
            }
            artifacts.Add(row.Id, new(row.Id, row.Kind, status, sha, size, row.MediaType));
        }
        ReadOnlyCollection<StudioCatalogArtifact> inventory = Array.AsReadOnly(artifacts.Values.OrderBy(a => a.ArtifactId, StringComparer.Ordinal).ToArray());
        List<StudioCompiledDesign> designs = new List<StudioCompiledDesign>();
        StudioCompiledDesignKey Key(string id) => new(manifest.ProjectId, manifestSha, id);
        StudioCompiledDesignKey? defaultKey = null;
        StudioCatalogArtifact? indexPin = null;
        StudioCompiledDesignCatalogKind kind;
        StudioCSharpHlsDesignIndex? index = session.CSharpHlsDesignIndex;
        if (index is not null)
        {
            kind = StudioCompiledDesignCatalogKind.CSharpHlsDesignIndex;
            if (index.Schema is not (CSharpHlsDesignIndexReader.SchemaV2 or CSharpHlsDesignIndexReader.SchemaV3) ||
                !Digest(index.SnapshotSha256) || !Digest(index.CompanionSha256) ||
                index.Roots is not { Count: >= 1 and <= 60 } ||
                index.Roots.Select(r => r.RootId).Distinct(StringComparer.Ordinal).Count() != index.Roots.Count)
                throw new InvalidDataException("Catalog design index identity is invalid.");
            indexPin = RequiredArtifact(artifacts, CSharpHlsDesignIndexReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance);
            bool packed = artifacts.ContainsKey("packed-transition");
            if (packed)
            {
                StudioCatalogArtifact companion = RequiredArtifact(artifacts, "packed-transition", StudioArtifactKind.CandidateRunProvenance);
                StudioCatalogArtifact provenance = RequiredArtifact(artifacts, "transition-provenance", StudioArtifactKind.CandidateRunProvenance);
                if (indexPin.PinStatus != StudioCatalogArtifactPinStatus.Pinned ||
                    companion.PinStatus != StudioCatalogArtifactPinStatus.Pinned ||
                    provenance.PinStatus != StudioCatalogArtifactPinStatus.Pinned ||
                    !string.Equals(companion.RawSha256, index.CompanionSha256, StringComparison.OrdinalIgnoreCase) ||
                    index.Roots is not [var packedRoot] || packedRoot.HwirArtifactId != "transition-design" ||
                    packedRoot.RootId != index.DefaultRootId ||
                    packedRoot.RtlArtifactId is not (null or "transition-rtl"))
                    throw new InvalidDataException("Packed publication artifacts contradict the pinned design index.");
            }
            foreach (StudioCSharpHlsRoot root in index.Roots)
            {
                StudioCompiledDesignStatus status = root.Status switch
                {
                    "CandidateHwirPublished" => StudioCompiledDesignStatus.CandidateHwirPublished,
                    "NeedsContract" => StudioCompiledDesignStatus.NeedsContract,
                    "Refused" => StudioCompiledDesignStatus.Refused,
                    _ => throw new InvalidDataException("Unknown indexed design status.")
                };
                if (string.IsNullOrWhiteSpace(root.RootId) ||
                    root.RtlStatus is not ("CandidateOnly" or "NotRun" or "Refused") ||
                    (status == StudioCompiledDesignStatus.CandidateHwirPublished) != (root.HwirArtifactId is not null) ||
                    (root.RtlStatus == "CandidateOnly") != (root.RtlArtifactId is not null))
                    throw new InvalidDataException("Indexed design artifact roles contradict status.");
                StudioCatalogArtifact? hwir = BindRoot(artifacts, root.HwirArtifactId, root.HwirSha256, StudioArtifactKind.HardwareIr);
                StudioCatalogArtifact? rtl = BindRoot(artifacts, root.RtlArtifactId, root.RtlSha256, StudioArtifactKind.SystemVerilog);
                // Without a manifest-pinned index, the association is not a
                // manifest-bound claim even if an individual artifact is pinned.
                if (indexPin.PinStatus != StudioCatalogArtifactPinStatus.Pinned)
                {
                    hwir = WithoutPin(hwir);
                    rtl = WithoutPin(rtl);
                }
                // Root ModuleName is producer metadata; TopModuleId and profile
                // are not inferred from filenames, a preview, or naming conventions.
                string? top = root.HwirArtifactId is not null &&
                    (root.HwirArtifactId == manifest.DefaultGraphArtifactId ||
                     manifest.DefaultGraphArtifactId is null && root.RootId == index.DefaultRootId)
                    ? session.Graph.TopModuleId : null;
                StudioCSharpHlsTransitionResultV1? scheduled = session.ScheduledCandidate;
                if (scheduled is not null && (index.Roots.Count != 1 || hwir?.RawSha256 != scheduled.HwirSha256 ||
                    rtl?.RawSha256 != scheduled.RtlSha256 || !artifacts.TryGetValue("retained-schedule", out StudioCatalogArtifact? retained) ||
                    retained.RawSha256 != scheduled.ScheduleSha256))
                    throw new InvalidDataException("Scheduled catalog pins no longer match the loaded candidate.");
                designs.Add(new(Key(root.RootId), root.RootId, root.ModuleName, top,
                    scheduled is not null ? "hwp-clocked-fixed-pipeline-v1" :
                        packed ? "hwp-packed-transition-v1" : null, status,
                    hwir, NormalizeOptionalDigest(root.CanonicalHwirSha256), rtl, root.RtlStatus, root.RtlMapping)
                    { Lineage = scheduled?.Lineage, ScheduleSha256 = scheduled?.ScheduleSha256, LatencyCycles = scheduled?.LatencyCycles,
                      ScheduledRequestSha256 = scheduled?.RequestSha256, ScheduledSnapshotSha256 = scheduled?.CoreSnapshotSha256 });
            }
            StudioCompiledDesign? selected = designs.SingleOrDefault(d => d.Key.DesignId == index.DefaultRootId);
            if (selected is null || selected.Status != StudioCompiledDesignStatus.CandidateHwirPublished)
                throw new InvalidDataException("Catalog indexed default is absent or not published.");
            defaultKey = selected.Key;
        }
        else if (manifest.DefaultGraphArtifactId is { } id)
        {
            kind = StudioCompiledDesignCatalogKind.ManifestDefault;
            defaultKey = Key(id);
            // Existing default graph only. No guessed root/profile, no first RTL,
            // no recognition of transition publications from artifact filenames.
            designs.Add(new(defaultKey, null, null, session.Graph.TopModuleId, null,
                StudioCompiledDesignStatus.StructuralPreview,
                RequiredArtifact(artifacts, id, StudioArtifactKind.HardwareIr), null, null, null, null));
        }
        else
        {
            kind = StudioCompiledDesignCatalogKind.SourceOnly;
        }
        return new(manifest.ProjectId, manifestSha, manifest.SchemaVersion, kind,
            session.Graph.SnapshotId, session.Graph.TopModuleId, index?.Schema,
            NormalizeOptionalDigest(index?.SnapshotSha256), NormalizeOptionalDigest(index?.CompanionSha256),
            indexPin, defaultKey, designs.AsReadOnly(), inventory);
    }

    private static Dictionary<string, T> UniqueById<T>(IEnumerable<T> rows, Func<T, string> key)
    {
        Dictionary<string, T> result = new Dictionary<string, T>(StringComparer.Ordinal);
        foreach (T? row in rows)
            if (!result.TryAdd(key(row), row))
                throw new InvalidDataException("Duplicate artifact ID in catalog input.");
        return result;
    }

    private static StudioCatalogArtifact RequiredArtifact(Dictionary<string, StudioCatalogArtifact> rows,
        string id, StudioArtifactKind kind) =>
        rows.TryGetValue(id, out StudioCatalogArtifact? row) && row.Kind == kind ? row
            : throw new InvalidDataException("Catalog artifact identity or role is absent.");

    private static StudioCatalogArtifact? BindRoot(Dictionary<string, StudioCatalogArtifact> rows,
        string? id, string? sha, StudioArtifactKind kind)
    {
        if (id is null)
        {
            if (sha is not null) throw new InvalidDataException("Catalog root has digest without artifact ID.");
            return null;
        }
        if (!Digest(sha)) throw new InvalidDataException("Catalog root artifact digest is missing.");
        StudioCatalogArtifact row = RequiredArtifact(rows, id, kind);
        if (row.PinStatus == StudioCatalogArtifactPinStatus.Pinned &&
            !string.Equals(row.RawSha256, sha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Catalog root and manifest artifact digest differ.");
        return row;
    }
    private static StudioCatalogArtifact? WithoutPin(StudioCatalogArtifact? row) =>
        row is { PinStatus: StudioCatalogArtifactPinStatus.Pinned }
            ? row with { PinStatus = StudioCatalogArtifactPinStatus.Unpinned, RawSha256 = null, ByteLength = null } : row;
    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string? NormalizeOptionalDigest(string? value) => Digest(value) ? value!.ToLowerInvariant() : null;
}
