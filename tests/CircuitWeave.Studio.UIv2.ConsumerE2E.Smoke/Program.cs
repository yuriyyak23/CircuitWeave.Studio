using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Source;

bool captureScopeSmoke = args.Length == 1 && args[0] == "--capture-scope-smoke";
bool captureScopeSummary = args.Length == 2 && args[0] == "--capture-scope-summary";
bool producerCandidate = args.Length == 2 && args[0] == "--producer-candidate";
bool faultWinner = args.Length == 2 && args[0] == "--stage-aware-fault-winner";
bool publication = args.Length == 3 && args[0] == "--publication";
bool rejectPublication = args.Length == 2 && args[0] == "--reject-publication";
bool localDraft = args.Length == 2 && args[0] == "--local-draft";
bool producerReceipt = args.Length == 5 && args[0] == "--producer-receipt";
bool rejectProducerReceipt = args.Length == 5 && args[0] == "--reject-producer-receipt";
if (args.Length > 0 && !captureScopeSmoke && !captureScopeSummary && !producerCandidate && !faultWinner && !publication && !rejectPublication && !localDraft &&
    !producerReceipt && !rejectProducerReceipt)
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

if (captureScopeSmoke)
{
    byte[] evaluatedRequest = """{"schemaVersion":"circuitweave.csharp-hls-request/v8","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","sources":[{}],"metadataReferences":[{},{}],"projectReferences":[{"sources":[{}],"metadataReferences":[{}],"projectReferences":[]}]}}"""u8.ToArray();
    string evaluatedSummary = StudioCSharpHlsRequestCaptureScope.Describe(evaluatedRequest);
    Check(evaluatedSummary.Contains("ProjectEvaluated", StringComparison.Ordinal) &&
        evaluatedSummary.Contains("ExplicitIncludes", StringComparison.Ordinal) &&
        evaluatedSummary.Contains("2 project node(s)", StringComparison.Ordinal) &&
        evaluatedSummary.Contains("2 source file(s)", StringComparison.Ordinal) &&
        evaluatedSummary.Contains("3 metadata reference(s)", StringComparison.Ordinal),
        "ProjectEvaluated scope reports compile-item mode and bounded project graph totals");

    byte[] explicitOnlyRequest = """{"schemaVersion":"circuitweave.csharp-hls-request/v8","snapshot":{"coverage":"ExplicitFilesOnly","sources":[{},{}],"metadataReferences":[],"projectReferences":[]}}"""u8.ToArray();
    string explicitOnlySummary = StudioCSharpHlsRequestCaptureScope.Describe(explicitOnlyRequest);
    Check(explicitOnlySummary.Contains("ExplicitFilesOnly", StringComparison.Ordinal) &&
        explicitOnlySummary.Contains("2 explicitly listed source file(s)", StringComparison.Ordinal) &&
        explicitOnlySummary.Contains("ProjectReference closure are not captured", StringComparison.Ordinal),
        "ExplicitFilesOnly scope names the missing project evaluation and ProjectReference closure");

    byte[] unsupportedModeRequest = """{"schemaVersion":"circuitweave.csharp-hls-request/v8","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"Unknown","sources":[],"metadataReferences":[],"projectReferences":[]}}"""u8.ToArray();
    bool refused = false;
    try { _ = StudioCSharpHlsRequestCaptureScope.Describe(unsupportedModeRequest); }
    catch (InvalidDataException) { refused = true; }
    Check(refused, "unsupported ProjectEvaluated compile-item mode is refused rather than summarized as complete");

    byte[] v12Request = """{"schemaVersion":"circuitweave.csharp-hls-request/v12","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","languageVersion":"15.0","sources":[],"metadataReferences":[],"projectReferences":[{"languageVersion":"13.0","sources":[],"metadataReferences":[],"projectReferences":[]}]}}"""u8.ToArray();
    string v12Summary = StudioCSharpHlsRequestCaptureScope.Describe(v12Request);
    Check(v12Summary.Contains("capture aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", StringComparison.Ordinal) &&
          v12Summary.Contains("2 project node(s)", StringComparison.Ordinal),
        "request v12 capture scope displays the externally bound capture SHA and accepts per-node 13.0/15.0 language versions");

    foreach (string malformedV12 in new[]
    {
        """{"schemaVersion":"circuitweave.csharp-hls-request/v12","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","sources":[],"metadataReferences":[],"projectReferences":[]}}""",
        """{"schemaVersion":"circuitweave.csharp-hls-request/v12","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","languageVersion":"15.0","sources":[],"metadataReferences":[],"projectReferences":[{"sources":[],"metadataReferences":[],"projectReferences":[]}]}}""",
        """{"schemaVersion":"circuitweave.csharp-hls-request/v12","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","languageVersion":"14.0","sources":[],"metadataReferences":[],"projectReferences":[]}}"""
    })
    {
        bool malformedRefused = false;
        try { _ = StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(malformedV12)); }
        catch (InvalidDataException) { malformedRefused = true; }
        Check(malformedRefused, "request v12 refuses a missing or unsupported root/node languageVersion");
    }

    byte[] unversionedLanguageMode = """{"schemaVersion":"circuitweave.csharp-hls-request/v11","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","languageVersion":"13.0","sources":[],"metadataReferences":[],"projectReferences":[]}}"""u8.ToArray();
    bool unversionedLanguageRefused = false;
    try { _ = StudioCSharpHlsRequestCaptureScope.Describe(unversionedLanguageMode); }
    catch (InvalidDataException) { unversionedLanguageRefused = true; }
    Check(unversionedLanguageRefused, "requests before v12 cannot smuggle untyped project languageVersion fields");

    byte[] v13Request = """{"schemaVersion":"circuitweave.csharp-hls-request/v13","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","languageVersion":"15.0","outputType":"Library","sources":[],"metadataReferences":[],"projectReferences":[{"languageVersion":"13.0","outputType":"Exe","sources":[],"metadataReferences":[],"projectReferences":[]}]}}"""u8.ToArray();
    Check(StudioCSharpHlsRequestCaptureScope.Describe(v13Request).Contains("2 project node(s)", StringComparison.Ordinal),
        "request v13 accepts typed root/node outputType alongside per-node language versions");
    foreach (string malformedV13 in new[]
    {
        """{"schemaVersion":"circuitweave.csharp-hls-request/v13","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","outputType":"Library","sources":[],"metadataReferences":[],"projectReferences":[{}]}}""",
        """{"schemaVersion":"circuitweave.csharp-hls-request/v13","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"ExplicitIncludes","outputType":"WinExe","sources":[],"metadataReferences":[],"projectReferences":[]}}""",
        """{"schemaVersion":"circuitweave.csharp-hls-request/v12","snapshot":{"coverage":"ExplicitFilesOnly","outputType":"Library","sources":[],"metadataReferences":[],"projectReferences":[]}}"""
    })
    {
        bool outputTypeRefused = false;
        try { _ = StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(malformedV13)); }
        catch (InvalidDataException) { outputTypeRefused = true; }
        Check(outputTypeRefused, "request v13 requires supported outputType on all nodes and older schemas reject outputType smuggling");
    }
    Console.WriteLine($"PASS: {checks} request capture-scope checks.");
    return 0;
}
if (captureScopeSummary)
{
    byte[] request = await File.ReadAllBytesAsync(args[1]);
    Console.WriteLine(StudioCSharpHlsRequestCaptureScope.Describe(request));
    return 0;
}

string projectPath = producerReceipt || rejectProducerReceipt ? Path.GetFullPath(args[3]) :
    producerCandidate || faultWinner || publication || rejectPublication || localDraft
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
if (producerReceipt || rejectProducerReceipt)
{
    Check(session.SourceInventory is not null && session.CapturedSourceTexts is { Count: > 0 },
        "Core publication admits source inventory and captured source bytes in the same snapshot");
    Check(session.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) &&
          session.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog) &&
          session.CSharpHlsDesignIndex is { Roots.Count: > 0 },
        "Core publication admits HWIR, RTL, and the root index in the same snapshot");
    byte[] receiptBytes = await File.ReadAllBytesAsync(args[1]);
    string expectedRequestSha = args[2];
    if (rejectProducerReceipt)
        expectedRequestSha = new string('0', 64);
    try
    {
        StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
            receiptBytes, expectedRequestSha, session);
        if (rejectProducerReceipt) throw new InvalidOperationException("FAIL: mismatched producer receipt was accepted");
        Check(session.Project.ProjectId == args[4], "receipt publication project identity matches the explicit expectation");
        Check(receipt.RtlCandidatePublished && receipt.RtlArtifactIds.Count > 0,
            "bounded receipt links candidate RTL and design roots to the exact loaded snapshot");
        Check(string.Equals(receipt.ManifestSha256, session.ProjectManifestSha256, StringComparison.OrdinalIgnoreCase),
            "bounded receipt manifest SHA matches the loader-captured manifest bytes");
        StudioLoadResult<StudioWorkspaceSession> selected = await CSharpHlsRootSelection.SelectAsync(
            session, session.CSharpHlsDesignIndex!.DefaultRootId);
        Check(selected.Success && selected.Value is { RtlPreviews.Count: > 0 } selectedSession &&
              selectedSession.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
              selectedSession.CapturedSourceTexts is { Count: > 0 },
            "default Core root opens its HWIR and RTL while retaining the accepted captured sources");
        StudioCSharpHlsDesignIndex loadedIndex = session.CSharpHlsDesignIndex ??
            throw new InvalidDataException("Loaded Core publication has no design index.");
        StudioCSharpHlsRoot alternateRoot = loadedIndex.Roots.FirstOrDefault(root =>
            root.RootId != loadedIndex.DefaultRootId &&
            root.Status == "CandidateHwirPublished" && root.RtlStatus == "CandidateOnly") ??
            throw new InvalidDataException("Core publication has no second HWIR+RTL candidate root.");
        StudioLoadResult<StudioWorkspaceSession> alternate = await CSharpHlsRootSelection.SelectAsync(
            session, alternateRoot.RootId);
        Check(alternate.Success && alternate.Value?.SelectedCSharpHlsRootId == alternateRoot.RootId &&
              alternate.Value.RtlPreviews is { Count: > 0 } &&
              loadedIndex.DefaultRootId != alternateRoot.RootId,
            "another published root switches HWIR and RTL within the same immutable publication");
        StudioLoadResult<StudioWorkspaceSession> unknownRoot = await CSharpHlsRootSelection.SelectAsync(
            session, "missing-csharp-hls-root");
        Check(!unknownRoot.Success && unknownRoot.Value is null &&
              loadedIndex.DefaultRootId == receipt.DefaultRootId,
            "unknown root refusal returns no replacement session");
    }
    catch (InvalidDataException) when (rejectProducerReceipt)
    {
        Check(true, "mismatched request digest is rejected before receipt admission");
    }
    Console.WriteLine($"PASS: {checks} C# HLS producer receipt checks; no native UI or producer execution.");
    return 0;
}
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

    // Inspect the catalog attached by the actual loader, not a separately
    // projected or fabricated session. Legacy RTL remains inventory only.
    var legacyCatalog = session.DesignCatalog;
    Check(legacyCatalog is { Kind: StudioCompiledDesignCatalogKind.ManifestDefault,
        Designs.Count: 1, CanAuthorizeExecution: false } &&
        legacyCatalog.ManifestSha256 == session.ProjectManifestSha256!.ToLowerInvariant() &&
        legacyCatalog.DefaultDesign?.DesignId == "hwir-preview" &&
        legacyCatalog.Designs[0].RootId is null && legacyCatalog.Designs[0].Rtl is null &&
        legacyCatalog.PublicationArtifacts.Any(row => row.ArtifactId == "scalar_addw.sample.sv"),
        "loader attaches legacy default catalog without inferring RTL association or execution authority");

    // D-only derived corpus: copy the exact checked-in HWIR bytes and pin
    // into a distinct HWIR-only project. No producer or tool is invoked.
    // Reusing the artifact ID and digest deliberately exercises project scope.
    var originalGraph = session.Artifacts.Single(a => a.Artifact.Id == "hwir-preview");
    var originalIdentity = ArtifactDocumentIdentity.Capture(session, 1, originalGraph);
    var originalCapture = HwirGraphCapture.Inspect(session, 1).Capture;
    Check(originalIdentity is not null && originalCapture is not null &&
        originalIdentity.IsAdmitted(session, 1) && originalCapture.IsCurrent(session, 1),
        "full sample admits the original HWIR document and graph at revision 1");
    var originalRtl = RtlWorkspaceProjection.From(session, 1);
    Check(originalRtl.Count == 1 && originalRtl[0].CanDisplay,
        "full sample has an admitted RTL preview before the HWIR-only control");

    string scratch = Path.Combine(Path.GetTempPath(), "cw-hwir-only-consumer-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        JsonObject doc = JsonNode.Parse(await File.ReadAllTextAsync(projectPath))!.AsObject();
        JsonNode graphRow = doc["artifacts"]!.AsArray().Single(a =>
            a!["id"]!.GetValue<string>() == originalGraph.Artifact.Id)!;
        doc["artifacts"] = new JsonArray(graphRow.DeepClone());
        const string controlId = "rf6-derived-hwir-only-control";
        doc["projectId"] = controlId;
        doc["title"] = "RF6 derived HWIR-only test control - NOT VERIFIED";
        string relative = originalGraph.Artifact.RelativePath;
        string target = Path.Combine(scratch, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(originalGraph.AbsolutePath, target);
        string controlPath = Path.Combine(scratch, "studio.project.json");
        await File.WriteAllTextAsync(controlPath, doc.ToJsonString());

        var controlLoad = await new StudioWorkspaceLoader().OpenAsync(controlPath);
        Check(controlLoad.Success && controlLoad.Value is not null,
            "ordinary loader admits the derived HWIR-only project: " + controlLoad.Error);
        var control = controlLoad.Value!;
        Check(control.Project.ProjectId == controlId && control.Artifacts.Count == 1 &&
            control.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            control.Graph.TopModuleId == session.Graph.TopModuleId &&
            control.CSharpHlsDesignIndex is null && control.CSharpHlsProducerReceipt is null,
            "HWIR-only control retains structural graph without inventing producer receipt or index");

        var hwOnlyCatalog = control.DesignCatalog;
        Check(hwOnlyCatalog is { Kind: StudioCompiledDesignCatalogKind.ManifestDefault,
            Designs.Count: 1, PublicationArtifacts.Count: 1, CanAuthorizeExecution: false } &&
            hwOnlyCatalog.DefaultDesign is { } controlKey &&
            hwOnlyCatalog.Find(controlKey)?.Hwir is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } &&
            hwOnlyCatalog.Find(legacyCatalog!.DefaultDesign!) is null &&
            legacyCatalog.Find(controlKey) is null,
            "same graph bytes cannot transfer catalog keys between distinct loaded publications");

        var controlInspection = control.Artifacts.Single();
        var controlIdentity = ArtifactDocumentIdentity.Capture(control, 1, controlInspection);
        var controlCapture = HwirGraphCapture.Inspect(control, 1).Capture;
        Check(controlIdentity is not null && controlCapture is not null &&
            controlIdentity.ArtifactId == originalIdentity!.ArtifactId &&
            controlIdentity.Sha256 == originalIdentity.Sha256 &&
            controlInspection.ActualSize == originalGraph.ActualSize &&
            controlCapture.IsCurrent(control, 1),
            "identical admitted graph bytes have an independent control-project identity");
        Check(!originalIdentity!.IsAdmitted(control, 1) && !controlIdentity!.IsAdmitted(session, 1) &&
            !originalCapture!.IsCurrent(control, 1) && !controlCapture!.IsCurrent(session, 1),
            "same artifact ID and digest cannot cross project boundaries at the same revision");
        Check(!controlIdentity!.IsAdmitted(control, 2) && !controlCapture!.IsCurrent(control, 2),
            "same project and bytes cannot reuse graph or document identity at another revision");

        var controlRows = StageOverviewProjector.Build(control, stale: false, revision: 1);
        Check(controlRows.Count == 8 && controlRows.Single(row => row.Stage.Id == StageId.Hwir)
            is { Artifact: OverviewArtifactState.Inspected, ObservedItems: > 0 },
            "HWIR-only project exposes the structural stage in the eight-stage overview");
        Check(controlRows.Where(row => row.Stage.Id is not (StageId.Hwir or StageId.Physical))
            .All(row => row.Artifact == OverviewArtifactState.Absent && row.ObservedItems == 0) &&
            controlRows.Single(row => row.Stage.Id == StageId.Physical).Artifact == OverviewArtifactState.NotAssessed,
            "other stages cannot inherit absent artifacts from the full sample");
        Check(controlRows.All(row => row.Execution == OverviewExecutionState.Unknown &&
            row.Evidence == OverviewEvidenceState.Unknown && row.Tool == OverviewToolState.NotInspected),
            "all eight HWIR-only stages remain passive and unqualified");
        var controlPhysical = PhysicalWorkspaceProjection.Build(control, stale: false);
        Check(RtlWorkspaceProjection.From(control, 1).Count == 0 &&
            PhysicalWorkspaceProjection.FindRtlExperimentInput(control, false) is null &&
            controlPhysical.Prerequisites.Single(row => row.Name == "Published RTL candidate").State ==
                PhysicalPrerequisiteState.Absent && !controlPhysical.CanDisplayMetrics && !controlPhysical.CanClaimSignoff,
            "S05/S08 cannot borrow an RTL preview, experiment subject, metrics or signoff from the full sample");
        var missingRoot = await CSharpHlsRootSelection.SelectAsync(control, "missing-root");
        Check(!missingRoot.Success && missingRoot.Value is null,
            "unindexed HWIR-only publication cannot fabricate a selected Core root");
        var staleControl = StageOverviewProjector.Build(control, stale: true, revision: 1);
        Check(staleControl.All(row => row.Artifact == OverviewArtifactState.Stale &&
            row.ObservedItems == 0 && (row.Guide is null || !row.Guide.CanOpen)) &&
            PhysicalWorkspaceProjection.FindRtlExperimentInput(control, true) is null,
            "stale HWIR-only observation has no current stage items or guided actions");
        Check(originalIdentity!.IsAdmitted(session, 1) && originalCapture!.IsCurrent(session, 1) &&
            RtlWorkspaceProjection.From(session, 1).SequenceEqual(originalRtl),
            "inspection of the independent control leaves the full sample's graph and RTL projection intact");
    }
    finally
    {
        Directory.Delete(scratch, recursive: true);
    }
}


if (args.Length == 0)
{
    // Test-only v2 index over existing structural sample bytes. This is not a
    // producer receipt, canonical HWIR proof or source-to-RTL equivalence claim.
    string repository = FindRepositoryRoot();
    string secondManifest = Path.Combine(repository, "samples", "Actual8080", "candidate-projects",
        "GetHigh", "studio.project.json");
    string scratch = Path.Combine(Path.GetTempPath(), "cw-mixed-root-consumer-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        JsonObject first = JsonNode.Parse(await File.ReadAllTextAsync(projectPath))!.AsObject();
        JsonObject second = JsonNode.Parse(await File.ReadAllTextAsync(secondManifest))!.AsObject();
        JsonObject CopyPinned(JsonObject manifest, string manifestPath, string id, string relative)
        {
            var row = manifest["artifacts"]!.AsArray().Single(a => a!["id"]!.GetValue<string>() == id)!
                .DeepClone().AsObject();
            string source = Path.Combine(Path.GetDirectoryName(manifestPath)!, row["relativePath"]!.GetValue<string>());
            File.Copy(source, Path.Combine(scratch, relative));
            row["relativePath"] = relative;
            return row;
        }
        JsonObject graphA = CopyPinned(first, projectPath, "hwir-preview", "a.hwir.json");
        JsonObject graphB = CopyPinned(second, secondManifest, "a00-candidate-graph", "b.hwir.json");
        JsonObject rtlA = CopyPinned(first, projectPath, "scalar_addw.sample.sv", "a.sv");
        string Field(JsonObject row, string name) => row[name]!.GetValue<string>();
        // Property order and explicit nulls follow the v2 reader's canonical
        // wire DTO. Distinct test context pins are never producer credentials.
        object Root(string id, string module, JsonObject graph, JsonObject? rtl) => new
        {
            rootId = id, status = "CandidateHwirPublished", code = "TEST",
            message = "Synthetic mixed-root loader control",
            symbolIdentitySha256 = (string?)null, sourcePath = (string?)null,
            sourceSha256 = (string?)null, declarationStart = (int?)null, declarationLength = (int?)null,
            moduleName = module, designArtifactId = Field(graph, "id"),
            designArtifactSha256 = Field(graph, "sha256"),
            canonicalHwirSha256 = Field(graph, "sha256"), validatorDigest = (string?)null,
            rtlStatus = rtl is null ? "NotRun" : "CandidateOnly", rtlMapping = "Unmapped",
            rtlArtifactId = rtl is null ? null : Field(rtl, "id"),
            rtlArtifactSha256 = rtl is null ? null : Field(rtl, "sha256"),
            rtlCode = "TEST", rtlMessage = "Test only", diagnostics = (object?)null,
            diagnosticsTruncated = false, sourceHwirMappingStatus = "Unmapped",
            sourceHwirMappings = (object?)null, sourceHwirMappingsOmitted = 0
        };
        const string rootA = "test-a-rtl";
        const string rootB = "test-b-hwir";
        byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsDesignIndexReader.SchemaV2,
            snapshotSha256 = new string('a', 64), companionSha256 = new string('b', 64),
            defaultRootId = rootA,
            roots = new[] { Root(rootA, "scalar_addw_preview", graphA, rtlA),
                Root(rootB, "get_high_u16", graphB, null) },
            sourceOffsetUnit = "utf16"
        });
        const string indexPath = "index.json";
        await File.WriteAllBytesAsync(Path.Combine(scratch, indexPath), index);
        var indexRow = new JsonObject
        {
            ["id"] = CSharpHlsDesignIndexReader.ArtifactId, ["kind"] = "candidateRunProvenance",
            ["relativePath"] = indexPath, ["mediaType"] = "application/json",
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(index)), ["byteLength"] = index.Length
        };
        first["projectId"] = "rf6-derived-mixed-root-control";
        first["title"] = "RF6 synthetic mixed-root loader control - NOT VERIFIED";
        first["artifacts"] = new JsonArray(graphA, graphB, rtlA, indexRow);
        string manifestPath = Path.Combine(scratch, "studio.project.json");
        await File.WriteAllTextAsync(manifestPath, first.ToJsonString());

        var opened = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Check(opened.Success && opened.Value is not null, "mixed-root manifest loads: " + opened.Error);
        var mixed = opened.Value!;
        Check(mixed.CSharpHlsDesignIndex is { Roots.Count: 2 } &&
            mixed.CSharpHlsDesignIndex.DefaultRootId == rootA && mixed.CSharpHlsProducerReceipt is null &&
            mixed.Artifacts.Count == 4, "synthetic index is admitted as inventory only, without producer receipt");

        var catalog = mixed.DesignCatalog ?? throw new InvalidDataException("Loader did not attach compiled design catalog.");
        string manifestSha = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(manifestPath)));
        var keyA = new StudioCompiledDesignKey(mixed.Project.ProjectId, manifestSha, rootA);
        var keyB = keyA with { DesignId = rootB };
        Check(catalog.Kind == StudioCompiledDesignCatalogKind.CSharpHlsDesignIndex &&
            catalog.ProjectId == mixed.Project.ProjectId && catalog.ManifestSha256 == manifestSha &&
            catalog.ManifestSha256 == mixed.ProjectManifestSha256!.ToLowerInvariant() &&
            catalog.DesignIndexSchema == CSharpHlsDesignIndexReader.SchemaV2 &&
            catalog.DesignIndexArtifact is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } indexPin &&
            indexPin.RawSha256 == Convert.ToHexStringLower(SHA256.HashData(index)) &&
            indexPin.ByteLength == index.Length &&
            catalog.CoreSnapshotSha256 == new string('a', 64) &&
            catalog.CompanionSha256 == new string('b', 64) &&
            catalog.DefaultDesign == keyA && catalog.Designs.Count == 2 &&
            catalog.PublicationArtifacts.Count == 4 && !catalog.CanAuthorizeExecution,
            "actual loader attaches catalog with exact manifest, index and context pins, not execution authority");
        var designA = catalog.Find(keyA);
        var designB = catalog.Find(keyB);
        Check(designA is { RootId: rootA, ModuleName: "scalar_addw_preview",
            Status: StudioCompiledDesignStatus.CandidateHwirPublished, RtlStatus: "CandidateOnly",
            RtlMapping: "Unmapped", ProfileId: null } &&
            designA.Hwir is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } aPin &&
            aPin.ArtifactId == Field(graphA, "id") && aPin.RawSha256 == Field(graphA, "sha256") &&
            aPin.ByteLength == graphA["byteLength"]!.GetValue<long>() &&
            designA.Rtl is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } rtlPin &&
            rtlPin.ArtifactId == Field(rtlA, "id") && rtlPin.RawSha256 == Field(rtlA, "sha256") &&
            rtlPin.ByteLength == rtlA["byteLength"]!.GetValue<long>(),
            "catalog binds root A to its exact HWIR and RTL without inventing a profile");
        Check(designB is { RootId: rootB, ModuleName: "get_high_u16",
            Status: StudioCompiledDesignStatus.CandidateHwirPublished, RtlStatus: "NotRun",
            Rtl: null, ProfileId: null, TopModuleId: null } &&
            designB.Hwir is { PinStatus: StudioCatalogArtifactPinStatus.Pinned } bPin &&
            bPin.ArtifactId == Field(graphB, "id") && bPin.RawSha256 == Field(graphB, "sha256") &&
            bPin.ByteLength == graphB["byteLength"]!.GetValue<long>() &&
            catalog.PublicationArtifacts.Any(row => row.ArtifactId == Field(rtlA, "id")),
            "catalog retains sibling RTL as publication inventory, not root B RTL");
        Check(catalog.Find(keyA with { ProjectId = session.Project.ProjectId }) is null &&
            catalog.Find(keyA with { ManifestSha256 = new string('0', 64) }) is null &&
            catalog.Find(keyA with { DesignId = rootA.ToUpperInvariant() }) is null,
            "catalog lookup refuses cross-project, cross-manifest and wrong-case design keys");

        var aResult = await CSharpHlsRootSelection.SelectAsync(mixed, rootA);
        Check(aResult.Success && aResult.Value is not null, "select HWIR+RTL root: " + aResult.Error);
        var a = aResult.Value!;
        var aGraph = HwirGraphCapture.Inspect(a, 1).Capture;
        var aRtl = RtlWorkspaceProjection.From(a, 1);
        Check(aGraph is { SelectedRootId: rootA } && aGraph.ArtifactId == Field(graphA, "id") &&
            aGraph.Sha256 == Field(graphA, "sha256") && aGraph.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            aRtl.Count == 1 && aRtl[0].CanDisplay && aRtl[0].Identity.ArtifactId == Field(rtlA, "id") &&
            PhysicalWorkspaceProjection.FindRtlExperimentInput(a, false) is
                { ProducerRootId: rootA, ProducerTop: "scalar_addw_preview" },
            "S03/S05/S08 agree on exact HWIR+RTL root without proof");
        var bResult = await CSharpHlsRootSelection.SelectAsync(a, rootB);
        Check(bResult.Success && bResult.Value is not null, "select HWIR-only root: " + bResult.Error);
        var b = bResult.Value!;
        var bGraph = HwirGraphCapture.Inspect(b, 2).Capture;
        Check(bGraph is { SelectedRootId: rootB } && bGraph.ArtifactId == Field(graphB, "id") &&
            bGraph.Sha256 == Field(graphB, "sha256") && bGraph.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            b.RtlPreviews is { Count: 0 } && b.RtlText is null && b.RtlArtifactPath is null,
            "HWIR-only selection replaces graph and clears decoded RTL");
        Check(RtlWorkspaceProjection.From(b, 2).Count == 0 &&
            PhysicalWorkspaceProjection.FindRtlExperimentInput(b, false) is null &&
            PhysicalWorkspaceProjection.Build(b, false).Prerequisites.Single(p => p.Name == "Published RTL candidate")
                .State == PhysicalPrerequisiteState.NotSupported,
            "publication-wide sibling RTL cannot become selected-root S05/S08 input");
        Check(!aGraph!.IsCurrent(b, 2) && !bGraph!.IsCurrent(a, 1) &&
            b.ProjectManifestSha256 == a.ProjectManifestSha256 &&
            ReferenceEquals(a.Artifacts, b.Artifacts) && ReferenceEquals(a.CSharpHlsDesignIndex, b.CSharpHlsDesignIndex),
            "root switch changes graph identity, not admitted publication inventory");
        var rows = StageOverviewProjector.Build(b, stale: false, revision: 2);
        Check(rows.Count == 8 && rows.All(row => row.Execution == OverviewExecutionState.Unknown &&
            row.Evidence == OverviewEvidenceState.Unknown && row.Tool == OverviewToolState.NotInspected),
            "mixed-root overview grants no execution, evidence or tool authority");
        var missing = await CSharpHlsRootSelection.SelectAsync(b, "missing-root");
        Check(!missing.Success && missing.Value is null && bGraph!.IsCurrent(b, 2),
            "unknown root refusal preserves prior view");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        bool cancelledSelection = false;
        try { _ = await CSharpHlsRootSelection.SelectAsync(b, rootA, cancelled.Token); }
        catch (OperationCanceledException) { cancelledSelection = true; }
        Check(cancelledSelection && bGraph!.IsCurrent(b, 2), "cancelled selection cannot replace prior view");
        var backResult = await CSharpHlsRootSelection.SelectAsync(b, rootA);
        Check(backResult.Success && backResult.Value is not null, "switch back to HWIR+RTL: " + backResult.Error);
        var back = backResult.Value!;
        var backGraph = HwirGraphCapture.Inspect(back, 3).Capture;
        var backRtl = RtlWorkspaceProjection.From(back, 3);
        Check(backGraph is { SelectedRootId: rootA } && backGraph.ArtifactId == aGraph!.ArtifactId &&
            !aGraph.IsCurrent(back, 3) && backRtl.Count == 1 && backRtl[0].CanDisplay &&
            backRtl[0].Identity.ArtifactId == aRtl[0].Identity.ArtifactId &&
            backRtl[0].Identity.Sha256 == aRtl[0].Identity.Sha256 &&
            back.ProjectManifestSha256 == mixed.ProjectManifestSha256 && back.CSharpHlsProducerReceipt is null,
            "A-B-A round trip restores exact root bytes at a new revision without receipt promotion");
        Check(aGraph.IsCurrent(a, 1) && bGraph!.IsCurrent(b, 2) &&
            PhysicalWorkspaceProjection.FindRtlExperimentInput(back, true) is null &&
            !PhysicalWorkspaceProjection.Build(back, false).CanClaimSignoff,
            "prior immutable views remain intact; stale or candidate data cannot claim signoff");

        Check(ReferenceEquals(mixed.DesignCatalog, a.DesignCatalog) &&
            ReferenceEquals(catalog, b.DesignCatalog) && ReferenceEquals(catalog, back.DesignCatalog) &&
            catalog.DefaultDesign == keyA && ReferenceEquals(catalog.Find(keyB), designB),
            "A-B-A selection retains one immutable publication catalog; default is not mutable selection");
        Check(aRtl[0].Identity.SelectedRootId == keyA.DesignId &&
            aRtl[0].Identity.PublicationManifestSha256 == keyA.ManifestSha256 &&
            aRtl[0].Identity.HwirArtifactId == designA!.Hwir!.ArtifactId &&
            aRtl[0].Identity.HwirSha256 == designA.Hwir.RawSha256 &&
            aRtl[0].Identity.Sha256 == designA.Rtl!.RawSha256 &&
            backRtl[0].Identity.PublicationManifestSha256 == keyA.ManifestSha256 &&
            backRtl[0].Identity.Revision != aRtl[0].Identity.Revision,
            "S05 identity agrees with catalog pins while UI revision remains a separate domain");

        // A selected root must re-read the exact admitted bytes, not reuse
        // a graph/preview from a previous selection. Mutate only disposable
        // copies, retain the original length, and restore each input in finally.
        async Task RefuseChangedRoot(string relativePath, string targetRoot,
            StudioWorkspaceSession prior, HwirGraphCapture priorCapture, long revision,
            bool expectRtl)
        {
            string target = Path.Combine(scratch, relativePath);
            byte[] original = await File.ReadAllBytesAsync(target);
            byte[] changed = (byte[])original.Clone();
            // Change an interior ASCII letter without changing file length.
            // Admission must reject the changed digest before parsing.
            int letter = Array.FindIndex(original, value => value == (byte)'a');
            if (letter < 0) throw new InvalidDataException("Test fixture has no mutation byte.");
            changed[letter] = (byte)'b';
            var priorRtl = RtlWorkspaceProjection.From(prior, revision);
            string? priorManifest = prior.ProjectManifestSha256;
            try
            {
                await File.WriteAllBytesAsync(target, changed);
                Check(new FileInfo(target).Length == original.Length &&
                    !SHA256.HashData(changed).SequenceEqual(SHA256.HashData(original)),
                    "same-length mutation changes the selected artifact digest: " + relativePath);
                var refused = await CSharpHlsRootSelection.SelectAsync(prior, targetRoot);
                Check(!refused.Success && refused.Value is null &&
                    !string.IsNullOrWhiteSpace(refused.Error),
                    "selected root refuses changed bytes at read-at-use: " + relativePath);
                var reloaded = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
                Check(!reloaded.Success && reloaded.Value is null,
                    "full publication revalidation refuses the same changed bytes: " + relativePath);
                Check(priorCapture.IsCurrent(prior, revision) &&
                    prior.ProjectManifestSha256 == priorManifest &&
                    prior.CSharpHlsProducerReceipt is null &&
                    RtlWorkspaceProjection.From(prior, revision).SequenceEqual(priorRtl) &&
                    (priorRtl.Count > 0) == expectRtl,
                    "refusal leaves the prior in-memory view intact, not revalidated: " + relativePath);
                Check(ReferenceEquals(prior.DesignCatalog, catalog) && !catalog.CanAuthorizeExecution,
                    "retained catalog is load-time metadata only during read-at-use refusal: " + relativePath);
                var staleRows = StageOverviewProjector.Build(prior, stale: true, revision: revision);
                Check(staleRows.All(row => row.Artifact == OverviewArtifactState.Stale &&
                    row.ObservedItems == 0 && (row.Guide is null || !row.Guide.CanOpen)) &&
                    PhysicalWorkspaceProjection.FindRtlExperimentInput(prior, true) is null,
                    "explicit stale observation grants no current stage items or physical input: " + relativePath);
            }
            finally
            {
                await File.WriteAllBytesAsync(target, original);
            }

            var restored = await CSharpHlsRootSelection.SelectAsync(prior, targetRoot);
            Check(restored.Success && restored.Value is not null &&
                restored.Value.SelectedCSharpHlsRootId == targetRoot &&
                restored.Value.ProjectManifestSha256 == priorManifest &&
                restored.Value.CSharpHlsProducerReceipt is null,
                "restored exact bytes allow explicit root selection without receipt promotion: " + relativePath);
            var revalidated = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
            Check(revalidated.Success && revalidated.Value?.ProjectManifestSha256 == priorManifest,
                "restored publication passes full loader revalidation: " + relativePath);
            Check(ReferenceEquals(restored.Value!.DesignCatalog, catalog) &&
                revalidated.Value!.DesignCatalog is { } freshCatalog &&
                !ReferenceEquals(freshCatalog, catalog) && !freshCatalog.CanAuthorizeExecution &&
                freshCatalog.DefaultDesign == keyA && freshCatalog.Find(keyA) == designA &&
                freshCatalog.Find(keyB) == designB,
                "reloading exact bytes recreates equivalent catalog keys, not a reused session object: " + relativePath);
        }
        await RefuseChangedRoot("b.hwir.json", rootB, back, backGraph!, 3, expectRtl: true);
        await RefuseChangedRoot("a.sv", rootA, b, bGraph!, 2, expectRtl: false);
    }
    finally { Directory.Delete(scratch, recursive: true); }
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
