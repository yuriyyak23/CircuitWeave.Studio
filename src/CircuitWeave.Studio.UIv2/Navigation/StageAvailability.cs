using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Navigation;

public enum StageDataState { NoProject, NoArtifact, AvailableUnqualified }

public sealed record StageAvailability(StageId Stage, StageDataState State, int Artifacts, string Detail);

/// <summary>Presence-only projection. File admission is owned exclusively by StudioWorkspaceLoader.</summary>
public static class StageAvailabilityProjector
{
    public static StageAvailability For(StageId stage, StudioWorkspaceSession? session)
    {
        if (session is null) return new(stage, StageDataState.NoProject, 0, "Open a validated publication.");
        int found = stage switch
        {
            StageId.Sources => (session.SourceInventory is null ? 0 : 1) +
                               (session.CapturedSourceTexts?.Count ?? 0),
            StageId.Bindings => Count(session, StudioArtifactKind.HardwareBindings),
            StageId.Hwir => session.Graph.Nodes.Count,
            StageId.Optimization => Count(session, StudioArtifactKind.Mlir),
            StageId.Rtl => Count(session, StudioArtifactKind.SystemVerilog),
            StageId.Simulation => Count(session, StudioArtifactKind.VcdWaveform,
                StudioArtifactKind.FstWaveform, StudioArtifactKind.RetireTrace),
            StageId.Verification => Count(session, StudioArtifactKind.VerificationReport),
            StageId.Physical => 0,
            _ => 0
        };
        return new(stage, found > 0 ? StageDataState.AvailableUnqualified :
            StageDataState.NoArtifact, found, found > 0
            ? "Published data available · NOT a verified execution result."
            : stage == StageId.Physical
                ? "Physical report admission is not connected in UIv2; no signoff can be inferred."
                : "No matching admitted artifact in this snapshot.");
    }

    private static int Count(StudioWorkspaceSession s, params StudioArtifactKind[] kinds) =>
        s.Artifacts.Count(a => kinds.Contains(a.Artifact.Kind));
}

