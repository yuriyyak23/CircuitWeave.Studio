using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;

namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>Presence in a validated publication, not completion of an EDA stage.</summary>
public enum OverviewArtifactFacet { NoProject, Absent, Present, Unsupported }
public enum OverviewExecutionFacet { Unknown, NotRun, Running, Completed, Failed, Blocked }
public enum OverviewEvidenceFacet { Unknown, NotRun, Unqualified, Failed, Qualified }
public enum OverviewToolFacet { NotInspected, NotInstalled, Ready, Blocked, Stale }

/// <summary>
/// Four independent facets for a compact stage card. This projection deliberately
/// cannot claim Completed, Qualified or Ready from a manifest or file presence.
/// </summary>
public sealed record OverviewStageCapability(
    StageId Stage,
    OverviewArtifactFacet Artifact,
    int PublishedItems,
    string ItemKind,
    OverviewExecutionFacet Execution,
    OverviewEvidenceFacet Evidence,
    OverviewToolFacet Tool,
    bool Stale,
    string Detail,
    string NextAction)
{
    public string ArtifactLabel => Artifact switch
    {
        OverviewArtifactFacet.NoProject => "No project",
        OverviewArtifactFacet.Unsupported => "Not admitted",
        OverviewArtifactFacet.Absent => "Absent",
        _ => $"Present · {PublishedItems} {ItemKind}"
    };

    public string ExecutionLabel => Execution switch
    {
        OverviewExecutionFacet.Unknown => "Unknown",
        OverviewExecutionFacet.NotRun => "NotRun",
        OverviewExecutionFacet.Running => "Running",
        OverviewExecutionFacet.Completed => "Completed",
        OverviewExecutionFacet.Failed => "Failed",
        _ => "Blocked"
    };

    public string EvidenceLabel => Evidence switch
    {
        OverviewEvidenceFacet.Unknown => "Unknown",
        OverviewEvidenceFacet.NotRun => "NotRun",
        OverviewEvidenceFacet.Unqualified => "Unqualified",
        OverviewEvidenceFacet.Failed => "Failed",
        _ => "Qualified"
    };

    public string ToolLabel => Tool switch
    {
        OverviewToolFacet.NotInspected => "Not inspected",
        OverviewToolFacet.NotInstalled => "Not installed",
        OverviewToolFacet.Ready => "Ready",
        OverviewToolFacet.Blocked => "Blocked",
        _ => "Stale"
    };
}

public static class StageOverviewProjection
{
    /// <summary>
    /// Reads only already admitted StudioWorkspaceSession fields. A manifest is not
    /// an execution receipt; a verification-report file is not qualified evidence;
    /// a catalog tool name is not a host capability check.
    /// </summary>
    public static OverviewStageCapability For(StageId stage,
        StudioWorkspaceSession? session, long revision, bool stale)
    {
        StageAvailability presence = StageAvailabilityProjector.For(stage, session);
        string itemKind = stage switch
        {
            StageId.Sources => "source records",
            StageId.Hwir => "graph nodes",
            StageId.Bindings => "binding artifacts",
            StageId.Optimization => "MLIR artifacts",
            StageId.Rtl => "RTL artifacts",
            StageId.Simulation => "trace artifacts",
            StageId.Verification => "report artifacts",
            _ => "reports"
        };

        OverviewArtifactFacet artifact;
        int count = presence.Artifacts;
        string detail = presence.Detail;

        if (session is null)
        {
            artifact = OverviewArtifactFacet.NoProject;
            count = 0;
        }
        else if (stage == StageId.Physical)
        {
            // S08 currently offers bounded candidate inventory, but the accepted
            // loader does not supply a verified target/corner/units report binding.
            artifact = OverviewArtifactFacet.Unsupported;
            count = 0;
            detail = "No trusted physical report binding: inspect prerequisites and candidates.";
        }
        else if (stage == StageId.Hwir)
        {
            // Do not count graph nodes as present HWIR unless a unique exact
            // manifest artifact is admitted (including SHA and byte length).
            var (capture, reason) = HwirGraphCapture.Inspect(session, revision);
            artifact = capture is not null && session.Graph.Nodes.Count > 0
                ? OverviewArtifactFacet.Present : OverviewArtifactFacet.Absent;
            count = artifact == OverviewArtifactFacet.Present ? session.Graph.Nodes.Count : 0;
            detail = reason;
        }
        else
        {
            artifact = presence.State == StageDataState.AvailableUnqualified
                ? OverviewArtifactFacet.Present : OverviewArtifactFacet.Absent;
        }

        return new(stage, artifact, count, itemKind,
            OverviewExecutionFacet.Unknown,
            artifact == OverviewArtifactFacet.Present
                ? OverviewEvidenceFacet.Unqualified : OverviewEvidenceFacet.Unknown,
            OverviewToolFacet.NotInspected,
            session is not null && stale,
            detail,
            artifact switch
            {
                OverviewArtifactFacet.NoProject => "Open a validated publication",
                OverviewArtifactFacet.Present => "Inspect published content",
                OverviewArtifactFacet.Unsupported => "Inspect report prerequisites",
                _ => "Inspect missing prerequisites"
            });
    }

    public static IReadOnlyList<OverviewStageCapability> Capture(
        StudioWorkspaceSession? session, long revision, bool stale) =>
        StageCatalog.All.Select(s => For(s.Id, session, revision, stale)).ToArray();
}
