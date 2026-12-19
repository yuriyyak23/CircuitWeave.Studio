using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Evidence;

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
        if (stage == StageId.Physical)
            return new(stage, StageDataState.NotAssessed, 0,
                "Physical report admission is not connected in UIv2; no signoff can be inferred.")
            { Freshness = freshness };

        // Reuse the graph workspace guard for exact manifest identity, digest,
        // size, selected root and top. A graph DTO alone is not data availability.
        string? refusal = null;
        int found;
        if (stage == StageId.Hwir)
        {
            var (capture, reason) = HwirGraphCapture.Inspect(session, revision);
            found = capture?.Graph.Nodes.Count ?? 0;
            if (found == 0) refusal = reason;
        }
        else if (!EvidenceMatrixProjector.WithinInventoryBudget(session))
            return new(stage, StageDataState.NotAssessed, 0, "Artifact inventory exceeds the inspection limit.")
            { Freshness = freshness };
        else
        {
            int Count(StudioWorkspaceSession current, params StudioArtifactKind[] kinds)
            {
                inventory ??= new(current);
                return current.Artifacts.Count(a => kinds.Contains(a.Artifact.Kind) &&
                    inventory.Unique(a.Artifact.Id) is not null && inventory.IsManifestMember(a) &&
                    EvidenceMatrixProjector.IsPinned(a));
            }
            found = stage switch
            {
                StageId.Sources => (session.SourceInventory is null ? 0 : 1) +
                                   (session.CapturedSourceTexts?.Count ?? 0),
                StageId.Bindings => Count(session, StudioArtifactKind.HardwareBindings),
                StageId.Optimization => Count(session, StudioArtifactKind.Mlir),
                StageId.Rtl => Count(session, StudioArtifactKind.SystemVerilog),
                StageId.Simulation => Count(session, StudioArtifactKind.VcdWaveform,
                    StudioArtifactKind.FstWaveform, StudioArtifactKind.RetireTrace),
                StageId.Verification => Count(session, StudioArtifactKind.VerificationReport),
                _ => 0
            };
        }

        return new(stage, found > 0 ? StageDataState.AvailableUnqualified :
            StageDataState.NoArtifact, found, stale
            ? "Retained snapshot is stale; revalidation is required."
            : found > 0
                ? "Published data available · execution and independent evidence are not established."
                : Missing(stage))
        { Freshness = freshness, InspectionRefusal = refusal };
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
