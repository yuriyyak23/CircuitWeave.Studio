using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

const string RunId = "20261210T173645206Z-b45dc39d2a104d29bce6efd348369ccd";
const string RunManifestSha = "19d09bbf1592274fc1a69d4410250bb78da276c4e6ea41c4cab0011cbeb9d8ef";
const string CscCaptureSha = "dc820474119cbdd30100e22e57b596bff3ac4dc94ade7d57ac7e31b2f03c8e3a";
const string CandidateHandoffSha = "897ccab42752744bd9e9658c56fe1fd932892156bd4a1696f0275b82831ecc24";
const string CandidatePayloadSha = "eddf7d648792c759ca676c9e0e0248a641e43280d96a0df7b84903135094d2f8";
const string RtlSha = "04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e";
const string RunEvidenceSha = "937dd62aa4e42587967bd21791020a9300cd85f140ffd4e446256ae71bf469a4";
const string ToolBridgeReceiptSha = "c92c4b197ca8c73e0c1cf0c4be9088c714c001a1bb48d3519307886d6a78e7ad";
const string VerificationReceiptSha = "3176cc76d930307cd09e06f7dcd9699515a3221e0abcb9306aa030eb7ccb2c93";
const string EmitterProfileSha = "1a527754c7f5133ef8cd50948d5429a2388c8ffb8f35da9f3d5bf40c2c1216f0";
const string VerifierProfileSha = "040eb75fc81811f8a5ec66d3828376e36518329fb74487cd602264202c33cc1c";
const string SourceInventoryId = "r2-source-inventory";
const string CapturedSourcesId = "r2-captured-sources";
const string HwirId = "r2-prototype-candidate-hwir";
const string RtlId = "r2-candidate-rtl";
const string ReceiptId = "r2-studio-candidate-bundle-receipt";
const string TransactionReceiptSchema = "circuitweave.studio-candidate-bundle-transaction/v1";
const int MaximumReceiptBytes = 64 * 1024;

var json = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    WriteIndented = true
};

if (args.Length == 3 && args[0] == "--verify-existing")
{
    string existingSampleRoot = Path.Combine(Path.GetFullPath(args[1]), "samples", "HybridCPU", "Intel8080-r2-candidate");
    string existingManifestPath = Path.Combine(existingSampleRoot, "studio.project.json");
    string supplementalReceiptPath = Path.GetFullPath(args[2]);
    try
    {
        if (File.Exists(supplementalReceiptPath))
            throw new IOException("Refusing to overwrite an existing supplemental preview digest receipt.");
        StudioWorkspaceSession existingSession = await OpenRequiredAsync(existingSampleRoot);
        Require(existingSession.Graph.TopModuleId == "module:get_low_u16" &&
            existingSession.Graph.Trust == StudioDocumentTrust.StructuralOnly,
            "existing sample reload remains structural-only at get_low_u16");
        using JsonDocument existingManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(existingManifestPath));
        JsonElement artifacts = existingManifest.RootElement.GetProperty("artifacts");
        JsonElement FindArtifact(string id) => artifacts.EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == id);
        JsonElement candidatePin = FindArtifact(HwirId);
        JsonElement rtlPin = FindArtifact(RtlId);
        string candidatePath = Path.GetFullPath(Path.Combine(existingSampleRoot,
            candidatePin.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar)));
        string rtlPath = Path.GetFullPath(Path.Combine(existingSampleRoot,
            rtlPin.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsUnderRoot(existingSampleRoot, candidatePath) || !IsUnderRoot(existingSampleRoot, rtlPath))
            throw new InvalidDataException("Manifest artifact path escaped the existing sample root.");
        byte[] candidateBytes = await ReadPinnedAsync(candidatePath,
            candidatePin.GetProperty("byteLength").GetInt64(), CandidatePayloadSha);
        byte[] rtlBytes = await ReadPinnedAsync(rtlPath, rtlPin.GetProperty("byteLength").GetInt64(), RtlSha);
        StudioRtlPreview preview = existingSession.RtlPreviews?.Single(item => item.ArtifactId == RtlId)
            ?? throw new InvalidDataException("Loader did not expose the selected RTL preview.");
        Require(preview.HasDeclaredDigest && preview.Size == rtlBytes.Length && preview.Sha256 == RtlSha &&
            preview.Text is not null && Sha(System.Text.Encoding.UTF8.GetBytes(preview.Text)) == RtlSha,
            "loader preview digest and bytes match exact manifest-pinned RTL");
        var digestReceipt = new
        {
            schema = "circuitweave.studio-current-r2-preview-digest-receipt/v1",
            runId = RunId,
            qualification = "CandidateOnly",
            manifest = new { path = Path.GetRelativePath(Path.GetFullPath(args[1]), existingManifestPath), byteLength = new FileInfo(existingManifestPath).Length, sha256 = Sha(await File.ReadAllBytesAsync(existingManifestPath)) },
            selectedTop = existingSession.Graph.TopModuleId,
            loaderTrust = existingSession.Graph.Trust.ToString(),
            prototypeCandidatePayload = new { artifactId = HwirId, status = "CandidateOnly", byteLength = candidateBytes.Length, sha256 = Sha(candidateBytes) },
            canonicalHwir = new { status = "NotRun", byteLength = (long?)null, sha256 = (string?)null },
            canonicalValidatorDigest = new { status = "NotEstablished", digest = (string?)null },
            ephemeralLoaderPreview = new { artifactId = RtlId, status = "AvailableEphemeralTextView", persisted = false, byteLength = preview.Size, sha256 = preview.Sha256 },
            emittedRtl = new { artifactId = RtlId, status = "CandidateOnly", byteLength = rtlBytes.Length, sha256 = Sha(rtlBytes) },
            previewMatchesRtl = preview.Sha256 == Sha(rtlBytes)
        };
        byte[] digestReceiptBytes = JsonSerializer.SerializeToUtf8Bytes(digestReceipt, json);
        Directory.CreateDirectory(Path.GetDirectoryName(supplementalReceiptPath)!);
        await using (FileStream receiptStream = new(supplementalReceiptPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await receiptStream.WriteAsync(digestReceiptBytes);
            await receiptStream.FlushAsync();
            receiptStream.Flush(flushToDisk: true);
        }
        Console.WriteLine("PASS existing sample loader preview has exact length/SHA matching the pinned RTL; no sample files changed.");
        Console.WriteLine($"SUPPLEMENTAL_RECEIPT={supplementalReceiptPath}");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine(ex);
        return 1;
    }
}

if (args.Length != 3)
{
    Console.Error.WriteLine("Usage: CircuitWeave.Studio.Intel8080CurrentR2Candidate.Smoke <Core repository> <Studio repository> <TempEnv evidence directory>");
    return 2;
}

string coreRoot = Path.GetFullPath(args[0]);
string studioRoot = Path.GetFullPath(args[1]);
string evidenceRoot = Path.GetFullPath(args[2]);
string sampleRoot = Path.Combine(studioRoot, "samples", "HybridCPU", "Intel8080-r2-candidate");
string runRoot = Path.Combine(coreRoot, "artifacts", "csharp-hls", "runs", RunId);
string captureVerifyRoot = Path.Combine(coreRoot, "artifacts", "csharp-hls", "capture-verifications", RunId);
string candidateRoot = Path.Combine(coreRoot, "artifacts", "csharp-hls", "candidate-outputs",
    "20261210-8080-getlow-toolbridge-v2", RunId + "-prototype-r1");

try
{
    if (File.Exists(Path.Combine(sampleRoot, "studio.project.json")))
        throw new IOException("Refusing to overwrite an existing current-r2 Studio pointer.");
    Directory.CreateDirectory(evidenceRoot);
    PackageInputs input = await ReadInputsAsync(runRoot, captureVerifyRoot, candidateRoot);
    await PublishAsync(input, sampleRoot, CancellationToken.None);
    StudioWorkspaceSession session = await OpenRequiredAsync(sampleRoot);
    ValidateLoadedSession(session, input);
    CheckTransactionReceipt(sampleRoot, input);

    string transactionRoot = Path.Combine(evidenceRoot, "last-good-boundary-r2-short");
    string lastGoodRoot = Path.Combine(transactionRoot, "last-good");
    Directory.CreateDirectory(transactionRoot);
    await PublishAsync(input, lastGoodRoot, CancellationToken.None);
    byte[] priorPointer = await File.ReadAllBytesAsync(Path.Combine(lastGoodRoot, "studio.project.json"));
    string priorPointerSha = Sha(priorPointer);
    _ = await OpenRequiredAsync(lastGoodRoot);

    using (CancellationTokenSource cancelled = new())
    {
        try
        {
            await PublishAsync(input, lastGoodRoot, cancelled.Token, _ =>
            {
                cancelled.Cancel();
                return Task.CompletedTask;
            });
            throw new InvalidOperationException("Cancellation before pointer commit unexpectedly succeeded.");
        }
        catch (OperationCanceledException) { }
    }
    RequirePointerUnchanged(lastGoodRoot, priorPointer, priorPointerSha, "cancellation before pointer commit");
    _ = await OpenRequiredAsync(lastGoodRoot);

    byte[] changedRtl = input.RtlBytes.ToArray();
    changedRtl[0] ^= 0x01;
    await RefuseMutationWithoutPointerChangeAsync(input with { RtlBytes = changedRtl }, lastGoodRoot,
        priorPointer, priorPointerSha, "RTL");

    CapturedInput firstSource = input.CapturedInputs[0];
    byte[] changedSource = firstSource.Bytes.ToArray();
    changedSource[0] ^= 0x01;
    CapturedInput[] changedSources = input.CapturedInputs.ToArray();
    changedSources[0] = firstSource with { Bytes = changedSource };
    await RefuseMutationWithoutPointerChangeAsync(input with { CapturedInputs = changedSources }, lastGoodRoot,
        priorPointer, priorPointerSha, "source");

    await RefuseTamperedPublishedArtifactAsync(sampleRoot, transactionRoot, RtlId, RtlSha);
    string firstSourceArtifactId = "r2-source-00-" + SafeId(input.CapturedInputs[0].RelativePath);
    await RefuseTamperedPublishedArtifactAsync(sampleRoot, transactionRoot, firstSourceArtifactId, input.CapturedInputs[0].Sha256);

    var report = new
    {
        schema = "circuitweave.studio-current-r2-candidate-smoke-receipt/v1",
        runId = RunId,
        qualification = "CandidateOnly",
        manifestPath = Path.GetRelativePath(studioRoot, Path.Combine(sampleRoot, "studio.project.json")),
        manifestBytes = new FileInfo(Path.Combine(sampleRoot, "studio.project.json")).Length,
        manifestSha256 = Sha(await File.ReadAllBytesAsync(Path.Combine(sampleRoot, "studio.project.json"))),
        corePins = new
        {
            runManifestSha256 = Sha(input.RunManifest), cscCaptureSha256 = Sha(input.CscCapture),
            candidateHandoffSha256 = Sha(input.CandidateHandoff), candidatePayloadSha256 = Sha(input.CandidatePayload),
            rtlSha256 = Sha(input.RtlBytes), runEvidenceReceiptSha256 = Sha(input.RunEvidenceReceipt),
            toolBridgeReceiptSha256 = Sha(input.ToolBridgeReceipt), verificationReceiptSha256 = Sha(input.VerificationReceipt)
        },
        loadedGraph = new { topModuleId = session.Graph.TopModuleId, trust = session.Graph.Trust.ToString() },
        capturedCscInputs = new { total = input.CapturedInputs.Count, authored = input.CapturedInputs.Count(x => !x.IsGeneratedCompileRow), generatedCompileRowsRunBoundOnly = input.CapturedInputs.Count(x => x.IsGeneratedCompileRow) },
        verification = new
        {
            outcome = "PASS-GETLOW-65536", vectors = 65536, mutant = "[7:0]->[6:0] refused; no mutant published",
            studioRtlPreviewIsEphemeralFromPinnedRtl = session.RtlPreviews?.Single(x => x.ArtifactId == RtlId).Sha256 == RtlSha,
            canonicalHwir = "NotRun", canonicalValidatorDigest = "NotEstablished", persistedPreviewArtifact = "NotPresent",
            sourceRevision = "NotEstablished", sourceToRtl = "Unmapped", requestedEffectiveCoreModePair = "NotEstablished",
            producerAdmission = "NotEstablished", studioLoader = "StructuralOnly/CandidateOnly",
            cancellationPreservedLastGoodPointer = true, mutatedRtlPreservedLastGoodPointer = true,
            mutatedSourcePreservedLastGoodPointer = true, corruptedPublishedRtlRefused = true,
            corruptedPublishedSourceRefused = true, nativeGuiGate = "NotRun"
        },
        lastGoodManifestSha256 = priorPointerSha,
        transactionRoot = Path.GetRelativePath(studioRoot, transactionRoot),
        coreProducerReceipt = "EvidenceUnavailable",
        coreAtomicReceipt = "EvidenceUnavailable"
    };
    byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(report, json);
    await File.WriteAllBytesAsync(Path.Combine(evidenceRoot, "verification-receipt-r2-short.json"), reportBytes);
    Console.WriteLine("PASS fresh r2 CandidateOnly bundle opened via StudioWorkspaceLoader as StructuralOnly; selected top=get_low_u16.");
    Console.WriteLine("PASS 9 exact Csc source rows pinned (7 authored; 2 generated Compile rows marked run-bound only); actual RTL SHA verified.");
    Console.WriteLine("PASS cancellation, mutated RTL and mutated source preserved last-good manifest/workspace; loader refused corrupted published artifacts.");
    Console.WriteLine($"RUN={RunId} candidatePayload={CandidatePayloadSha} RTL={RtlSha}");
    Console.WriteLine($"MANIFEST={Path.Combine(sampleRoot, "studio.project.json")}");
    Console.WriteLine($"RECEIPT={Path.Combine(evidenceRoot, "verification-receipt-r2-short.json")}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    return 1;
}

async Task<PackageInputs> ReadInputsAsync(string runRoot, string captureVerifyRoot, string candidateRoot)
{
    byte[] runManifest = await ReadPinnedAsync(Path.Combine(runRoot, "run-manifest.json"), 6379, RunManifestSha);
    byte[] cscCapture = await ReadPinnedAsync(Path.Combine(runRoot, "csc-inputs", "csc-input-capture.json"), 38883, CscCaptureSha);
    byte[] handoff = await ReadPinnedAsync(Path.Combine(runRoot, "candidate-handoff.json"), 10826, CandidateHandoffSha);
    byte[] s0Receipt = await ReadPinnedAsync(Path.Combine(captureVerifyRoot, "current-tree-s0-replay-r1", "verification-receipt.json"),
        3020, "71ad5df246734e8d5bd11e0fbde2cbc1dc100b6b25e9de77843414c29ccfa2eb");
    byte[] runEvidence = await ReadPinnedAsync(Path.Combine(candidateRoot, "candidateonly-run-evidence.json"), 6323, RunEvidenceSha);
    byte[] candidatePayload = await ReadPinnedAsync(Path.Combine(candidateRoot, "prototype-candidate-hwir.bin"), 5010, CandidatePayloadSha);
    byte[] toolBridgeReceipt = await ReadPinnedAsync(Path.Combine(candidateRoot, "rtl-emission", "toolbridge-candidate-receipt.json"),
        2518, ToolBridgeReceiptSha);
    byte[] rtl = await ReadPinnedAsync(Path.Combine(candidateRoot, "rtl-emission", "candidate.sv"), 263, RtlSha);
    byte[] verificationReceipt = await ReadPinnedAsync(Path.Combine(candidateRoot, "rtl-verification-r1", "verification-receipt.json"),
        1778, VerificationReceiptSha);
    byte[] emitterProfile = await ReadPinnedAsync(Path.Combine(candidateRoot, "toolbridge-profile.json"),
        2348, EmitterProfileSha);
    byte[] verifierProfile = await ReadPinnedAsync(Path.Combine(candidateRoot, "verification-profile.json"),
        1600, VerifierProfileSha);

    using JsonDocument manifestDoc = JsonDocument.Parse(runManifest);
    using JsonDocument cscDoc = JsonDocument.Parse(cscCapture);
    using JsonDocument handoffDoc = JsonDocument.Parse(handoff);
    using JsonDocument evidenceDoc = JsonDocument.Parse(runEvidence);
    using JsonDocument payloadDoc = JsonDocument.Parse(candidatePayload);
    using JsonDocument toolReceiptDoc = JsonDocument.Parse(toolBridgeReceipt);
    using JsonDocument verificationDoc = JsonDocument.Parse(verificationReceipt);
    Require(manifestDoc.RootElement.GetProperty("runId").GetString() == RunId, "exact run manifest");
    Require(handoffDoc.RootElement.GetProperty("status").GetString() == "CandidateOnly", "CandidateOnly handoff");
    JsonElement evidence = evidenceDoc.RootElement;
    Require(evidence.GetProperty("qualification").GetString() == "CandidateOnly" &&
        evidence.GetProperty("runId").GetString() == RunId &&
        evidence.GetProperty("strictCanonicalHwir").GetString() == "Refused(HWI0301); canonical HWIR NotRun" &&
        evidence.GetProperty("sourceToRtl").GetString() == "Unmapped", "bounded run receipt limitations");
    Require(evidence.GetProperty("runManifest").GetProperty("sha256").GetString() == RunManifestSha &&
        evidence.GetProperty("candidateHandoff").GetProperty("sha256").GetString() == CandidateHandoffSha &&
        evidence.GetProperty("emission").GetProperty("rtlSha256").GetString() == RtlSha &&
        evidence.GetProperty("emission").GetProperty("rtlBytes").GetInt32() == rtl.Length &&
        evidence.GetProperty("verification").GetProperty("result").GetString() == "PASS-GETLOW-65536" &&
        evidence.GetProperty("verification").GetProperty("vectors").GetInt32() == 65536,
        "run receipt binds exact run, RTL and exhaustive verifier");
    Require(payloadDoc.RootElement.GetProperty("schemaVersion").GetString() == "hwir/v0.1" &&
        payloadDoc.RootElement.GetProperty("topModule").GetString() == "get_low_u16",
        "prototype candidate payload is structurally compatible with loader HWIR import");
    Require(toolReceiptDoc.RootElement.GetProperty("qualification").GetString() == "CandidateOnly" &&
        toolReceiptDoc.RootElement.GetProperty("effectiveMode").GetString() == "Prototype" &&
        toolReceiptDoc.RootElement.GetProperty("outputSha256").GetString() == RtlSha,
        "ToolBridge Prototype emission receipt identity");
    Require(verificationDoc.RootElement.GetProperty("result").GetString() == "PASS-GETLOW-65536" &&
        verificationDoc.RootElement.GetProperty("candidateRtlSha256").GetString() == RtlSha,
        "independent verifier receipt identity");

    JsonElement sourceInputs = cscDoc.RootElement.GetProperty("sourceInputs");
    if (sourceInputs.ValueKind != JsonValueKind.Array || sourceInputs.GetArrayLength() != 9)
        throw new InvalidDataException("Fresh Csc capture must contain exactly nine retained source inputs.");
    List<CapturedInput> captured = new(sourceInputs.GetArrayLength());
    foreach (JsonElement row in sourceInputs.EnumerateArray())
    {
        string relative = CanonicalSourcePath(row.GetProperty("Path").GetString()!);
        long length = row.GetProperty("bytes").GetInt64();
        string expectedSha = row.GetProperty("Sha256").GetString()!;
        string sourcePath = Path.GetFullPath(Path.Combine(runRoot, "csc-inputs", relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsUnderRoot(Path.Combine(runRoot, "csc-inputs"), sourcePath))
            throw new InvalidDataException("Csc source path escapes its retained run root: " + relative);
        byte[] bytes = await ReadPinnedAsync(sourcePath, length, expectedSha);
        captured.Add(new(relative, bytes, expectedSha, relative.StartsWith("obj/", StringComparison.Ordinal)));
    }
    if (captured.Count(x => !x.IsGeneratedCompileRow) != 7 || captured.Count(x => x.IsGeneratedCompileRow) != 2)
        throw new InvalidDataException("Expected seven authored and two run-bound obj Compile rows.");
    return new(runManifest, cscCapture, handoff, s0Receipt, runEvidence, candidatePayload,
        toolBridgeReceipt, verificationReceipt, emitterProfile, verifierProfile, rtl, captured);
}

async Task PublishAsync(PackageInputs input, string outputRoot, CancellationToken cancellationToken,
    Func<CancellationToken, Task>? beforePointerCommit = null)
{
    cancellationToken.ThrowIfCancellationRequested();
    VerifyInputs(input);
    Directory.CreateDirectory(outputRoot);
    string bundleId = "r2-" + Guid.NewGuid().ToString("N")[..8];
    string artifactRelativeRoot = "artifacts/" + bundleId;
    string stageRoot = Path.Combine(outputRoot, "artifacts", ".stage-" + bundleId);
    string committedRoot = Path.Combine(outputRoot, artifactRelativeRoot.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(stageRoot);

    List<FileSpec> files = [];
    AddCore("r2-run-manifest", "run-manifest.json", input.RunManifest, "run-manifest");
    AddCore("r2-csc-input-capture", "csc-input-capture.json", input.CscCapture, "csc-input-capture");
    AddCore("r2-candidate-handoff", "candidate-handoff.json", input.CandidateHandoff, "candidate-handoff");
    AddCore("r2-s0-replay-receipt", "s0-replay-receipt.json", input.S0Receipt, "semantic-replay");
    AddCore("r2-run-evidence-receipt", "candidateonly-run-evidence.json", input.RunEvidenceReceipt, "run-evidence");
    AddCore(HwirId, "prototype-candidate-hwir.json", input.CandidatePayload, "prototype-candidate-hwir", "hardwareIr");
    AddCore("r2-toolbridge-receipt", "toolbridge-candidate-receipt.json", input.ToolBridgeReceipt, "toolbridge-emission-receipt");
    AddCore("r2-emitter-profile", "toolbridge-profile.json", input.EmitterProfile, "proposed-emitter-profile");
    AddCore("r2-verification-receipt", "rtl-verification-receipt.json", input.VerificationReceipt, "independent-rtl-verification");
    AddCore("r2-verifier-profile", "verification-profile.json", input.VerifierProfile, "proposed-verifier-profile");
    AddCore(RtlId, "candidate.sv", input.RtlBytes, "emitted-candidate-rtl", "systemVerilog", "text/x-systemverilog");

    string sourceRelativeRoot = artifactRelativeRoot + "/captured-sources";
    List<object> sourceIdentities = [];
    List<object> capturedPayloads = [];
    for (int i = 0; i < input.CapturedInputs.Count; i++)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CapturedInput item = input.CapturedInputs[i];
        string packagedSourcePath = item.IsGeneratedCompileRow
            ? "generated-" + i.ToString("D2") + ".cs"
            : item.RelativePath;
        string relativePath = sourceRelativeRoot + "/" + packagedSourcePath;
        string absolutePath = Path.GetFullPath(Path.Combine(outputRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsUnderRoot(outputRoot, absolutePath)) throw new InvalidDataException("Captured source path escapes bundle root.");
        string sourceId = "r2-source-" + i.ToString("D2") + "-" + SafeId(item.RelativePath);
        files.Add(new(sourceId, "candidateRunProvenance", relativePath, "text/x-csharp", item.Bytes,
            item.Sha256, item.IsGeneratedCompileRow ? "run-bound-generated-compile-row" : "authored-csc-source", item.RelativePath));
        sourceIdentities.Add(new { path = absolutePath, sha256 = item.Sha256, length = item.Bytes.Length, relativePath = item.RelativePath });
        capturedPayloads.Add(new { path = absolutePath, bytes = Convert.ToBase64String(item.Bytes) });
    }

    byte[] inventoryBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "studio.local-source-inventory/v1",
        disposition = "incomplete-unqualified",
        project = "emu8080.Core.csproj (exact current-run Csc source inputs; local CandidateOnly projection)",
        configuration = "Release/net11.0",
        semanticReportSha256 = CscCaptureSha,
        capturedSourceFiles = sourceIdentities,
        symbols = Array.Empty<object>()
    }, json);
    string inventorySha = Sha(inventoryBytes);
    byte[] capturedSourcesBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.captured-sources/v1",
        inventorySha256 = inventorySha,
        files = capturedPayloads
    }, json);
    files.Add(new(SourceInventoryId, "sourceInventory", artifactRelativeRoot + "/source-inventory.json", "application/json",
        inventoryBytes, inventorySha, "incomplete-unqualified-source-inventory", null));
    files.Add(new(CapturedSourcesId, "capturedSources", artifactRelativeRoot + "/captured-sources.json", "application/json",
        capturedSourcesBytes, Sha(capturedSourcesBytes), "captured-source-bytes", null));

    byte[] designSet = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.studio-candidate-design-set/v1",
        qualification = "CandidateOnly",
        runId = RunId,
        designSetId = "r2-getlow",
        selectedTopModule = "get_low_u16",
        topModuleSource = "prototype candidate payload hwir/v0.1; structural import only",
        modules = new[]
        {
            new
            {
                moduleId = "get_low_u16", top = true,
                prototypeCandidateHwir = new { artifactId = HwirId, byteLength = input.CandidatePayload.Length, sha256 = CandidatePayloadSha, semanticAdmission = "CandidateOnly" },
                canonicalHwir = new { status = "NotRun", artifactId = (string?)null, byteLength = (long?)null, sha256 = (string?)null },
                canonicalValidatorDigest = new { status = "NotEstablished", digest = (string?)null },
                previewArtifact = new { status = "NotPresent", artifactId = (string?)null, byteLength = (long?)null, sha256 = (string?)null },
                rtl = new { artifactId = RtlId, byteLength = input.RtlBytes.Length, sha256 = RtlSha, status = "CandidateOnly", mapping = "Unmapped" }
            }
        },
        sourceRevision = "NotEstablished",
        sourceToRtl = "Unmapped",
        producerAdmission = "NotEstablished"
    }, json);
    files.Add(new("r2-design-set", "candidateRunProvenance", artifactRelativeRoot + "/design-set.json", "application/json",
        designSet, Sha(designSet), "design-set-and-selected-top", null));

    foreach (FileSpec file in files)
    {
        string relativeToBundle = Path.GetRelativePath(artifactRelativeRoot.Replace('/', Path.DirectorySeparatorChar),
            file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        await WriteImmutableAsync(Path.Combine(stageRoot, relativeToBundle), file.Bytes, file.Sha256, cancellationToken);
    }

    byte[] transactionReceipt = BuildTransactionReceipt(input, inventoryBytes, capturedSourcesBytes, designSet, files);
    if (transactionReceipt.Length > MaximumReceiptBytes)
        throw new InvalidDataException("Studio CandidateOnly receipt exceeds 64 KiB.");
    string receiptRelative = artifactRelativeRoot + "/studio-candidate-bundle-receipt.json";
    files.Add(new(ReceiptId, "candidateRunProvenance", receiptRelative, "application/json",
        transactionReceipt, Sha(transactionReceipt), "studio-bundle-transaction-receipt", null));
    await WriteImmutableAsync(Path.Combine(stageRoot, "studio-candidate-bundle-receipt.json"), transactionReceipt,
        Sha(transactionReceipt), cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();

    Directory.CreateDirectory(Path.GetDirectoryName(committedRoot)!);
    Directory.Move(stageRoot, committedRoot);
    foreach (FileSpec file in files.Where(x => x.RelativePath.StartsWith(artifactRelativeRoot + "/", StringComparison.Ordinal)))
    {
        string finalPath = Path.Combine(outputRoot, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        byte[] actual = await File.ReadAllBytesAsync(finalPath, cancellationToken);
        if (actual.LongLength != file.Bytes.LongLength || Sha(actual) != file.Sha256)
            throw new InvalidDataException("Committed immutable artifact differs: " + file.Id);
    }
    if (beforePointerCommit is not null) await beforePointerCommit(cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();

    var manifest = new
    {
        schemaVersion = "cwstudio.project/v1",
        projectId = "intel8080-current-r2-candidate",
        title = "Intel 8080 GetLow current r2 — CandidateOnly / StructuralOnly",
        defaultGraphArtifactId = HwirId,
        artifacts = files.Select(file => new
        {
            id = file.Id, kind = file.Kind, relativePath = file.RelativePath, mediaType = file.MediaType,
            sha256 = file.Sha256, byteLength = file.Bytes.Length
        }).ToArray()
    };
    byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, json);
    string pointer = Path.Combine(outputRoot, "studio.project.json");
    string temporaryPointer = Path.Combine(outputRoot, ".studio.project.json." + Guid.NewGuid().ToString("N") + ".tmp");
    await WriteNewDurableAsync(temporaryPointer, manifestBytes, cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();
    File.Move(temporaryPointer, pointer, overwrite: true);

    void AddCore(string id, string name, byte[] bytes, string role, string kind = "candidateRunProvenance", string mediaType = "application/json")
    {
        string path = artifactRelativeRoot + "/" + name;
        files.Add(new(id, kind, path, mediaType, bytes, Sha(bytes), role, null));
    }
}

byte[] BuildTransactionReceipt(PackageInputs input, byte[] inventory, byte[] capturedSources,
    byte[] designSet, IReadOnlyList<FileSpec> files)
{
    var receipt = new
    {
        schema = TransactionReceiptSchema,
        qualification = "CandidateOnly",
        status = "CandidateOnly",
        transactionType = "Studio-owned structural-only CandidateOnly bundle receipt; not a Core producer/atomic receipt",
        commitProtocol = "write immutable artifact set and verify SHA/length, then atomically replace studio.project.json as last pointer",
        runId = RunId,
        producerIdentity = "CircuitWeave.Frontend.Roslyn/1.0.0.0",
        requestSha256 = "1f45d3c73c566ad3e9d5d70a139ab8a871fb4960a8718ab4ef200e8b2eee2aa5",
        cscCapture = new { byteLength = input.CscCapture.Length, sha256 = Sha(input.CscCapture) },
        candidateHandoff = new { byteLength = input.CandidateHandoff.Length, sha256 = Sha(input.CandidateHandoff) },
        runEvidenceReceipt = new { byteLength = input.RunEvidenceReceipt.Length, sha256 = Sha(input.RunEvidenceReceipt) },
        sourceRevision = "NotEstablished",
        sourceInventory = new { artifactId = SourceInventoryId, byteLength = inventory.Length, sha256 = Sha(inventory), disposition = "incomplete-unqualified" },
        capturedSources = new { artifactId = CapturedSourcesId, byteLength = capturedSources.Length, sha256 = Sha(capturedSources) },
        designSet = new
        {
            artifactId = "r2-design-set", byteLength = designSet.Length, sha256 = Sha(designSet),
            designSetId = "r2-getlow", selectedTopModule = "get_low_u16",
            candidateHwirPayload = new { artifactId = HwirId, byteLength = input.CandidatePayload.Length, sha256 = CandidatePayloadSha, schema = "hwir/v0.1", status = "CandidateOnly" },
            canonicalHwir = new { status = "NotRun", byteLength = (long?)null, sha256 = (string?)null },
            validatorDigest = new { status = "NotEstablished", digest = (string?)null },
            preview = new { status = "NotPresent", byteLength = (long?)null, sha256 = (string?)null },
            rtl = new { artifactId = RtlId, byteLength = input.RtlBytes.Length, sha256 = RtlSha, status = "CandidateOnly" }
        },
        requestedEffectiveCoreModePair = "NotEstablished",
        emitterStage = new { requestedMode = "Prototype", effectiveMode = "Prototype", profileStatus = "Proposed", profileSha256 = EmitterProfileSha, receiptSha256 = ToolBridgeReceiptSha },
        verifierStage = new { profileStatus = "Proposed", profileSha256 = VerifierProfileSha, receiptSha256 = VerificationReceiptSha },
        verification = new { result = "PASS-GETLOW-65536", vectors = 65536, qualification = "CandidateOnly", receiptSha256 = VerificationReceiptSha },
        sourceToRtl = "Unmapped",
        coreProducerReceipt = "EvidenceUnavailable",
        coreAtomicReceipt = "EvidenceUnavailable",
        producerAdmission = "NotEstablished",
        sdkClosureComplete = false,
        generatorCallbacks = "NotEstablished",
        acceptedZeroOutput = "NotEstablished",
        studioLoader = "StructuralOnly/CandidateOnly",
        nativeGuiGate = "NotRun",
        files = files.Select(file => new { artifactId = file.Id, kind = file.Kind, relativePath = file.RelativePath, role = file.Role, byteLength = file.Bytes.Length, sha256 = file.Sha256 }).ToArray(),
        limits = new[]
        {
            "The loader imported the hwir/v0.1 prototype payload structurally; canonical HWIR validation was not run and no canonical HWIR bytes or validator digest are present.",
            "The Studio RTL preview is an ephemeral view of the manifest-pinned RTL; no separate preview artifact or preview SHA is published.",
            "The source inventory includes nine exact Csc Compile rows; two obj rows are run-bound only and do not claim accepted generator output.",
            "The ToolBridge Prototype mode pair applies only to the emitter stage; the Core request mode pair remains NotEstablished.",
            "No Core producer admission, Core atomic publication, source-to-RTL lineage, source revision, or qualification is claimed."
        }
    };
    _ = files;
    return JsonSerializer.SerializeToUtf8Bytes(receipt, json);
}

async Task<StudioWorkspaceSession> OpenRequiredAsync(string root)
{
    StudioLoadResult<StudioWorkspaceSession> result = await new StudioWorkspaceLoader()
        .OpenAsync(Path.Combine(root, "studio.project.json"));
    if (!result.Success || result.Value is null)
        throw new InvalidDataException("StudioWorkspaceLoader refused fresh r2 CandidateOnly bundle: " + result.Error);
    return result.Value;
}

void ValidateLoadedSession(StudioWorkspaceSession session, PackageInputs input)
{
    Require(session.Graph.TopModuleId == "module:get_low_u16", "ordinary loader selected exact get_low_u16 graph top");
    Require(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "loader kept graph trust StructuralOnly");
    Require(session.SourceInventory?.CapturedSourceFiles?.Count == 9 && session.CapturedSourceTexts?.Count == 9,
        "all nine exact Csc source rows are present in local unqualified inventory");
    Require(session.RtlPreviews?.SingleOrDefault(x => x.ArtifactId == RtlId)?.Sha256 == RtlSha,
        "ephemeral RTL preview reads the pinned 263-byte RTL artifact");
    Require(session.CSharpHlsProducerReceipt is null && session.CSharpHlsDesignIndex is null,
        "no Core producer receipt or design index was represented as accepted");
    Require(input.CandidatePayload.Length == 5010 && input.RtlBytes.Length == 263,
        "candidate payload and RTL lengths are distinct and pinned");
}

void CheckTransactionReceipt(string root, PackageInputs input)
{
    using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "studio.project.json")));
    JsonElement receiptPin = manifest.RootElement.GetProperty("artifacts").EnumerateArray()
        .Single(x => x.GetProperty("id").GetString() == ReceiptId);
    string receiptPath = Path.Combine(root, receiptPin.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar));
    byte[] bytes = File.ReadAllBytes(receiptPath);
    Require(bytes.Length <= MaximumReceiptBytes && bytes.Length == receiptPin.GetProperty("byteLength").GetInt32(), "bounded transaction receipt size");
    Require(Sha(bytes) == receiptPin.GetProperty("sha256").GetString(), "manifest pins exact transaction receipt bytes");
    using JsonDocument receipt = JsonDocument.Parse(bytes);
    JsonElement value = receipt.RootElement;
    Require(value.GetProperty("qualification").GetString() == "CandidateOnly" &&
        value.GetProperty("sourceToRtl").GetString() == "Unmapped" &&
        value.GetProperty("designSet").GetProperty("canonicalHwir").GetProperty("status").GetString() == "NotRun" &&
        value.GetProperty("designSet").GetProperty("preview").GetProperty("status").GetString() == "NotPresent",
        "receipt keeps canonical HWIR/preview absent and lineage unmapped");
    Require(value.GetProperty("requestedEffectiveCoreModePair").GetString() == "NotEstablished" &&
        value.GetProperty("emitterStage").GetProperty("effectiveMode").GetString() == "Prototype" &&
        value.GetProperty("coreProducerReceipt").GetString() == "EvidenceUnavailable" &&
        value.GetProperty("coreAtomicReceipt").GetString() == "EvidenceUnavailable",
        "stage mode is separate from Core request and Core receipt claims");
    _ = input;
}

async Task RefuseMutationWithoutPointerChangeAsync(PackageInputs changed, string root, byte[] pointer,
    string pointerSha, string label)
{
    try
    {
        await PublishAsync(changed, root, CancellationToken.None);
        throw new InvalidOperationException("Mutated " + label + " unexpectedly reached pointer commit.");
    }
    catch (InvalidDataException ex) when (ex.Message.Contains(label, StringComparison.OrdinalIgnoreCase)) { }
    RequirePointerUnchanged(root, pointer, pointerSha, label + " mutation refusal");
    _ = await OpenRequiredAsync(root);
}

async Task RefuseTamperedPublishedArtifactAsync(string sampleRoot, string testRoot, string artifactId, string expectedSha)
{
    string corruptRoot = Path.Combine(testRoot, "corrupt-" + SafeId(artifactId));
    await CopyDirectoryAsync(sampleRoot, corruptRoot);
    using JsonDocument manifest = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(corruptRoot, "studio.project.json")));
    JsonElement pin = manifest.RootElement.GetProperty("artifacts").EnumerateArray()
        .Single(x => x.GetProperty("id").GetString() == artifactId);
    string relative = pin.GetProperty("relativePath").GetString()!;
    string artifactPath = Path.Combine(corruptRoot, relative.Replace('/', Path.DirectorySeparatorChar));
    byte[] bytes = await File.ReadAllBytesAsync(artifactPath);
    Require(Sha(bytes) == expectedSha && bytes.Length > 0, "pre-mutation bytes match current manifest pin: " + artifactId);
    bytes[0] ^= 0x01;
    await File.WriteAllBytesAsync(artifactPath, bytes);
    StudioLoadResult<StudioWorkspaceSession> refused = await new StudioWorkspaceLoader()
        .OpenAsync(Path.Combine(corruptRoot, "studio.project.json"));
    Require(!refused.Success && refused.Value is null, "ordinary loader refuses corrupted published " + artifactId);
}

void VerifyInputs(PackageInputs input)
{
    Check(input.RunManifest, RunManifestSha, "run manifest");
    Check(input.CscCapture, CscCaptureSha, "Csc capture");
    Check(input.CandidateHandoff, CandidateHandoffSha, "candidate handoff");
    Check(input.CandidatePayload, CandidatePayloadSha, "candidate HWIR payload");
    Check(input.RunEvidenceReceipt, RunEvidenceSha, "run evidence receipt");
    Check(input.ToolBridgeReceipt, ToolBridgeReceiptSha, "ToolBridge receipt");
    Check(input.RtlBytes, RtlSha, "RTL");
    Check(input.VerificationReceipt, VerificationReceiptSha, "verification receipt");
    Check(input.EmitterProfile, EmitterProfileSha, "emitter profile");
    Check(input.VerifierProfile, VerifierProfileSha, "verifier profile");
    foreach (CapturedInput source in input.CapturedInputs)
        Check(source.Bytes, source.Sha256, "source " + source.RelativePath);
    void Check(byte[] bytes, string sha, string label)
    {
        if (Sha(bytes) != sha) throw new InvalidDataException("Candidate input pin mismatch: " + label);
    }
}

async Task<byte[]> ReadPinnedAsync(string path, long expectedLength, string expectedSha)
{
    FileInfo info = new(path);
    if (!info.Exists || info.Length != expectedLength) throw new InvalidDataException("Exact artifact length mismatch: " + path);
    byte[] bytes = await File.ReadAllBytesAsync(path);
    if (bytes.LongLength != expectedLength || Sha(bytes) != expectedSha)
        throw new InvalidDataException("Exact artifact SHA-256 mismatch: " + path);
    return bytes;
}

async Task WriteImmutableAsync(string path, byte[] bytes, string sha, CancellationToken token)
{
    token.ThrowIfCancellationRequested();
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    if (File.Exists(path)) throw new IOException("Refusing to overwrite immutable Studio artifact: " + path);
    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    await WriteNewDurableAsync(temp, bytes, token);
    token.ThrowIfCancellationRequested();
    if (Sha(await File.ReadAllBytesAsync(temp, token)) != sha) throw new InvalidDataException("Staged artifact hash mismatch: " + path);
    File.Move(temp, path);
}

async Task WriteNewDurableAsync(string path, byte[] bytes, CancellationToken token)
{
    await using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
    await stream.WriteAsync(bytes, token);
    await stream.FlushAsync(token);
    stream.Flush(flushToDisk: true);
}

async Task CopyDirectoryAsync(string source, string destination)
{
    Directory.CreateDirectory(destination);
    foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
    {
        string relative = Path.GetRelativePath(source, file);
        string target = Path.Combine(destination, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        await using FileStream input = File.OpenRead(file);
        await using FileStream output = new(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await input.CopyToAsync(output);
    }
}

void RequirePointerUnchanged(string root, byte[] expected, string expectedSha, string label)
{
    byte[] current = File.ReadAllBytes(Path.Combine(root, "studio.project.json"));
    Require(current.AsSpan().SequenceEqual(expected) && Sha(current) == expectedSha, "last-good manifest retained after " + label);
}

string CanonicalSourcePath(string value)
{
    string path = value.Replace('\\', '/');
    if (path.Length is < 1 or > 4096 || path.StartsWith('/') || path.Contains(':') ||
        path.Split('/').Any(part => part is "" or "." or ".."))
        throw new InvalidDataException("Unsafe Csc source path.");
    return path;
}

bool IsUnderRoot(string root, string path) =>
    Path.GetFullPath(path).StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase);
string SafeId(string value) => string.Concat(value.Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '-'));
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void Require(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("Check failed: " + label);
}

sealed record CapturedInput(string RelativePath, byte[] Bytes, string Sha256, bool IsGeneratedCompileRow);
sealed record FileSpec(string Id, string Kind, string RelativePath, string MediaType, byte[] Bytes,
    string Sha256, string Role, string? SourceRelativePath);
sealed record PackageInputs(byte[] RunManifest, byte[] CscCapture, byte[] CandidateHandoff,
    byte[] S0Receipt, byte[] RunEvidenceReceipt, byte[] CandidatePayload, byte[] ToolBridgeReceipt,
    byte[] VerificationReceipt, byte[] EmitterProfile, byte[] VerifierProfile,
    byte[] RtlBytes, IReadOnlyList<CapturedInput> CapturedInputs);
