using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Source;

bool producerCandidate = args.Length == 2 && args[0] == "--producer-candidate";
bool faultWinner = args.Length == 2 && args[0] == "--stage-aware-fault-winner";
bool publication = args.Length == 3 && args[0] == "--publication";
bool rejectPublication = args.Length == 2 && args[0] == "--reject-publication";
bool localDraft = args.Length == 2 && args[0] == "--local-draft";
if (args.Length > 0 && !producerCandidate && !faultWinner && !publication && !rejectPublication && !localDraft)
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

string projectPath = producerCandidate || faultWinner || publication || rejectPublication || localDraft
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
if (localDraft)
{
    Check(session.SourceInventory is { IsLocalDraft: true, ProducerCheckedFiles: null }, "source inventory is a local draft without producer claim");
    Check(session.CapturedSourceTexts?.Count > 0, "source bytes pass loader integrity checks");
    Check(session.Graph.Trust == StudioDocumentTrust.Untrusted && session.Graph.Nodes.Count == 0 &&
        session.Project.DefaultGraphArtifactId is null, "no hardware graph is published");
    Check(session.SourceInventory!.Symbols.Count > 0 && session.SourceInventory.Symbols
        .SelectMany(s => s.Declarations).Any(d => session.CapturedSourceTexts!.ContainsKey(d.File)),
        "draft symbols reference captured source files");
    Console.WriteLine($"PASS: {checks} local draft consumer checks; no native UI or compiler run.");
    return 0;
}
if (publication)
{
    Check(session.Project.ProjectId == args[2], "generic publication project identity matches the explicit expectation");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "generic publication HWIR remains StructuralOnly");
    PhysicalWorkspaceData physical = PhysicalWorkspaceProjection.Build(session, stale: false);
    PhysicalPrerequisite rtlCandidate = physical.Prerequisites.Single(item =>
        item.Name == "Published RTL candidate");
    Check(rtlCandidate.State == (session.Artifacts.Any(item =>
              item.Artifact.Kind == StudioArtifactKind.SystemVerilog)
              ? PhysicalPrerequisiteState.Inspected : PhysicalPrerequisiteState.Absent) &&
          !physical.CanDisplayMetrics && !physical.CanClaimSignoff,
        "Physical Stage 8 RTL prerequisite follows exact publication inventory without granting report or signoff capability");
    if (session.Project.ProjectId == "hybridcpu-working-scalar-dispatch")
    {
        BridgeHwirDigestComparison bridgeHwir = BridgeHwirDigestProjection.Build(session, stale: false);
        Check(bridgeHwir.State == BridgeHwirDigestState.DigestMismatch && bridgeHwir.ArtifactId == "hwir",
            "Core dispatch v7 Bridge digest is compared to the exact manifest HWIR bytes without asserting lineage");
    }
    Check(session.Project.Artifacts.Count > 0 && session.Artifacts.Count == session.Project.Artifacts.Count &&
          session.Project.Artifacts.All(artifact => session.Artifacts.Count(observed =>
              observed.Artifact.Id == artifact.Id && observed.HasDeclaredDigest &&
              observed.ActualSize == artifact.ByteLength &&
              string.Equals(observed.ActualSha256, artifact.Sha256, StringComparison.OrdinalIgnoreCase)) == 1),
        "generic publication inventory is admitted with exact artifact IDs, sizes, and SHA-256");
    if (session.SourceInventory is { } sourceInventory)
    {
        Check(sourceInventory.ProducerAdmissionDisposition == "incomplete-unqualified" &&
            sourceInventory.CapturedSourceFiles?.Count > 0,
            "source inventory admits captured C# identities only as incomplete/unqualified");
        int? checkedFiles = sourceInventory.ProducerCheckedFiles;
        int? checkedImports = sourceInventory.ProducerCheckedImports;
        int? checkedProjects = sourceInventory.ProducerCheckedImportProjects;
        int? importOccurrences = sourceInventory.ProducerImportFileOccurrences;
        bool producerCountsBounded =
            (checkedFiles is null or >= 0 and <= 20_000) &&
            (checkedImports is null or >= 1 and <= 4_096) &&
            (checkedProjects is null or >= 1 and <= 101) &&
            (importOccurrences is null or >= 1 and <= 413_696) &&
            (checkedProjects is null) == (importOccurrences is null) &&
            (checkedImports is null || importOccurrences is null || importOccurrences >= checkedImports);
        StudioSourceReachabilitySummary? producerReachability = sourceInventory.SourceReachability;
        bool producerReachabilityBounded = producerReachability is null ||
            (producerReachability.TypeCount is > 0 and <= 20_000 &&
             producerReachability.ReportSha256.Length == 64 &&
             producerReachability.ReportSha256.All(char.IsAsciiHexDigit));
        Check(sourceInventory.ProducerAdmissionDisposition == "incomplete-unqualified" &&
            producerCountsBounded && producerReachabilityBounded,
            "producer capture/import/reachability claims remain incomplete and satisfy the bounded consumer schema");
        IReadOnlyList<SourceAdmissionRow> admission = SourceAdmissionProjection.Build(sourceInventory, stale: false);
        string reachabilityValue = admission.Single(row => row.Label == "Source reachability").Value;
        string generatedValue = admission.Single(row => row.Label == "Generated source provenance").Value;
        bool generatedSourceClaimsUnqualified = (sourceInventory.GeneratedSourceFiles?.Count ?? 0) == 0
            ? generatedValue == "Not published"
            : sourceInventory.GeneratedSourceProvenance?.Status == "opt-in-unqualified"
                ? generatedValue.EndsWith("opt-in-unqualified", StringComparison.Ordinal)
                : generatedValue.EndsWith("provenance unavailable", StringComparison.Ordinal);
        Check(admission.Any(row => row.Label == "Roslyn/Csc admission" && row.Value == "Not established") &&
            reachabilityValue == (producerReachability is { ProducerCheckedEdges: true }
                ? "Producer-supplied, unverified" : "Not established") &&
            generatedSourceClaimsUnqualified,
            "source admission projection preserves missing Roslyn admission and keeps producer reachability/generator claims unverified");
    }
}
else if (faultWinner)
{
    Check(session.Project.ProjectId == "hybridcpu-stage-aware-fault-winner", "stage-aware publication identity is exact");
    Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "stage-aware HWIR remains StructuralOnly");
    Check(session.Artifacts.Any(x => x.Artifact.Id == "winner-systemverilog" && x.Artifact.Kind == StudioArtifactKind.SystemVerilog), "published RTL is admitted as a candidate artifact");
    PhysicalWorkspaceData physical = PhysicalWorkspaceProjection.Build(session, stale: false);
    PhysicalPrerequisite rtlCandidate = physical.Prerequisites.Single(item =>
        item.Name == "Published RTL candidate");
    Check(rtlCandidate.State == PhysicalPrerequisiteState.Inspected &&
          rtlCandidate.Detail.Contains("remains a candidate", StringComparison.Ordinal) &&
          rtlCandidate.Detail.Contains("Source/HWIR lineage", StringComparison.Ordinal),
        "Physical Stage 8 sees the exact loader-admitted RTL as a candidate without inventing its source lineage");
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
    PhysicalRtlExperimentInput? experimentInput = PhysicalWorkspaceProjection.FindRtlExperimentInput(session, false);
    Check(experimentInput is { ArtifactId: "scalar_addw.sample.sv", Size: 262 } &&
          string.Equals(experimentInput.Sha256, "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4",
              StringComparison.OrdinalIgnoreCase),
        "Stage 8 binds the actual accepted handwritten RTL fixture by ID, byte length and SHA");
    Check(session.Project.Artifacts.Count == session.Artifacts.Count &&
        session.Project.Artifacts.All(artifact => session.Artifacts.Count(observed =>
            observed.Artifact.Id == artifact.Id && observed.HasDeclaredDigest &&
            observed.ActualSize == artifact.ByteLength &&
            string.Equals(observed.ActualSha256, artifact.Sha256, StringComparison.OrdinalIgnoreCase)) == 1),
        "repository sample pins every artifact's exact bytes while retaining unverified sample trust");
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
