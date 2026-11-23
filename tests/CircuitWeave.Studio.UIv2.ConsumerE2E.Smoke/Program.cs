using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;

bool producerCandidate = args.Length == 2 && args[0] == "--producer-candidate";
bool faultWinner = args.Length == 2 && args[0] == "--stage-aware-fault-winner";
bool publication = args.Length == 3 && args[0] == "--publication";
bool rejectPublication = args.Length == 2 && args[0] == "--reject-publication";
if (args.Length > 0 && !producerCandidate && !faultWinner && !publication && !rejectPublication)
{
    Console.Error.WriteLine("Usage: run without arguments for the repository sample, --producer-candidate <studio.project.json> for the fixed MultiplyWord candidate, --stage-aware-fault-winner <studio.project.json>, --publication <studio.project.json> <expected-project-id> for a generic publication, or --reject-publication <non-publication-json> for a fail-closed loader check.");
    return 2;
}

int checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}

string projectPath = producerCandidate || faultWinner || publication || rejectPublication
    ? Path.GetFullPath(args[1])
    : Path.Combine(FindRepositoryRoot(), "samples", "HybridCPU", "studio.project.json");
StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
if (rejectPublication)
{
    Check(File.Exists(projectPath) && new FileInfo(projectPath).Length > 0,
        "selected non-publication fixture exists and is nonempty");
    Check(!loaded.Success && loaded.Value is null && !string.IsNullOrWhiteSpace(loaded.Error),
        "StudioWorkspaceLoader rejects the supplied non-publication and returns no session");
    IReadOnlyList<StageOverviewRow> rejectedOverview = StageOverviewProjector.Build(null, stale: false);
    Check(rejectedOverview.All(x => x.Artifact == OverviewArtifactState.NoProject &&
        x.Execution == OverviewExecutionState.Unknown && x.Evidence == OverviewEvidenceState.Unknown &&
        x.Tool == OverviewToolState.NotInspected),
        "rejected producer receipt cannot be projected as a project, execution, evidence, or tool status");
    Console.WriteLine($"PASS: {checks} consumer checks (expected non-publication refusal); file-only load, no EDA launch or native UI assertion.");
    return 0;
}
Check(loaded.Success && loaded.Value is not null, "StudioWorkspaceLoader accepts the selected publication");
StudioWorkspaceSession session = loaded.Value!;
if (publication)
{
    Check(session.Project.ProjectId == args[2], "generic publication project identity matches the explicit expectation");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "generic publication HWIR remains StructuralOnly");
    Check(session.Project.Artifacts.Count > 0 && session.Artifacts.Count == session.Project.Artifacts.Count &&
          session.Project.Artifacts.All(artifact => session.Artifacts.Count(observed =>
              observed.Artifact.Id == artifact.Id && observed.HasDeclaredDigest &&
              observed.ActualSize == artifact.ByteLength &&
              string.Equals(observed.ActualSha256, artifact.Sha256, StringComparison.OrdinalIgnoreCase)) == 1),
        "generic publication inventory is admitted with exact artifact IDs, sizes, and SHA-256");
}
else if (faultWinner)
{
    Check(session.Project.ProjectId == "hybridcpu-stage-aware-fault-winner", "stage-aware publication identity is exact");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "stage-aware HWIR remains StructuralOnly");
    Check(session.Artifacts.Any(x => x.Artifact.Id == "winner-systemverilog" && x.Artifact.Kind == StudioArtifactKind.SystemVerilog), "published RTL is admitted as a candidate artifact");
    Check(session.Artifacts.All(x => x.Artifact.Kind != StudioArtifactKind.VerificationReport), "candidate receipt does not become an independent formal report");
}
else if (producerCandidate)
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
else if (faultWinner)
{
    StageOverviewRow rtl = For(StageId.Rtl);
    Check(rtl.Artifact == OverviewArtifactState.Inspected, "stage-aware candidate RTL is shown as inspected");
    Check(rtl.Execution == OverviewExecutionState.Unknown && rtl.Evidence == OverviewEvidenceState.Unknown, "candidate RTL grants no execution or independent evidence");
    StageOverviewRow formal = For(StageId.Verification);
    Check(formal.Artifact == OverviewArtifactState.Absent && formal.Evidence == OverviewEvidenceState.Unknown, "independent formal evidence remains absent");
}
else if (publication)
{
    bool hasRtl = session.Artifacts.Any(x => x.Artifact.Kind == StudioArtifactKind.SystemVerilog);
    bool hasFormal = session.Artifacts.Any(x => x.Artifact.Kind == StudioArtifactKind.VerificationReport);
    bool hasWaveform = session.Artifacts.Any(x => x.Artifact.Kind is
        StudioArtifactKind.VcdWaveform or StudioArtifactKind.FstWaveform or StudioArtifactKind.RetireTrace);
    StageOverviewRow rtl = For(StageId.Rtl);
    StageOverviewRow simulation = For(StageId.Simulation);
    StageOverviewRow formal = For(StageId.Verification);
    StageOverviewRow physical = For(StageId.Physical);
    Check(rtl.Artifact == (hasRtl ? OverviewArtifactState.Inspected : OverviewArtifactState.Absent),
        "generic publication RTL status matches admitted artifact presence");
    Check(rtl.Execution == OverviewExecutionState.Unknown && rtl.Evidence == OverviewEvidenceState.Unknown,
        "candidate RTL does not imply execution or independent evidence");
    Check(simulation.Artifact == (hasWaveform ? OverviewArtifactState.Inspected : OverviewArtifactState.Absent) &&
          simulation.Execution == OverviewExecutionState.Unknown && simulation.Evidence == OverviewEvidenceState.Unknown,
        "generic publication waveform status follows exact inventory without claiming execution or evidence");
    Check(formal.Artifact == (hasFormal ? OverviewArtifactState.Inspected : OverviewArtifactState.Absent),
        "generic publication formal status matches admitted report presence");
    Check(formal.Evidence is OverviewEvidenceState.Unknown or OverviewEvidenceState.Unqualified,
        "generic publication report remains unqualified");
    Check(physical.Artifact == OverviewArtifactState.NotAssessed && physical.Execution == OverviewExecutionState.Unknown &&
          physical.Evidence == OverviewEvidenceState.Unknown,
        "physical reports remain NotAssessed without a separate host-pinned scope");
    Check(overview.All(row => row.Execution == OverviewExecutionState.Unknown &&
        row.Tool == OverviewToolState.NotInspected &&
        row.Evidence is OverviewEvidenceState.Unknown or OverviewEvidenceState.Unqualified),
        "generic publication grants no execution, approved tool, or verified evidence state");
}

IReadOnlyList<StageOverviewRow> staleOverview = StageOverviewProjector.Build(session, stale: true, revision: 2);
Check(staleOverview.All(x => x.Artifact == OverviewArtifactState.Stale), "stale publication is surfaced on every stage");
Check(staleOverview.Where(x => x.Guide is not null).All(x => !x.Guide!.CanOpen), "stale publication disables guided actions");
IReadOnlyList<StageOverviewRow> noProject = StageOverviewProjector.Build(null, stale: false);
Check(noProject.All(x => x.Artifact == OverviewArtifactState.NoProject), "missing project is surfaced across all stages");
Check(noProject.Where(x => x.Guide is not null).All(x => !x.Guide!.CanOpen), "missing project disables guided actions");
Console.WriteLine($"PASS: {checks} consumer checks ({(publication ? "explicit generic publication" : faultWinner ? "explicit stage-aware fault winner" : producerCandidate ? "fixed MultiplyWord candidate" : "repository sample")}); file-only load and projections, no EDA launch or native UI assertion.");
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
