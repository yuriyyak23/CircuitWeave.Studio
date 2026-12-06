using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces.VcdIndex;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args.Length == 1 && args[0] == "--formal-candidate-self-test")
{
    FormalRunCandidateSmoke.Run();
    return;
}

if (args.Length >= 1 && args[0] == "--prototype-candidate-handoff-reader")
{
    PrototypeCandidateHandoffReaderSmokeEntry.Run(args);
    return;
}

bool csrCandidate = args.Length == 2 && args[1] == "--csr-candidate";
bool powerControlCsrCandidate = args.Length == 2 && args[1] == "--power-control-csr-candidate";
bool vectorPodCsrCandidate = args.Length == 2 && args[1] == "--vector-pod-csr-candidate";
bool immediateDispatchCandidate = args.Length == 2 && args[1] == "--immediate-dispatch-candidate";
bool unsupportedImmediateDispatchCandidate = args.Length == 2 && args[1] == "--unsupported-immediate-dispatch-candidate";
bool vectorPodLegacyCandidate = args.Length == 2 && args[1] == "--vector-pod-csr-legacy-candidate";
bool unsupportedVectorPodReceipt = args.Length == 2 && args[1] == "--unsupported-vector-pod-receipt";
bool schedulerRunEvidence = args.Length == 2 && args[1] == "--scheduler-run-evidence";
bool schedulerCycleCounter = args.Length == 2 && args[1] == "--scheduler-cycle-counter";
bool stageflowCsrSemantics = args.Length == 2 && args[1] == "--stageflow-csr-semantics";
bool smtRankTail = args.Length == 2 && args[1] == "--smt-rank-tail";
bool smtRankCollected = args.Length == 2 && args[1] == "--smt-rank-collected";
bool csrStorageEventCrosscheck = args.Length == 2 && args[1] == "--csr-storage-event-crosscheck";
bool memoryLogicalEventCandidate = args.Length == 2 && args[1] == "--memory-logical-event-candidate";
bool pipelineMemoryStepReceipts = args.Length == 2 && args[1] == "--pipeline-memory-step-receipts";
bool assistRankedCandidateChain = args.Length == 2 && args[1] == "--assist-ranked-candidate-chain";
bool assistReservation = args.Length == 2 && args[1] == "--assist-reservation";
bool assistAttemptChain = args.Length == 2 && args[1] == "--assist-attempt-chain";
bool stageBLane = args.Length == 2 && args[1] == "--stage-b-lane";
bool smtAssistRankReachability = args.Length == 2 && args[1] == "--smt-assist-rank-reachability";
bool consumedDecodedBundleSlots = args.Length == 2 && args[1] == "--consumed-decoded-bundle-slots";
bool pageFaultDelivery = args.Length == 2 && args[1] == "--pagefault-delivery";
bool stageAwareFaultWinner = args.Length == 2 && args[1] == "--stage-aware-fault-winner";
bool trapEntryRetire = args.Length == 2 && args[1] == "--trap-entry-retire";
bool schedulerTdmPhase = args.Length == 2 && args[1] == "--scheduler-tdm-phase";
bool vectorSegmentRead = args.Length == 2 && args[1] == "--vector-segment-read";
bool schedulerTdmLegacyRank = args.Length == 2 && args[1] == "--scheduler-tdm-legacy-rank";
bool schedulerTdmPortState = args.Length == 2 && args[1] == "--scheduler-tdm-port-state";
bool smtLegalityGuardPlane = args.Length == 2 && args[1] == "--smt-legality-guard-plane";
bool pageFaultComposed = args.Length == 2 && args[1] == "--pagefault-composed";
bool pageFaultComposedV2 = args.Length == 2 && args[1] == "--pagefault-composed-v2";
bool smtDuplicateRetry = args.Length == 2 && args[1] == "--smt-duplicate-retry";
bool smtNominationRepeat = args.Length == 2 && args[1] == "--smt-nomination-repeat";
bool formalCandidateBundle = args.Length == 2 && args[1] == "--formal-candidate-bundle";
bool genericWorkspace = args.Length == 2 && args[1] == "--generic-workspace";
bool multiplywordCleanBaseline = args.Length == 2 && args[1] == "--multiplyword-clean-baseline";
if (!csrCandidate && !powerControlCsrCandidate && !vectorPodCsrCandidate && !immediateDispatchCandidate && !unsupportedImmediateDispatchCandidate && !vectorPodLegacyCandidate && !unsupportedVectorPodReceipt && !schedulerRunEvidence && !schedulerCycleCounter && !stageflowCsrSemantics && !smtRankTail && !smtRankCollected && !csrStorageEventCrosscheck && !memoryLogicalEventCandidate && !pipelineMemoryStepReceipts && !assistRankedCandidateChain && !assistReservation && !assistAttemptChain && !stageBLane && !smtAssistRankReachability && !consumedDecodedBundleSlots && !pageFaultDelivery && !stageAwareFaultWinner && !trapEntryRetire && !schedulerTdmPhase && !vectorSegmentRead && !schedulerTdmLegacyRank && !schedulerTdmPortState && !smtLegalityGuardPlane && !pageFaultComposed && !pageFaultComposedV2 && !smtDuplicateRetry && !smtNominationRepeat && !formalCandidateBundle && !genericWorkspace && !multiplywordCleanBaseline && args.Length is not (1 or 4))
    throw new ArgumentException("Usage: EXT08 ProducerBundleProbe <studio.project.json> [source-sha256 source-commit source-kind] | <studio.project.json> --csr-candidate | --power-control-csr-candidate | --vector-pod-csr-candidate");

var projectPath = Path.GetFullPath(args[0]);
if (multiplywordCleanBaseline)
{
    var result = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    if (!result.Success || result.Value is not { } session)
        throw new InvalidDataException("Clean MultiplyWord publication rejected by Studio: " + result.Error);

    string[] expectedIds = ["bridge-provenance", "dot", "hwir", "scalar-mlir", "source-map"];
    Require(session.Project.SchemaVersion == StudioContractVersions.Project &&
            session.Project.ProjectId == "hybridcpu-multiplyword" &&
            session.Project.DefaultGraphArtifactId == "hwir",
        "fresh MultiplyWord publication is admitted under the Studio project contract");
    Require(session.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            session.Graph.Nodes.Count > 0 && session.Graph.TopModuleId.Length > 0,
        "published HWIR imports as a non-empty StructuralOnly graph");
    Require(session.Project.Artifacts.Select(item => item.Id).Order(StringComparer.Ordinal)
                .SequenceEqual(expectedIds.Order(StringComparer.Ordinal), StringComparer.Ordinal) &&
            session.Project.Artifacts.ToDictionary(item => item.Id, item => item.Kind, StringComparer.Ordinal)
                .OrderBy(item => item.Key, StringComparer.Ordinal)
                .SequenceEqual(new Dictionary<string, StudioArtifactKind>(StringComparer.Ordinal)
                {
                    ["bridge-provenance"] = StudioArtifactKind.BridgeProvenance,
                    ["dot"] = StudioArtifactKind.DotGraph,
                    ["hwir"] = StudioArtifactKind.HardwareIr,
                    ["scalar-mlir"] = StudioArtifactKind.Mlir,
                    ["source-map"] = StudioArtifactKind.SourceMap
                }.OrderBy(item => item.Key, StringComparer.Ordinal)) &&
            session.Artifacts.Count == expectedIds.Length &&
            session.Artifacts.All(item => item.HasDeclaredDigest &&
                item.ActualSize == item.Artifact.ByteLength &&
                string.Equals(item.ActualSha256, item.Artifact.Sha256, StringComparison.OrdinalIgnoreCase)),
        "all five declared publication artifacts are present and match manifest SHA-256 and byte length");
    Require(session.SourceMap is { Mappings.Count: > 0 } sourceMap &&
            sourceMap.SnapshotId == session.Project.ProjectId &&
            session.BridgeProvenance is not null &&
            session.Artifacts.Any(item => item.Artifact.Id == "bridge-provenance" &&
                item.Artifact.Kind == StudioArtifactKind.BridgeProvenance),
        "source map and bridge provenance are available as ordinary pinned artifacts");

    string root = Path.GetDirectoryName(projectPath)!;
    async Task<StudioLoadResult<StudioWorkspaceSession>> MutatedCopyAsync(string caseName,
        Action<string, JsonObject> mutate)
    {
        string scratch = Path.Combine(Path.GetTempPath(), "cwstudio-ext08-multiplyword-" +
            caseName + "-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyTreeWithoutReparsePoints(root, scratch);
            string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
            JsonObject manifest = JsonNode.Parse(await File.ReadAllBytesAsync(copiedManifest))!.AsObject();
            mutate(scratch, manifest);
            await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
            return await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        }
        finally
        {
            if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
        }
    }

    var staleSha = await MutatedCopyAsync("sha", (_, manifest) =>
    {
        JsonObject hwir = manifest["artifacts"]!.AsArray().Select(node => node!.AsObject())
            .Single(item => item["id"]!.GetValue<string>() == "hwir");
        hwir["sha256"] = new string('0', 64);
    });
    Require(!staleSha.Success && staleSha.Error == "Artifact SHA-256 mismatch.",
        "a stale declared SHA-256 pin is refused");

    var staleSize = await MutatedCopyAsync("size", (scratch, manifest) =>
    {
        JsonObject hwir = manifest["artifacts"]!.AsArray().Select(node => node!.AsObject())
            .Single(item => item["id"]!.GetValue<string>() == "hwir");
        hwir["byteLength"] = hwir["byteLength"]!.GetValue<long>() + 1;
    });
    Require(!staleSize.Success && staleSize.Error == "Artifact byte length differs from manifest.",
        "a manifest byte-length mismatch is refused");

    var missing = await MutatedCopyAsync("missing", (scratch, manifest) =>
    {
        JsonObject hwir = manifest["artifacts"]!.AsArray().Select(node => node!.AsObject())
            .Single(item => item["id"]!.GetValue<string>() == "hwir");
        string missingPath = Path.Combine(scratch, hwir["relativePath"]!.GetValue<string>());
        File.Delete(missingPath);
    });
    Require(!missing.Success && missing.Error == "Artifact path escapes workspace or does not exist.",
        "a missing referenced HWIR is refused with the artifact-path missing diagnostic");

    var unsupportedVersion = await MutatedCopyAsync("version", (_, manifest) =>
        manifest["schemaVersion"] = "cwstudio.project/v999");
    Require(!unsupportedVersion.Success && unsupportedVersion.Error ==
            "Unsupported Studio schemaVersion (expected " + StudioContractVersions.Project + ").",
        "an unsupported project schema version is refused with the exact schema diagnostic");

    Console.WriteLine("EXT08 clean MultiplyWord E2E PASS: 5 pinned artifacts admitted; SHA/size/missing/version mutations refused on disposable copies; StructuralOnly; no EDA/proof claim.");
    return;
}
if (genericWorkspace)
{
    var result = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    if (!result.Success || result.Value is not { } genericSession)
        throw new InvalidDataException("Generic producer workspace rejected by Studio: " + result.Error);
    Require(genericSession.Project.SchemaVersion == StudioContractVersions.Project &&
            genericSession.Project.ProjectId == "hybridcpu-typed-slot-facts",
        "typed-slot publication is admitted through the generic Studio v1 project contract");
    Require(genericSession.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            genericSession.Graph.Nodes.Count > 0 && genericSession.Graph.TopModuleId.Length > 0,
        "default HWIR is imported as a bounded structural-only graph");
    Require(genericSession.Project.DefaultGraphArtifactId == "hwir" &&
            genericSession.Artifacts.Count == genericSession.Project.Artifacts.Count &&
            genericSession.Artifacts.All(item => item.HasDeclaredDigest &&
                item.ActualSize == item.Artifact.ByteLength &&
                string.Equals(item.ActualSha256, item.Artifact.Sha256, StringComparison.OrdinalIgnoreCase)),
        "all manifest artifacts are staged and match declared byte lengths and SHA-256 pins");
    Require(genericSession.Artifacts.Any(item => item.Artifact.Id == "typed-slot-rtl" &&
                item.Artifact.Kind == StudioArtifactKind.SystemVerilog) &&
            genericSession.Artifacts.Any(item => item.Artifact.Id == "typed-slot-run-receipt" &&
                item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance),
        "candidate RTL and receipt remain ordinary published artifacts without a specialized receipt projection");
    string genericScratch = Path.Combine(Path.GetTempPath(), "cwstudio-ext08-generic-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, genericScratch);
        string copiedManifest = Path.Combine(genericScratch, Path.GetFileName(projectPath));
        JsonObject tampered = JsonNode.Parse(await File.ReadAllBytesAsync(copiedManifest))!.AsObject();
        JsonObject staleHwir = tampered["artifacts"]!.AsArray()
            .Select(node => node!.AsObject())
            .Single(node => node["id"]!.GetValue<string>() == "hwir");
        staleHwir["sha256"] = new string('0', 64);
        await File.WriteAllTextAsync(copiedManifest, tampered.ToJsonString());
        var stale = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(!stale.Success && stale.Error?.Contains("Artifact SHA-256 mismatch: hwir", StringComparison.Ordinal) == true,
            "a well-formed stale HWIR pin fails closed without preventing the real publication from being changed");
    }
    finally
    {
        if (Directory.Exists(genericScratch)) Directory.Delete(genericScratch, recursive: true);
    }
    Console.WriteLine($"EXT08 generic typed-slot workspace PASS: {genericSession.Artifacts.Count} manifest artifacts opened and hash/size checked; stale HWIR pin refused; graph StructuralOnly; producer claims unqualified; no EDA tool or proof.");
    return;
}
if (formalCandidateBundle)
{
    var result = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    if (!result.Success || result.Value is not { } formalWorkspace)
        throw new InvalidDataException("EXT14 formal bundle rejected by Studio: " + result.Error);
    Require(formalWorkspace.Project.ProjectId == "ext14project" && formalWorkspace.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "formal producer bundle opens with its structural-only project identity");
    var candidate = formalWorkspace.FormalRunCandidates?.SingleOrDefault();
    Require(candidate is { ToolId: "sby", ToolVersion: "0.0-test", ProofScopeId: "scope_sby",
                ClaimedStatus: "PASS", ReportArtifactId: "ext14-005", WitnessCount: 0 } &&
            formalWorkspace.Diagnostics.Any(item => item.Contains("Formal NotRun", StringComparison.Ordinal)),
        "published candidate receipt reaches the Studio loader with exact tool/scope/report and remains Formal NotRun");
    var report = formalWorkspace.Artifacts.Single(item => item.Artifact.Id == "ext14-005");
    Require(report.Artifact.Kind == StudioArtifactKind.VerificationReport &&
            report.HasDeclaredDigest && report.ActualSize == report.Artifact.ByteLength,
        "linked raw formal report is manifest-bound in the loaded Studio snapshot");
    Console.WriteLine("EXT08 EXT14 end-to-end PASS: published SBY candidate loads as UNQUALIFIED; StructuralOnly/Formal NotRun; no EDA tool or proof.");
    return;
}
if (vectorPodCsrCandidate)
{
    await VerifyVectorPodCsrCandidate(projectPath);
    return;
}
if (schedulerRunEvidence)
{
    await VerifySchedulerRunEvidence(projectPath);
    return;
}
if (schedulerCycleCounter)
{
    await VerifySchedulerCycleCounter(projectPath);
    return;
}
if (stageflowCsrSemantics)
{
    await VerifyStageflowCsrSemantics(projectPath);
    return;
}
if (smtRankTail)
{
    await VerifySmtRankTail(projectPath);
    return;
}
if (smtRankCollected)
{
    await VerifySmtRankCollected(projectPath);
    return;
}
if (csrStorageEventCrosscheck)
{
    await VerifyCsrStorageEventCrosscheck(projectPath);
    return;
}
if (memoryLogicalEventCandidate)
{
    await VerifyMemoryLogicalEventCandidate(projectPath);
    return;
}
if (pipelineMemoryStepReceipts)
{
    await VerifyPipelineMemoryStepReceipts(projectPath);
    return;
}
if (assistRankedCandidateChain)
{
    await VerifyAssistRankedCandidateChain(projectPath);
    return;
}
if (assistReservation)
{
    await VerifyAssistReservation(projectPath);
    return;
}
if (assistAttemptChain)
{
    await VerifyAssistAttemptChain(projectPath);
    return;
}
if (stageBLane)
{
    await VerifyStageBLane(projectPath);
    return;
}
if (smtAssistRankReachability)
{
    await VerifySmtAssistRankReachability(projectPath);
    return;
}
if (consumedDecodedBundleSlots)
{
    await VerifyConsumedDecodedBundleSlots(projectPath);
    return;
}
if (pageFaultDelivery)
{
    await VerifyPageFaultDelivery(projectPath);
    return;
}
if (stageAwareFaultWinner)
{
    await VerifyStageAwareFaultWinner(projectPath);
    return;
}
if (trapEntryRetire)
{
    await VerifyTrapEntryRetire(projectPath);
    return;
}
if (schedulerTdmPhase)
{
    await VerifySchedulerTdmPhase(projectPath);
    return;
}
if (vectorSegmentRead)
{
    await VerifyVectorSegmentRead(projectPath);
    return;
}
if (schedulerTdmLegacyRank)
{
    await VerifySchedulerTdmLegacyRank(projectPath, "scheduler-tdm-source-mask-publication-v1");
    return;
}
if (schedulerTdmPortState)
{
    await VerifySchedulerTdmLegacyRank(projectPath, "scheduler-tdm-port-state-publication-v2");
    return;
}
if (smtLegalityGuardPlane)
{
    await VerifySmtLegalityGuardPlane(projectPath);
    return;
}
if (pageFaultComposed)
{
    await VerifyPageFaultComposed(projectPath);
    return;
}
if (pageFaultComposedV2)
{
    await VerifyPageFaultComposedV2(projectPath);
    return;
}
if (smtDuplicateRetry)
{
    await VerifySmtDuplicateRetry(projectPath);
    return;
}
if (smtNominationRepeat)
{
    await VerifySmtNominationRepeat(projectPath);
    return;
}
if (immediateDispatchCandidate)
{
    await VerifyImmediateDispatchCandidate(projectPath);
    return;
}
if (unsupportedImmediateDispatchCandidate)
{
    var unsupported = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(unsupported.Success && unsupported.Value is { ImmediateDispatchReceipt: null } unsupportedWorkspace &&
        unsupportedWorkspace.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        unsupportedWorkspace.Diagnostics.Any(d => d.Contains("receipt observation unavailable", StringComparison.Ordinal)),
        "unsupported expanded dispatch receipt remains data-only unavailable while structural project loads");
    Console.WriteLine("EXT08 unsupported dispatch profile PASS: structural fallback retained; no candidate receipt interpretation or tool launch.");
    return;
}
if (vectorPodLegacyCandidate)
{
    await VerifyLegacyVectorPodCsrCandidate(projectPath);
    return;
}
if (unsupportedVectorPodReceipt)
{
    var unsupported = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(unsupported.Success && unsupported.Value is { VectorPodCsrReceipts: null, LegacyVectorPodCsrReceipts: null } unavailable &&
        unavailable.Project.ProjectId == VectorPodCsrReceiptReader.SupportedProjectId &&
        unavailable.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        unavailable.Diagnostics.Any(d => d.Contains("receipt observation unavailable", StringComparison.Ordinal)),
        "unsupported VectorPod receipt tuple remains unavailable without preventing structural project load: " +
        (unsupported.Error ?? string.Join(" | ", unsupported.Value?.Diagnostics ?? Array.Empty<string>())));
    Console.WriteLine("EXT08 unsupported VectorPod receipt PASS: exact profiles not conflated; structural fallback retained.");
    return;
}
if (powerControlCsrCandidate)
{
    await VerifyPowerControlCsrCandidate(projectPath);
    return;
}
var expectedSourceSha = args.Length == 4 ? args[1] : "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe";
var expectedSourceCommit = args.Length == 4 ? args[2] : "6946ccab9d888f7dae0a4d8e18480f436138acd9";
var expectedSourceKind = args.Length == 4 ? args[3] : "pinnedGolden";
var loader = new StudioWorkspaceLoader();
var loaded = await loader.OpenAsync(projectPath);
if (!loaded.Success || loaded.Value is null)
    throw new InvalidDataException("Producer bundle refused: " + loaded.Error);

var workspace = loaded.Value;
Require(workspace.Project.SchemaVersion == StudioContractVersions.Project,
    "producer project schema is the Studio v1 contract");
Require(csrCandidate
        ? workspace.Project.ProjectId == "hybridcpu-csr-access"
        : workspace.Project.ProjectId is "hybridcpu-addword" or "hybridcpu-working-addword",
    csrCandidate ? "expected the producer CSR access candidate project" : "expected a producer AddWord candidate project");
Require(workspace.Project.DefaultGraphArtifactId == "hwir" &&
        workspace.Graph.SchemaVersion == StudioContractVersions.Graph &&
        workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly,
    "default HWIR is admitted as structural-only");
Require(workspace.Graph.Nodes.Count > 0 && workspace.Graph.TopModuleId.Length > 0,
    "producer HWIR graph has a bounded top-level projection");
Require(workspace.Artifacts.Count == workspace.Project.Artifacts.Count &&
        workspace.Artifacts.All(a => a.HasDeclaredDigest && a.ActualSize == a.Artifact.ByteLength &&
            string.Equals(a.ActualSha256, a.Artifact.Sha256, StringComparison.OrdinalIgnoreCase)),
    "all declared producer artifacts match their byte lengths and SHA-256 pins");
var candidateRtl = workspace.Artifacts.SingleOrDefault(a => a.Artifact.Id == "windows-candidate-rtl");
var candidateWaveform = workspace.Artifacts.SingleOrDefault(a => a.Artifact.Id == "windows-candidate-waveform");
var candidateReceipt = workspace.Artifacts.SingleOrDefault(a => a.Artifact.Id == "windows-candidate-receipt");
if (csrCandidate)
{
    Require(workspace.SourceMap is { SchemaVersion: StudioContractVersions.SourceMap } csrMap &&
            csrMap.SnapshotId == workspace.Project.ProjectId && csrMap.Mappings.Count == 35 &&
            csrMap.Mappings.Select(m => m.Source.Commit).Distinct(StringComparer.Ordinal).Count() == 1 &&
            csrMap.Mappings.All(m => m.Source.Commit.Length == 40 && m.Source.Commit.All(char.IsAsciiHexDigit)),
        "CSR source map is imported with bounded source mappings");
    var runReceiptArtifact = workspace.Artifacts.SingleOrDefault(a => a.Artifact.Id == "csr-access-run-receipt");
    Require(runReceiptArtifact is not null && candidateRtl is null && candidateWaveform is null && candidateReceipt is null,
        "CSR run receipt is distinct from the AddWord Windows RTL/VCD receipt");
    using var csrReceipt = JsonDocument.Parse(await File.ReadAllBytesAsync(runReceiptArtifact!.AbsolutePath));
    var csrRoot = csrReceipt.RootElement;
    bool hasRunHwir = workspace.Artifacts.Any(a => a.Artifact.Id == "csr-access-run-hwir");
    Require(workspace.CsrCandidateRunReceipt is { } view && view.SourceVectorCount == 105808 &&
            view.SimulatedVectorCount == 105808 && view.Artifacts.Count == 7 &&
            view.RunHwirArtifactMatchesReceipt == hasRunHwir &&
            view.PublishedPreviewSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == "hwir").ActualSha256 &&
            view.Trust.Contains("StructuralOnly", StringComparison.Ordinal) &&
            workspace.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "import-time CSR receipt view distinguishes run-HWIR bytes from the published preview and stays StructuralOnly/Formal NotRun");
    string ArtifactDigest(string id) => workspace.Artifacts.Single(a => a.Artifact.Id == id).ActualSha256;
    bool ReceiptBinds(string field, string artifactId) =>
        string.Equals(csrRoot.GetProperty(field).GetString(), ArtifactDigest(artifactId), StringComparison.OrdinalIgnoreCase);
    bool ValidDigest(string field)
    {
        var value = csrRoot.GetProperty(field).GetString();
        return value is { Length: 64 } && value.All(Uri.IsHexDigit);
    }
    Require(csrRoot.GetProperty("schema").GetString() == "circuitweave.csr-access-run/v1" &&
        csrRoot.GetProperty("status").GetString() == "candidate-rtl-simulated" &&
        csrRoot.GetProperty("trust").GetString() == "StructuralOnly; candidate simulation is not Golden equivalence" &&
        csrRoot.GetProperty("sourceVectorCount").GetInt32() == 105808 &&
        csrRoot.GetProperty("simulatedVectorCount").GetInt32() == 105808 &&
        csrRoot.GetProperty("simulationResult").GetString() == "PASS CsrAccess: 105808 raw-enum expectation vectors" &&
        ValidDigest("hwirSha256") && ValidDigest("hwirArtifactSha256") &&
        ReceiptBinds("mlirSha256", "csr-access-mlir") &&
        ReceiptBinds("rtlSha256", "csr-access-rtl") &&
        ReceiptBinds("vectorsSha256", "csr-access-vectors") &&
        ReceiptBinds("simulationLogSha256", "csr-access-simulation") &&
        ReceiptBinds("circtLogSha256", "csr-access-circt-log") &&
        ReceiptBinds("iverilogLogSha256", "csr-access-iverilog-log") &&
        ReceiptBinds("testbenchSha256", "csr-access-testbench"),
        "CSR receipt hashes for published MLIR/RTL/vectors/logs match; candidate hashes remain non-Golden");
    if (hasRunHwir)
    {
        Require(ReceiptBinds("hwirArtifactSha256", "csr-access-run-hwir") &&
                string.Equals(csrRoot.GetProperty("hwirArtifactSha256").GetString(),
                    workspace.CsrCandidateRunReceipt!.RunHwirArtifactSha256, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(workspace.CsrCandidateRunReceipt.PublishedPreviewSha256,
                    workspace.CsrCandidateRunReceipt.RunHwirArtifactSha256, StringComparison.OrdinalIgnoreCase),
            "CSR receipt binds the separately published canonical run-HWIR bytes while the Studio preview keeps its own digest");
    }
    else
        Require(workspace.CsrCandidateRunReceipt is { RunHwirArtifactMatchesReceipt: false } &&
                workspace.Diagnostics.Any(d => d.Contains("does not include the candidate run-HWIR bytes", StringComparison.Ordinal)),
            "legacy CSR publication clearly reports that run-HWIR bytes are unavailable for receipt verification");
    Require(workspace.BuildState?.Status != "verified" && workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "CSR candidate simulation does not promote producer trust or BuildState");

    string receiptText = await File.ReadAllTextAsync(runReceiptArtifact.AbsolutePath);
    IReadOnlyList<StudioCapturedSourceFile> capturedCsrSources = workspace.SourceInventory?.CapturedSourceFiles
        ?? throw new InvalidDataException("CSR access source inventory is unavailable to the probe.");
    var unrelatedCsrSource = capturedCsrSources.First(item =>
        !item.Path.Replace('\\', '/').EndsWith("/CloseToHSL/Core/Architecture/Registers/CSR/CsrFile.cs", StringComparison.OrdinalIgnoreCase) &&
        !item.Path.Replace('\\', '/').EndsWith("/CloseToHSL/Core/Architecture/Registers/CSR/CsrAccessPolicy.cs", StringComparison.OrdinalIgnoreCase) &&
        capturedCsrSources.Count(other => string.Equals(other.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)) == 1);
    JsonObject substitutedSourceReceipt = (JsonNode.Parse(receiptText) ?? throw new InvalidDataException()).AsObject();
    substitutedSourceReceipt["sourceSha256"]!["csrFile"] = unrelatedCsrSource.Sha256;
    byte[] substitutedSourceBytes = System.Text.Encoding.UTF8.GetBytes(substitutedSourceReceipt.ToJsonString());
    string substitutedSourceDigest = Convert.ToHexString(SHA256.HashData(substitutedSourceBytes)).ToLowerInvariant();
    StudioArtifactInspection[] substitutedSourceInspections = workspace.Artifacts.Select(item =>
        item.Artifact.Id == runReceiptArtifact.Artifact.Id
            ? item with { Artifact = item.Artifact with { Sha256 = substitutedSourceDigest, ByteLength = substitutedSourceBytes.Length },
                ActualSha256 = substitutedSourceDigest, ActualSize = substitutedSourceBytes.Length }
            : item).ToArray();
    bool unrelatedSourceSubstitutionRejected = false;
    try
    {
        new CsrCandidateRunReceiptReader().Read(
            workspace.Project with { Artifacts = substitutedSourceInspections.Select(item => item.Artifact).ToArray() },
            substitutedSourceInspections, substitutedSourceBytes,
            capturedSourceFiles: capturedCsrSources);
    }
    catch (InvalidDataException) { unrelatedSourceSubstitutionRejected = true; }
    Require(unrelatedSourceSubstitutionRejected,
        "CSR receipt rejects a unique unrelated captured-source digest substituted for csrFile");
    var unrelatedPolicySource = capturedCsrSources.First(item =>
        !item.Path.Replace('\\', '/').EndsWith("/CloseToHSL/Core/Architecture/Registers/CSR/CsrFile.cs", StringComparison.OrdinalIgnoreCase) &&
        !item.Path.Replace('\\', '/').EndsWith("/CloseToHSL/Core/Architecture/Registers/CSR/CsrAccessPolicy.cs", StringComparison.OrdinalIgnoreCase) &&
        capturedCsrSources.Count(other => string.Equals(other.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)) == 1);
    JsonObject substitutedPolicyReceipt = (JsonNode.Parse(receiptText) ?? throw new InvalidDataException()).AsObject();
    substitutedPolicyReceipt["sourceSha256"]!["policy"] = unrelatedPolicySource.Sha256;
    byte[] substitutedPolicyBytes = System.Text.Encoding.UTF8.GetBytes(substitutedPolicyReceipt.ToJsonString());
    string substitutedPolicyDigest = Convert.ToHexString(SHA256.HashData(substitutedPolicyBytes)).ToLowerInvariant();
    StudioArtifactInspection[] substitutedPolicyInspections = workspace.Artifacts.Select(item =>
        item.Artifact.Id == runReceiptArtifact.Artifact.Id
            ? item with { Artifact = item.Artifact with { Sha256 = substitutedPolicyDigest, ByteLength = substitutedPolicyBytes.Length },
                ActualSha256 = substitutedPolicyDigest, ActualSize = substitutedPolicyBytes.Length }
            : item).ToArray();
    bool unrelatedPolicySubstitutionRejected = false;
    try
    {
        new CsrCandidateRunReceiptReader().Read(
            workspace.Project with { Artifacts = substitutedPolicyInspections.Select(item => item.Artifact).ToArray() },
            substitutedPolicyInspections, substitutedPolicyBytes,
            capturedSourceFiles: capturedCsrSources);
    }
    catch (InvalidDataException) { unrelatedPolicySubstitutionRejected = true; }
    Require(unrelatedPolicySubstitutionRejected,
        "CSR receipt rejects a unique unrelated captured-source digest substituted for policy");
    void Refuse(string text, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null, CancellationToken cancellationToken = default)
    {
        bool rejected = false;
        try
        {
            new CsrCandidateRunReceiptReader().Read(project ?? workspace.Project,
                artifacts ?? workspace.Artifacts, System.Text.Encoding.UTF8.GetBytes(text), cancellationToken);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException) { rejected = true; }
        Require(rejected, "CSR receipt reader refuses " + name);
    }
    string MutateJson(Action<JsonObject> edit)
    {
        JsonObject candidate = (JsonNode.Parse(receiptText) ?? throw new InvalidDataException()).AsObject();
        edit(candidate);
        return candidate.ToJsonString();
    }
    Refuse(receiptText.Replace("\"schema\":", "\"schema\": \"duplicate\", \"schema\":", StringComparison.Ordinal), "duplicate keys");
    Refuse(receiptText.Replace("\"schema\":", "\"extra\": true, \"schema\":", StringComparison.Ordinal), "unknown properties");
    Refuse(MutateJson(root => root.Remove("circtVersion")), "missing root property");
    Refuse(MutateJson(root => root["sourceSha256"]!.AsObject().Remove("policy")), "missing nested property");
    Refuse(MutateJson(root => root["schema"] = 3), "wrong JSON value type");
    Refuse(MutateJson(root => root["hwirSha256"] = "not-a-digest"), "invalid digest syntax");
    Refuse(MutateJson(root => root["sourceVectorCount"] = 0), "invalid counts");
    Refuse(MutateJson(root => root["status"] = "verified"), "trust-raising status");
    Refuse(receiptText.Replace("raw-enum expectation vectors", "raw-enum \\u202Eexpectation vectors", StringComparison.Ordinal), "bidi formatting in display text");
    Refuse(MutateJson(root => root["simulationResult"] = string.Concat("invalid ", (char)0xD800, " surrogate")), "invalid surrogate in display text");
    Refuse(MutateJson(root => root["mlirSha256"] = new string('0', 64)), "artifact digest mismatch");
    if (hasRunHwir)
        Refuse(MutateJson(root => root["hwirArtifactSha256"] = new string('0', 64)), "run-HWIR receipt digest mismatch");
    Refuse(receiptText, "wrong project identity", workspace.Project with { ProjectId = "other-project" });
    Refuse(receiptText, "missing linked artifacts", artifacts: workspace.Artifacts.Where(a => a.Artifact.Id != "csr-access-rtl").ToArray());
    Refuse(receiptText, "duplicate or extra inspected artifacts", artifacts: workspace.Artifacts.Append(workspace.Artifacts[0]).ToArray());
    Refuse(receiptText + " ", "stale receipt bytes");
    byte[] oversizedReceipt = System.Text.Encoding.UTF8.GetBytes(new string(' ', 16 * 1024 + 1));
    string oversizedDigest = Convert.ToHexString(SHA256.HashData(oversizedReceipt)).ToLowerInvariant();
    StudioArtifactInspection[] oversizedInspection = workspace.Artifacts.Select(a => a.Artifact.Id == "csr-access-run-receipt"
        ? a with { Artifact = a.Artifact with { Sha256 = oversizedDigest, ByteLength = oversizedReceipt.Length },
            ActualSha256 = oversizedDigest, ActualSize = oversizedReceipt.Length } : a).ToArray();
    Refuse(System.Text.Encoding.UTF8.GetString(oversizedReceipt), "oversized receipt bytes",
        workspace.Project with { Artifacts = oversizedInspection.Select(a => a.Artifact).ToArray() }, oversizedInspection);
    bool cancellationObserved = false;
    try
    {
        new CsrCandidateRunReceiptReader().Read(workspace.Project, workspace.Artifacts,
            System.Text.Encoding.UTF8.GetBytes(receiptText), new CancellationToken(canceled: true));
    }
    catch (OperationCanceledException) { cancellationObserved = true; }
    Require(cancellationObserved, "CSR receipt reader honors cancellation before parsing");
    StudioArtifactInspection[] wrongKind = workspace.Artifacts.Select(a => a.Artifact.Id == "csr-access-rtl"
        ? a with { Artifact = a.Artifact with { Kind = StudioArtifactKind.HardwareIr } } : a).ToArray();
    Refuse(receiptText, "wrong linked artifact kind",
        workspace.Project with { Artifacts = wrongKind.Select(a => a.Artifact).ToArray() }, wrongKind);
    StudioArtifactInspection[] wrongPin = workspace.Artifacts.Select(a => a.Artifact.Id == "csr-access-rtl"
        ? a with { Artifact = a.Artifact with { Sha256 = new string('0', 64) } } : a).ToArray();
    Refuse(receiptText, "wrong manifest SHA pin",
        workspace.Project with { Artifacts = wrongPin.Select(a => a.Artifact).ToArray() }, wrongPin);
    StudioArtifactInspection[] wrongLength = workspace.Artifacts.Select(a => a.Artifact.Id == "csr-access-rtl"
        ? a with { Artifact = a.Artifact with { ByteLength = a.ActualSize + 1 } } : a).ToArray();
    Refuse(receiptText, "wrong declared artifact length",
        workspace.Project with { Artifacts = wrongLength.Select(a => a.Artifact).ToArray() }, wrongLength);
}
else
{
    Require(workspace.SourceMap is { SchemaVersion: StudioContractVersions.SourceMap } map &&
            map.SnapshotId == workspace.Project.ProjectId && map.Mappings.Count > 0 &&
            map.Mappings.All(m => m.Source.Commit == expectedSourceCommit),
        "source map retains the expected source commit");
    Require(workspace.BridgeProvenance is
            { } provenance && provenance.SourceKind == expectedSourceKind &&
            provenance.OriginalSourceSha256 == expectedSourceSha &&
            provenance.HwirSha256.Length == 64 &&
            workspace.Graph.Notice?.Contains("no independently qualified", StringComparison.OrdinalIgnoreCase) == true,
        "producer bridge provenance is imported without raising trust");
    Require(workspace.Project.Artifacts.Any(a => a.Id == "scalar-mlir" && a.Kind == StudioArtifactKind.Mlir),
        "producer MLIR supplement is present in the versioned project");
    if (candidateReceipt is null)
    {
        Require(candidateRtl is null && candidateWaveform is null,
            "RTL and waveform cannot be present without the candidate-run provenance artifact");
    }
    else
    {
        Require(expectedSourceKind == "capturedWorkingTree" && candidateRtl is not null && candidateWaveform is not null,
            "candidate RTL, waveform and provenance must be present as a complete group on the captured lane");
        using var receipt = JsonDocument.Parse(await File.ReadAllBytesAsync(candidateReceipt.AbsolutePath));
        var root = receipt.RootElement;
        var runReceipt = root.GetProperty("receipt");
        var mlirArtifact = workspace.Artifacts.Single(a => a.Artifact.Id == "scalar-mlir");
        var rtl = candidateRtl!;
        var waveform = candidateWaveform!;
        Require(root.GetProperty("schema").GetString() == "circuitweave.imported-windows-candidate/v1" &&
            root.GetProperty("status").GetString() == "unattested-candidate" &&
            runReceipt.GetProperty("status").GetString() == "finite-vector-candidate-only" &&
            runReceipt.GetProperty("operation").GetString() == "AddWord" &&
            runReceipt.GetProperty("vectorCount").GetInt32() == 8292 &&
            runReceipt.GetProperty("mlirSha256").GetString() == mlirArtifact.ActualSha256 &&
            runReceipt.GetProperty("rtlSha256").GetString() == rtl.ActualSha256 &&
            runReceipt.GetProperty("waveformSha256").GetString() == waveform.ActualSha256,
            "candidate receipt binds the imported MLIR, RTL and waveform byte identities");
        var selection = StudioWaveformArtifactSelection.Capture(workspace, waveform);
        var vcd = await selection.CaptureVcdIndexAsync(workspace);
        Require(vcd.ObservedSha256 == waveform.ActualSha256 && vcd.Index.EventCount > 0 &&
            vcd.Index.Timescale is not null &&
            vcd.Index.Catalog.Signals.Any(s => s.HierarchicalName == "scalar_addw_golden_vectors.dut.result"),
            "Studio indexes the receipt-pinned vector VCD and exposes the candidate result signal");
    }
}
Require(workspace.BuildState?.Status != "verified" && workspace.Graph.Trust != StudioDocumentTrust.VerifiedEvidence,
    "candidate run evidence cannot promote the project to verified trust");

var scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-producer-tamper-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(scratch);
try
{
    CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
    var hwir = workspace.Project.Artifacts.Single(a => a.Id == "hwir");
    var hwirPath = Path.Combine(scratch, hwir.RelativePath.Replace('/', Path.DirectorySeparatorChar));
    await using (var stream = new FileStream(hwirPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var first = stream.ReadByte();
        if (first < 0) throw new InvalidDataException("Empty producer HWIR artifact.");
        stream.Position = 0;
        stream.WriteByte((byte)(first ^ 1));
        stream.Flush(true);
    }
    var tampered = await loader.OpenAsync(Path.Combine(scratch, Path.GetFileName(projectPath)));
    Require(!tampered.Success && tampered.Value is null,
        "modified producer HWIR bytes are rejected before a partial workspace is returned");
    if (csrCandidate)
    {
        File.Copy(Path.Combine(Path.GetDirectoryName(projectPath)!, hwir.RelativePath.Replace('/', Path.DirectorySeparatorChar)),
            hwirPath, overwrite: true);
        StudioArtifactInspection receipt = workspace.Artifacts.Single(a => a.Artifact.Id == "csr-access-run-receipt");
        string receiptPath = Path.Combine(scratch, receipt.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        string duplicateJson = (await File.ReadAllTextAsync(receiptPath))
            .Replace("\"schema\":", "\"schema\": \"duplicate\", \"schema\":", StringComparison.Ordinal);
        byte[] duplicateBytes = System.Text.Encoding.UTF8.GetBytes(duplicateJson);
        await File.WriteAllBytesAsync(receiptPath, duplicateBytes);
        string scratchManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(scratchManifest)) ?? throw new InvalidDataException())
            .AsObject();
        JsonObject receiptReference = manifest["artifacts"]!.AsArray()
            .Select(node => node!.AsObject()).Single(node => node["id"]!.GetValue<string>() == receipt.Artifact.Id);
        receiptReference["sha256"] = Convert.ToHexString(SHA256.HashData(duplicateBytes)).ToLowerInvariant();
        receiptReference["byteLength"] = duplicateBytes.Length;
        await File.WriteAllTextAsync(scratchManifest, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        var viewUnavailable = await loader.OpenAsync(scratchManifest);
        Require(viewUnavailable.Success && viewUnavailable.Value is { CsrCandidateRunReceipt: null } unavailable &&
            unavailable.Diagnostics.Any(d => d.Contains("Duplicate CSR receipt property", StringComparison.Ordinal)),
            "malformed CSR receipt disables only its view and preserves the validated generic workspace");
    }
}
finally
{
    Directory.Delete(scratch, recursive: true);
}

Console.WriteLine($"EXT08 producer bundle PASS: project={workspace.Project.ProjectId}; " +
    $"artifacts={workspace.Artifacts.Count}; sourceMappings={workspace.SourceMap!.Mappings.Count}; " +
    $"sourceKind={(csrCandidate ? "capturedSources" : expectedSourceKind)}; trust={workspace.Graph.Trust}; " +
    $"candidateRun={(csrCandidate ? "CSR receipt-checked finite-vector simulation candidate" : candidateReceipt is null ? "absent" : "finite-vector + Studio VCD index")}; " +
    $"formal=NotRun; tampered-HWIR=refused.");

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidDataException("EXT08 producer bundle: " + message);
}

static async Task VerifyPowerControlCsrCandidate(string projectPath)
{
    var loader = new StudioWorkspaceLoader();
    var loaded = await loader.OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is not null, "current power-control CSR producer bundle loads");
    var workspace = loaded.Value!;
    Require(workspace.Project.ProjectId == "hybridcpu-power-control-csr" &&
            workspace.SourceMap is { SchemaVersion: StudioContractVersions.SourceMap } map &&
            map.SnapshotId == workspace.Project.ProjectId && map.Mappings.Count == 41,
        "power-control CSR source mappings are imported under the manifest project identity");
    Require(workspace.Artifacts.Count == 15 && workspace.Artifacts.All(a => a.HasDeclaredDigest &&
            a.ActualSize == a.Artifact.ByteLength && string.Equals(a.ActualSha256, a.Artifact.Sha256, StringComparison.OrdinalIgnoreCase)),
        "all current producer artifacts match their declared lengths and digests");
    Require(workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly && workspace.BuildState?.Status != "verified" &&
            workspace.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "current candidate remains StructuralOnly with Formal NotRun");
    var view = workspace.CsrCandidateRunReceipt ?? throw new InvalidDataException("Power-control receipt projection is missing.");
    Require(view.ProjectLabel == "Power-control CSR" &&
            view.SourceVectorCount == 315559 && view.SimulatedVectorCount == 315559 && view.Sources.Count == 3 &&
            view.Artifacts.Count == 7 && view.RunHwirArtifactMatchesReceipt &&
            view.PublishedPreviewSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == "hwir").ActualSha256 &&
            view.RunHwirArtifactSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == "power-control-run-hwir").ActualSha256 &&
            !string.Equals(view.PublishedPreviewSha256, view.RunHwirArtifactSha256, StringComparison.OrdinalIgnoreCase) &&
            view.Trust.Contains("no Golden equivalence", StringComparison.Ordinal) &&
            !workspace.Diagnostics.Any(d => d.Contains("does not include the candidate run-HWIR bytes", StringComparison.Ordinal)),
        "typed receipt view binds seven outputs and separately published run-HWIR bytes, distinguishes preview, and stays unqualified");
    Require(workspace.CsrCandidateRunHwir is { } runGraph &&
            runGraph.ArtifactId == "power-control-run-hwir" &&
            runGraph.Sha256 == view.RunHwirArtifactSha256 &&
            runGraph.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            runGraph.Graph.Title.Contains("candidate structural", StringComparison.Ordinal) &&
            runGraph.Graph.Notice!.Contains("do not establish HWIR equivalence", StringComparison.Ordinal) &&
            runGraph.TopModuleMatchesPublishedPreview &&
            runGraph.Graph.Nodes is System.Collections.IList { IsReadOnly: true } &&
            runGraph.Graph.Edges is System.Collections.IList { IsReadOnly: true } &&
            runGraph.Graph.SnapshotId != workspace.Graph.SnapshotId &&
            workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "receipt-bound run-HWIR is exposed as a separate structural candidate graph without preview-equivalence or trust promotion");

    var graphReader = new HwirGraphImport();
    var graphProbeRoot = Path.Combine(Path.GetTempPath(), "cw-ext08-run-hwir-reader-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(graphProbeRoot);
    try
    {
        var malformedPath = Path.Combine(graphProbeRoot, "malformed.hwir.json");
        await File.WriteAllTextAsync(malformedPath, "{\"schemaVersion\":\"wrong\",\"modules\":[]}");
        var malformed = await graphReader.ReadAsync(malformedPath);
        Require(!malformed.Success && malformed.Value is null,
            "bounded run-HWIR projection refuses malformed or unsupported HWIR without replacing the default graph");

        await File.WriteAllTextAsync(malformedPath,
            "{\"schemaVersion\":\"hwir/v0.1\",\"schemaVersion\":\"hwir/v0.1\",\"topModule\":\"x\",\"modules\":[]}");
        var duplicateProperty = await graphReader.ReadAsync(malformedPath);
        Require(!duplicateProperty.Success && duplicateProperty.Value is null,
            "bounded HWIR reader rejects duplicate JSON properties");

        var oversizedPath = Path.Combine(graphProbeRoot, "oversized.hwir.json");
        await using (var oversized = new FileStream(oversizedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            oversized.SetLength(32L * 1024 * 1024 + 1);
        var oversizedResult = await graphReader.ReadAsync(oversizedPath);
        Require(!oversizedResult.Success && oversizedResult.Value is null,
            "bounded run-HWIR projection rejects input above the 32 MiB reader limit");

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        bool cancellationPropagated = false;
        try { await graphReader.ReadAsync(workspace.Artifacts.Single(a => a.Artifact.Id == "power-control-run-hwir").AbsolutePath, canceled.Token); }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested) { cancellationPropagated = true; }
        Require(cancellationPropagated, "bounded run-HWIR projection propagates cancellation");
    }
    finally { Directory.Delete(graphProbeRoot, recursive: true); }

    var receiptArtifact = workspace.Artifacts.Single(a => a.Artifact.Id == "power-control-run-receipt");
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptArtifact.AbsolutePath);
    string receiptText = System.Text.Encoding.UTF8.GetString(receiptBytes);
    var reader = new CsrCandidateRunReceiptReader();
    void Refuse(byte[] bytes, string name, StudioProjectManifest? project = null, bool reseal = false)
    {
        var inspections = workspace.Artifacts;
        var useProject = project ?? workspace.Project;
        if (reseal)
        {
            string digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            inspections = Array.AsReadOnly(workspace.Artifacts.Select(item => item.Artifact.Id == receiptArtifact.Artifact.Id
                ? item with { Artifact = item.Artifact with { Sha256 = digest, ByteLength = bytes.Length }, ActualSha256 = digest, ActualSize = bytes.Length }
                : item).ToArray());
            useProject = useProject with { Artifacts = inspections.Select(item => item.Artifact).ToArray() };
        }
        bool rejected = false;
        try { reader.Read(useProject, inspections, bytes,
            capturedSourceFiles: workspace.SourceInventory?.CapturedSourceFiles); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException) { rejected = true; }
        Require(rejected, "power-control receipt reader refuses " + name);
    }
    string Mutate(Action<JsonObject> edit)
    {
        JsonObject json = (JsonNode.Parse(receiptText) ?? throw new InvalidDataException()).AsObject();
        edit(json);
        return json.ToJsonString();
    }
    Refuse(receiptBytes, "wrong project ID", workspace.Project with { ProjectId = "hybridcpu-csr-access" });
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root["schema"] = "circuitweave.csr-access-run/v1")), "wrong schema", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root["rtlSha256"] = new string('0', 64))), "changed linked RTL digest", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root["waveform"] = "trace.vcd")), "unsupported waveform claim", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root["claim"] = "Golden equivalent")), "trust-raising claim", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root["extra"] = true)), "unknown field", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root.Remove("sourceCommit"))), "missing source commit", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root => root["hwirArtifactSha256"] = new string('0', 64))),
        "run-HWIR receipt digest mismatch", reseal: true);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root =>
        root["sourceHashes"]!["PowerControlCsr.cs"] = new string('0', 64))),
        "source digest absent from captured source inventory", reseal: true);
    IReadOnlyList<StudioCapturedSourceFile> capturedSources = workspace.SourceInventory?.CapturedSourceFiles
        ?? throw new InvalidDataException("Power-control source inventory is unavailable to the probe.");
    var unrelatedSource = capturedSources.First(item =>
        !item.Path.Replace('\\', '/').EndsWith("/Arch/PowerControlCsr.cs", StringComparison.OrdinalIgnoreCase) &&
        capturedSources.Count(other => string.Equals(other.Sha256, item.Sha256, StringComparison.OrdinalIgnoreCase)) == 1);
    Refuse(System.Text.Encoding.UTF8.GetBytes(Mutate(root =>
        root["sourceHashes"]!["PowerControlCsr.cs"] = unrelatedSource.Sha256)),
        "unique unrelated captured-source digest substituted for PowerControlCsr.cs", reseal: true);
    Refuse(receiptBytes.Concat(new byte[] { 0x20 }).ToArray(), "stale receipt bytes");

    var scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-power-csr-hwir-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        var runHwir = workspace.Artifacts.Single(a => a.Artifact.Id == "power-control-run-hwir");
        var runHwirPath = Path.Combine(scratch, runHwir.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        await File.AppendAllTextAsync(runHwirPath, " ");
        var stale = await loader.OpenAsync(Path.Combine(scratch, Path.GetFileName(projectPath)));
        Require(!stale.Success && stale.Value is null,
            "modified run-HWIR bytes are rejected before a partial workspace is returned");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 power-control CSR bundle PASS: 15 pinned artifacts; 41 source mappings; 7 linked receipt outputs; separate run-HWIR structural graph; malformed/duplicate/oversized/cancel controls; 9 negative receipt cases; StructuralOnly; Formal=NotRun; no EDA tools launched.");
}

static async Task VerifyVectorPodCsrCandidate(string projectPath)
{
    string bundleName = Path.GetFileName(Path.GetDirectoryName(projectPath)!);
    string expectedProfile = bundleName is "csr-clear-retire-studio-publication-v1" or "csr-clear-retire-studio-publication-v2"
        ? "csr-clear-retire-v1" : "csr-clear-retire-v3";
    if (bundleName is not ("csr-clear-retire-studio-publication-v1" or "csr-clear-retire-studio-publication-v2" or "csr-clear-retire-studio-publication-v3"))
        throw new InvalidDataException("This probe accepts only the surveyed CSR_CLEAR publication v1/v2/v3 profiles.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is not null, "current VectorPod CSR producer publication loads");
    var workspace = loaded.Value!;
    Require(workspace.Project.ProjectId == VectorPodCsrReceiptReader.SupportedProjectId &&
            workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly && workspace.BuildState?.Status != "verified",
        "VectorPod CSR project remains StructuralOnly");
    var view = workspace.VectorPodCsrReceipts ?? throw new InvalidDataException(
        "VectorPod CSR receipt summary is missing: " + string.Join(" | ", workspace.Diagnostics));
    Require(view.ReceiptProfile == expectedProfile &&
            view.CandidateReceiptSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.CandidateReceiptArtifactId).ActualSha256 &&
            view.SimulationReceiptSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.SimulationReceiptArtifactId).ActualSha256 &&
            view.VerificationReceiptSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.VerificationReceiptArtifactId).ActualSha256 &&
            view.ProducerReportedCandidateStatus == "StructuralOnly" &&
            view.ProducerReportedSimulationTrust == "StructuralOnly" &&
            view.ProducerReportedVerificationCandidateStatus == "StructuralOnly" &&
            view.ProducerReportedIcarusStatus == "PASS" &&
            view.ProducerReportedCsrVectorCount == 363584 &&
            view.ProducerReportedCounterTransitionVectorCount == 20036 &&
            view.ProducerReportedDecodeRetireCallEventVectorCount == 262144 &&
            view.ProducerReportedIcarusVectorCount == 645764 && view.SourceHashFieldCount == 18 &&
            view.ProjectionModuleCount == 7 && !view.ProducerReportsGoldenEquivalence &&
            !view.ProducerReportsStatefulImplementation && !view.ProducerReportsPhysicalTimingModeled &&
            view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal),
        "three pinned receipt schemas bind output hashes and remain producer-reported unqualified claims");
    if (bundleName == "csr-clear-retire-studio-publication-v1")
        Require(workspace.SourceInventory is { } inventory &&
            inventory.Symbols.Any(symbol => symbol.Coverage?.Inventory == "partial-semantic" &&
                symbol.Declarations.SelectMany(declaration => declaration.MemberIds ?? Array.Empty<string>())
                    .Any(id => symbol.Members?.All(member => member.Id != id) == true)),
            "explicit partial-semantic inventory preserves declaration-wide IDs beyond its selected members");
    Require(workspace.Diagnostics.Any(message => message.Contains("UNQUALIFIED", StringComparison.Ordinal)) &&
            workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "receipt projection does not promote graph trust or formal status");

    var candidateArtifact = workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.CandidateReceiptArtifactId);
    var simulationArtifact = workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.SimulationReceiptArtifactId);
    var verificationArtifact = workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.VerificationReceiptArtifactId);
    byte[] candidateBytes = await File.ReadAllBytesAsync(candidateArtifact.AbsolutePath);
    byte[] simulationBytes = await File.ReadAllBytesAsync(simulationArtifact.AbsolutePath);
    byte[] verificationBytes = await File.ReadAllBytesAsync(verificationArtifact.AbsolutePath);
    var reader = new VectorPodCsrReceiptReader();
    void Refuse(byte[] candidate, byte[] simulation, byte[] verification, string name,
        StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? inspections = null,
        CancellationToken token = default)
    {
        bool rejected = false;
        try { reader.Read(project ?? workspace.Project, inspections ?? workspace.Artifacts, candidate, simulation, verification, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { rejected = true; }
        Require(rejected, "VectorPod CSR reader refuses " + name);
    }
    (StudioProjectManifest Project, IReadOnlyList<StudioArtifactInspection> Inspections) Reseal(
        string artifactId, byte[] replacement)
    {
        string digest = Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant();
        StudioArtifactInspection[] updated = workspace.Artifacts.Select(item => item.Artifact.Id == artifactId
            ? item with { Artifact = item.Artifact with { Sha256 = digest, ByteLength = replacement.Length },
                ActualSha256 = digest, ActualSize = replacement.Length }
            : item).ToArray();
        return (workspace.Project with { Artifacts = updated.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(updated));
    }
    void RefuseResealed(byte[] replacement, string artifactId, string name, byte[] candidate, byte[] simulation, byte[] verification)
    {
        var sealedInput = Reseal(artifactId, replacement);
        Refuse(candidate, simulation, verification, name, sealedInput.Project, sealedInput.Inspections);
    }

    string candidateText = System.Text.Encoding.UTF8.GetString(candidateBytes);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(candidateText.Replace("\"schema\":", "\"unknown\":true,\"schema\":", StringComparison.Ordinal)),
        candidateArtifact.Artifact.Id, "unknown root property", candidateBytes, simulationBytes, verificationBytes);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(candidateText.Replace("\"schema\":", "\"schema\":\"wrong\",\"schema\":", StringComparison.Ordinal)),
        candidateArtifact.Artifact.Id, "duplicate JSON property", candidateBytes, simulationBytes, verificationBytes);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(candidateText.Replace(
            "circuitweave.vector-pod-csr-candidate-run/v1", "circuitweave.unsupported/v1", StringComparison.Ordinal)),
        candidateArtifact.Artifact.Id, "wrong schema", candidateBytes, simulationBytes, verificationBytes);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(candidateText.Replace("\"goldenEquivalence\": false", "\"goldenEquivalence\": true", StringComparison.Ordinal)),
        candidateArtifact.Artifact.Id, "trust-raising Golden equivalence declaration", candidateBytes, simulationBytes, verificationBytes);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(candidateText.Replace("\"vectorCount\": 363584", "\"vectorCount\": 1", StringComparison.Ordinal)),
        candidateArtifact.Artifact.Id, "cross-receipt vector count mismatch", candidateBytes, simulationBytes, verificationBytes);
    var simulationJson = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(simulationBytes)) ?? throw new InvalidDataException()).AsObject();
    var simulationHashes = simulationJson["sha256"]!.AsObject();
    simulationHashes["simulation.log"] = new string('0', 64);
    byte[] badSimulationLink = System.Text.Encoding.UTF8.GetBytes(simulationJson.ToJsonString());
    var resealedSimulation = Reseal(simulationArtifact.Artifact.Id, badSimulationLink);
    Refuse(candidateBytes, badSimulationLink, verificationBytes, "simulation output digest mismatch",
        resealedSimulation.Project, resealedSimulation.Inspections);
    string deepJson = "{\"nested\":" + new string('{', 13) + "\"x\":0" + new string('}', 13) + "}";
    var resealedDeep = Reseal(simulationArtifact.Artifact.Id, System.Text.Encoding.UTF8.GetBytes(deepJson));
    Refuse(candidateBytes, System.Text.Encoding.UTF8.GetBytes(deepJson), verificationBytes, "JSON nesting above the parser limit",
        resealedDeep.Project, resealedDeep.Inspections);
    var verificationJson = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(verificationBytes)) ?? throw new InvalidDataException()).AsObject();
    verificationJson["independentIcarus"]!["status"] = "FAIL";
    byte[] badVerificationStatus = System.Text.Encoding.UTF8.GetBytes(verificationJson.ToJsonString());
    var resealedVerification = Reseal(verificationArtifact.Artifact.Id, badVerificationStatus);
    Refuse(candidateBytes, simulationBytes, badVerificationStatus, "non-PASS producer status",
        resealedVerification.Project, resealedVerification.Inspections);
    Refuse(new byte[16 * 1024 + 1], simulationBytes, verificationBytes, "oversized receipt input");
    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        Refuse(candidateBytes, simulationBytes, verificationBytes, "cancellation", token: canceled.Token);
    }
    Refuse(candidateBytes, simulationBytes, verificationBytes, "the wrong project ID",
        workspace.Project with { ProjectId = "hybridcpu-csr-access" });
    string requiredId = VectorPodCsrReceiptReader.CandidateReceiptArtifactId;
    var missing = workspace.Artifacts.Where(item => item.Artifact.Id != requiredId).ToArray();
    Refuse(candidateBytes, simulationBytes, verificationBytes, "missing candidate receipt pin",
        workspace.Project with { Artifacts = missing.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(missing));

    var scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-vectorpod-missing-receipt-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        var copiedManifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifestPath)) ?? throw new InvalidDataException()).AsObject();
        JsonArray artifactRows = manifest["artifacts"]!.AsArray();
        for (int i = artifactRows.Count - 1; i >= 0; i--)
            if (artifactRows[i]?["id"]?.GetValue<string>() == requiredId) artifactRows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifestPath, manifest.ToJsonString());
        var missingOptional = await new StudioWorkspaceLoader().OpenAsync(copiedManifestPath);
        Require(missingOptional.Success && missingOptional.Value is { VectorPodCsrReceipts: null } value &&
                value.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
                value.Diagnostics.Any(message => message.Contains("receipt observation unavailable", StringComparison.Ordinal)),
            "missing optional producer receipt leaves project readable and records an unavailable diagnostic");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine($"EXT08 VectorPod CSR {view.ReceiptProfile} receipts PASS: three pins and output links match; producer-reported simulation PASS remains UNQUALIFIED; StructuralOnly; Formal=NotRun; no solver or simulator launched.");
}

static async Task VerifyImmediateDispatchCandidate(string projectPath)
{
    var expectedCasesByBundle = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["dispatch-72-publication-v1"] = 315648,
        ["dispatch-72-publication-v2"] = 315648,
        ["dispatch-addiw-publication-v1"] = 284960,
        ["dispatch-addiw-publication-v2"] = 284960,
        ["dispatch-auipc-publication-v1"] = 289344,
        ["dispatch-base-rotate-publication-v1"] = 236736,
        ["dispatch-countops-publication-v1"] = 302496,
        ["dispatch-sixty-publication-v1"] = 263040,
        ["dispatch-sixtyfour-publication-v1"] = 280576,
        ["dispatch-base-five-publication-v1"] = 219200,
        ["dispatch-verified-candidate-publication"] = 197280,
        ["dispatch-highmul-publication-v2"] = 359488
    };
    string bundleName = Path.GetFileName(Path.GetDirectoryName(projectPath)!);
    if (!expectedCasesByBundle.TryGetValue(bundleName, out int expectedCases))
        throw new InvalidDataException("This probe accepts only the surveyed immediate-dispatch publication family.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } w && w.Project.ProjectId == ImmediateDispatchReceiptReader.SupportedProjectId,
        "actual immediate-dispatch producer bundle loads");
    var workspace = loaded.Value!;
    var view = workspace.ImmediateDispatchReceipt ?? throw new InvalidDataException("Immediate-dispatch receipt observation unavailable: " + string.Join(" | ", workspace.Diagnostics));
    string expectedProfile = bundleName switch
    {
        "dispatch-base-five-publication-v1" => "immediate-dispatch-base-five-v1",
        "dispatch-verified-candidate-publication" => "immediate-dispatch-verified-candidate-v1",
        "dispatch-highmul-publication-v2" => "immediate-dispatch-high-multiply-v1",
        _ => "immediate-dispatch-v1"
    };
    Require(view.CaseCount == expectedCases && view.ProducerReportedStatus == "finite-candidate / unattested-candidate" &&
        view.ReceiptProfile == expectedProfile && view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) && workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        view.MlirSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == "hierarchy-mlir").ActualSha256 &&
        view.RtlSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == "windows-candidate-rtl").ActualSha256 &&
        view.WaveformSha256 == workspace.Artifacts.Single(a => a.Artifact.Id == "windows-candidate-waveform").ActualSha256,
        "receipt bytes and three published output digests are pinned while claims remain unqualified");
    var receiptPin = workspace.Artifacts.Single(a => a.Artifact.Id == ImmediateDispatchReceiptReader.ArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptPin.AbsolutePath);
    var reader = new ImmediateDispatchReceiptReader();
    void Refuse(byte[] input, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null, CancellationToken token = default)
    {
        bool rejected = false;
        try { reader.Read(project ?? workspace.Project, artifacts ?? workspace.Artifacts, input, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException) { rejected = true; }
        Require(rejected, "immediate-dispatch reader refuses " + name);
    }
    var root = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(bytes)) ?? throw new InvalidDataException()).AsObject();
    void RefuseEdited(Action<JsonObject> edit, string name)
    {
        var clone = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject(); edit(clone);
        byte[] replacement = System.Text.Encoding.UTF8.GetBytes(clone.ToJsonString());
        string digest = Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant();
        var updated = workspace.Artifacts.Select(a => a.Artifact.Id == receiptPin.Artifact.Id ? a with
        { Artifact = a.Artifact with { Sha256 = digest, ByteLength = replacement.Length }, ActualSha256 = digest, ActualSize = replacement.Length } : a).ToArray();
        Refuse(replacement, name, workspace.Project with { Artifacts = updated.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(updated));
    }
    RefuseEdited(n => n["unexpected"] = true, "unknown wrapper property");
    RefuseEdited(n => n["status"] = "verified", "trust-raising wrapper status");
    RefuseEdited(n => n["receipt"]!["cases"] = 0, "out-of-range case count");
    RefuseEdited(n => n["receipt"]!["rtlSha256"] = new string('0', 64), "changed manifest output digest");
    if (expectedProfile == "immediate-dispatch-base-five-v1")
        RefuseEdited(n => n["receipt"]!["caseBreakdown"]!["total"] = 1, "inconsistent base-five case breakdown");
    if (expectedProfile == "immediate-dispatch-verified-candidate-v1")
        RefuseEdited(n => n["receipt"]!["admissionCases"] = 0, "out-of-range verified-candidate sub-count");
    if (expectedProfile == "immediate-dispatch-high-multiply-v1")
    {
        RefuseEdited(n => n["receipt"]!["cases"] = 359487, "mismatched high-multiply case count");
        RefuseEdited(n => n["receipt"]!["slice"]![1] = "MUL", "changed high-multiply slice");
        RefuseEdited(n => n["receipt"]!["toolchain"]!["goldenEquivalence"] = true,
            "trust-raising high-multiply toolchain claim");
    }
    Refuse(bytes, "wrong project", workspace.Project with { ProjectId = "other" });
    Refuse(bytes, "wrong default graph", workspace.Project with { DefaultGraphArtifactId = "windows-candidate-rtl" });
    using var canceled = new CancellationTokenSource(); canceled.Cancel();
    Refuse(bytes, "cancellation", token: canceled.Token);
    var scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-immediate-missing-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        var manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        var manifest = (JsonNode.Parse(await File.ReadAllTextAsync(manifestPath)) ?? throw new InvalidDataException()).AsObject();
        var rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == ImmediateDispatchReceiptReader.ArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        var withoutReceipt = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(withoutReceipt.Success && withoutReceipt.Value is { ImmediateDispatchReceipt: null } optional &&
            optional.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            optional.Diagnostics.Any(d => d.Contains("receipt artifact is not published", StringComparison.Ordinal)),
            "missing optional dispatch receipt leaves project loadable with unavailable diagnostic");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    string profileControls = expectedProfile == "immediate-dispatch-v1" ? "7 common negative controls" : "7 common plus profile-specific negative controls";
    Console.WriteLine($"EXT08 immediate-dispatch receipt PASS: {bundleName}, producer-reported {view.CaseCount} cases, 3 pinned output links, {profileControls} plus missing optional receipt fallback; UNQUALIFIED; no EDA tools launched.");
}

static async Task VerifySchedulerRunEvidence(string projectPath)
{
    string bundleName = Path.GetFileName(Path.GetDirectoryName(projectPath)!);
    if (bundleName != "scheduler-outer-gate-refresh-publication-v2")
        throw new InvalidDataException("This probe accepts only the surveyed scheduler publication v2 bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } w &&
        w.Project.ProjectId == SchedulerRunEvidenceReceiptReader.SupportedProjectId,
        "actual scheduler producer publication loads");
    var workspace = loaded.Value!;
    var view = workspace.SchedulerRunEvidenceReceipt ??
        throw new InvalidDataException("Scheduler run-evidence view unavailable: " + string.Join(" | ", workspace.Diagnostics));
    Require(view.ProducerReportedStatus == "PASS (producer-reported)" &&
        view.SimulationResult == "PASS (producer-reported)" && view.SimulationVectors == 521 &&
        view.ClassAdmissionResult == "PASS (producer-reported)" && view.ClassAdmissionCases == 264 &&
        view.BoundArtifactCount == 13 && view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        workspace.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "run receipt links 13 artifacts and exposes bounded producer counts without trust promotion");

    var receiptArtifact = workspace.Artifacts.Single(a => a.Artifact.Id == SchedulerRunEvidenceReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptArtifact.AbsolutePath);
    var reader = new SchedulerRunEvidenceReceiptReader();
    void Refuse(byte[] bytes, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null, CancellationToken token = default)
    {
        bool rejected = false;
        try { reader.Read(project ?? workspace.Project, artifacts ?? workspace.Artifacts, bytes, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { rejected = true; }
        Require(rejected, "scheduler receipt reader refuses " + name);
    }
    void RefuseEdited(byte[] replacement, string name)
    {
        string digest = Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant();
        var updated = workspace.Artifacts.Select(item => item.Artifact.Id == receiptArtifact.Artifact.Id
            ? item with { Artifact = item.Artifact with { Sha256 = digest, ByteLength = replacement.Length },
                ActualSha256 = digest, ActualSize = replacement.Length } : item).ToArray();
        Refuse(replacement, name, workspace.Project with { Artifacts = updated.Select(item => item.Artifact).ToArray() },
            Array.AsReadOnly(updated));
    }

    JsonObject root = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(receiptBytes)) ?? throw new InvalidDataException()).AsObject();
    void RefuseMutation(Action<JsonObject> edit, string name)
    {
        JsonObject edited = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
        edit(edited);
        RefuseEdited(System.Text.Encoding.UTF8.GetBytes(edited.ToJsonString()), name);
    }
    RefuseMutation(node => node["unexpected"] = true, "unknown root property");
    RefuseMutation(node => node["status"] = "verified", "trust-raising status");
    string rawReceipt = System.Text.Encoding.UTF8.GetString(receiptBytes);
    int rootSchema = rawReceipt.IndexOf("\"schema\"", StringComparison.Ordinal);
    RefuseEdited(System.Text.Encoding.UTF8.GetBytes(rawReceipt.Insert(rootSchema, "\"schema\":\"duplicate\",")),
        "duplicate root property");
    RefuseMutation(node => node["simulation"]!["vectors"] = 0, "out-of-range simulation count");
    RefuseMutation(node => node["artifacts"]!["design.sv"]!["sha256"] = new string('0', 64), "changed linked RTL digest");
    Refuse(receiptBytes, "wrong project", workspace.Project with { ProjectId = "other-project" });
    Refuse(receiptBytes, "wrong default graph", workspace.Project with { DefaultGraphArtifactId = "scheduler-outer-gate-refresh-canonical-hwir" });
    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        Refuse(receiptBytes, "cancellation", token: canceled.Token);
    }

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-scheduler-receipt-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SchedulerRunEvidenceReceiptReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var withoutReceipt = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(withoutReceipt.Success && withoutReceipt.Value is { SchedulerRunEvidenceReceipt: null } fallback &&
            fallback.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            fallback.Diagnostics.Any(d => d.Contains("receipt artifact is not published", StringComparison.Ordinal)),
            "missing optional scheduler receipt preserves StructuralOnly project fallback");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 scheduler run-evidence PASS: 13 linked manifest artifacts, 521 simulation vectors, 264 class-admission cases, 8 negative controls plus missing-receipt fallback; producer-reported PASS remains UNQUALIFIED; no tools launched.");
}

static async Task VerifySchedulerCycleCounter(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "scheduler-cycle-counter-publication-v1")
        throw new InvalidDataException("This probe accepts only the surveyed scheduler-cycle-counter publication v1 bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SchedulerCycleCounterReceiptReader.SupportedProjectId,
        "actual scheduler-cycle-counter producer publication loads");
    var snapshot = loaded.Value!;
    var view = snapshot.SchedulerCycleCounterReceipt ??
        throw new InvalidDataException("Scheduler-cycle-counter receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.ProducerStatus == "candidate-structural-only (producer-reported)" &&
        view.SimulationAttempts == 1028 && view.AcceptedCalls == 736 && view.TdmHits == 11 && view.FinalCount == 736 &&
        view.SourceVectorCount == 32768 && view.SmtWays == 4 && view.TdmPeriod == 64 &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)) &&
        view.UnqualifiedDeclarations.Count == 3,
        "cycle-counter receipt links only manifest-pinned RTL/testbench/log/vectors and retains StructuralOnly/Formal NotRun caveats");

    var receiptArtifact = snapshot.Artifacts.Single(item => item.Artifact.Id == SchedulerCycleCounterReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptArtifact.AbsolutePath);
    var reader = new SchedulerCycleCounterReceiptReader();
    void Refuse(byte[] bytes, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null, CancellationToken token = default)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, bytes, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { rejected = true; }
        Require(rejected, "scheduler-cycle-counter reader refuses " + name);
    }
    string raw = System.Text.Encoding.UTF8.GetString(receiptBytes);
    JsonObject Parse() => (JsonNode.Parse(raw) ?? throw new InvalidDataException()).AsObject();
    void RefuseResealed(byte[] replacement, string name)
    {
        string digest = Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant();
        StudioArtifactInspection[] inspections = snapshot.Artifacts.Select(item => item.Artifact.Id == receiptArtifact.Artifact.Id
            ? item with { Artifact = item.Artifact with { Sha256 = digest, ByteLength = replacement.Length },
                ActualSha256 = digest, ActualSize = replacement.Length } : item).ToArray();
        Refuse(replacement, name,
            snapshot.Project with { Artifacts = inspections.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(inspections));
    }
    void RefuseEdited(Action<JsonObject> edit, string name)
    {
        JsonObject root = Parse();
        edit(root);
        RefuseResealed(System.Text.Encoding.UTF8.GetBytes(root.ToJsonString()), name);
    }
    RefuseEdited(root => root["unexpected"] = true, "unknown root field");
    RefuseEdited(root => root["status"] = "verified", "trust-raising status");
    RefuseEdited(root => root["simulation"]!["attempts"] = 0, "invalid simulation count");
    RefuseEdited(root => root["simulation"]!["acceptedCalls"] = 737, "inconsistent final count");
    RefuseEdited(root => root["hwir"]!["rtlSha256"] = new string('0', 64), "wrong linked RTL digest");
    RefuseEdited(root => root["sourceProjection"]!["vectorSha256"] = new string('0', 64), "wrong linked vector digest");
    int schemaIndex = raw.IndexOf("\"schema\"", StringComparison.Ordinal);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(raw.Insert(schemaIndex, "\"schema\":\"duplicate\",")),
        "duplicate root property");
    Refuse(receiptBytes, "wrong project", snapshot.Project with { ProjectId = "other-project" });
    Refuse(receiptBytes.Concat(new byte[] { 0x20 }).ToArray(), "stale receipt bytes");
    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        Refuse(receiptBytes, "cancellation", token: canceled.Token);
    }

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-scheduler-cycle-counter-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SchedulerCycleCounterReceiptReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { SchedulerCycleCounterReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("receipt artifact is not published", StringComparison.Ordinal)),
            "missing optional cycle-counter receipt preserves structural fallback");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 scheduler-cycle-counter PASS: actual v1 publication, four manifest-bound digests, 10 negative controls plus missing-receipt fallback; producer PASS remains UNQUALIFIED; no tools launched.");
}

static async Task VerifyStageflowCsrSemantics(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "stageflow-cycle-csr-studio-v1")
        throw new InvalidDataException("This probe accepts only the surveyed StageFlow CSR publication v1 bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == StageflowCsrSemanticsReceiptReader.SupportedProjectId,
        "actual StageFlow CSR producer publication loads");
    var snapshot = loaded.Value!;
    var view = snapshot.StageflowCsrSemanticsReceipt ?? throw new InvalidDataException(
        "StageFlow CSR semantics view unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    StudioArtifactInspection semanticsArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == StageflowCsrSemanticsReceiptReader.SemanticsArtifactId);
    StudioArtifactInspection inventoryArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == StageflowCsrSemanticsReceiptReader.SourceInventoryArtifactId);
    StudioArtifactInspection captureIndexArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == StageflowCsrSemanticsReceiptReader.CaptureIndexArtifactId);
    StudioArtifactInspection captureReceiptArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == StageflowCsrSemanticsReceiptReader.CaptureReceiptArtifactId);
    Require(view.Status == "passed (producer-reported)" && view.VectorCount == 3360 &&
        view.RegisteredAddressCount == 40 && view.AddressInputCount == 42 && view.PrivilegeValueCount == 8 &&
        view.OperationCount == 5 && view.StateVariantCount == 2 && view.IntegratedCallEventCaseCount == 24 &&
        view.ReceiptSha256 == semanticsArtifact.ActualSha256 &&
        view.SourceInventorySha256 == inventoryArtifact.ActualSha256 &&
        view.CaptureIndexSha256 == captureIndexArtifact.ActualSha256 &&
        view.CaptureReceiptSha256 == captureReceiptArtifact.ActualSha256 &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "cross-check summary binds exact artifact bytes and preserves producer-only StructuralOnly/Formal NotRun status");

    byte[] semantics = await File.ReadAllBytesAsync(semanticsArtifact.AbsolutePath);
    byte[] captureIndex = await File.ReadAllBytesAsync(captureIndexArtifact.AbsolutePath);
    byte[] captureReceipt = await File.ReadAllBytesAsync(captureReceiptArtifact.AbsolutePath);
    byte[] inventory = await File.ReadAllBytesAsync(inventoryArtifact.AbsolutePath);
    var reader = new StageflowCsrSemanticsReceiptReader();
    var baseProject = snapshot.Project;
    var baseArtifacts = snapshot.Artifacts;
    void Refuse(string changedArtifactId, byte[] replacement, string name,
        StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? artifacts = null,
        ReadOnlyMemory<byte>? semanticOverride = null, ReadOnlyMemory<byte>? indexOverride = null,
        ReadOnlyMemory<byte>? captureOverride = null, ReadOnlyMemory<byte>? inventoryOverride = null,
        CancellationToken token = default)
    {
        StudioArtifactInspection[] changed = baseArtifacts.ToArray();
        StudioProjectManifest changedProject = project ?? baseProject;
        if (changedArtifactId.Length > 0)
        {
            string sha = Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant();
            changed = changed.Select(item => item.Artifact.Id == changedArtifactId
                ? item with { Artifact = item.Artifact with { Sha256 = sha, ByteLength = replacement.Length }, ActualSha256 = sha, ActualSize = replacement.Length }
                : item).ToArray();
            changedProject = changedProject with { Artifacts = changed.Select(item => item.Artifact).ToArray() };
        }
        bool rejected = false;
        try
        {
            reader.Read(changedProject, artifacts ?? Array.AsReadOnly(changed),
                semanticOverride ?? semantics, indexOverride ?? captureIndex,
                captureOverride ?? captureReceipt, inventoryOverride ?? inventory, token);
        }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { rejected = true; }
        Require(rejected, "StageFlow CSR reader refuses " + name);
    }
    JsonObject ParseSemantics() => (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(semantics)) ?? throw new InvalidDataException()).AsObject();
    JsonObject ParseIndex() => (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(captureIndex)) ?? throw new InvalidDataException()).AsObject();
    JsonObject ParseCapture() => (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(captureReceipt)) ?? throw new InvalidDataException()).AsObject();
    JsonObject ParseInventory() => (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(inventory)) ?? throw new InvalidDataException()).AsObject();
    Refuse("", Array.Empty<byte>(), "wrong project", baseProject with { ProjectId = "other-project" });
    Refuse("", Array.Empty<byte>(), "missing source capture artifact", artifacts: Array.AsReadOnly(baseArtifacts.Where(a => a.Artifact.Id != StageflowCsrSemanticsReceiptReader.CaptureIndexArtifactId).ToArray()));
    JsonObject badSemantics = ParseSemantics(); badSemantics["unexpected"] = true;
    Refuse(StageflowCsrSemanticsReceiptReader.SemanticsArtifactId, System.Text.Encoding.UTF8.GetBytes(badSemantics.ToJsonString()),
        "unknown semantics property", semanticOverride: System.Text.Encoding.UTF8.GetBytes(badSemantics.ToJsonString()));
    badSemantics = ParseSemantics(); badSemantics["status"] = "verified";
    Refuse(StageflowCsrSemanticsReceiptReader.SemanticsArtifactId, System.Text.Encoding.UTF8.GetBytes(badSemantics.ToJsonString()),
        "trust-raising semantics status", semanticOverride: System.Text.Encoding.UTF8.GetBytes(badSemantics.ToJsonString()));
    badSemantics = ParseSemantics(); badSemantics["vectors"] = -1;
    Refuse(StageflowCsrSemanticsReceiptReader.SemanticsArtifactId, System.Text.Encoding.UTF8.GetBytes(badSemantics.ToJsonString()),
        "negative vector count", semanticOverride: System.Text.Encoding.UTF8.GetBytes(badSemantics.ToJsonString()));
    JsonObject badIndex = ParseIndex(); badIndex["files"]![0]!["sha256"] = new string('0', 64);
    Refuse(StageflowCsrSemanticsReceiptReader.CaptureIndexArtifactId, System.Text.Encoding.UTF8.GetBytes(badIndex.ToJsonString()),
        "capture-index source digest substitution", indexOverride: System.Text.Encoding.UTF8.GetBytes(badIndex.ToJsonString()));
    badIndex = ParseIndex();
    badIndex["files"]![1]!["relativePath"] = badIndex["files"]![0]!["relativePath"]!.GetValue<string>();
    Refuse(StageflowCsrSemanticsReceiptReader.CaptureIndexArtifactId, System.Text.Encoding.UTF8.GetBytes(badIndex.ToJsonString()),
        "duplicate or mismatched capture-index source path", indexOverride: System.Text.Encoding.UTF8.GetBytes(badIndex.ToJsonString()));
    JsonObject badCapture = ParseCapture(); badCapture["sourceInventorySha256"] = new string('0', 64);
    Refuse(StageflowCsrSemanticsReceiptReader.CaptureReceiptArtifactId, System.Text.Encoding.UTF8.GetBytes(badCapture.ToJsonString()),
        "source inventory digest substitution", captureOverride: System.Text.Encoding.UTF8.GetBytes(badCapture.ToJsonString()));
    JsonObject badInventory = ParseInventory(); badInventory["semanticReportSha256"] = new string('0', 64);
    Refuse(StageflowCsrSemanticsReceiptReader.SourceInventoryArtifactId, System.Text.Encoding.UTF8.GetBytes(badInventory.ToJsonString()),
        "cross-check digest substitution in inventory", inventoryOverride: System.Text.Encoding.UTF8.GetBytes(badInventory.ToJsonString()));
    badInventory = ParseInventory();
    string firstInventoryPath = badInventory["capturedSourceFiles"]![0]!["path"]!.GetValue<string>();
    string secondInventoryPath = badInventory["capturedSourceFiles"]![1]!["path"]!.GetValue<string>();
    badInventory["capturedSourceFiles"]![0]!["path"] = secondInventoryPath;
    badInventory["capturedSourceFiles"]![1]!["path"] = firstInventoryPath;
    Refuse(StageflowCsrSemanticsReceiptReader.SourceInventoryArtifactId, System.Text.Encoding.UTF8.GetBytes(badInventory.ToJsonString()),
        "source inventory path-to-digest substitution", inventoryOverride: System.Text.Encoding.UTF8.GetBytes(badInventory.ToJsonString()));
    badInventory = ParseInventory();
    badInventory["capturedSourceFiles"]![1]!["path"] = badInventory["capturedSourceFiles"]![0]!["path"]!.GetValue<string>();
    Refuse(StageflowCsrSemanticsReceiptReader.SourceInventoryArtifactId, System.Text.Encoding.UTF8.GetBytes(badInventory.ToJsonString()),
        "duplicate source inventory path", inventoryOverride: System.Text.Encoding.UTF8.GetBytes(badInventory.ToJsonString()));
    Refuse("", Array.Empty<byte>(), "cancellation", token: new CancellationToken(canceled: true));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-stageflow-csr-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == StageflowCsrSemanticsReceiptReader.CaptureReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { StageflowCsrSemanticsReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("one or more expected manifest artifacts are missing", StringComparison.Ordinal)),
            "missing optional StageFlow CSR receipt preserves structural fallback");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 StageFlow CSR semantics PASS: actual v1 publication, four bound artifacts, 12 negative controls plus missing-artifact fallback; producer cross-check remains UNQUALIFIED; no tools launched.");
}

static async Task VerifySmtRankTail(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "smt-rank-tail-candidate-v9")
        throw new InvalidDataException("This probe accepts only the surveyed SMT rank-tail candidate v9 bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SmtRankTailReceiptReader.SupportedProjectId,
        "actual SMT rank-tail producer publication loads");
    var snapshot = loaded.Value!;
    var view = snapshot.SmtRankTailReceipts ?? throw new InvalidDataException(
        "SMT rank-tail receipt view unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.ProducerReportedReferenceCases == 33_554_432 &&
        view.ProducerReportedRtlVectors == 131_072 && view.BoundArtifactCount == 6 &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "the exact receipt pair binds seven artifacts without trust promotion");

    byte[] reference = await File.ReadAllBytesAsync(snapshot.Artifacts.Single(a =>
        a.Artifact.Id == SmtRankTailReceiptReader.ReferenceArtifactId).AbsolutePath);
    byte[] simulation = await File.ReadAllBytesAsync(snapshot.Artifacts.Single(a =>
        a.Artifact.Id == SmtRankTailReceiptReader.SimulationArtifactId).AbsolutePath);
    var reader = new SmtRankTailReceiptReader();
    void Refuse(byte[] refBytes, byte[] simBytes, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null, CancellationToken token = default)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, refBytes, simBytes, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { rejected = true; }
        Require(rejected, "SMT rank-tail reader refuses " + name);
    }
    void RefuseEditedSimulation(byte[] replacement, string name)
    {
        string digest = Convert.ToHexString(SHA256.HashData(replacement)).ToLowerInvariant();
        var changed = snapshot.Artifacts.Select(item => item.Artifact.Id == SmtRankTailReceiptReader.SimulationArtifactId
            ? item with { Artifact = item.Artifact with { Sha256 = digest, ByteLength = replacement.Length },
                ActualSha256 = digest, ActualSize = replacement.Length } : item).ToArray();
        Refuse(reference, replacement,
            name, snapshot.Project with { Artifacts = changed.Select(item => item.Artifact).ToArray() },
            Array.AsReadOnly(changed));
    }
    int simulationJsonOffset = simulation.Length >= 3 && simulation[0] == 0xEF && simulation[1] == 0xBB && simulation[2] == 0xBF ? 3 : 0;
    JsonObject simulationRoot = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(simulation.AsSpan(simulationJsonOffset))) ?? throw new InvalidDataException()).AsObject();
    JsonObject unknown = (JsonNode.Parse(simulationRoot.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    unknown["unexpected"] = true;
    RefuseEditedSimulation(System.Text.Encoding.UTF8.GetBytes(unknown.ToJsonString()), "unknown simulation property");
    string simulationText = System.Text.Encoding.UTF8.GetString(simulation.AsSpan(simulationJsonOffset));
    int firstSchema = simulationText.IndexOf("\"schema\"", StringComparison.Ordinal);
    RefuseEditedSimulation(System.Text.Encoding.UTF8.GetBytes(simulationText.Insert(firstSchema, "\"schema\":\"duplicate\",")),
        "duplicate simulation property");
    JsonObject changedLink = (JsonNode.Parse(simulationRoot.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    changedLink["fileSha256"]!["smt-rank-tail.sv"] = new string('0', 64);
    RefuseEditedSimulation(System.Text.Encoding.UTF8.GetBytes(changedLink.ToJsonString()), "tampered RTL link");
    Refuse(reference, simulation, "wrong project", snapshot.Project with { ProjectId = "other-project" });
    Refuse(reference, simulation, "wrong default graph", snapshot.Project with { DefaultGraphArtifactId = SmtRankTailReceiptReader.ReferenceArtifactId });
    string wrongReceiptSha = new('0', 64);
    StudioArtifactInspection[] staleReceiptPins = snapshot.Artifacts.Select(item =>
        item.Artifact.Id == SmtRankTailReceiptReader.SimulationArtifactId
            ? item with { Artifact = item.Artifact with { Sha256 = wrongReceiptSha }, ActualSha256 = wrongReceiptSha }
            : item).ToArray();
    Refuse(reference, simulation, "stale receipt byte pin",
        snapshot.Project with { Artifacts = staleReceiptPins.Select(item => item.Artifact).ToArray() },
        Array.AsReadOnly(staleReceiptPins));
    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        Refuse(reference, simulation, "cancellation", token: canceled.Token);
    }

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-smt-rank-tail-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() is var id &&
                id is SmtRankTailReceiptReader.ReferenceArtifactId or SmtRankTailReceiptReader.SimulationArtifactId)
                rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { SmtRankTailReceipts: null } ws &&
            ws.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            ws.Diagnostics.Any(d => d.Contains("receipt artifacts are not published", StringComparison.Ordinal)),
            "missing optional SMT receipts preserve StructuralOnly project fallback");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 SMT rank-tail receipt PASS: actual v9 publication, 6 manifest-linked hashes, 7 negative controls plus missing-receipt fallback; UNQUALIFIED; no tools launched.");
}

static async Task VerifySmtRankCollected(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "smt-rank-collected-composition-v6")
        throw new InvalidDataException("This probe accepts only the surveyed SMT rank-collected composition v6 bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SmtRankCollectedCrosscheckReader.SupportedProjectId,
        "actual SMT rank-collected publication loads");
    var snapshot = loaded.Value!;
    var summary = snapshot.SmtRankCollectedCrosscheck ?? throw new InvalidDataException(
        "SMT rank-collected cross-check unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(snapshot.Artifacts.Count == 15 && summary.ProducerVectors == 4761 &&
        summary.ProducerStatus == "passed" && summary.ProducerOracle.StartsWith("separately coded", StringComparison.Ordinal) &&
        summary.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("no source-authenticity", StringComparison.Ordinal)),
        "exact manifest-pinned semantic cross-check is bounded and does not consume stale simulation declarations");

    StudioArtifactInspection artifact = snapshot.Artifacts.Single(item =>
        item.Artifact.Id == SmtRankCollectedCrosscheckReader.ArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(artifact.AbsolutePath);
    var reader = new SmtRankCollectedCrosscheckReader();
    void Refuse(byte[] input, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? inspections = null, CancellationToken token = default)
    {
        bool refused = false;
        try { reader.Read(project ?? snapshot.Project, inspections ?? snapshot.Artifacts, input, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { refused = true; }
        Require(refused, "SMT rank-collected reader refuses " + name);
    }
    void RefuseResealed(byte[] input, string name, bool changeLength = true)
    {
        string digest = Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
        var changed = snapshot.Artifacts.Select(item => item.Artifact.Id == artifact.Artifact.Id
            ? item with
            {
                Artifact = item.Artifact with
                {
                    Sha256 = digest,
                    ByteLength = changeLength ? input.Length : item.Artifact.ByteLength
                },
                ActualSha256 = digest,
                ActualSize = changeLength ? input.Length : item.ActualSize
            }
            : item).ToArray();
        Refuse(input, name, snapshot.Project with { Artifacts = changed.Select(item => item.Artifact).ToArray() },
            Array.AsReadOnly(changed));
    }

    JsonObject root = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(bytes)) ?? throw new InvalidDataException()).AsObject();
    JsonObject extra = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    extra["toolVersion"] = "firtool-1.160";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(extra.ToJsonString()), "extra stale tool declaration");
    string text = System.Text.Encoding.UTF8.GetString(bytes);
    int vectorsOffset = text.IndexOf("\"vectors\"", StringComparison.Ordinal);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(text.Insert(vectorsOffset, "\"vectors\":1,")), "duplicate property");
    JsonObject badStatus = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    badStatus["status"] = new string('x', 33);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(badStatus.ToJsonString()), "oversized status");
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(text.Replace("\"scope\"", "\"sc0pe\"", StringComparison.Ordinal)),
        "resealed wrong payload property with original manifest byte length", changeLength: false);
    StudioArtifactInspection[] wrongLength = snapshot.Artifacts.Select(item => item.Artifact.Id == artifact.Artifact.Id
        ? item with { Artifact = item.Artifact with { ByteLength = item.Artifact.ByteLength + 1 } }
        : item).ToArray();
    Refuse(bytes, "manifest declared byte-length mismatch",
        snapshot.Project with { Artifacts = wrongLength.Select(item => item.Artifact).ToArray() },
        Array.AsReadOnly(wrongLength));
    Refuse(bytes, "stale manifest digest", snapshot.Project with
    {
        Artifacts = snapshot.Project.Artifacts.Select(item => item.Id == artifact.Artifact.Id
            ? item with { Sha256 = new string('0', 64) } : item).ToArray()
    });
    Refuse(bytes, "wrong project", snapshot.Project with { ProjectId = "other-project" });
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        Refuse(bytes, "cancellation", token: cancelled.Token);
    }
    Refuse(new byte[2049], "oversized artifact");

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-smt-rank-collected-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SmtRankCollectedCrosscheckReader.ArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { SmtRankCollectedCrosscheck: null } noCrosscheck &&
            noCrosscheck.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noCrosscheck.Diagnostics.Any(d => d.Contains("optional manifest artifact is not published", StringComparison.Ordinal)),
            "missing optional cross-check preserves structural project fallback");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 SMT rank-collected cross-check PASS: actual v6 publication; 15 manifest artifacts; 9 negatives plus missing-artifact fallback; simulation receipt ignored; UNQUALIFIED; no tools launched.");
}

static async Task VerifyCsrStorageEventCrosscheck(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "csr-storage-event-studio-v1")
        throw new InvalidDataException("This probe accepts only the surveyed CSR storage-event v1 bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == CsrStorageEventCrosscheckReader.SupportedProjectId,
        "actual CSR storage-event publication loads");
    var snapshot = loaded.Value!;
    var summary = snapshot.CsrStorageEventCrosscheck ?? throw new InvalidDataException(
        "CSR storage-event cross-check unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(snapshot.Artifacts.Count == snapshot.Project.Artifacts.Count && summary.VectorCount == 3360 &&
        summary.RegisteredAddressCount == 40 && summary.AddressInputCount == 42 &&
        summary.PrivilegeValueCount == 8 && summary.OperationCount == 5 &&
        summary.StateVariantCount == 2 && summary.IntegratedCallEventVectorCount == 24 &&
        summary.ProducerStatus.Contains("passed", StringComparison.Ordinal) &&
        summary.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "actual optional cross-check is bounded and remains unqualified StructuralOnly data");

    StudioArtifactInspection artifact = snapshot.Artifacts.Single(item =>
        item.Artifact.Id == CsrStorageEventCrosscheckReader.ArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(artifact.AbsolutePath);
    var reader = new CsrStorageEventCrosscheckReader();
    void Refuse(byte[] input, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? inspections = null, CancellationToken token = default)
    {
        bool refused = false;
        try { reader.Read(project ?? snapshot.Project, inspections ?? snapshot.Artifacts, input, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { refused = true; }
        Require(refused, "CSR storage-event reader refuses " + name);
    }
    void RefuseResealed(byte[] input, string name, int? declaredLength = null)
    {
        string digest = Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
        StudioArtifactInspection[] changed = snapshot.Artifacts.Select(item => item.Artifact.Id == artifact.Artifact.Id
            ? item with
            {
                Artifact = item.Artifact with
                {
                    Sha256 = digest,
                    ByteLength = declaredLength ?? input.Length
                },
                ActualSha256 = digest,
                ActualSize = input.Length
            }
            : item).ToArray();
        Refuse(input, name, snapshot.Project with { Artifacts = changed.Select(item => item.Artifact).ToArray() },
            Array.AsReadOnly(changed));
    }

    string text = System.Text.Encoding.UTF8.GetString(bytes);
    JsonObject root = (JsonNode.Parse(text) ?? throw new InvalidDataException()).AsObject();
    JsonObject unknown = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    unknown["toolVersion"] = "firtool-1.163.0";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(unknown.ToJsonString()), "unknown producer tool claim");
    int vectorsOffset = text.IndexOf("\"vectors\"", StringComparison.Ordinal);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(text.Insert(vectorsOffset, "\"vectors\":1,")), "duplicate property");
    JsonObject badStatus = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    badStatus["status"] = "verified";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(badStatus.ToJsonString()), "trust-raising status");
    JsonObject badVectors = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    badVectors["vectors"] = -1;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(badVectors.ToJsonString()), "out-of-range vector count");
    JsonObject wrongScope = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    wrongScope["scope"] = "RTL equivalence proven";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(wrongScope.ToJsonString()), "trust-raising scope");
    Refuse(bytes, "manifest declared byte-length mismatch", snapshot.Project with
    {
        Artifacts = snapshot.Project.Artifacts.Select(item => item.Id == artifact.Artifact.Id
            ? item with { ByteLength = item.ByteLength + 1 } : item).ToArray()
    });
    Refuse(bytes, "stale manifest digest", snapshot.Project with
    {
        Artifacts = snapshot.Project.Artifacts.Select(item => item.Id == artifact.Artifact.Id
            ? item with { Sha256 = new string('0', 64) } : item).ToArray()
    });
    Refuse(bytes, "wrong project", snapshot.Project with { ProjectId = "other-project" });
    Refuse(bytes, "missing required artifact", inspections: snapshot.Artifacts
        .Where(item => item.Artifact.Id != artifact.Artifact.Id).ToArray());
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        Refuse(bytes, "cancellation", token: cancelled.Token);
    }
    Refuse(new byte[4097], "oversized payload");

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-csr-storage-event-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == CsrStorageEventCrosscheckReader.ArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { CsrStorageEventCrosscheck: null } withoutCrosscheck &&
            withoutCrosscheck.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            withoutCrosscheck.Diagnostics.Any(d => d.Contains("optional manifest artifact is not published", StringComparison.Ordinal)),
            "missing optional cross-check keeps the project StructuralOnly and readable");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 CSR storage-event cross-check PASS: actual v1 publication; manifest-bound 681-byte artifact; 11 negatives plus optional-artifact StructuralOnly fallback; UNQUALIFIED; no tools launched.");
}

static async Task VerifyMemoryLogicalEventCandidate(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "memory-logical-event-publication-full")
        throw new InvalidDataException("This probe accepts only the surveyed memory logical-event publication bundle.");
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == MemoryLogicalEventCandidateReader.SupportedProjectId,
        "actual memory logical-event producer publication loads");
    var snapshot = loaded.Value!;
    StudioMemoryLogicalEventCandidate candidate = snapshot.MemoryLogicalEventCandidate ??
        throw new InvalidDataException("Memory logical-event candidate unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(snapshot.Artifacts.Count == snapshot.Project.Artifacts.Count && candidate.Nodes == 1110 &&
        candidate.EventHorizon == 4096 && candidate.OutstandingCapacity == 8 &&
        candidate.TimeBasis == "serializedLogicalEventOrder" && !candidate.PhysicalCyclesEstablished &&
        candidate.ExcludedClaims.SequenceEqual(["physicalClock", "reset", "stall", "simultaneousArbitration", "physicalRamTiming", "cpuEquivalence"]) &&
        candidate.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        candidate.Qualification.Contains("StructuralOnly", StringComparison.Ordinal) &&
        candidate.Qualification.Contains("Formal NotRun", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "actual candidate is bounded producer-declared data and preserves StructuralOnly/Formal NotRun");

    StudioArtifactInspection artifact = snapshot.Artifacts.Single(item =>
        item.Artifact.Id == MemoryLogicalEventCandidateReader.ArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(artifact.AbsolutePath);
    var reader = new MemoryLogicalEventCandidateReader();
    void Refuse(byte[] input, string name, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? inspections = null, CancellationToken token = default)
    {
        bool refused = false;
        try { reader.Read(project ?? snapshot.Project, inspections ?? snapshot.Artifacts, input, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException)
        { refused = true; }
        Require(refused, "memory logical-event reader refuses " + name);
    }
    void RefuseResealed(byte[] input, string name, int? declaredLength = null)
    {
        string digest = Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
        StudioArtifactInspection[] changed = snapshot.Artifacts.Select(item => item.Artifact.Id == artifact.Artifact.Id
            ? item with { Artifact = item.Artifact with { Sha256 = digest, ByteLength = declaredLength ?? input.Length },
                ActualSha256 = digest, ActualSize = input.Length }
            : item).ToArray();
        Refuse(input, name, snapshot.Project with { Artifacts = changed.Select(item => item.Artifact).ToArray() },
            Array.AsReadOnly(changed));
    }

    string text = System.Text.Encoding.UTF8.GetString(bytes);
    JsonObject root = (JsonNode.Parse(text) ?? throw new InvalidDataException()).AsObject();
    JsonObject unknown = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    unknown["toolVersion"] = "untrusted";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(unknown.ToJsonString()), "unknown property");
    int dispositionOffset = text.IndexOf("\"disposition\"", StringComparison.Ordinal);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(text.Insert(dispositionOffset,
        "\"disposition\":\"producerObservedUnqualified\",")), "duplicate property");
    JsonObject promoted = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    promoted["disposition"] = "verified";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(promoted.ToJsonString()), "trust-raising disposition");
    JsonObject cycles = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    cycles["physicalCyclesEstablished"] = true;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(cycles.ToJsonString()), "physical-cycle claim");
    JsonObject badCount = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    badCount["nodes"] = -1;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(badCount.ToJsonString()), "out-of-range node count");
    JsonObject badHorizon = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    badHorizon["eventHorizon"] = 1_000_001;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(badHorizon.ToJsonString()), "oversized event horizon");
    JsonObject fakeHash = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    fakeHash["sourceCaptureSha256"] = new string('0', 64);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(fakeHash.ToJsonString()), "source digest inconsistent with manifest declaration");
    JsonObject badExclusion = (JsonNode.Parse(root.ToJsonString()) ?? throw new InvalidDataException()).AsObject();
    badExclusion["excludedClaims"]!.AsArray()[0] = "rtlEquivalenceProven";
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(badExclusion.ToJsonString()), "trust-raising excluded-claim replacement");
    StudioArtifactInspection[] wrongSourceKind = snapshot.Artifacts.Select(item => item.Artifact.Id == "source-inventory"
        ? item with { Artifact = item.Artifact with { Kind = StudioArtifactKind.VerificationReport } } : item).ToArray();
    Refuse(bytes, "wrong source artifact kind", snapshot.Project with
        { Artifacts = wrongSourceKind.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(wrongSourceKind));
    StudioArtifactInspection[] missingSource = snapshot.Artifacts.Where(item => item.Artifact.Id != "source-inventory").ToArray();
    Refuse(bytes, "missing referenced source artifact", snapshot.Project with
        { Artifacts = missingSource.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(missingSource));
    Refuse(bytes, "manifest declared byte-length mismatch", snapshot.Project with
    { Artifacts = snapshot.Project.Artifacts.Select(item => item.Id == artifact.Artifact.Id
        ? item with { ByteLength = item.ByteLength + 1 } : item).ToArray() });
    Refuse(bytes, "stale manifest digest", snapshot.Project with
    { Artifacts = snapshot.Project.Artifacts.Select(item => item.Id == artifact.Artifact.Id
        ? item with { Sha256 = new string('0', 64) } : item).ToArray() });
    Refuse(bytes, "wrong project", snapshot.Project with { ProjectId = "other-project" });
    Refuse(bytes, "wrong default graph", snapshot.Project with { DefaultGraphArtifactId = "dot" });
    Refuse(bytes, "missing optional artifact", inspections: snapshot.Artifacts
        .Where(item => item.Artifact.Id != artifact.Artifact.Id).ToArray());
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        Refuse(bytes, "cancellation", token: cancelled.Token);
    }
    Refuse(new byte[4 * 1024 + 1], "oversized payload");

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-memory-logical-event-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = (JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest)) ?? throw new InvalidDataException()).AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == MemoryLogicalEventCandidateReader.ArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        var fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { MemoryLogicalEventCandidate: null } withoutCandidate &&
            withoutCandidate.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            withoutCandidate.Diagnostics.Any(d => d.Contains("optional manifest artifact is not published", StringComparison.Ordinal)),
            "missing optional memory candidate leaves structural project readable");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 memory logical-event candidate PASS: actual publication; manifest-bound receipt; 17 negatives and optional-artifact StructuralOnly fallback; UNQUALIFIED; no tools launched.");
}

static async Task VerifyPipelineMemoryStepReceipts(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "memory-controller-edge-publication-v1")
        throw new InvalidDataException("This probe accepts only the surveyed pipeline memory-step publication bundle.");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == PipelineMemoryStepReceiptReader.SupportedProjectId,
        "actual pipeline memory-step publication loads");
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioPipelineMemoryStepReceipts summary = snapshot.PipelineMemoryStepReceipts ??
        throw new InvalidDataException("Pipeline memory-step receipt summary unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly && summary.EvaluatorResult == "PASS (producer-reported)" &&
        summary.Vectors == 400 && summary.EvaluatorVectors == 400 && summary.Modules == 3 &&
        summary.PipelineDisabledHoldChecks == 200 && summary.EnabledPostEdgeStallAdvanceChecks == 29 &&
        summary.SecondEnabledControllerEdgePublicationChecks == 1 && summary.StaleQueuedHeadSkippedChecks == 1 &&
        summary.CanceledInServiceCompletionSuppressedChecks == 1 && summary.CanceledPublishedCompletionUnavailableToTakeChecks == 1 &&
        summary.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        summary.Qualification.Contains("StructuralOnly", StringComparison.Ordinal) &&
        summary.Qualification.Contains("Formal NotRun", StringComparison.Ordinal) &&
        summary.Limitations.Any(x => x.Contains("no physical", StringComparison.OrdinalIgnoreCase)) &&
        snapshot.Diagnostics.Any(x => x.Contains("Formal NotRun", StringComparison.Ordinal)),
        "actual three-receipt projection binds 400-vector candidate observations and keeps PASS unqualified");
    Require(!string.Equals(summary.HwirSemanticSha256,
            snapshot.Artifacts.Single(a => a.Artifact.Id == "hwir").ActualSha256,
            StringComparison.OrdinalIgnoreCase),
        "canonical HWIR semantic digest is not confused with the preview file SHA");

    StudioArtifactInspection candidateArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == PipelineMemoryStepReceiptReader.CandidateArtifactId);
    StudioArtifactInspection runArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == PipelineMemoryStepReceiptReader.RunArtifactId);
    StudioArtifactInspection evaluatorArtifact = snapshot.Artifacts.Single(a => a.Artifact.Id == PipelineMemoryStepReceiptReader.EvaluatorArtifactId);
    string root = Path.GetDirectoryName(projectPath)!;
    byte[] candidateBytes = await File.ReadAllBytesAsync(Path.Combine(root, candidateArtifact.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
    byte[] runBytes = await File.ReadAllBytesAsync(Path.Combine(root, runArtifact.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
    byte[] evaluatorBytes = await File.ReadAllBytesAsync(Path.Combine(root, evaluatorArtifact.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
    PipelineMemoryStepReceiptReader reader = new();
    void Refuse(byte[] c, byte[] r, byte[] e, string name,
        StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? inspections = null)
    {
        bool refused = false;
        try { reader.Read(project ?? snapshot.Project, inspections ?? snapshot.Artifacts, c, r, e); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { refused = true; }
        Require(refused, "pipeline memory-step reader refuses " + name);
    }
    Refuse(candidateBytes, runBytes.Concat(new byte[] { 0 }).ToArray(), evaluatorBytes, "stale run-receipt digest");
    Refuse(candidateBytes, runBytes, evaluatorBytes, "foreign project",
        snapshot.Project with { ProjectId = "unrelated" });
    StudioArtifactInspection[] wrongRtlPin = snapshot.Artifacts.Select(item => item.Artifact.Id == "pipeline-step-rtl"
        ? item with { Artifact = item.Artifact with { Sha256 = new string('0', 64) } } : item).ToArray();
    Refuse(candidateBytes, runBytes, evaluatorBytes, "linked RTL manifest digest mismatch",
        snapshot.Project with { Artifacts = wrongRtlPin.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(wrongRtlPin));
    using (JsonDocument evaluatorDoc = JsonDocument.Parse(evaluatorBytes))
    {
        JsonObject changed = JsonNode.Parse(evaluatorBytes)!.AsObject();
        changed["vectors"] = 401;
        byte[] changedBytes = System.Text.Encoding.UTF8.GetBytes(changed.ToJsonString());
        string changedSha = Convert.ToHexString(SHA256.HashData(changedBytes)).ToLowerInvariant();
        StudioArtifactInspection[] resealed = snapshot.Artifacts.Select(item => item.Artifact.Id == PipelineMemoryStepReceiptReader.EvaluatorArtifactId
            ? item with { Artifact = item.Artifact with { Sha256 = changedSha, ByteLength = changedBytes.Length },
                ActualSha256 = changedSha, ActualSize = changedBytes.Length }
            : item).ToArray();
        Refuse(candidateBytes, runBytes, changedBytes, "evaluator vector-count mismatch",
            snapshot.Project with { Artifacts = resealed.Select(item => item.Artifact).ToArray() }, Array.AsReadOnly(resealed));
    }
    string evaluatorText = System.Text.Encoding.UTF8.GetString(evaluatorBytes);
    string duplicatePropertyText = evaluatorText.Replace("\"result\": \"PASS\",",
        "\"result\": \"PASS\", \"result\": \"PASS\",", StringComparison.Ordinal);
    Require(!string.Equals(evaluatorText, duplicatePropertyText, StringComparison.Ordinal),
        "actual evaluator fixture contains expected result property");
    byte[] duplicatePropertyBytes = System.Text.Encoding.UTF8.GetBytes(duplicatePropertyText);
    string duplicatePropertySha = Convert.ToHexString(SHA256.HashData(duplicatePropertyBytes)).ToLowerInvariant();
    StudioArtifactInspection[] duplicatePropertyPins = snapshot.Artifacts.Select(item => item.Artifact.Id == PipelineMemoryStepReceiptReader.EvaluatorArtifactId
        ? item with { Artifact = item.Artifact with { Sha256 = duplicatePropertySha, ByteLength = duplicatePropertyBytes.Length },
            ActualSha256 = duplicatePropertySha, ActualSize = duplicatePropertyBytes.Length }
        : item).ToArray();
    Refuse(candidateBytes, runBytes, duplicatePropertyBytes, "duplicate evaluator result property",
        snapshot.Project with { Artifacts = duplicatePropertyPins.Select(item => item.Artifact).ToArray() },
        Array.AsReadOnly(duplicatePropertyPins));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-pipeline-memory-step-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == PipelineMemoryStepReceiptReader.EvaluatorArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { PipelineMemoryStepReceipts: null } withoutReceipt &&
            withoutReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            withoutReceipt.Diagnostics.Any(d => d.Contains("one or more optional receipt artifacts are not published", StringComparison.Ordinal)),
            "missing optional pipeline memory-step receipt keeps structural workspace readable");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 pipeline memory-step receipts PASS: actual three-receipt publication; unqualified evaluator claim; semantic HWIR digest kept distinct; stale/project/count negatives and optional fallback; no tools launched.");
}

static async Task VerifyLegacyVectorPodCsrCandidate(string projectPath)
{
    string bundleName = Path.GetFileName(Path.GetDirectoryName(projectPath)!);
    int expectedBoundOutputs = bundleName switch
    {
        "vector-pod-csr-studio-publication-v1" => 6,
        "vector-pod-csr-studio-publication-v2" => 10,
        _ => throw new InvalidDataException("This probe accepts only the surveyed VectorPod publication v1/v2 profiles.")
    };
    var loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } w && w.Project.ProjectId == VectorPodCsrReceiptReader.SupportedProjectId,
        "legacy VectorPod CSR producer publication loads");
    var workspace = loaded.Value!;
    var view = workspace.LegacyVectorPodCsrReceipts ?? throw new InvalidDataException("Legacy VectorPod receipt summary unavailable: " + string.Join(" | ", workspace.Diagnostics));
    Require(view.ProducerReportedVectorCount == 363584 && view.ProducerReportedSimulationStatus == "PASS (producer-reported)" &&
        view.BoundOutputCount == expectedBoundOutputs && view.ReceiptProfile == "publication-v" + (expectedBoundOutputs == 6 ? "1" : "2") &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly && workspace.BuildState?.Status != "verified" &&
        workspace.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "legacy profile binds three receipt bytes, six verification outputs and retains StructuralOnly/Formal NotRun");
    var ca = workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.CandidateReceiptArtifactId);
    var sa = workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.SimulationReceiptArtifactId);
    var va = workspace.Artifacts.Single(a => a.Artifact.Id == VectorPodCsrReceiptReader.VerificationReceiptArtifactId);
    byte[] c = await File.ReadAllBytesAsync(ca.AbsolutePath), s = await File.ReadAllBytesAsync(sa.AbsolutePath), v = await File.ReadAllBytesAsync(va.AbsolutePath);
    var reader = new LegacyVectorPodCsrReceiptReader();
    void Refuse(byte[] candidate, byte[] simulation, byte[] verification, string name,
        StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? artifacts = null, CancellationToken token = default)
    {
        bool rejected = false;
        try { reader.Read(project ?? workspace.Project, artifacts ?? workspace.Artifacts, candidate, simulation, verification, token); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or OperationCanceledException) { rejected = true; }
        Require(rejected, "legacy VectorPod reader refuses " + name);
    }
    (StudioProjectManifest Project, IReadOnlyList<StudioArtifactInspection> Inspections) Reseal(string id, byte[] bytes)
    {
        string hash = Convert.ToHexString(SHA256.HashData(bytes));
        StudioArtifactInspection[] rows = workspace.Artifacts.Select(a => a.Artifact.Id == id ? a with
        { Artifact = a.Artifact with { Sha256 = hash, ByteLength = bytes.Length }, ActualSha256 = hash, ActualSize = bytes.Length } : a).ToArray();
        return (workspace.Project with { Artifacts = rows.Select(x => x.Artifact).ToArray() }, Array.AsReadOnly(rows));
    }
    void RefuseResealed(byte[] bytes, string id, string name, byte[] candidate = null!, byte[] simulation = null!, byte[] verification = null!)
    {
        var sealedBytes = Reseal(id, bytes);
        Refuse(candidate ?? c, simulation ?? s, verification ?? v, name, sealedBytes.Project, sealedBytes.Inspections);
    }
    string cText = System.Text.Encoding.UTF8.GetString(c);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(cText.Replace("\"schema\":", "\"extra\":true,\"schema\":", StringComparison.Ordinal)), ca.Artifact.Id, "unknown candidate field");
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(cText.Replace("\"schema\":", "\"schema\":\"x\",\"schema\":", StringComparison.Ordinal)), ca.Artifact.Id, "duplicate candidate field");
    var cJson = (JsonNode.Parse(cText) ?? throw new InvalidDataException()).AsObject(); cJson["goldenEquivalence"] = true;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(cJson.ToJsonString()), ca.Artifact.Id, "Golden-equivalence claim");
    var sJson = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(s)) ?? throw new InvalidDataException()).AsObject(); sJson["simulatedVectors"] = 1;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(sJson.ToJsonString()), sa.Artifact.Id, "mismatched count/receipt binding");
    var vJson = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(v)) ?? throw new InvalidDataException()).AsObject(); vJson["outputs"]!["vector-pod-csr.sv"]!["bytes"] = 1;
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(vJson.ToJsonString()), va.Artifact.Id, "output byte-length mismatch");
    vJson = (JsonNode.Parse(System.Text.Encoding.UTF8.GetString(v)) ?? throw new InvalidDataException()).AsObject(); vJson["outputs"]!["vector-pod-csr.sv"]!["sha256"] = new string('0', 64);
    RefuseResealed(System.Text.Encoding.UTF8.GetBytes(vJson.ToJsonString()), va.Artifact.Id, "output digest mismatch");
    Refuse(c, s, v, "wrong project", workspace.Project with { ProjectId = "other" });
    using (var canceled = new CancellationTokenSource()) { canceled.Cancel(); Refuse(c, s, v, "cancellation", token: canceled.Token); }
    Refuse(new byte[16 * 1024 + 1], s, v, "oversized receipt");
    var scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-vectorpod-legacy-missing-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        var manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        var manifest = (JsonNode.Parse(await File.ReadAllTextAsync(manifestPath)) ?? throw new InvalidDataException()).AsObject();
        var rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == VectorPodCsrReceiptReader.CandidateReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        var missingReceipt = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(missingReceipt.Success && missingReceipt.Value is { LegacyVectorPodCsrReceipts: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("receipt observation unavailable", StringComparison.Ordinal)),
            "missing optional legacy receipt leaves structural project readable with diagnostic");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine($"EXT08 VectorPod CSR {view.ReceiptProfile} PASS: actual publication; {expectedBoundOutputs} bound outputs; 9 direct negatives plus missing optional receipt; producer PASS UNQUALIFIED; no EDA tools launched.");
}

static async Task VerifyAssistRankedCandidateChain(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) != "assist-ranked-candidate-chain-v1")
        throw new InvalidDataException("This probe accepts only the surveyed assist-ranked publication.");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == AssistRankedCandidateChainReader.SupportedProjectId,
        "actual assist-ranked publication loads");
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioAssistRankedCandidateChain view = snapshot.AssistRankedCandidateChain ??
        throw new InvalidDataException("Assist-ranked projection unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly && view.Vectors == 38 &&
        view.DirectedVectors == 6 && view.RandomVectors == 32 && view.OutputsPerVector == 134 &&
        view.OutputComparisons == 5092 && view.RankCommitVectorCounts.SequenceEqual([1, 0, 0, 0]) &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        view.Qualification.Contains("Formal NotRun", StringComparison.Ordinal) &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "pinned producer-reported counts remain StructuralOnly and Formal NotRun");
    Require(!string.Equals(view.HwirSemanticDigest,
            snapshot.Artifacts.Single(a => a.Artifact.Id == "hwir").ActualSha256,
            StringComparison.OrdinalIgnoreCase),
        "canonical HWIR semantic digest remains distinct from preview-file SHA");
    StudioArtifactInspection compile = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistRankedCandidateChainReader.CompileReceiptArtifactId);
    StudioArtifactInspection evaluator = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistRankedCandidateChainReader.EvaluatorArtifactId);
    byte[] c = await File.ReadAllBytesAsync(compile.AbsolutePath), e = await File.ReadAllBytesAsync(evaluator.AbsolutePath);
    var reader = new AssistRankedCandidateChainReader();
    void Refuse(byte[] cb, byte[] eb, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, cb, eb); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "assist-ranked reader refuses " + reason);
    }
    Refuse(c, e.Concat(new byte[] { 0 }).ToArray(), "stale evaluator bytes");
    Refuse(c, e, "foreign project", snapshot.Project with { ProjectId = "unrelated" });
    StudioArtifactInspection[] wrongPin = snapshot.Artifacts.Select(a => a.Artifact.Id == "rtl-000"
        ? a with { Artifact = a.Artifact with { Sha256 = new string('0', 64) } } : a).ToArray();
    Refuse(c, e, "wrong ranked RTL manifest pin",
        snapshot.Project with { Artifacts = wrongPin.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongPin));
    JsonObject changedCounts = JsonNode.Parse(e)!.AsObject();
    changedCounts["vectorCount"] = 39;
    byte[] changed = System.Text.Encoding.UTF8.GetBytes(changedCounts.ToJsonString());
    string changedSha = Convert.ToHexString(SHA256.HashData(changed)).ToLowerInvariant();
    StudioArtifactInspection[] resealed = snapshot.Artifacts.Select(a => a.Artifact.Id == AssistRankedCandidateChainReader.EvaluatorArtifactId
        ? a with { Artifact = a.Artifact with { Sha256 = changedSha, ByteLength = changed.Length }, ActualSha256 = changedSha, ActualSize = changed.Length }
        : a).ToArray();
    Refuse(c, changed, "resealed evaluator count inconsistency",
        snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealed));
    string duplicate = System.Text.Encoding.UTF8.GetString(e).Replace("\"vectorCount\": 38,",
        "\"vectorCount\": 38, \"vectorCount\": 38,", StringComparison.Ordinal);
    Require(duplicate != System.Text.Encoding.UTF8.GetString(e), "evaluator fixture has vectorCount key");
    byte[] duplicateBytes = System.Text.Encoding.UTF8.GetBytes(duplicate);
    string duplicateSha = Convert.ToHexString(SHA256.HashData(duplicateBytes)).ToLowerInvariant();
    StudioArtifactInspection[] duplicatePins = snapshot.Artifacts.Select(a => a.Artifact.Id == AssistRankedCandidateChainReader.EvaluatorArtifactId
        ? a with { Artifact = a.Artifact with { Sha256 = duplicateSha, ByteLength = duplicateBytes.Length }, ActualSha256 = duplicateSha, ActualSize = duplicateBytes.Length }
        : a).ToArray();
    Refuse(c, duplicateBytes, "duplicate evaluator property",
        snapshot.Project with { Artifacts = duplicatePins.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(duplicatePins));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-assist-ranked-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string copiedManifest = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(copiedManifest))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == AssistRankedCandidateChainReader.EvaluatorArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(copiedManifest, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
        Require(fallback.Success && fallback.Value is { AssistRankedCandidateChain: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifacts are not published", StringComparison.Ordinal)),
            "missing optional evaluator receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 assist-ranked candidate chain PASS: actual publication, six manifest-bound artifacts plus fact-bus layout, 5 negatives plus optional-receipt fallback; claims UNQUALIFIED, StructuralOnly, Formal NotRun; no EDA tools launched.");
}

static async Task VerifyAssistReservation(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) is not ("assist-reservation-v1" or "assist-reservation-v2"))
        throw new InvalidDataException("This probe accepts only surveyed assist-reservation v1/v2 publications.");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace && workspace.Project.ProjectId == AssistReservationReader.SupportedProjectId,
        "actual assist-reservation publication loads");
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioAssistReservationSummary view = snapshot.AssistReservation ?? throw new InvalidDataException("Assist reservation projection unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.SemanticVectors == 24192 && view.RtlScenarios == 11 && snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) && view.Qualification.Contains("Formal NotRun", StringComparison.Ordinal),
        "producer-reported vector/scenario counts remain unqualified");
    StudioArtifactInspection semantic = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistReservationReader.SemanticReceiptArtifactId);
    StudioArtifactInspection simulation = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistReservationReader.SimulationReceiptArtifactId);
    byte[] sb = await File.ReadAllBytesAsync(semantic.AbsolutePath), rb = await File.ReadAllBytesAsync(simulation.AbsolutePath);
    var reader = new AssistReservationReader();
    void Refuse(byte[] s, byte[] r, string reason, StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, s, r); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "assist-reservation reader refuses " + reason);
    }
    Refuse(sb, rb.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    Refuse(sb, rb, "foreign project", snapshot.Project with { ProjectId = "other" });
    JsonObject badSchema = JsonNode.Parse(rb)!.AsObject(); badSchema["schema"] = "circuitweave.assist-reservation-rtl-receipt/v2";
    byte[] altered = System.Text.Encoding.UTF8.GetBytes(badSchema.ToJsonString());
    var simRow = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistReservationReader.SimulationReceiptArtifactId);
    string alteredSha = Convert.ToHexString(SHA256.HashData(altered)).ToLowerInvariant();
    StudioArtifactInspection[] changedPins = snapshot.Artifacts.Select(a => a.Artifact.Id == simRow.Artifact.Id
        ? a with { Artifact = a.Artifact with { Sha256 = alteredSha, ByteLength = altered.Length }, ActualSha256 = alteredSha, ActualSize = altered.Length } : a).ToArray();
    Refuse(sb, altered, "unsupported schema", snapshot.Project with { Artifacts = changedPins.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(changedPins));
    StudioArtifactInspection[] badRtl = snapshot.Artifacts.Select(a => a.Artifact.Id == AssistReservationReader.RtlArtifactId
        ? a with { Artifact = a.Artifact with { Sha256 = new string('0', 64) } } : a).ToArray();
    Refuse(sb, rb, "altered RTL artifact linkage", snapshot.Project with { Artifacts = badRtl.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(badRtl));
    JsonObject badCount = JsonNode.Parse(rb)!.AsObject(); badCount["rtlScenarios"] = 12;
    byte[] countBytes = System.Text.Encoding.UTF8.GetBytes(badCount.ToJsonString());
    string countSha = Convert.ToHexString(SHA256.HashData(countBytes)).ToLowerInvariant();
    StudioArtifactInspection[] countPins = snapshot.Artifacts.Select(a => a.Artifact.Id == simRow.Artifact.Id
        ? a with { Artifact = a.Artifact with { Sha256 = countSha, ByteLength = countBytes.Length }, ActualSha256 = countSha, ActualSize = countBytes.Length } : a).ToArray();
    Refuse(sb, countBytes, "resealed unexpected scenario count", snapshot.Project with { Artifacts = countPins.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(countPins));
    string dup = System.Text.Encoding.UTF8.GetString(rb).Replace("\"status\": \"passed\",", "\"status\": \"passed\", \"status\": \"passed\",", StringComparison.Ordinal);
    byte[] dupBytes = System.Text.Encoding.UTF8.GetBytes(dup); string dupSha = Convert.ToHexString(SHA256.HashData(dupBytes)).ToLowerInvariant();
    StudioArtifactInspection[] dupPins = snapshot.Artifacts.Select(a => a.Artifact.Id == simRow.Artifact.Id
        ? a with { Artifact = a.Artifact with { Sha256 = dupSha, ByteLength = dupBytes.Length }, ActualSha256 = dupSha, ActualSize = dupBytes.Length } : a).ToArray();
    Refuse(sb, dupBytes, "duplicate JSON key", snapshot.Project with { Artifacts = dupPins.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(dupPins));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-assist-reservation-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--) if (rows[i]?["id"]?.GetValue<string>() == AssistReservationReader.SimulationReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { AssistReservation: null } noReceipt && noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifacts are not published", StringComparison.Ordinal)),
            "missing optional simulation receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 assist-reservation PASS: actual v1/v2 publication, 6 negatives plus optional fallback; producer claims UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifyAssistAttemptChain(string projectPath)
{
    if (Path.GetFileName(Path.GetDirectoryName(projectPath)!) is not ("assist-attempt-chain-v1" or "assist-attempt-chain-v2" or "assist-attempt-chain-v3"))
        throw new InvalidDataException("This probe accepts only surveyed assist-attempt-chain v1/v2/v3 publications.");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace && workspace.Project.ProjectId == AssistAttemptChainReader.SupportedProjectId,
        "actual assist-attempt-chain publication loads: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    if (snapshot.SourceInventory?.CapturedSourceFiles is null)
        Require(snapshot.CapturedSourceTexts is null && snapshot.Diagnostics.Any(d => d.Contains("no source bytes were joined", StringComparison.Ordinal)),
            "legacy source coverage index cannot authorize captured-source joins");
    StudioAssistAttemptChainSummary view = snapshot.AssistAttemptChain ?? throw new InvalidDataException("Assist attempt-chain projection unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.SemanticVectors == 4096 && view.RtlSemanticVectors == 4108 && view.DirectedScenarios == 12 &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) && view.Qualification.Contains("Formal NotRun", StringComparison.Ordinal),
        "semantic and RTL producer counts remain distinct and unqualified");
    Require(snapshot.Artifacts.All(a => a.Artifact.Id != "vcd" && a.Artifact.Id != "assist-attempt-chain-waveform"),
        "combinational publication does not invent a waveform artifact");
    StudioArtifactInspection semanticRow = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistAttemptChainReader.SemanticArtifactId);
    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == AssistAttemptChainReader.RtlReceiptArtifactId);
    byte[] semanticBytes = await File.ReadAllBytesAsync(semanticRow.AbsolutePath), receiptBytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new AssistAttemptChainReader();
    void Refuse(byte[] s, byte[] r, string reason, StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, s, r); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "assist-attempt-chain reader refuses " + reason);
    }
    Refuse(semanticBytes, receiptBytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    Refuse(semanticBytes, receiptBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    JsonObject wrongSchema = JsonNode.Parse(receiptBytes)!.AsObject(); wrongSchema["schema"] = "circuitweave.assist-attempt-chain-rtl-receipt/v2";
    byte[] wrongSchemaBytes = System.Text.Encoding.UTF8.GetBytes(wrongSchema.ToJsonString());
    StudioArtifactInspection[] resealed = Reseal(snapshot.Artifacts, receiptRow, wrongSchemaBytes);
    Refuse(semanticBytes, wrongSchemaBytes, "unsupported schema", snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealed));
    StudioArtifactInspection[] badRtl = snapshot.Artifacts.Select(a => a.Artifact.Id == AssistAttemptChainReader.RtlArtifactId
        ? a with { Artifact = a.Artifact with { Sha256 = new string('0', 64) } } : a).ToArray();
    Refuse(semanticBytes, receiptBytes, "altered RTL artifact linkage", snapshot.Project with { Artifacts = badRtl.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(badRtl));
    JsonObject wrongCount = JsonNode.Parse(receiptBytes)!.AsObject(); wrongCount["semanticVectors"] = 999;
    byte[] wrongCountBytes = System.Text.Encoding.UTF8.GetBytes(wrongCount.ToJsonString());
    StudioArtifactInspection[] countPins = Reseal(snapshot.Artifacts, receiptRow, wrongCountBytes);
    Refuse(semanticBytes, wrongCountBytes, "resealed unexpected vector count", snapshot.Project with { Artifacts = countPins.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(countPins));
    JsonObject unknown = JsonNode.Parse(receiptBytes)!.AsObject(); unknown["unreviewed"] = true;
    byte[] unknownBytes = System.Text.Encoding.UTF8.GetBytes(unknown.ToJsonString());
    StudioArtifactInspection[] unknownPins = Reseal(snapshot.Artifacts, receiptRow, unknownBytes);
    Refuse(semanticBytes, unknownBytes, "unknown receipt field", snapshot.Project with { Artifacts = unknownPins.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(unknownPins));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-assist-attempt-chain-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--) if (rows[i]?["id"]?.GetValue<string>() == AssistAttemptChainReader.RtlReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { AssistAttemptChain: null } noReceipt && noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifacts are not published", StringComparison.Ordinal)),
            "missing optional RTL receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 assist-attempt-chain PASS: actual v1/v2/v3 publication, 6 negatives plus optional fallback; distinct producer counts UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifyStageBLane(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "stage-b-lane-v1",
        "probe accepts only the surveyed stage-b-lane-v1 top-level publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace && workspace.Project.ProjectId == StageBLaneReader.SupportedProjectId,
        "actual Stage B lane manifest loads: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioStageBLaneSummary view = snapshot.StageBLane ?? throw new InvalidDataException(
        "Stage B lane projection unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Vectors == 74744 && view.ExhaustiveLaneMasks == 65536 && view.ReplayChooserCases == 5120 &&
        view.DirectedRtlScenarios == 7 && snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        view.Qualification.Contains("Formal NotRun", StringComparison.Ordinal),
        "Stage B lane producer counts stay bounded and unqualified");
    Require(snapshot.Project.Artifacts.All(a => a.RelativePath.StartsWith(
            "snapshots/a7fba2fe7962a98a1ccd9bbbf64a5ad628c6084a9b1d45bbdb279c1c3c96710c/", StringComparison.Ordinal)),
        "only manifest-selected a7f snapshot artifacts are included; alternate snapshot remains unmerged");

    StudioArtifactInspection semanticRow = snapshot.Artifacts.Single(a => a.Artifact.Id == StageBLaneReader.SemanticArtifactId);
    StudioArtifactInspection simulationRow = snapshot.Artifacts.Single(a => a.Artifact.Id == StageBLaneReader.SimulationArtifactId);
    byte[] semanticBytes = await File.ReadAllBytesAsync(semanticRow.AbsolutePath);
    byte[] simulationBytes = await File.ReadAllBytesAsync(simulationRow.AbsolutePath);
    var reader = new StageBLaneReader();
    void Refuse(byte[] s, byte[] r, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, s, r); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "Stage B lane reader refuses " + reason);
    }

    Refuse(semanticBytes, simulationBytes.Concat(new byte[] { 0 }).ToArray(), "stale simulation receipt bytes");
    Refuse(semanticBytes, simulationBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    JsonObject wrongSchema = JsonNode.Parse(simulationBytes)!.AsObject();
    wrongSchema["schema"] = "circuitweave.stage-b-lane-rtl-receipt/v2";
    byte[] wrongSchemaBytes = System.Text.Encoding.UTF8.GetBytes(wrongSchema.ToJsonString());
    StudioArtifactInspection[] resealedSchema = Reseal(snapshot.Artifacts, simulationRow, wrongSchemaBytes);
    Refuse(semanticBytes, wrongSchemaBytes, "unsupported schema",
        snapshot.Project with { Artifacts = resealedSchema.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedSchema));
    StudioArtifactInspection[] badRtl = snapshot.Artifacts.Select(a => a.Artifact.Id == StageBLaneReader.RtlArtifactId
        ? a with { Artifact = a.Artifact with { Sha256 = new string('0', 64) } } : a).ToArray();
    Refuse(semanticBytes, simulationBytes, "altered RTL artifact link",
        snapshot.Project with { Artifacts = badRtl.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(badRtl));
    JsonObject wrongCount = JsonNode.Parse(simulationBytes)!.AsObject();
    wrongCount["directedRtlScenarios"] = 8;
    byte[] wrongCountBytes = System.Text.Encoding.UTF8.GetBytes(wrongCount.ToJsonString());
    StudioArtifactInspection[] resealedCount = Reseal(snapshot.Artifacts, simulationRow, wrongCountBytes);
    Refuse(semanticBytes, wrongCountBytes, "resealed unexpected scenario count",
        snapshot.Project with { Artifacts = resealedCount.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedCount));
    StudioArtifactInspection[] alternateSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == StageBLaneReader.RtlArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
            "a7fba2fe7962a98a1ccd9bbbf64a5ad628c6084a9b1d45bbdb279c1c3c96710c",
            "fe23c8279e004604f33486e8a17c114b950b414084c211f0562a7a24af879ea6", StringComparison.Ordinal) } } : a).ToArray();
    Refuse(semanticBytes, simulationBytes, "cross-snapshot artifact mixing",
        snapshot.Project with { Artifacts = alternateSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(alternateSnapshot));
    string duplicate = System.Text.Encoding.UTF8.GetString(simulationBytes).Replace(
        "\"status\": \"passed\"", "\"status\": \"passed\", \"status\": \"passed\"", StringComparison.Ordinal);
    Require(duplicate != System.Text.Encoding.UTF8.GetString(simulationBytes), "simulation receipt fixture has status property");
    byte[] duplicateBytes = System.Text.Encoding.UTF8.GetBytes(duplicate);
    StudioArtifactInspection[] resealedDuplicate = Reseal(snapshot.Artifacts, simulationRow, duplicateBytes);
    Refuse(semanticBytes, duplicateBytes, "duplicate receipt key",
        snapshot.Project with { Artifacts = resealedDuplicate.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedDuplicate));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-stage-b-lane-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == StageBLaneReader.SimulationArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { StageBLane: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifacts are not published", StringComparison.Ordinal)),
            "missing optional simulation receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 Stage B lane PASS: actual manifest-selected snapshot, 7 negatives plus optional fallback; producer claims UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifySmtAssistRankReachability(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "smt-assist-rank-reachability-v1",
        "probe accepts only the surveyed SMT Assist rank-reachability publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SmtAssistRankReachabilityReader.SupportedProjectId,
        "actual SMT Assist manifest loads: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioSmtAssistRankReachabilitySummary view = snapshot.SmtAssistRankReachability ??
        throw new InvalidDataException("SMT Assist crosscheck unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Vectors == 396 && view.Status == "passed (producer-reported)" &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        view.Qualification.Contains("no SMT solver execution or proof", StringComparison.Ordinal) &&
        !snapshot.Diagnostics.Any(d => d.Contains("smt-assist-source-capture-index.json", StringComparison.Ordinal)),
        "SMT Assist reports only bounded producer data and does not surface capture-index paths or solver proof");
    Require(snapshot.Project.Artifacts.All(a => a.RelativePath.StartsWith(
        "snapshots/0a48d60848282cfc8f8bfd7969fe122f126b0d8303f7798ac90f619e7e8ff2ee/", StringComparison.Ordinal)),
        "only manifest-selected 0a48 snapshot is included");

    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a =>
        a.Artifact.Id == SmtAssistRankReachabilityReader.ArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new SmtAssistRankReachabilityReader();
    void Refuse(byte[] bytes, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, bytes); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "SMT Assist reader refuses " + reason);
    }
    Refuse(receiptBytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    Refuse(receiptBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] wrongSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == SmtAssistRankReachabilityReader.ArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
            "0a48d60848282cfc8f8bfd7969fe122f126b0d8303f7798ac90f619e7e8ff2ee",
            "other-snapshot", StringComparison.Ordinal) } } : a).ToArray();
    Refuse(receiptBytes, "cross-snapshot artifact path",
        snapshot.Project with { Artifacts = wrongSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongSnapshot));
    JsonObject wrongCount = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongCount["vectors"] = 397;
    byte[] wrongCountBytes = System.Text.Encoding.UTF8.GetBytes(wrongCount.ToJsonString());
    StudioArtifactInspection[] resealedCount = Reseal(snapshot.Artifacts, receiptRow, wrongCountBytes);
    Refuse(wrongCountBytes, "resealed unexpected vector count",
        snapshot.Project with { Artifacts = resealedCount.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedCount));
    string duplicate = System.Text.Encoding.UTF8.GetString(receiptBytes).Replace(
        "\"status\": \"passed\"", "\"status\": \"passed\", \"status\": \"passed\"", StringComparison.Ordinal);
    Require(duplicate != System.Text.Encoding.UTF8.GetString(receiptBytes), "SMT receipt fixture has status property");
    byte[] duplicateBytes = System.Text.Encoding.UTF8.GetBytes(duplicate);
    StudioArtifactInspection[] resealedDuplicate = Reseal(snapshot.Artifacts, receiptRow, duplicateBytes);
    Refuse(duplicateBytes, "duplicate JSON property",
        snapshot.Project with { Artifacts = resealedDuplicate.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedDuplicate));
    string absolutePathProperty = System.Text.Encoding.UTF8.GetString(receiptBytes).Replace(
        "\"status\": \"passed\"", "\"status\": \"passed\", \"sourcePath\": \"C:\\\\Users\\\\victim\\\\secret.cs\"", StringComparison.Ordinal);
    byte[] extraPropertyBytes = System.Text.Encoding.UTF8.GetBytes(absolutePathProperty);
    StudioArtifactInspection[] resealedExtraProperty = Reseal(snapshot.Artifacts, receiptRow, extraPropertyBytes);
    Refuse(extraPropertyBytes, "unrecognized absolute-path property",
        snapshot.Project with { Artifacts = resealedExtraProperty.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedExtraProperty));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-smt-assist-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SmtAssistRankReachabilityReader.ArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { SmtAssistRankReachability: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional semantic crosscheck preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 SMT Assist rank-reachability PASS: actual manifest, six negatives plus optional fallback; producer crosscheck only, no solver run or proof.");
}

static async Task VerifyConsumedDecodedBundleSlots(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "publication",
        "probe accepts the surveyed consumed decoded-bundle slots publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == ConsumedDecodedBundleSlotsReader.SupportedProjectId,
        "actual consumed decoded-bundle slots manifest loads: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioConsumedDecodedBundleSlotsSummary view = snapshot.ConsumedDecodedBundleSlots ??
        throw new InvalidDataException("Consumed slots receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.OracleVectors == 4240 && view.Status == "RTL_SIMULATION_PASS_SOURCE_FACTS_ONLY (producer-reported)" &&
        view.ManifestBoundReceiptArtifactHashes == 3 && view.UnboundReceiptArtifactHashes == 9 && view.SourceHashClaims == 5,
        "receipt claims are bounded and only three receipt output hashes are linked to manifest artifacts");
    Require(view.HwirSemanticDigest != view.HwirPreviewFileSha256,
        "HWIR semantic digest stays distinct from manifest preview-file SHA");
    Require(view.FactBoundary.Contains("independent inputs", StringComparison.Ordinal) &&
        view.Qualification.Contains("not proven same-cycle", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "independent-input boundary remains unqualified");
    Require(!snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal)),
        "workspace diagnostics do not echo machine-local source paths");

    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a =>
        a.Artifact.Id == ConsumedDecodedBundleSlotsReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new ConsumedDecodedBundleSlotsReader();
    void Refuse(byte[] bytes, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, bytes); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "consumed decoded-bundle slots reader refuses " + reason);
    }
    Refuse(receiptBytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    Refuse(receiptBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] wrongSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == ConsumedDecodedBundleSlotsReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
            "573405c27129e7f869a9185eea3827a247f2c270b2b7dd28d3763904ddc75d56", "other-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(receiptBytes, "cross-snapshot artifact path",
        snapshot.Project with { Artifacts = wrongSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongSnapshot));
    JsonObject wrongSchema = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongSchema["schema"] = "circuitweave.processor-consumed-decoded-bundle-slots/v2";
    byte[] wrongSchemaBytes = System.Text.Encoding.UTF8.GetBytes(wrongSchema.ToJsonString());
    StudioArtifactInspection[] resealedSchema = Reseal(snapshot.Artifacts, receiptRow, wrongSchemaBytes);
    Refuse(wrongSchemaBytes, "wrong schema with refreshed manifest receipt pin",
        snapshot.Project with { Artifacts = resealedSchema.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedSchema));
    JsonObject wrongRtl = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongRtl["artifacts"]!["consumed-slots.sv"] = new string('0', 64);
    byte[] wrongRtlBytes = System.Text.Encoding.UTF8.GetBytes(wrongRtl.ToJsonString());
    StudioArtifactInspection[] resealedRtl = Reseal(snapshot.Artifacts, receiptRow, wrongRtlBytes);
    Refuse(wrongRtlBytes, "altered manifest-bound RTL link",
        snapshot.Project with { Artifacts = resealedRtl.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRtl));
    JsonObject wrongCount = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongCount["oracleVectors"] = 4241;
    byte[] wrongCountBytes = System.Text.Encoding.UTF8.GetBytes(wrongCount.ToJsonString());
    StudioArtifactInspection[] resealedCount = Reseal(snapshot.Artifacts, receiptRow, wrongCountBytes);
    Refuse(wrongCountBytes, "resealed unexpected vector count",
        snapshot.Project with { Artifacts = resealedCount.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedCount));
    string duplicate = System.Text.Encoding.UTF8.GetString(receiptBytes).Replace(
        "\"schema\":  \"circuitweave.processor-consumed-decoded-bundle-slots/v1\"",
        "\"schema\":  \"circuitweave.processor-consumed-decoded-bundle-slots/v1\", \"schema\": \"duplicate\"", StringComparison.Ordinal);
    Require(duplicate != System.Text.Encoding.UTF8.GetString(receiptBytes), "consumed slots receipt fixture has schema property");
    byte[] duplicateBytes = System.Text.Encoding.UTF8.GetBytes(duplicate);
    StudioArtifactInspection[] resealedDuplicate = Reseal(snapshot.Artifacts, receiptRow, duplicateBytes);
    Refuse(duplicateBytes, "duplicate receipt property",
        snapshot.Project with { Artifacts = resealedDuplicate.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedDuplicate));
    string unknown = System.Text.Encoding.UTF8.GetString(receiptBytes).Replace(
        "\"oracleVectors\":  4240", "\"oracleVectors\":  4240, \"authority\": \"verified\"", StringComparison.Ordinal);
    Require(unknown != System.Text.Encoding.UTF8.GetString(receiptBytes), "consumed slots receipt fixture has vector count");
    byte[] unknownBytes = System.Text.Encoding.UTF8.GetBytes(unknown);
    StudioArtifactInspection[] resealedUnknown = Reseal(snapshot.Artifacts, receiptRow, unknownBytes);
    Refuse(unknownBytes, "unknown trust-raising property",
        snapshot.Project with { Artifacts = resealedUnknown.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedUnknown));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-consumed-slots-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(scratch);
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == ConsumedDecodedBundleSlotsReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { ConsumedDecodedBundleSlots: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 consumed decoded-bundle slots PASS: actual v9 publication, eight negatives plus optional fallback; producer-only source facts, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifyPageFaultDelivery(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "pagefault-delivery-studio-v3",
        "probe accepts the surveyed pagefault-delivery publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == PageFaultDeliveryRtlReceiptReader.SupportedProjectId,
        "actual pagefault-delivery manifest loads: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioPageFaultDeliveryRtlReceipt view = snapshot.PageFaultDeliveryRtlReceipt ??
        throw new InvalidDataException("pagefault delivery receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.VectorCount == 6 && view.RuntimeDerivedVectors == 3 &&
        view.CandidateClaim.StartsWith("PASS", StringComparison.Ordinal) &&
        view.MutantClaim.StartsWith("DETECTED", StringComparison.Ordinal),
        "receipt producer claims stay bounded");
    Require(view.IcarusVersion == "Icarus Verilog 14.0-devel" && view.Scope.Contains("Not arbitration", StringComparison.Ordinal) &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) && snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly,
        "tool version and narrow non-equivalence scope remain explicit");
    Require(!snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal)),
        "workspace diagnostics omit machine-local paths");
    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == PageFaultDeliveryRtlReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new PageFaultDeliveryRtlReceiptReader();
    void Refuse(byte[] bytes, string reason, StudioProjectManifest? project = null, IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, bytes); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "pagefault-delivery reader refuses " + reason);
    }
    Refuse(receiptBytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] wrongRootBytes = System.Text.Encoding.UTF8.GetBytes("null" + new string(' ', receiptBytes.Length - 4));
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, wrongRootBytes);
    Refuse(wrongRootBytes, "non-object JSON root with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(resealedRoot));
    Refuse(receiptBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] wrongSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == PageFaultDeliveryRtlReceiptReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace("7ea3c7f2d6485ad648dffe0970f7ce89b1ebc95658be770a2c1707c1cc143dcd", "other-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(receiptBytes, "cross-snapshot path", snapshot.Project with { Artifacts = wrongSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongSnapshot));
    JsonObject wrongSchema = JsonNode.Parse(receiptBytes)!.AsObject(); wrongSchema["schema"] = "wrong/v1";
    byte[] wrongSchemaBytes = System.Text.Encoding.UTF8.GetBytes(wrongSchema.ToJsonString());
    StudioArtifactInspection[] resealed = Reseal(snapshot.Artifacts, receiptRow, wrongSchemaBytes);
    Refuse(wrongSchemaBytes, "wrong schema with refreshed receipt pin", snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealed));
    JsonObject wrongVersion = JsonNode.Parse(receiptBytes)!.AsObject(); wrongVersion["toolchain"]!["iverilog"] = "Icarus Verilog 0.0";
    byte[] wrongVersionBytes = System.Text.Encoding.UTF8.GetBytes(wrongVersion.ToJsonString());
    StudioArtifactInspection[] resealedVersion = Reseal(snapshot.Artifacts, receiptRow, wrongVersionBytes);
    Refuse(wrongVersionBytes, "wrong tool version with refreshed receipt pin", snapshot.Project with { Artifacts = resealedVersion.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedVersion));
    Console.WriteLine("EXT08 pagefault-delivery PASS: actual publication, six profile/stale/root negatives; four output links manifest-bound; producer claims UNQUALIFIED, StructuralOnly, Formal NotRun; runtime-comparison/source artifacts excluded; no EDA tools launched.");
}

static async Task VerifyStageAwareFaultWinner(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "stage-aware-fault-winner-studio-v4",
        "probe accepts the surveyed stage-aware fault-winner publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == StageAwareFaultWinnerRtlReceiptReader.SupportedProjectId,
        "actual stage-aware fault-winner manifest loads: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioStageAwareFaultWinnerRtlReceipt view = snapshot.StageAwareFaultWinnerRtlReceipt ??
        throw new InvalidDataException("stage-aware fault-winner receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.VectorCount == 268 && view.RuntimeDerivedVectors == 3 &&
        view.CandidateClaim.StartsWith("PASS", StringComparison.Ordinal) &&
        view.MutantClaim.StartsWith("DETECTED", StringComparison.Ordinal),
        "stage winner vector counts and candidate/mutant labels stay exact producer claims");
    Require(view.IcarusVersion == "Icarus Verilog 14.0-devel" && view.VvpVersion == "Icarus vvp 14.0-devel" &&
        view.Scope.Contains("stage winner arbitration", StringComparison.Ordinal) &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "toolchain, arbitration-only scope and StructuralOnly/Formal NotRun remain explicit");
    Require(!snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal)),
        "stage-aware fault-winner diagnostics omit machine-local paths");

    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a =>
        a.Artifact.Id == StageAwareFaultWinnerRtlReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new StageAwareFaultWinnerRtlReceiptReader();
    void Refuse(byte[] bytes, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, bytes); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException) { rejected = true; }
        Require(rejected, "stage-aware fault-winner reader refuses " + reason);
    }

    Refuse(receiptBytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] wrongRootBytes = System.Text.Encoding.UTF8.GetBytes("null" + new string(' ', receiptBytes.Length - 4));
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, wrongRootBytes);
    Refuse(wrongRootBytes, "non-object JSON root with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(resealedRoot));
    Refuse(receiptBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] wrongSnapshot = snapshot.Artifacts.Select(a =>
        a.Artifact.Id == StageAwareFaultWinnerRtlReceiptReader.ReceiptArtifactId
            ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
                "e19d2a055306722c2ce4eea667e4159a2262b039b76548b3014ba197fb3a6238", "other-snapshot", StringComparison.Ordinal) } }
            : a).ToArray();
    Refuse(receiptBytes, "cross-snapshot path",
        snapshot.Project with { Artifacts = wrongSnapshot.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(wrongSnapshot));

    JsonObject wrongSchema = JsonNode.Parse(receiptBytes)!.AsObject(); wrongSchema["schema"] = "wrong/v1";
    byte[] wrongSchemaBytes = System.Text.Encoding.UTF8.GetBytes(wrongSchema.ToJsonString());
    StudioArtifactInspection[] resealed = Reseal(snapshot.Artifacts, receiptRow, wrongSchemaBytes);
    Refuse(wrongSchemaBytes, "wrong schema with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealed));

    JsonObject wrongVersion = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongVersion["toolchain"]!["iverilog"] = "Icarus Verilog 0.0";
    byte[] wrongVersionBytes = System.Text.Encoding.UTF8.GetBytes(wrongVersion.ToJsonString());
    StudioArtifactInspection[] resealedVersion = Reseal(snapshot.Artifacts, receiptRow, wrongVersionBytes);
    Refuse(wrongVersionBytes, "wrong tool version with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealedVersion.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(resealedVersion));

    JsonObject wrongCount = JsonNode.Parse(receiptBytes)!.AsObject(); wrongCount["vectorCount"] = 267;
    byte[] wrongCountBytes = System.Text.Encoding.UTF8.GetBytes(wrongCount.ToJsonString());
    StudioArtifactInspection[] resealedCount = Reseal(snapshot.Artifacts, receiptRow, wrongCountBytes);
    Refuse(wrongCountBytes, "wrong vector count with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealedCount.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(resealedCount));

    StudioArtifactInspection[] wrongOutputLink = snapshot.Artifacts.Select(a => a.Artifact.Id == "winner-systemverilog"
        ? a with { ActualSha256 = new string('0', 64) }
        : a).ToArray();
    Refuse(receiptBytes, "mutated candidate RTL bytes", snapshot.Project,
        Array.AsReadOnly(wrongOutputLink));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-stage-winner-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == StageAwareFaultWinnerRtlReceiptReader.ReceiptArtifactId)
                rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { StageAwareFaultWinnerRtlReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional stage-aware fault-winner receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }

    Console.WriteLine("EXT08 stage-aware fault-winner PASS: actual v4 publication, eight stale/profile/root/version/count/output negatives plus optional fallback; four output links manifest-bound; UNQUALIFIED, StructuralOnly, Formal NotRun; source artifacts excluded; no tools launched.");
}

static async Task VerifyTrapEntryRetire(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "trap-carrier-projection-v10",
        "probe accepts only the surveyed trap-entry v10 publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == TrapEntryRetireRtlReceiptReader.SupportedProjectId,
        "actual trap-entry publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioTrapEntryRetireRtlReceipt view = snapshot.TrapEntryRetireRtlReceipt ??
        throw new InvalidDataException("trap-entry receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "PASS_VECTOR_CHECK" && view.ClaimLevel == "CombinationalProjectionOnly" &&
        view.Rows == 4 && view.Mismatches == 0 && view.Module == "processor_trap_entry_retire_projection",
        "trap-entry result remains a fixed producer-reported combinational projection claim");
    Require(view.Scope.Contains("does not model retirement state", StringComparison.Ordinal) &&
        view.Scope.Contains("hardware equivalence", StringComparison.Ordinal) &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "trap-entry receipt preserves narrow scope and StructuralOnly/Formal NotRun");
    Require(!snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal) ||
        d.Contains("AppData\\Local\\Temp", StringComparison.Ordinal)),
        "trap-entry diagnostics do not surface source/tool/runtime paths");

    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a =>
        a.Artifact.Id == TrapEntryRetireRtlReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new TrapEntryRetireRtlReceiptReader();
    void Refuse(byte[] bytes, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, bytes); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "trap-entry reader refuses " + reason);
    }

    Refuse(receiptBytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] wrongRootBytes = PadUtf8("null", receiptBytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, wrongRootBytes);
    Refuse(wrongRootBytes, "non-object JSON root with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(receiptBytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] wrongSnapshot = snapshot.Artifacts.Select(a =>
        a.Artifact.Id == TrapEntryRetireRtlReceiptReader.ReceiptArtifactId
            ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
                "c64ebdc7c67ce6960b648d7d809e1dab7f3dc0a5352864de3513018119e76344", "other-snapshot", StringComparison.Ordinal) } }
            : a).ToArray();
    Refuse(receiptBytes, "cross-snapshot reference",
        snapshot.Project with { Artifacts = wrongSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongSnapshot));

    JsonObject wrongSchema = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongSchema["schema"] = "wrong/v1";
    byte[] wrongSchemaBytes = PadUtf8(wrongSchema.ToJsonString(), receiptBytes.Length);
    StudioArtifactInspection[] resealedSchema = Reseal(snapshot.Artifacts, receiptRow, wrongSchemaBytes);
    Refuse(wrongSchemaBytes, "re-sealed wrong schema",
        snapshot.Project with { Artifacts = resealedSchema.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedSchema));

    JsonObject wrongRows = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongRows["rows"] = 3;
    byte[] wrongRowsBytes = PadUtf8(wrongRows.ToJsonString(), receiptBytes.Length);
    StudioArtifactInspection[] resealedRows = Reseal(snapshot.Artifacts, receiptRow, wrongRowsBytes);
    Refuse(wrongRowsBytes, "re-sealed wrong row count",
        snapshot.Project with { Artifacts = resealedRows.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRows));

    JsonObject wrongInputHash = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongInputHash["inputs"]!["rtlSha256"] = new string('0', 64);
    byte[] wrongInputHashBytes = PadUtf8(wrongInputHash.ToJsonString(), receiptBytes.Length);
    StudioArtifactInspection[] resealedInputHash = Reseal(snapshot.Artifacts, receiptRow, wrongInputHashBytes);
    Refuse(wrongInputHashBytes, "re-sealed RTL input hash mismatch",
        snapshot.Project with { Artifacts = resealedInputHash.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(resealedInputHash));

    StudioArtifactInspection[] wrongRtlBytes = snapshot.Artifacts.Select(a => a.Artifact.Id == "trap-entry-systemverilog"
        ? a with { ActualSha256 = new string('0', 64) }
        : a).ToArray();
    Refuse(receiptBytes, "manifest-linked RTL bytes changed", snapshot.Project, Array.AsReadOnly(wrongRtlBytes));

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-trap-entry-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == TrapEntryRetireRtlReceiptReader.ReceiptArtifactId)
                rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { TrapEntryRetireRtlReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional trap-entry receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }

    Console.WriteLine("EXT08 trap-entry-retire PASS: actual v10 publication, eight stale/profile/root/schema/count/hash negatives plus optional fallback; receipt and three input hashes manifest-bound; paths excluded; UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifySchedulerTdmPhase(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "scheduler-tdm-publication-v1",
        "probe accepts only the surveyed scheduler TDM publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SchedulerTdmPhaseReceiptReader.SupportedProjectId,
        "actual scheduler TDM publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioArtifactInspection initialReceipt = snapshot.Artifacts.Single(a => a.Artifact.Id == SchedulerTdmPhaseReceiptReader.ReceiptArtifactId);
    byte[] initialBytes = await File.ReadAllBytesAsync(initialReceipt.AbsolutePath);
    StudioSchedulerTdmPhaseReceipt view = snapshot.SchedulerTdmPhaseReceipt ??
        throw new InvalidDataException("scheduler TDM receipt unavailable through Studio loader: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "candidate-structural-only" && view.Attempts == 1028 && view.AcceptedCalls == 736 &&
        view.PhaseHits == 8 && view.ForcedHits == 5 && view.LegacyRotateHits == 3 && view.FinalCount == 736,
        "scheduler TDM values remain fixed producer-reported simulation counts");
    Require(view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)) &&
        view.Qualification.Contains("no C#-to-RTL", StringComparison.Ordinal),
        "scheduler TDM scope remains candidate-only, StructuralOnly, and Formal NotRun");
    Require(!snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal) ||
        d.Contains("AppData\\Local\\Temp", StringComparison.Ordinal)),
        "scheduler TDM diagnostics do not surface source/tool/runtime paths");

    StudioArtifactInspection receiptRow = initialReceipt;
    byte[] bytes = initialBytes;
    var reader = new SchedulerTdmPhaseReceiptReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "scheduler TDM reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "non-object JSON root after receipt re-seal",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "foreign-project" });
    JsonObject wrongStatus = JsonNode.Parse(bytes)!.AsObject(); wrongStatus["status"] = "qualified";
    byte[] wrongStatusBytes = PadUtf8(wrongStatus.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedStatus = Reseal(snapshot.Artifacts, receiptRow, wrongStatusBytes);
    Refuse(wrongStatusBytes, "re-sealed qualified status",
        snapshot.Project with { Artifacts = resealedStatus.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedStatus));
    JsonObject wrongLink = JsonNode.Parse(bytes)!.AsObject(); wrongLink["rtlSha256"] = new string('0', 64);
    byte[] wrongLinkBytes = PadUtf8(wrongLink.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedLink = Reseal(snapshot.Artifacts, receiptRow, wrongLinkBytes);
    Refuse(wrongLinkBytes, "re-sealed RTL digest mismatch",
        snapshot.Project with { Artifacts = resealedLink.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedLink));
    JsonObject malformedDigest = JsonNode.Parse(bytes)!.AsObject(); malformedDigest["schedulerSha256"] = new string('g', 64);
    byte[] malformedDigestBytes = PadUtf8(malformedDigest.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedMalformedDigest = Reseal(snapshot.Artifacts, receiptRow, malformedDigestBytes);
    Refuse(malformedDigestBytes, "re-sealed non-hex producer digest",
        snapshot.Project with { Artifacts = resealedMalformedDigest.Select(a => a.Artifact).ToArray() },
        Array.AsReadOnly(resealedMalformedDigest));
    Refuse(bytes, "changed manifest-bound RTL bytes", snapshot.Project,
        Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == "scheduler-tdm-systemverilog"
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-scheduler-tdm-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SchedulerTdmPhaseReceiptReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { SchedulerTdmPhaseReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional scheduler TDM receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 scheduler TDM phase PASS: actual publication, stale/root/project/status/linked-hash/malformed-digest negatives plus missing-receipt fallback; four publication artifacts manifest-bound, source/method/HWIR digests remain producer claims; UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifyVectorSegmentRead(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "vector-segment-read-v1",
        "probe accepts only the surveyed vector-segment publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == VectorSegmentReadRtlReceiptReader.SupportedProjectId,
        "actual vector-segment publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioVectorSegmentReadRtlReceipt view = snapshot.VectorSegmentReadRtlReceipt ??
        throw new InvalidDataException("vector-segment RTL receipt unavailable through Studio loader: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "PASS_STRUCTURAL_LIFECYCLE_RTL_VS_INDEPENDENT_ORACLE" &&
        view.Vectors == 4096 && view.InputPorts == 65 && view.OutputPorts == 70 &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "vector-segment counts remain a fixed producer-reported structural lifecycle result");
    Require(view.Qualification.Contains("C#-to-RTL", StringComparison.Ordinal) &&
        view.Qualification.Contains("sequential-controller", StringComparison.Ordinal) &&
        !snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal) ||
            d.Contains("AppData\\Local\\Temp", StringComparison.Ordinal)),
        "vector-segment scope limits and path-free diagnostics remain explicit");

    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == VectorSegmentReadRtlReceiptReader.ReceiptArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new VectorSegmentReadRtlReceiptReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "vector-segment reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "re-sealed non-object root",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] traversalPath = snapshot.Artifacts.Select(a =>
        a.Artifact.Id == "source-map"
            ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
                "source-map.json", "..\\..\\outside.json", StringComparison.Ordinal) } }
            : a).ToArray();
    Refuse(bytes, "path-bearing profile entry outside the exact surveyed filename",
        snapshot.Project with { Artifacts = traversalPath.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(traversalPath));
    JsonObject wrongTrust = JsonNode.Parse(bytes)!.AsObject(); wrongTrust["trust"] = "Qualified";
    byte[] wrongTrustBytes = PadUtf8(wrongTrust.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedTrust = Reseal(snapshot.Artifacts, receiptRow, wrongTrustBytes);
    Refuse(wrongTrustBytes, "re-sealed qualified trust",
        snapshot.Project with { Artifacts = resealedTrust.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedTrust));
    JsonObject wrongCount = JsonNode.Parse(bytes)!.AsObject(); wrongCount["vectors"] = 4095;
    byte[] wrongCountBytes = PadUtf8(wrongCount.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedCount = Reseal(snapshot.Artifacts, receiptRow, wrongCountBytes);
    Refuse(wrongCountBytes, "re-sealed wrong vector count",
        snapshot.Project with { Artifacts = resealedCount.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedCount));
    JsonObject wrongLink = JsonNode.Parse(bytes)!.AsObject();
    wrongLink["artifacts"]!["vector-segment-read-lifecycle.sv"] = new string('0', 64);
    byte[] wrongLinkBytes = PadUtf8(wrongLink.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedLink = Reseal(snapshot.Artifacts, receiptRow, wrongLinkBytes);
    Refuse(wrongLinkBytes, "re-sealed RTL digest mismatch",
        snapshot.Project with { Artifacts = resealedLink.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedLink));
    Refuse(bytes, "changed manifest-bound vector bytes", snapshot.Project,
        Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == "vector-segment-rtl-vectors"
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-vector-segment-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == VectorSegmentReadRtlReceiptReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { VectorSegmentReadRtlReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional vector-segment receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 vector-segment read PASS: actual publication, stale/root/project/profile-path/trust/count/link/vector-hash negatives plus missing-receipt fallback; bounded output claims only, UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifySchedulerTdmLegacyRank(string projectPath, string expectedDirectory)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == expectedDirectory,
        "probe accepts only the expected scheduler TDM legacy-rank publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SchedulerTdmLegacyRankReceiptReader.SupportedProjectId,
        "actual scheduler TDM legacy-rank publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == SchedulerTdmLegacyRankReceiptReader.ReceiptArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    StudioSchedulerTdmLegacyRankReceipt view = snapshot.SchedulerTdmLegacyRankReceipt ??
        throw new InvalidDataException("scheduler TDM legacy-rank receipt unavailable through Studio loader: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "candidate-structural-only" && view.Attempts == 1028 && view.AcceptedCalls == 736 &&
        view.PhaseHits == 6 && view.ForcedHits == 1 && view.LegacyRotateHits == 1 && view.FinalCount == 736 &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "scheduler TDM legacy-rank values remain fixed producer claims and Formal NotRun");
    Require(view.LegacyRanks.SequenceEqual(new[] { "forceTdm=0: [0,1,2,3]", "forceTdm=1: [1,2,3,0]",
            "selected only in CreditFairnessEnabled=false branch" }) &&
        view.DynamicGateInputs.Count is 2 or 4 && view.Qualification.Contains("UNQUALIFIED", StringComparison.Ordinal),
        "scheduler TDM legacy-rank gate and rank labels remain fixed scoped claims");
    string[] readerDiagnostics = snapshot.Diagnostics.Where(d => d.Contains("Scheduler TDM legacy-rank receipt", StringComparison.Ordinal)).ToArray();
    Require(readerDiagnostics.Length > 0 && readerDiagnostics.All(d => !d.Contains("C:\\", StringComparison.Ordinal)),
        "scheduler TDM legacy-rank loader diagnostics do not echo local paths");
    var reader = new SchedulerTdmLegacyRankReceiptReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "scheduler TDM legacy-rank reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "re-sealed non-object root",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    string snapshotId = snapshot.Artifacts[0].Artifact.RelativePath.Replace('\\', '/').Split('/')[1];
    StudioArtifactInspection[] wrongSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == SchedulerTdmLegacyRankReceiptReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
            snapshotId, "foreign-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "foreign snapshot", snapshot.Project with { Artifacts = wrongSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongSnapshot));
    StudioArtifactInspection[] wrongProfilePath = snapshot.Artifacts.Select(a => a.Artifact.Id == "source-map"
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(
            "source-map.json", "..\\..\\outside.json", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "profile path traversal", snapshot.Project with
        { Artifacts = wrongProfilePath.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(wrongProfilePath));
    JsonObject wrongPhase = JsonNode.Parse(bytes)!.AsObject(); wrongPhase["simulation"]!["phaseHits"] = 7;
    byte[] wrongPhaseBytes = PadUtf8(wrongPhase.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedPhase = Reseal(snapshot.Artifacts, receiptRow, wrongPhaseBytes);
    Refuse(wrongPhaseBytes, "re-sealed changed phase count",
        snapshot.Project with { Artifacts = resealedPhase.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedPhase));
    JsonObject wrongRank = JsonNode.Parse(bytes)!.AsObject(); wrongRank["legacyRanks"]![1] = "qualified order";
    byte[] wrongRankBytes = PadUtf8(wrongRank.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedRank = Reseal(snapshot.Artifacts, receiptRow, wrongRankBytes);
    Refuse(wrongRankBytes, "re-sealed rank output claim",
        snapshot.Project with { Artifacts = resealedRank.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRank));
    JsonObject wrongGate = JsonNode.Parse(bytes)!.AsObject();
    JsonArray gateRows = wrongGate["dynamicGateInputs"]!.AsArray();
    gateRows[gateRows.Count - 1] = "x";
    byte[] wrongGateBytes = PadUtf8(wrongGate.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedGate = Reseal(snapshot.Artifacts, receiptRow, wrongGateBytes);
    Refuse(wrongGateBytes, "re-sealed changed dynamic-gate input",
        snapshot.Project with { Artifacts = resealedGate.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedGate));
    JsonObject wrongNotice = JsonNode.Parse(bytes)!.AsObject(); wrongNotice["notice"] = "qualified";
    byte[] wrongNoticeBytes = PadUtf8(wrongNotice.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedNotice = Reseal(snapshot.Artifacts, receiptRow, wrongNoticeBytes);
    Refuse(wrongNoticeBytes, "re-sealed changed notice",
        snapshot.Project with { Artifacts = resealedNotice.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedNotice));
    JsonObject malformedDigest = JsonNode.Parse(bytes)!.AsObject(); malformedDigest["methodSha256"] = new string('g', 64);
    byte[] malformedDigestBytes = PadUtf8(malformedDigest.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedDigest = Reseal(snapshot.Artifacts, receiptRow, malformedDigestBytes);
    Refuse(malformedDigestBytes, "re-sealed malformed producer digest",
        snapshot.Project with { Artifacts = resealedDigest.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedDigest));
    foreach (string linkedId in new[] { "scheduler-tdm-systemverilog", "scheduler-tdm-testbench", "scheduler-tdm-simulation-log" })
        Refuse(bytes, "changed manifest-bound bytes for " + linkedId, snapshot.Project,
            Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == linkedId
                ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-tdm-legacy-rank-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SchedulerTdmLegacyRankReceiptReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { SchedulerTdmLegacyRankReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional scheduler TDM legacy-rank receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 scheduler TDM legacy-rank PASS: actual publication, stale/root/project/snapshot/profile-path/count/rank/gate/notice/digest and all linked-artifact negatives plus missing-receipt fallback; only receipt/RTL/testbench/log manifest-bound; remaining digests unbound; UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifyPageFaultComposedV2(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "pagefault-delivery-composed-studio-v7",
        "v2 consumer probe accepts only the existing composed page-fault Studio v7 publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == PageFaultComposedRtlReceiptReader.SupportedProjectId,
        "actual v2 page-fault publication opens through the production Studio loader: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioPageFaultComposedRtlReceipt view = snapshot.PageFaultComposedRtlReceipt ??
        throw new InvalidDataException("actual v2 page-fault receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.ReceiptSchema == PageFaultComposedRtlReceiptReader.CurrentReceiptSchema &&
        view.CandidateClaim == "PASS (producer-reported)" && view.CandidateRtlDigestMatchesArtifact &&
        view.VectorsDigestMatchesArtifact && view.CandidateRtlSha256 == view.ComposedRtlArtifactSha256 &&
        view.VectorCount == 298 && view.RuntimeDerivedVectors == 9 && view.ActiveGoldenRuntimeMetadataMatches == 3,
        "actual v2 receipt is bound to the manifest-pinned RTL and vectors bytes with surveyed bounded counts");
    bool formalNotRun = snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal));
    bool pathFreeDiagnostics = !snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal));
    bool bytesOnly = view.Qualification.Contains("bytes only", StringComparison.Ordinal);
    bool equivalenceCaveat = view.Qualification.Contains("does not authenticate the producer", StringComparison.Ordinal) &&
        view.Qualification.Contains("C#↔HWIR↔RTL equivalence or proof", StringComparison.Ordinal);
    Require(snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly && formalNotRun && bytesOnly &&
        equivalenceCaveat && pathFreeDiagnostics,
        $"actual v2 publication stays StructuralOnly/Formal NotRun, path-free and explicitly unqualified (trust={snapshot.Graph.Trust}; FormalNotRun={formalNotRun}; bytesOnly={bytesOnly}; equivalenceCaveat={equivalenceCaveat}; pathFreeDiagnostics={pathFreeDiagnostics})");

    StudioArtifactInspection receipt = snapshot.Artifacts.Single(a =>
        a.Artifact.Id == PageFaultComposedRtlReceiptReader.ReceiptArtifactId);
    byte[] receiptBytes = await File.ReadAllBytesAsync(receipt.AbsolutePath);
    JsonObject wrongVectorsClaim = JsonNode.Parse(receiptBytes)!.AsObject();
    wrongVectorsClaim["vectorsSha256"] = new string('0', 64);
    byte[] changedReceipt = System.Text.Encoding.UTF8.GetBytes(wrongVectorsClaim.ToJsonString() + "\n");
    StudioArtifactInspection[] resealed = Reseal(snapshot.Artifacts, receipt, changedReceipt);
    bool refused = false;
    try
    {
        _ = new PageFaultComposedRtlReceiptReader().Read(
            snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() },
            Array.AsReadOnly(resealed), changedReceipt);
    }
    catch (InvalidDataException) { refused = true; }
    Require(refused, "actual v2 profile rejects a producer vectors digest mismatch even when the receipt manifest pin is refreshed");
    Console.WriteLine("EXT08 composed page-fault v2 PASS: actual Studio v7 publication opened by production loader; RTL/vector byte binding and resealed wrong-vector-digest refusal; UNQUALIFIED, StructuralOnly, Formal NotRun; no EDA tool or proof.");
}

static async Task VerifyPageFaultComposed(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "pagefault-metadata-winner-studio-v18",
        "probe accepts only the surveyed composed page-fault v18 publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == PageFaultComposedRtlReceiptReader.SupportedProjectId,
        "actual composed page-fault publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioPageFaultComposedRtlReceipt view = snapshot.PageFaultComposedRtlReceipt ??
        throw new InvalidDataException("composed page-fault receipt unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.VectorCount == 298 && view.RuntimeDerivedVectors == 9 && view.ActiveGoldenRuntimeMetadataMatches == 3 &&
        view.CandidateClaim == "PASS (producer-reported)" && !view.CandidateRtlDigestMatchesArtifact &&
        view.CandidateRtlSha256 == "5eb304cf4f29d036a5bf09c5b5553ba52d3e4f9a69a413fb6a5538bb90b002e8" &&
        view.ComposedRtlArtifactSha256 == "8e7cf40bfc1ba419c9db37ceec8d09e6be51dc2b4f547037d436ec79e7b8349c",
        "receipt's RTL digest is explicitly inconsistent with the separately pinned composed-systemverilog artifact");
    Require(snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)) &&
        view.Qualification.Contains("no C#↔HWIR↔RTL equivalence or proof", StringComparison.Ordinal) &&
        !snapshot.Diagnostics.Any(d => d.Contains("C:\\Users\\", StringComparison.Ordinal)),
        "composed receipt remains unqualified, path-free and without equivalence or proof claims");
    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == PageFaultComposedRtlReceiptReader.ReceiptArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new PageFaultComposedRtlReceiptReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "composed page-fault reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "re-sealed non-object root",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    string snapshotId = receiptRow.Artifact.RelativePath.Replace('\\', '/').Split('/')[1];
    StudioArtifactInspection[] foreignSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == PageFaultComposedRtlReceiptReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(snapshotId, "foreign-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "foreign snapshot", snapshot.Project with { Artifacts = foreignSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(foreignSnapshot));
    StudioArtifactInspection[] pathTraversal = snapshot.Artifacts.Select(a => a.Artifact.Id == "captured-sources"
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace("captured-sources.json", "..\\outside.json", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "profile path traversal", snapshot.Project with { Artifacts = pathTraversal.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(pathTraversal));
    JsonObject wrongRtlClaim = JsonNode.Parse(bytes)!.AsObject(); wrongRtlClaim["candidateRtlSha256"] = new string('0', 64);
    byte[] wrongRtlBytes = PadUtf8(wrongRtlClaim.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedRtl = Reseal(snapshot.Artifacts, receiptRow, wrongRtlBytes);
    Refuse(wrongRtlBytes, "changed producer RTL digest claim even with refreshed receipt pin",
        snapshot.Project with { Artifacts = resealedRtl.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRtl));
    Refuse(bytes, "mutated published composed RTL bytes", snapshot.Project,
        Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == "composed-systemverilog"
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-pagefault-composed-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        string scratchSnapshotId = rows.Select(row => row?["relativePath"]?.GetValue<string>())
            .Where(path => path is not null).Select(path => path!.Replace('\\', '/').Split('/'))
            .Select(parts => parts.Length == 3 ? parts[1] : "").FirstOrDefault(id => id.Length > 0) ??
            throw new InvalidDataException("page-fault snapshot identity missing");
        string snapshotRoot = Path.Combine(scratch, "snapshots", scratchSnapshotId);
        string rtlPath = Path.Combine(snapshotRoot, "composed-systemverilog");
        string vectorsPath = Path.Combine(snapshotRoot, "vectors.jsonl");
        string receiptPath = Path.Combine(snapshotRoot, "composed-rtl-receipt.json");
        string processorRoot = Path.GetDirectoryName(Path.GetDirectoryName(projectPath)!)!;
        string sourceRtlPath = Path.Combine(processorRoot, "pagefault-metadata-winner-hwir-v16", "rtl-input", "processor-pagefault-delivery.sv");
        byte[] sourceRtlBytes = await File.ReadAllBytesAsync(sourceRtlPath);
        string HashBytes(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
        JsonObject v2Receipt = JsonNode.Parse(await File.ReadAllTextAsync(receiptPath))!.AsObject();
        string originalRtlClaim = v2Receipt["candidateRtlSha256"]!.GetValue<string>();
        if (HashBytes(sourceRtlBytes) != originalRtlClaim)
            throw new InvalidDataException("current exact composed RTL source no longer matches the v18 producer claim");
        await File.WriteAllBytesAsync(rtlPath, sourceRtlBytes);
        v2Receipt["schema"] = PageFaultComposedRtlReceiptReader.CurrentReceiptSchema;
        v2Receipt["vectorsSha256"] = HashBytes(await File.ReadAllBytesAsync(vectorsPath));
        byte[] v2Bytes = System.Text.Encoding.UTF8.GetBytes(v2Receipt.ToJsonString() + "\n");
        await File.WriteAllBytesAsync(receiptPath, v2Bytes);
        foreach (JsonNode? row in rows)
        {
            if (row?["id"]?.GetValue<string>() is not ("composed-systemverilog" or "composed-rtl-receipt")) continue;
            string fileName = row["id"]!.GetValue<string>() == "composed-systemverilog"
                ? "composed-systemverilog" : "composed-rtl-receipt.json";
            byte[] artifactBytes = await File.ReadAllBytesAsync(Path.Combine(snapshotRoot, fileName));
            row["sha256"] = HashBytes(artifactBytes);
            row["byteLength"] = artifactBytes.LongLength;
        }
        string outerManifestPath = Path.Combine(scratch, "manifest.json");
        if (File.Exists(outerManifestPath))
        {
            JsonObject outerManifest = JsonNode.Parse(await File.ReadAllTextAsync(outerManifestPath))!.AsObject();
            if (outerManifest.ContainsKey("rtlReceiptSha256")) outerManifest["rtlReceiptSha256"] = HashBytes(v2Bytes);
            await File.WriteAllTextAsync(outerManifestPath, outerManifest.ToJsonString() + "\n");
        }
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString() + "\n");

        StudioLoadResult<StudioWorkspaceSession> v2Loaded = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        if (!v2Loaded.Success || v2Loaded.Value is not { } v2Workspace || v2Workspace.PageFaultComposedRtlReceipt is not { } v2)
            throw new InvalidDataException("composed page-fault v2 receipt unavailable: " + v2Loaded.Error);
        Require(v2Workspace.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            v2.ReceiptSchema == PageFaultComposedRtlReceiptReader.CurrentReceiptSchema &&
            v2.CandidateRtlDigestMatchesArtifact && v2.VectorsDigestMatchesArtifact &&
            v2.CandidateRtlSha256 == v2.ComposedRtlArtifactSha256 && v2.VectorCount == 298 &&
            v2.Qualification.Contains("bytes only", StringComparison.Ordinal) &&
            v2Workspace.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
            "v2 receipt links exact candidate RTL and vectors bytes while remaining StructuralOnly/UNQUALIFIED");
        StudioArtifactInspection v2ReceiptRow = v2Workspace.Artifacts.Single(a => a.Artifact.Id == PageFaultComposedRtlReceiptReader.ReceiptArtifactId);
        byte[] v2ReceiptBytes = await File.ReadAllBytesAsync(v2ReceiptRow.AbsolutePath);
        JsonObject wrongV2RtlClaim = JsonNode.Parse(v2ReceiptBytes)!.AsObject();
        wrongV2RtlClaim["candidateRtlSha256"] = new string('0', 64);
        byte[] wrongV2RtlBytes = System.Text.Encoding.UTF8.GetBytes(wrongV2RtlClaim.ToJsonString() + "\n");
        StudioArtifactInspection[] resealedV2Rtl = Reseal(v2Workspace.Artifacts, v2ReceiptRow, wrongV2RtlBytes);
        Refuse(wrongV2RtlBytes, "v2 candidate digest mismatch after receipt reseal",
            v2Workspace.Project with { Artifacts = resealedV2Rtl.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedV2Rtl));
        JsonObject wrongV2VectorsClaim = JsonNode.Parse(v2ReceiptBytes)!.AsObject();
        wrongV2VectorsClaim["vectorsSha256"] = new string('0', 64);
        byte[] wrongV2VectorsBytes = System.Text.Encoding.UTF8.GetBytes(wrongV2VectorsClaim.ToJsonString() + "\n");
        StudioArtifactInspection[] resealedV2Vectors = Reseal(v2Workspace.Artifacts, v2ReceiptRow, wrongV2VectorsBytes);
        Refuse(wrongV2VectorsBytes, "v2 vectors digest mismatch after receipt reseal",
            v2Workspace.Project with { Artifacts = resealedV2Vectors.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedV2Vectors));
        JsonObject unknownV2Schema = JsonNode.Parse(v2ReceiptBytes)!.AsObject(); unknownV2Schema["schema"] = "future/v99";
        byte[] unknownV2Bytes = System.Text.Encoding.UTF8.GetBytes(unknownV2Schema.ToJsonString() + "\n");
        StudioArtifactInspection[] resealedUnknown = Reseal(v2Workspace.Artifacts, v2ReceiptRow, unknownV2Bytes);
        Refuse(unknownV2Bytes, "unknown receipt version without legacy fallback",
            v2Workspace.Project with { Artifacts = resealedUnknown.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedUnknown));
        JsonObject missingV2Vectors = JsonNode.Parse(v2ReceiptBytes)!.AsObject(); missingV2Vectors.Remove("vectorsSha256");
        byte[] missingV2VectorsBytes = System.Text.Encoding.UTF8.GetBytes(missingV2Vectors.ToJsonString() + "\n");
        StudioArtifactInspection[] resealedMissingVector = Reseal(v2Workspace.Artifacts, v2ReceiptRow, missingV2VectorsBytes);
        Refuse(missingV2VectorsBytes, "missing required v2 vectors digest",
            v2Workspace.Project with { Artifacts = resealedMissingVector.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedMissingVector));
        string v2Text = System.Text.Encoding.UTF8.GetString(v2ReceiptBytes);
        string schemaProperty = "\"schema\":\"" + PageFaultComposedRtlReceiptReader.CurrentReceiptSchema + "\",";
        string duplicateSchemaText = v2Text.Replace(schemaProperty,
            schemaProperty + "\"schema\":\"" + PageFaultComposedRtlReceiptReader.CurrentReceiptSchema + "\",", StringComparison.Ordinal);
        if (duplicateSchemaText == v2Text) throw new InvalidDataException("Unable to construct duplicate v2 schema field negative.");
        byte[] duplicateV2SchemaBytes = System.Text.Encoding.UTF8.GetBytes(duplicateSchemaText);
        StudioArtifactInspection[] resealedDuplicateSchema = Reseal(v2Workspace.Artifacts, v2ReceiptRow, duplicateV2SchemaBytes);
        Refuse(duplicateV2SchemaBytes, "duplicate v2 schema field",
            v2Workspace.Project with { Artifacts = resealedDuplicateSchema.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedDuplicateSchema));

        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == PageFaultComposedRtlReceiptReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { PageFaultComposedRtlReceipt: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional composed receipt preserves the structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 composed page-fault PASS: actual v18 inconsistent profile preserved; synthetic v2 positive and RTL/vectors/unknown-schema/missing/duplicate-field negatives; missing fallback; no proof or tools claimed.");
}

static async Task VerifySmtNominationRepeat(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "repeat-publication",
        "probe accepts only the surveyed SMT nomination-repeat publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SmtNominationRepeatCandidateReader.SupportedProjectId,
        "actual SMT nomination-repeat publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioSmtNominationRepeatCandidate view = snapshot.SmtNominationRepeatCandidate ??
        throw new InvalidDataException("SMT nomination-repeat candidate unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "unqualified" && view.SourceCount == 7 &&
        view.Scope == "VT-aware admission suppresses repeats after commit; legality and other state remain external." &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "SMT nomination-repeat receipt remains a bounded unqualified producer claim");
    Require(view.Qualification.Contains("no RTL, temporal, or Golden equivalence or proof", StringComparison.Ordinal) &&
        !string.Join("\n", snapshot.Diagnostics).Contains("C:\\Users\\Yuriy\\Desktop\\HybridCPU ISE", StringComparison.Ordinal),
        "SMT nomination-repeat scope excludes equivalence and project source paths");

    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == SmtNominationRepeatCandidateReader.ReceiptArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new SmtNominationRepeatCandidateReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "SMT nomination-repeat reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "re-sealed non-object root",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    StudioArtifactInspection[] foreignSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == SmtNominationRepeatCandidateReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace("665a17aebcb5385ed9ae4c976a5e328a6ecdc725d1682a8f5d70b4a13d5185cc", "foreign-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "foreign snapshot", snapshot.Project with { Artifacts = foreignSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(foreignSnapshot));
    StudioArtifactInspection[] traversal = snapshot.Artifacts.Select(a => a.Artifact.Id == "source-map"
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace("source-map.json", "..\\outside.json", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "manifest path traversal", snapshot.Project with { Artifacts = traversal.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(traversal));
    foreach ((string name, Action<JsonObject> mutate) in new (string, Action<JsonObject>)[]
    {
        ("status", root => root["status"] = "verified"),
        ("scope", root => root["scope"] = "full source and RTL equivalence"),
        ("source input count", root => root["sourceInputs"]!.AsArray().RemoveAt(0)),
        ("source path", root => root["sourceInputs"]![0]!["path"] = "C:\\private\\other.cs"),
        ("unknown field", root => { JsonNode? value = root["scope"]?.DeepClone(); root.Remove("scope"); root["scopx"] = value; })
    })
    {
        JsonObject changed = JsonNode.Parse(bytes)!.AsObject(); mutate(changed);
        byte[] changedBytes = PadUtf8(changed.ToJsonString(), bytes.Length);
        StudioArtifactInspection[] resealed = Reseal(snapshot.Artifacts, receiptRow, changedBytes);
        Refuse(changedBytes, "re-sealed changed " + name,
            snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealed));
    }
    Refuse(bytes, "changed manifest receipt digest", snapshot.Project,
        Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == SmtNominationRepeatCandidateReader.ReceiptArtifactId
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    Refuse(bytes, "changed source sibling pin", snapshot.Project with { Artifacts = snapshot.Project.Artifacts.Select(a => a.Id == "source-inventory"
        ? a with { Sha256 = new string('0', 64) } : a).ToArray() });

    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-smt-nomination-repeat-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SmtNominationRepeatCandidateReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { SmtNominationRepeatCandidate: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional SMT nomination-repeat receipt preserves the structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 SMT nomination-repeat PASS: actual publication, stale/root/project/snapshot/path/status/scope/source/count/digest negatives plus missing fallback; only receipt bound, source claims omitted, UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifySmtDuplicateRetry(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "smt-main-duplicate-retry-v1",
        "probe accepts only the surveyed SMT duplicate-retry publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SmtDuplicateRetryCrosscheckReader.SupportedProjectId,
        "actual SMT duplicate-retry publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioSmtDuplicateRetryCrosscheck view = snapshot.SmtDuplicateRetryCrosscheck ??
        throw new InvalidDataException("SMT duplicate-retry crosscheck unavailable: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "passed" && view.Vectors == 256 &&
        view.Oracle == "independent attempt-state equations over all boolean input combinations" &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "SMT duplicate-retry crosscheck remains producer-reported and StructuralOnly");
    Require(view.Scope.Contains("failure preserves candidate for retry", StringComparison.Ordinal) &&
        view.Scope.Contains("Not full policy/temporal/RTL/Golden equivalence", StringComparison.Ordinal) &&
        view.Qualification.Contains("not full policy, temporal, RTL, Golden equivalence", StringComparison.Ordinal) &&
        snapshot.Diagnostics.Where(d => d.Contains("SMT duplicate-retry crosscheck", StringComparison.Ordinal))
            .Any(d => !d.Contains("C:\\", StringComparison.Ordinal)),
        "SMT duplicate-retry scope and no-equivalence/path limits are preserved");
    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == SmtDuplicateRetryCrosscheckReader.ReceiptArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new SmtDuplicateRetryCrosscheckReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "SMT duplicate-retry reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "re-sealed non-object root",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    string snapshotId = receiptRow.Artifact.RelativePath.Replace('\\', '/').Split('/')[1];
    StudioArtifactInspection[] foreignSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == SmtDuplicateRetryCrosscheckReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(snapshotId, "foreign-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "foreign snapshot", snapshot.Project with { Artifacts = foreignSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(foreignSnapshot));
    StudioArtifactInspection[] profilePath = snapshot.Artifacts.Select(a => a.Artifact.Id == "source-map"
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace("source-map.json", "..\\..\\outside.json", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "profile path traversal", snapshot.Project with { Artifacts = profilePath.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(profilePath));
    foreach ((string name, Action<JsonObject> mutate) in new (string, Action<JsonObject>)[]
    {
        ("vector count", root => root["vectors"] = 255),
        ("status", root => root["status"] = "verified"),
        ("scope", root => root["scope"] = "full RTL equivalence"),
        ("unknown field", root => root["proof"] = true)
    })
    {
        JsonObject changed = JsonNode.Parse(bytes)!.AsObject(); mutate(changed);
        byte[] changedBytes = PadUtf8(changed.ToJsonString(), bytes.Length);
        StudioArtifactInspection[] resealed = Reseal(snapshot.Artifacts, receiptRow, changedBytes);
        Refuse(changedBytes, "re-sealed changed " + name,
            snapshot.Project with { Artifacts = resealed.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealed));
    }
    Refuse(bytes, "changed manifest-bound receipt digest", snapshot.Project,
        Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == SmtDuplicateRetryCrosscheckReader.ReceiptArtifactId
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-smt-duplicate-retry-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SmtDuplicateRetryCrosscheckReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { SmtDuplicateRetryCrosscheck: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional SMT duplicate-retry receipt preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 SMT duplicate-retry PASS: actual publication, stale/root/project/snapshot/profile-path/count/status/scope/schema/digest negatives plus missing fallback; only receipt-bound producer claim, UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static async Task VerifySmtLegalityGuardPlane(string projectPath)
{
    Require(Path.GetFileName(Path.GetDirectoryName(projectPath)!) == "smt-legality-guard-plane-v1",
        "probe accepts only the surveyed SMT legality guard-plane publication");
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader().OpenAsync(projectPath);
    Require(loaded.Success && loaded.Value is { } workspace &&
        workspace.Project.ProjectId == SmtLegalityGuardPlaneCrosscheckReader.SupportedProjectId,
        "actual SMT legality guard-plane publication opens: " + loaded.Error);
    StudioWorkspaceSession snapshot = loaded.Value!;
    StudioSmtLegalityGuardPlaneCrosscheck view = snapshot.SmtLegalityGuardPlaneCrosscheck ??
        throw new InvalidDataException("SMT legality guard-plane crosscheck unavailable through Studio loader: " + string.Join(" | ", snapshot.Diagnostics));
    Require(view.Status == "passed" && view.Vectors == 12_288 &&
        view.Oracle == "independently coded C# guard equations against evaluated HWIR" &&
        snapshot.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
        snapshot.Diagnostics.Any(d => d.Contains("Formal NotRun", StringComparison.Ordinal)),
        "SMT legality guard-plane crosscheck remains producer-reported and StructuralOnly");
    Require(view.Scope.Contains("certificate allow result is supplied input", StringComparison.Ordinal) &&
        view.Qualification.Contains("C#-to-HWIR/RTL equivalence", StringComparison.Ordinal) &&
        snapshot.Diagnostics.Where(d => d.Contains("SMT legality guard-plane crosscheck", StringComparison.Ordinal))
            .Any(d => !d.Contains("C:\\", StringComparison.Ordinal)),
        "SMT legality guard-plane scope, equivalence and path limits are preserved");
    StudioArtifactInspection receiptRow = snapshot.Artifacts.Single(a => a.Artifact.Id == SmtLegalityGuardPlaneCrosscheckReader.ReceiptArtifactId);
    byte[] bytes = await File.ReadAllBytesAsync(receiptRow.AbsolutePath);
    var reader = new SmtLegalityGuardPlaneCrosscheckReader();
    void Refuse(byte[] candidate, string reason, StudioProjectManifest? project = null,
        IReadOnlyList<StudioArtifactInspection>? artifacts = null)
    {
        bool rejected = false;
        try { reader.Read(project ?? snapshot.Project, artifacts ?? snapshot.Artifacts, candidate); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
        { rejected = true; }
        Require(rejected, "SMT legality guard-plane reader refuses " + reason);
    }
    Refuse(bytes.Concat(new byte[] { 0 }).ToArray(), "stale receipt bytes");
    byte[] nullBytes = PadUtf8("null", bytes.Length);
    StudioArtifactInspection[] resealedRoot = Reseal(snapshot.Artifacts, receiptRow, nullBytes);
    Refuse(nullBytes, "re-sealed non-object root",
        snapshot.Project with { Artifacts = resealedRoot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedRoot));
    Refuse(bytes, "foreign project", snapshot.Project with { ProjectId = "other" });
    string snapshotId = snapshot.Artifacts[0].Artifact.RelativePath.Replace('\\', '/').Split('/')[1];
    StudioArtifactInspection[] foreignSnapshot = snapshot.Artifacts.Select(a => a.Artifact.Id == SmtLegalityGuardPlaneCrosscheckReader.ReceiptArtifactId
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace(snapshotId, "foreign-snapshot", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "foreign snapshot", snapshot.Project with { Artifacts = foreignSnapshot.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(foreignSnapshot));
    StudioArtifactInspection[] profilePath = snapshot.Artifacts.Select(a => a.Artifact.Id == "source-map"
        ? a with { Artifact = a.Artifact with { RelativePath = a.Artifact.RelativePath.Replace("source-map.json", "..\\..\\outside.json", StringComparison.Ordinal) } }
        : a).ToArray();
    Refuse(bytes, "profile path traversal", snapshot.Project with { Artifacts = profilePath.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(profilePath));
    JsonObject wrongCount = JsonNode.Parse(bytes)!.AsObject(); wrongCount["vectors"] = 12_287;
    byte[] wrongCountBytes = PadUtf8(wrongCount.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedCount = Reseal(snapshot.Artifacts, receiptRow, wrongCountBytes);
    Refuse(wrongCountBytes, "re-sealed changed vector count",
        snapshot.Project with { Artifacts = resealedCount.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedCount));
    JsonObject wrongScope = JsonNode.Parse(bytes)!.AsObject(); wrongScope["scope"] = "qualified equivalence";
    byte[] wrongScopeBytes = PadUtf8(wrongScope.ToJsonString(), bytes.Length);
    StudioArtifactInspection[] resealedScope = Reseal(snapshot.Artifacts, receiptRow, wrongScopeBytes);
    Refuse(wrongScopeBytes, "re-sealed changed scope",
        snapshot.Project with { Artifacts = resealedScope.Select(a => a.Artifact).ToArray() }, Array.AsReadOnly(resealedScope));
    Refuse(bytes, "changed manifest-bound receipt identity", snapshot.Project,
        Array.AsReadOnly(snapshot.Artifacts.Select(a => a.Artifact.Id == SmtLegalityGuardPlaneCrosscheckReader.ReceiptArtifactId
            ? a with { ActualSha256 = new string('0', 64) } : a).ToArray()));
    string scratch = Path.Combine(Path.GetTempPath(), "cw-ext08-smt-legality-" + Guid.NewGuid().ToString("N"));
    try
    {
        CopyTree(Path.GetDirectoryName(projectPath)!, scratch);
        string manifestPath = Path.Combine(scratch, Path.GetFileName(projectPath));
        JsonObject manifest = JsonNode.Parse(await File.ReadAllTextAsync(manifestPath))!.AsObject();
        JsonArray rows = manifest["artifacts"]!.AsArray();
        for (int i = rows.Count - 1; i >= 0; i--)
            if (rows[i]?["id"]?.GetValue<string>() == SmtLegalityGuardPlaneCrosscheckReader.ReceiptArtifactId) rows.RemoveAt(i);
        await File.WriteAllTextAsync(manifestPath, manifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> fallback = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Require(fallback.Success && fallback.Value is { SmtLegalityGuardPlaneCrosscheck: null } noReceipt &&
            noReceipt.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            noReceipt.Diagnostics.Any(d => d.Contains("optional receipt artifact", StringComparison.Ordinal)),
            "missing optional SMT legality guard-plane crosscheck preserves structural workspace");
    }
    finally { Directory.Delete(scratch, recursive: true); }
    Console.WriteLine("EXT08 SMT legality guard-plane PASS: actual publication, stale/root/project/snapshot/profile-path/count/scope/receipt-hash negatives plus missing-receipt fallback; producer-only crosscheck, UNQUALIFIED, StructuralOnly, Formal NotRun; no tools launched.");
}

static byte[] PadUtf8(string value, int size)
{
    byte[] bytes = System.Text.Encoding.UTF8.GetBytes(value);
    if (bytes.Length > size) throw new InvalidDataException("Fixture mutation exceeds receipt byte bound.");
    Array.Resize(ref bytes, size);
    for (int i = System.Text.Encoding.UTF8.GetByteCount(value); i < bytes.Length; i++) bytes[i] = (byte)' ';
    return bytes;
}

static StudioArtifactInspection[] Reseal(IReadOnlyList<StudioArtifactInspection> rows, StudioArtifactInspection receipt, byte[] bytes)
{
    string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    return rows.Select(a => a.Artifact.Id == receipt.Artifact.Id
        ? a with { Artifact = a.Artifact with { Sha256 = sha, ByteLength = bytes.Length }, ActualSha256 = sha, ActualSize = bytes.Length }
        : a).ToArray();
}

static void CopyTree(string source, string destination)
{
    foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(source, directory);
        Directory.CreateDirectory(Path.Combine(destination, relative));
    }
    foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(source, file);
        var target = Path.Combine(destination, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(file, target, overwrite: false);
    }
}

static void CopyTreeWithoutReparsePoints(string source, string destination)
{
    FileAttributes sourceAttributes = File.GetAttributes(source);
    if ((sourceAttributes & FileAttributes.ReparsePoint) != 0 ||
        (sourceAttributes & FileAttributes.Directory) == 0)
        throw new InvalidDataException("MultiplyWord fixture root must be a regular directory without reparse points.");

    Directory.CreateDirectory(destination);
    CopyDirectory(source, destination);

    static void CopyDirectory(string currentSource, string currentDestination)
    {
        foreach (string entry in Directory.EnumerateFileSystemEntries(currentSource))
        {
            FileAttributes attributes = File.GetAttributes(entry);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("MultiplyWord fixture contains a reparse point: " + entry);

            string target = Path.Combine(currentDestination, Path.GetFileName(entry));
            if ((attributes & FileAttributes.Directory) != 0)
            {
                Directory.CreateDirectory(target);
                CopyDirectory(entry, target);
            }
            else
            {
                Directory.CreateDirectory(currentDestination);
                File.Copy(entry, target, overwrite: false);
            }
        }
    }
}
