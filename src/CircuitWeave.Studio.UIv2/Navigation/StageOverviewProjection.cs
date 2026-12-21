using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Settings;
using CircuitWeave.Studio.UIv2.Evidence;

namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>Artifact inspection is distinct from execution, evidence and tool readiness.</summary>
public enum OverviewArtifactState { NoProject, Absent, Inspected, NotAssessed, Stale }
public enum OverviewExecutionState { Unknown }
public enum OverviewEvidenceState { Unknown, Unqualified, NotAssessed }
public enum OverviewToolState { NotInspected }

public sealed record OverviewGuidedTask(string Title, string Detail, bool CanOpen);

public sealed record StageOverviewRow(
    StageDefinition Stage,
    OverviewArtifactState Artifact,
    OverviewExecutionState Execution,
    OverviewEvidenceState Evidence,
    OverviewToolState Tool,
    int ObservedItems,
    string ArtifactSummary,
    string NextAction)
{
    public OverviewGuidedTask? Guide { get; init; }
    // Existing display facets are compatibility projections. New consumers can
    // use the same passive axes without reconstructing a stage from file counts.
    public StageAvailability? Availability { get; init; }
}

/// <summary>
/// Pure, bounded overview over an already accepted StudioWorkspaceSession.
/// Candidate build telemetry and producer-declared PASS cannot grant execution,
/// independent evidence, or an installed/approved external tool capability.
/// </summary>
public static class StageOverviewProjector
{
    public static IReadOnlyList<StageOverviewRow> Build(StudioWorkspaceSession? session, bool stale, long revision = 0)
    {
        EvidenceMatrixProjector.Inventory? inventory = session is not null && EvidenceMatrixProjector.WithinInventoryBudget(session)
            ? EvidenceMatrixProjector.ForProjection(session) : null;
        return StageCatalog.All.Select(stage =>
        {
            StageAvailability available = StageAvailabilityProjector.For(stage.Id, session, stale, revision, inventory);
            int displayItems = available.CurrentItems;
            OverviewArtifactState artifact = available.State == StageDataState.NoProject
                ? OverviewArtifactState.NoProject
                : available.Freshness == StageFreshness.Stale ? OverviewArtifactState.Stale
                : available.State switch
                {
                    StageDataState.NotAssessed => OverviewArtifactState.NotAssessed,
                    StageDataState.AvailableUnqualified => OverviewArtifactState.Inspected,
                    _ => OverviewArtifactState.Absent
                };

            string artifactText = artifact switch
            {
                OverviewArtifactState.NoProject => "No project",
                OverviewArtifactState.Stale => "Stale capture",
                OverviewArtifactState.NotAssessed => "Not assessed",
                OverviewArtifactState.Absent => "Absent",
                _ => "Present · " + displayItems + " " + (stage.Id switch
                {
                    StageId.Sources => "source items",
                    StageId.Hwir => "graph nodes",
                    _ => "artifacts"
                })
            };

            OverviewEvidenceState evidence =
                artifact == OverviewArtifactState.NotAssessed ? OverviewEvidenceState.NotAssessed :
                stage.Id == StageId.Verification &&
                available.Trust == StageObservationTrust.Unqualified
                    ? OverviewEvidenceState.Unqualified
                    : OverviewEvidenceState.Unknown;

            string action = session is null
                ? "Open an accepted studio.project.json before inspecting this stage."
                : stale
                    ? "Revalidate the publication; retained data is not a current selection."
                    : artifact == OverviewArtifactState.Inspected
                        ? "Inspect the published data in this read-only workspace; no proof is implied."
                        : stage.Id == StageId.Physical
                            ? "Inspect target, corner and report prerequisites inside Physical Design."
                            : stage.Id == StageId.Hwir && available.InspectionRefusal is { } refusal
                                ? "HWIR unavailable: " + refusal
                                : available.InspectionRefusal ?? available.Detail + " " + MissingInput(stage.Id);

            if (available.PhysicalReportCandidates > 0)
                action = $"{available.PhysicalReportCandidates} pinned physical report candidates · inspect metadata in Physical Design. Target and signoff NotAssessed.";
            if (available.PlanSummary is { } plan)
            {
                if (artifact == OverviewArtifactState.Absent) artifactText = "MLIR absent";
                action = plan + " · Inspect Optimization. Target measurements require separate evidence.";
            }

            return new StageOverviewRow(stage, artifact, OverviewExecutionState.Unknown,
                evidence, OverviewToolState.NotInspected,
                artifact == OverviewArtifactState.Inspected ? displayItems : 0,
                artifactText, action)
            {
                Guide = GuideFor(stage.Id, session, revision, artifact, action, available.PlanSummary is not null),
                Availability = available
            };
        }).ToArray();
    }

    private static OverviewGuidedTask? GuideFor(StageId stage, StudioWorkspaceSession? session,
        long revision, OverviewArtifactState artifact, string nextAction, bool hasPlan)
    {
        string? title = stage switch
        {
            StageId.Bindings => "Inspect published bindings",
            StageId.Optimization => "Inspect allocation and schedule",
            StageId.Hwir => "Explore hardware structure",
            StageId.Sources => "Browse source inventory",
            StageId.Simulation => "Inspect the VCD preview",
            StageId.Rtl => "Browse published SystemVerilog",
            StageId.Verification => "Review published report metadata",
            StageId.Physical => "Review physical report prerequisites",
            _ => null
        };
        if (title is null) return null;
        if (session is null || artifact == OverviewArtifactState.Stale ||
            artifact == OverviewArtifactState.NotAssessed && stage != StageId.Physical)
            return new(title, nextAction, false);

        return stage switch
        {
            StageId.Bindings => new(title, nextAction, artifact == OverviewArtifactState.Inspected),
            StageId.Hwir when artifact == OverviewArtifactState.Inspected =>
                new(title, "Choose a node in the published structural graph.", true),
            StageId.Sources when session.SourceInventory?.Symbols.Count > 0 ||
                session.CapturedSourceTexts?.Count > 0 =>
                new(title, "Browse published symbols or captured source. Opening text requires an exact capture.", true),
            StageId.Optimization => new(title, nextAction, artifact == OverviewArtifactState.Inspected ||
                hasPlan),
            StageId.Simulation when artifact == OverviewArtifactState.Inspected &&
                session.Timeline?.Catalog.Signals.Count > 0 && HasExactArtifact(session, revision, StudioArtifactKind.VcdWaveform) =>
                new(title, "Inspect captured VCD signals in the bounded timeline.", true),
            StageId.Simulation =>
                new(title, "Requires a captured VCD timeline with signals. FST and retire traces cannot supply this preview.", false),
            StageId.Sources => new(title, MissingInput(stage), false),
            StageId.Rtl => artifact == OverviewArtifactState.Inspected && HasExactArtifact(session, revision, StudioArtifactKind.SystemVerilog)
                ? new(title, "Inspect the published artifact inventory and any captured SystemVerilog text.", true)
                : new(title, nextAction, false),
            StageId.Verification => artifact == OverviewArtifactState.Inspected && HasExactArtifact(session, revision, StudioArtifactKind.VerificationReport)
                ? new(title, "Review report metadata and its independent evidence status.", true)
                : new(title, "Requires an inspected verification report with matching manifest SHA and size.", false),
            StageId.Physical => new(title, "Review the required target, corner, constraints and report scope.", true),
            _ => new(title, nextAction, false)
        };
    }

    private static bool HasExactArtifact(StudioWorkspaceSession session, long revision,
        StudioArtifactKind kind) => session.Artifacts.Any(inspection =>
        inspection.Artifact.Kind == kind &&
        (kind != StudioArtifactKind.SystemVerilog || session.CSharpHlsDesignIndex is null ||
            inspection.AbsolutePath == session.RtlArtifactPath) &&
        (kind != StudioArtifactKind.VerificationReport || EvidenceMatrixProjector.IsVerificationReport(inspection.Artifact)) &&
        ArtifactDocumentIdentity.Capture(session, revision, inspection) is not null);

    private static string MissingInput(StageId stage) => stage switch
    {
        StageId.Sources => "Publish a source inventory or captured C# text.",
        StageId.Bindings => "Publish a manifest-bound HardwareBindings artifact.",
        StageId.Hwir => "Publish an admitted graph with exact nodes.",
        StageId.Optimization => "Publish MLIR; absence does not mean a pass failed.",
        StageId.Rtl => "Publish a SystemVerilog artifact.",
        StageId.Simulation => "Publish a VCD, FST or retire trace.",
        StageId.Verification => "Publish a report; independent verification remains separate.",
        _ => "Inspect the read-only stage prerequisites."
    };
}

/// <summary>Bounded display of persisted local hints, not admission or path validation.
/// The existing preference store and validated loader own their respective boundaries.</summary>
public static class OverviewRecentHints
{
    public static IReadOnlyList<string> Project(IReadOnlyList<string>? recent) =>
        recent is null ? [] : recent.Take(UiPreferenceStore.MaxRecent)
            .Where(hint => !string.IsNullOrWhiteSpace(hint))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}
