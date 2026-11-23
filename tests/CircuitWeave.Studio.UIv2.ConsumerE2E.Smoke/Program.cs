using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;

bool producerCandidate = args.Length == 2 && args[0] == "--producer-candidate";
if (args.Length > 0 && !producerCandidate)
{
    Console.Error.WriteLine("Usage: run without arguments for the repository sample, or --producer-candidate <studio.project.json> for an explicitly supplied real publication.");
    return 2;
}

int checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}

string projectPath = producerCandidate
    ? Path.GetFullPath(args[1])
    : Path.Combine(FindRepositoryRoot(), "samples", "HybridCPU", "studio.project.json");
StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
Check(loaded.Success && loaded.Value is not null, "StudioWorkspaceLoader accepts the selected publication");
StudioWorkspaceSession session = loaded.Value!;
if (producerCandidate)
{
    Check(session.Project.ProjectId == "hybridcpu-multiplyword", "explicit producer candidate has expected MultiplyWord identity");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "producer HWIR trust remains StructuralOnly");
    Check(session.Graph.Nodes.Count == 14 && session.Graph.Edges.Count == 25, "producer-admitted HWIR graph is 14 nodes / 25 edges");
    Check(session.Artifacts.All(x => x.Artifact.Kind != StudioArtifactKind.SystemVerilog), "producer candidate has no RTL artifact");
    Check(session.Artifacts.All(x => x.Artifact.Kind != StudioArtifactKind.VerificationReport), "producer candidate has no formal report");
}
else
{
    Check(session.Project.ProjectId == "hybridcpu-studio-examples", "repository sample identity is explicit (sample, not producer output)");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "sample graph trust remains StructuralOnly");
}

IReadOnlyList<StageOverviewRow> overview = StageOverviewProjector.Build(session, stale: false, revision: 1);
StageOverviewRow For(StageId id) => overview.Single(x => x.Stage.Id == id);
StageOverviewRow hwir = For(StageId.Hwir);
Check(hwir.Artifact == OverviewArtifactState.Inspected && hwir.ObservedItems == session.Graph.Nodes.Count, "UIv2 Overview projects inspected HWIR and actual node count");
Check(hwir.Execution == OverviewExecutionState.Unknown && hwir.Evidence == OverviewEvidenceState.Unknown && hwir.Tool == OverviewToolState.NotInspected,
    "HWIR projection grants no execution, evidence, or tool capability");
if (producerCandidate)
{
    StageOverviewRow rtl = For(StageId.Rtl);
    Check(rtl.Artifact == OverviewArtifactState.Absent && rtl.Guide?.CanOpen == false, "missing RTL projects absent with unavailable guide");
    Check(rtl.Execution == OverviewExecutionState.Unknown && rtl.Evidence == OverviewEvidenceState.Unknown, "missing RTL remains unexecuted and unevidenced");
    StageOverviewRow formal = For(StageId.Verification);
    Check(formal.Artifact == OverviewArtifactState.Absent && formal.Evidence == OverviewEvidenceState.Unknown && formal.Guide?.CanOpen == false,
        "missing formal report projects absent without evidence claims");
}

IReadOnlyList<StageOverviewRow> staleOverview = StageOverviewProjector.Build(session, stale: true, revision: 2);
Check(staleOverview.All(x => x.Artifact == OverviewArtifactState.Stale), "stale publication is surfaced on every stage");
Check(staleOverview.Where(x => x.Guide is not null).All(x => !x.Guide!.CanOpen), "stale publication disables guided actions");
IReadOnlyList<StageOverviewRow> noProject = StageOverviewProjector.Build(null, stale: false);
Check(noProject.All(x => x.Artifact == OverviewArtifactState.NoProject), "missing project is surfaced across all stages");
Check(noProject.Where(x => x.Guide is not null).All(x => !x.Guide!.CanOpen), "missing project disables guided actions");
Console.WriteLine($"PASS: {checks} consumer checks ({(producerCandidate ? "explicit producer candidate" : "repository sample")}); file-only load and projections, no EDA launch or native UI assertion.");
return 0;

static string FindRepositoryRoot()
{
    for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
    {
        string fixture = Path.Combine(directory.FullName, "samples", "HybridCPU", "studio.project.json");
        if (File.Exists(fixture)) return directory.FullName;
    }
    throw new DirectoryNotFoundException("Could not locate repository sample samples/HybridCPU/studio.project.json.");
}
