using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.Integration;

/// <summary>Read-only snapshot of a published compiler bundle; no RTL equivalence claim.</summary>
public sealed record StudioWorkspaceSession(
    string ProjectPath,
    StudioProjectManifest Project,
    StudioGraphSnapshot Graph,
    IReadOnlyList<StudioArtifactInspection> Artifacts,
    StudioImportedSourceMap? SourceMap,
    StudioSignalCatalog? Signals,
    string? RtlText,
    string? RtlArtifactPath,
    IReadOnlyList<string> Diagnostics,
    StudioPublishedBuildState? BuildState = null,
    StudioVcdTimeline? Timeline = null,
    IReadOnlyList<StudioRetireTraceDocument>? RetireTraces = null,
    IReadOnlyList<StudioMlirPreview>? MlirPreviews = null,
    StudioSourceInventory? SourceInventory = null,
    StudioBridgeProvenance? BridgeProvenance = null,
    IReadOnlyDictionary<string, string>? CapturedSourceTexts = null,
    IReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>>? SourceDependencies = null,
    StudioSchedulerCallProvenance? SchedulerCallProvenance = null,
    StudioSemanticReplaySummary? SemanticReplay = null,
    StudioCsrCandidateRunReceipt? CsrCandidateRunReceipt = null,
    IReadOnlyList<StudioRtlPreview>? RtlPreviews = null,
    StudioCsrCandidateRunHwir? CsrCandidateRunHwir = null,
    StudioVectorPodCsrReceiptSummary? VectorPodCsrReceipts = null,
    StudioImmediateDispatchReceipt? ImmediateDispatchReceipt = null,
    StudioLegacyVectorPodCsrReceiptSummary? LegacyVectorPodCsrReceipts = null,
    StudioSchedulerRunEvidenceReceipt? SchedulerRunEvidenceReceipt = null,
    StudioSmtRankTailReceiptSummary? SmtRankTailReceipts = null,
    StudioSchedulerCycleCounterReceipt? SchedulerCycleCounterReceipt = null,
    StudioStageflowCsrSemanticsReceipt? StageflowCsrSemanticsReceipt = null,
    StudioSmtRankCollectedCrosscheck? SmtRankCollectedCrosscheck = null,
    StudioCsrStorageEventCrosscheck? CsrStorageEventCrosscheck = null,
    StudioMemoryLogicalEventCandidate? MemoryLogicalEventCandidate = null,
    StudioPipelineMemoryStepReceipts? PipelineMemoryStepReceipts = null,
    StudioAssistRankedCandidateChain? AssistRankedCandidateChain = null,
    StudioAssistReservationSummary? AssistReservation = null,
    StudioAssistAttemptChainSummary? AssistAttemptChain = null,
    StudioStageBLaneSummary? StageBLane = null,
    StudioSmtAssistRankReachabilitySummary? SmtAssistRankReachability = null,
    IReadOnlyList<StudioFormalRunCandidate>? FormalRunCandidates = null,
    StudioRtlMappingCandidateSet? RtlMappingCandidates = null,
    StudioConsumedDecodedBundleSlotsSummary? ConsumedDecodedBundleSlots = null,
    StudioPageFaultDeliveryRtlReceipt? PageFaultDeliveryRtlReceipt = null,
    StudioStageAwareFaultWinnerRtlReceipt? StageAwareFaultWinnerRtlReceipt = null,
    StudioTrapEntryRetireRtlReceipt? TrapEntryRetireRtlReceipt = null,
    StudioSchedulerTdmPhaseReceipt? SchedulerTdmPhaseReceipt = null,
    StudioVectorSegmentReadRtlReceipt? VectorSegmentReadRtlReceipt = null,
    StudioSchedulerTdmLegacyRankReceipt? SchedulerTdmLegacyRankReceipt = null,
    StudioSmtLegalityGuardPlaneCrosscheck? SmtLegalityGuardPlaneCrosscheck = null,
    StudioPageFaultComposedRtlReceipt? PageFaultComposedRtlReceipt = null,
    StudioSmtDuplicateRetryCrosscheck? SmtDuplicateRetryCrosscheck = null,
    StudioSmtNominationRepeatCandidate? SmtNominationRepeatCandidate = null,
    StudioTypedSlotFactsRunReceipt? TypedSlotFactsRunReceipt = null,
    IReadOnlyList<StudioPhysicalReportPreview>? PhysicalReportPreviews = null,
    IReadOnlyList<StudioYosysNetlistPreview>? YosysNetlistPreviews = null,
    StudioCSharpHlsDesignIndex? CSharpHlsDesignIndex = null,
    string? ProjectManifestSha256 = null,
    StudioCSharpHlsProducerReceipt? CSharpHlsProducerReceipt = null,
    StudioSyntheticAluExperiment? SyntheticAluExperiment = null)
{
    /// <summary>
    /// Whether every admitted artifact was pinned by the publication manifest. This describes
    /// load-time byte identity only; it does not establish a common generation or current file state.
    /// </summary>
    public StudioArtifactSetCoherence ArtifactSetCoherence =>
        StudioArtifactSetCoherenceProjector.Project(Artifacts);

    /// <summary>Root selected from the admitted Core design index; selection does not add target or physical constraints.</summary>
    public string? SelectedCSharpHlsRootId { get; init; }
    internal StudioWorkspaceLoader.Admission? LoadedPublication { get; init; }
    internal CSharpHlsRootSelection.View? SelectedView { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SelectedHwirOutputNodeId =>
        CSharpHlsRootSelection.IsSelectedView(this) ? SelectedView!.OutputNodeId : null;
    public StudioCSharpHlsTransitionResultV1? ScheduledCandidate { get; internal init; }

    /// <summary>Captured policy documents awaiting independently supplied execution pins.</summary>
    public StudioAppliedRunPublication? AppliedRunPublication { get; internal init; }

    /// <summary>Optional channel declarations awaiting an independent sequential-intent pin.</summary>
    public StudioChannelIntentPublication? ChannelIntentPublication { get; internal init; }

    /// <summary>One immutable catalog per loaded publication; selection views retain the same catalog.</summary>
    public CompiledDesignCatalog? DesignCatalog { get; init; }
}

public enum StudioArtifactSetCoherence
{
    Unavailable,
    Pinned
}

public static class StudioArtifactSetCoherenceProjector
{
    public static StudioArtifactSetCoherence Project(IReadOnlyList<StudioArtifactInspection>? artifacts)
    {
        if (artifacts is null || artifacts.Count == 0 || artifacts.Any(item =>
                !item.HasDeclaredDigest || item.Artifact.Sha256 is not { Length: 64 } digest ||
                !digest.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F') ||
                item.Artifact.ByteLength is null || item.ActualSize < 0 || item.Artifact.ByteLength != item.ActualSize ||
                !string.Equals(item.Artifact.Sha256, item.ActualSha256, StringComparison.OrdinalIgnoreCase)))
            return StudioArtifactSetCoherence.Unavailable;
        return StudioArtifactSetCoherence.Pinned;
    }
}
/// <summary>Observed source metadata only; the report is not an attested build or hardware proof.</summary>
public sealed record StudioSemanticReplaySummary(string ReportSha256, int Types, int Members, int Dependencies, bool ProvidesDependencies = false);
public sealed record StudioSchedulerCallSource(string Path, string Sha256, string Symbol, string Role);
public sealed record StudioSchedulerCallProvenance(string BaseCommit, string HwirSha256, IReadOnlyList<StudioSchedulerCallSource> Sources, bool CanonicalHwirDigestMatched = false);

public sealed record StudioObservedDependency(string Kind, string Target, string Assembly, string File, int Line, int Column);

public sealed record StudioMlirPreview(string ArtifactId, string AbsolutePath, string Sha256, bool HasDeclaredDigest, long Size,
    string? Text, string? UnavailableReason);

/// <summary>Separate receipt-bound run-HWIR structural projection; it is not equivalent to the published preview.</summary>
public sealed record StudioCsrCandidateRunHwir(string ArtifactId, string Sha256,
    StudioGraphSnapshot Graph, bool TopModuleMatchesPublishedPreview);

/// <summary>Bounded text view of one already captured SystemVerilog artifact; it is never compiled or executed.</summary>
public sealed record StudioRtlPreview(string ArtifactId, string AbsolutePath, string Sha256,
    bool HasDeclaredDigest, long Size, string? Text, string? UnavailableReason);

/// <summary>Captured report text for inspection only; never a physical admission or metric source.</summary>
public sealed record StudioPhysicalReportPreview(string ArtifactId, string Sha256, long Size,
    string? Text, string? UnavailableReason);

public sealed record StudioArtifactInspection(
    StudioArtifactReference Artifact, string AbsolutePath, string ActualSha256,
    bool HasDeclaredDigest, long ActualSize);

/// <summary>A selected published waveform bound to one inspected project snapshot; not execution or verification authority.</summary>
public sealed record StudioWaveformArtifactSelection(
    string ProjectPath, string ProjectId, StudioArtifactReference Artifact,
    string AbsolutePath, string ActualSha256, long ActualSize)
{
    public static StudioWaveformArtifactSelection Capture(
        StudioWorkspaceSession workspace, StudioArtifactInspection inspection)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(inspection);
        if (inspection.Artifact.Kind is not (StudioArtifactKind.VcdWaveform or StudioArtifactKind.FstWaveform) ||
            !workspace.Artifacts.Contains(inspection) ||
            !Path.IsPathFullyQualified(inspection.AbsolutePath) ||
            !IsSha256(inspection.ActualSha256) || inspection.ActualSize <= 0)
            throw new InvalidDataException("Waveform selection is not an inspected VCD/FST artifact in this project snapshot.");
        return new(workspace.ProjectPath, workspace.Project.ProjectId, inspection.Artifact,
            inspection.AbsolutePath, inspection.ActualSha256.ToLowerInvariant(), inspection.ActualSize);
    }

    public bool IsCurrent(StudioWorkspaceSession? workspace)
    {
        if (workspace is null || workspace.Project.ProjectId != ProjectId ||
            !SamePath(workspace.ProjectPath, ProjectPath))
            return false;
        return workspace.Artifacts.Any(current => current.Artifact == Artifact &&
            SamePath(current.AbsolutePath, AbsolutePath) && current.ActualSize == ActualSize &&
            string.Equals(current.ActualSha256, ActualSha256, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Indexes only the exact bytes captured when this project was loaded.</summary>
    public async Task<PinnedVcdIndex> CaptureVcdIndexAsync(StudioWorkspaceSession? workspace,
        CancellationToken cancellationToken = default)
    {
        if (!IsCurrent(workspace) || Artifact.Kind != StudioArtifactKind.VcdWaveform)
            throw new InvalidDataException("STALE: select a VCD from the current project snapshot.");
        return await PinnedVcdSummary.CaptureAsync(AbsolutePath, ActualSha256, cancellationToken)
            .ConfigureAwait(false);
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        { return false; }
    }
}

public sealed record StudioImportedSourceMap(
    string SchemaVersion, string SnapshotId, string Completeness,
    IReadOnlyList<StudioImportedSourceMapping> Mappings);

public sealed record StudioImportedSourceMapping(
    string GraphNodeId, StudioSourceLocation Source,
    string Assembly, string SourceIdentityDigest, string Role,
    string? HwirNodeId = null, string? RtlSignal = null);

/// <summary>Source-only, unqualified observations; never HWIR instances or proof.</summary>
public sealed record StudioSourceInventory(string Project, string Configuration, string SemanticReportSha256,
    IReadOnlyList<StudioSourceInventorySymbol> Symbols, int? ProducerCheckedFiles = null, string? SourceCaptureSha256 = null,
    IReadOnlyList<StudioCapturedSourceFile>? CapturedSourceFiles = null, string? ProducerRootProjectStatus = null,
    int? ProducerCheckedImports = null, string? ImportInventorySha256 = null,
    int? ProducerCheckedImportProjects = null, int? ProducerImportFileOccurrences = null,
    IReadOnlyList<StudioGeneratedSourceFile>? GeneratedSourceFiles = null,
    StudioGeneratedSourceProvenance? GeneratedSourceProvenance = null,
    StudioBridgeModelInventory? BridgeModelInventory = null,
    string? ProducerMetadataReferenceMode = null, int? ProducerMetadataReferenceCount = null,
    StudioSourceReachabilitySummary? SourceReachability = null,
    string? ProducerAdmissionDisposition = null, bool IsLocalDraft = false);
public sealed record StudioSourceReachabilitySummary(string ReportSha256, string RootAssembly, string RootSymbol, int TypeCount, bool ProducerCheckedEdges = false);
public sealed record StudioSourceReachability(int Depth, string? ParentAssembly, string? ParentSymbol, string? EdgeKind, string? FromMember);
public sealed record StudioCapturedSourceFile(string Path, string Sha256, long Length,
    string? RelativePath = null);
public sealed record StudioGeneratedSourceFile(string Path, string Sha256, long Length, string Generator, string HintName);
public sealed record StudioGeneratedSourceProvenance(string Path, string Sha256, string ManifestSha256, string Status);
public sealed record StudioBridgeModelInventory(string SourceIndexSha256, string SemanticReportSha256,
    int Types, int Classes, int Structs, int Declarations, int Members);
public sealed record StudioSourceInventorySymbol(string Symbol, string Assembly, string Kind,
    int MemberCount, IReadOnlyList<StudioSourceInventoryDeclaration> Declarations,
    IReadOnlyList<StudioSourceInventoryMember>? Members = null, string? ContainingType = null,
    StudioSourceCoverage? Coverage = null, string? BlockingReason = null,
    IReadOnlyList<string>? TypeDependencies = null, string? Accessibility = null,
    IReadOnlyList<StudioSourceAttribute>? Attributes = null, StudioSourceReachability? SourceReachability = null,
    StudioProducerStageStatus? ProducerStageStatus = null);
public sealed record StudioSourceAttribute(string Type, string Text, string File, int Line, int Column);
public sealed record StudioSourceCoverage(string Inventory, string HardwareRole, string Hwir, string Rtl,
    string Simulation, string IndependentVerification, string Studio);
public sealed record StudioSourceInventoryMember(string Id, string? Kind, int? ObservedDependencyCount,
    IReadOnlyList<StudioSourceInventoryMemberLocation> Locations, string? Accessibility = null,
    bool? IsStatic = null, IReadOnlyList<string>? Attributes = null, string? BlockingReason = null,
    StudioProducerStageStatus? ProducerStageStatus = null);
public sealed record StudioProducerStageStatus(string Inventory, string Hwir, string Rtl, string Simulation, string IndependentVerification, string Studio);
public sealed record StudioSourceInventoryMemberLocation(string File, int Line, int Column);
public sealed record StudioSourceInventoryDeclaration(string File, int Line, int Column, int MemberCount,
    IReadOnlyList<string>? MemberIds = null, IReadOnlyList<string>? Modifiers = null,
    IReadOnlyList<string>? Attributes = null);

/// <summary>Unattested producer-reported bridge identity, never hardware proof.</summary>
public sealed record StudioBridgeProvenance(string SnapshotDigest, string OriginalSourceSha256,
    string MetadataSha256, string HwirSha256, string SourcePath,
    string SourceKind = "pinnedGolden", string? BaseCommit = null, string? SourceCaptureSha256 = null);
