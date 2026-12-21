using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Evidence;
using CircuitWeave.Studio.UIv2.Physical;

namespace CircuitWeave.Studio.UIv2.Navigation;

public enum StageDataState { NoProject, NoArtifact, AvailableUnqualified, NotAssessed }
public enum StageFreshness { NotEstablished, AcceptedSnapshot, Stale }
public enum StageExecutionState { NotEstablished }
public enum StageCapabilityState { NotEstablished }
public enum StageObservationTrust { Unknown, Unqualified }

/// <summary>Passive observation of an accepted snapshot, not an execution receipt.
/// Artifacts counts observations in that snapshot, including retained stale data.</summary>
public sealed record StageAvailability(StageId Stage, StageDataState State, int Artifacts, string Detail)
{
    public StageFreshness Freshness { get; init; }
    public StageExecutionState Execution => StageExecutionState.NotEstablished;
    public StageCapabilityState Capability => StageCapabilityState.NotEstablished;
    public int CurrentItems => Freshness == StageFreshness.AcceptedSnapshot &&
        State == StageDataState.AvailableUnqualified ? Artifacts : 0;
    public StageObservationTrust Trust => CurrentItems > 0
        ? StageObservationTrust.Unqualified : StageObservationTrust.Unknown;
    // An admitted allocation or schedule does not imply a published MLIR pass.
    public string? PlanSummary { get; init; }
    public int PhysicalReportCandidates { get; init; }
    public string? InspectionRefusal { get; init; }
}

/// <summary>Shared passive projection; never admits files or establishes live-run,
/// tool capability or independent evidence. The existing loader owns admission.</summary>
public static class StageAvailabilityProjector
{
    public static StageAvailability For(StageId stage, StudioWorkspaceSession? session) =>
        For(stage, session, stale: false, revision: 0);

    public static StageAvailability For(StageId stage, StudioWorkspaceSession? session, bool stale, long revision)
        => For(stage, session, stale, revision, null);

    internal static StageAvailability For(StageId stage, StudioWorkspaceSession? session, bool stale, long revision,
        EvidenceMatrixProjector.Inventory? inventory)
    {
        if (session is null) return new(stage, StageDataState.NoProject, 0, "Open a validated publication.");
        StageFreshness freshness = stale ? StageFreshness.Stale : StageFreshness.AcceptedSnapshot;

        // Reuse the graph workspace guard for exact manifest identity, digest,
        // size, selected root and top. A graph DTO alone is not data availability.
        string? refusal = null;
        int found;
        if (stage == StageId.Hwir)
        {
            (HwirGraphCapture? capture, string? reason) = HwirGraphCapture.Inspect(session, revision);
            found = capture?.Graph.Nodes.Count ?? 0;
            if (found == 0) refusal = reason;
        }
        else if (!EvidenceMatrixProjector.WithinInventoryBudget(session))
            return new(stage, StageDataState.NotAssessed, 0, "Artifact inventory exceeds the inspection limit.")
            { Freshness = freshness };
        else
        {
            bool Pinned(StudioArtifactInspection item)
            {
                inventory ??= EvidenceMatrixProjector.ForProjection(session);
                return inventory.Unique(item.Artifact.Id) == item && inventory.IsManifestMember(item) &&
                    EvidenceMatrixProjector.IsPinned(item);
            }
            int Count(StudioWorkspaceSession current, params StudioArtifactKind[] kinds) =>
                current.Artifacts.Count(a => kinds.Contains(a.Artifact.Kind) && Pinned(a));
            if (stage == StageId.Physical)
            {
                int candidates = stale ? 0 : session.Artifacts.Count(item =>
                    PhysicalWorkspaceProjection.IsKnownPhysicalCandidate(item.Artifact) && Pinned(item));
                return new(stage, StageDataState.NotAssessed, 0,
                    "Physical report admission is not connected in UIv2; no signoff can be inferred.")
                { Freshness = freshness, PhysicalReportCandidates = candidates };
            }
            int SelectedRtl()
            {
                if (session.CSharpHlsDesignIndex is null)
                    return Count(session, StudioArtifactKind.SystemVerilog);
                if (!CSharpHlsRootSelection.IsSelectedView(session))
                {
                    refusal = "Select a published hardware root to inspect SystemVerilog.";
                    return 0;
                }
                StudioCSharpHlsRoot root = session.CSharpHlsDesignIndex.Roots.Single(r => r.RootId == session.SelectedCSharpHlsRootId);
                if (root.RtlStatus != "CandidateOnly" || root.RtlArtifactId is not { } id)
                {
                    refusal = $"Selected root · RTL {root.RtlStatus} · {root.RtlCode} · {root.RtlMessage}";
                    return 0;
                }
                inventory ??= EvidenceMatrixProjector.ForProjection(session);
                if (inventory.Unique(id) is { Artifact.Kind: StudioArtifactKind.SystemVerilog } rtl &&
                    Pinned(rtl) && string.Equals(rtl.ActualSha256, root.RtlSha256, StringComparison.OrdinalIgnoreCase) &&
                    rtl.AbsolutePath == session.RtlArtifactPath) return 1;
                refusal = "Selected RTL endpoint is missing, ambiguous or mismatched.";
                return 0;
            }
            found = stage switch
            {
                StageId.Sources when session.SourceInventory is not null &&
                    Count(session, StudioArtifactKind.SourceInventory) == 1 =>
                    1 + (Count(session, StudioArtifactKind.CapturedSources) == 1
                        ? session.CapturedSourceTexts?.Count ?? 0 : 0),
                StageId.Sources => 0,
                StageId.Bindings => Count(session, StudioArtifactKind.HardwareBindings),
                StageId.Optimization => Count(session, StudioArtifactKind.Mlir),
                StageId.Rtl => SelectedRtl(),
                StageId.Simulation => Count(session, StudioArtifactKind.VcdWaveform,
                    StudioArtifactKind.FstWaveform, StudioArtifactKind.RetireTrace),
                StageId.Verification => session.Artifacts.Count(item =>
                    EvidenceMatrixProjector.IsVerificationReport(item.Artifact) &&
                    EvidenceMatrixProjector.CanInspectReport(inventory ??= EvidenceMatrixProjector.ForProjection(session), item, item.ActualSha256)),
                _ => 0
            };
        }

        string? plan = null;
        if (!stale && stage == StageId.Optimization &&
            session.DesignCatalog is { DefaultDesign: { } key } catalog &&
            catalog.Find(key) is { PhysicalVariant: not null, RootId: { } root } design &&
            root == session.SelectedCSharpHlsRootId &&
            string.Equals(session.ProjectManifestSha256, key.ManifestSha256, StringComparison.OrdinalIgnoreCase))
        {
            if (design.RamArchitecture is not null && design.RamRecordSha256 is { Length: 64 } &&
                design.RamCompletion is { } timing)
                plan = $"RAM allocation · {timing.MinimumCompletionEnabledEdges}–{timing.MaximumCompletionEnabledEdges} enabled edges · structural only";
            else if (design.Lineage is not null && design.ScheduleSha256 is { Length: 64 })
                plan = $"Schedule · latency {design.LatencyCycles?.ToString() ?? "—"} cycles · II {design.InitiationIntervalCycles?.ToString() ?? "—"} cycles · declared";
        }

        return new(stage, found > 0 ? StageDataState.AvailableUnqualified :
            StageDataState.NoArtifact, found, stale
            ? "Retained snapshot is stale; revalidation is required."
            : found > 0
                ? "Published data available · execution and independent evidence are not established."
                : refusal ?? plan ?? Missing(stage))
        { Freshness = freshness, InspectionRefusal = refusal, PlanSummary = plan };
    }

    private static string Missing(StageId stage) => stage switch
    {
        StageId.Sources => "No captured source inventory in this snapshot.",
        StageId.Bindings => "No pinned bindings artifact in this snapshot.",
        StageId.Hwir => "No matching HWIR graph for the selected publication.",
        StageId.Optimization => "No pinned MLIR artifact. Search and ranking require a supported producer route.",
        StageId.Rtl => "No pinned SystemVerilog artifact. A partial HWIR result cannot establish RTL publication.",
        StageId.Simulation => "No pinned waveform or retire trace. Simulation execution is not established.",
        StageId.Verification => "No pinned verification report. Independent verification is not established.",
        _ => "Stage data is not assessed."
    };

}
