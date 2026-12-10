using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

const string RunId = "20261210T104320612Z-11974b5b76ed4eefb81b54796458deaa";
const string RunManifestSha = "1276613419453b3a240368df37069bd358830db40f930d6926eed0e63bde8948";
const string CscCaptureSha = "94e2106fdff7ae271b52592a53f2101712ca526cafda06c18daa009272398495";
const string CandidateHandoffSha = "897ccab42752744bd9e9658c56fe1fd932892156bd4a1696f0275b82831ecc24";
const string CanonicalHwirSha = "86110730784f46f4cfda973748cd271ae402354537d67692ac791c61c86f79a2";
const string RtlSha = "4635cff87aec65ea443f1de6bb5561ec3dc9b8f30669cc293e837c8d302b193c";
const string VerificationJoinSha = "4c56b7c82f6a055a533cddb814e873d3f4752cf8855aaf0e42fb7728cee3089a";
const string TransactionReceiptSchema = "circuitweave.studio-candidate-bundle-transaction/v1";
const int MaximumReceiptBytes = 64 * 1024;
const string SourceInventoryId = "r6-source-inventory";
const string CapturedSourcesId = "r6-captured-sources";
const string HwirId = "r6-source-bound-hwir";
const string RtlId = "r6-candidate-rtl";

var options = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    WriteIndented = true
};

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: CircuitWeave.Studio.Intel8080R6Candidate.Smoke <Core repository> <Studio repository>");
    return 2;
}

string coreRoot = Path.GetFullPath(args[0]);
string studioRoot = Path.GetFullPath(args[1]);
string sampleRoot = Path.Combine(studioRoot, "samples", "HybridCPU", "Intel8080-r6-candidate");
string coreRun = Path.Combine(coreRoot, "artifacts", "csharp-hls", "runs", RunId);
string verificationRoot = Path.Combine(coreRoot, "artifacts", "csharp-hls", "capture-verifications", RunId);
string r6Root = Path.Combine(verificationRoot, "current-tree-r6-replay");
string rtlRoot = Path.Combine(r6Root, "rtl-emission-r6-r2");
string s0Root = Path.Combine(verificationRoot, "current-tree-s0-replay-20261210-r1");

try
{
    PackageInputs input = await ReadInputsAsync(coreRoot, coreRun, verificationRoot, r6Root, rtlRoot, s0Root);
    await PublishAsync(input, sampleRoot, CancellationToken.None);
    StudioWorkspaceSession session = await OpenRequiredAsync(sampleRoot);
    ValidateLoadedSession(session, input);
    CheckTransactionReceipt(sampleRoot, input);

    string testRoot = Path.Combine(studioRoot, "TempEnv", "studio-r6-candidate-loader-smoke-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(testRoot);
    string lastGoodRoot = Path.Combine(testRoot, "last-good");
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
    RequirePointerUnchanged(lastGoodRoot, priorPointer, priorPointerSha, "cancellation");
    _ = await OpenRequiredAsync(lastGoodRoot);

    byte[] mutatedRtl = input.RtlBytes.ToArray();
    mutatedRtl[0] ^= 0x01;
    try
    {
        await PublishAsync(input with { RtlBytes = mutatedRtl }, lastGoodRoot, CancellationToken.None);
        throw new InvalidOperationException("Mutated RTL unexpectedly reached pointer commit.");
    }
    catch (InvalidDataException ex) when (ex.Message.Contains("RTL", StringComparison.Ordinal)) { }
    RequirePointerUnchanged(lastGoodRoot, priorPointer, priorPointerSha, "RTL mutation refusal");
    _ = await OpenRequiredAsync(lastGoodRoot);

    string corruptRoot = Path.Combine(testRoot, "corrupt-copy");
    await CopyDirectoryAsync(sampleRoot, corruptRoot);
    JsonDocument corruptManifest = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(corruptRoot, "studio.project.json")));
    string rtlRelativePath = corruptManifest.RootElement.GetProperty("artifacts").EnumerateArray()
        .Single(x => x.GetProperty("id").GetString() == RtlId).GetProperty("relativePath").GetString()!;
    using (corruptManifest)
    {
        string corruptRtlPath = Path.Combine(corruptRoot, rtlRelativePath.Replace('/', Path.DirectorySeparatorChar));
        byte[] corruptRtl = await File.ReadAllBytesAsync(corruptRtlPath);
        corruptRtl[0] ^= 0x01;
        await File.WriteAllBytesAsync(corruptRtlPath, corruptRtl);
        StudioLoadResult<StudioWorkspaceSession> refused = await new StudioWorkspaceLoader()
            .OpenAsync(Path.Combine(corruptRoot, "studio.project.json"));
        if (refused.Success || refused.Error is null)
            throw new InvalidOperationException("Ordinary loader did not refuse mutated exact r6 RTL bytes: " + refused.Error);
    }

    Console.WriteLine("PASS r6 candidate bundle opened through StudioWorkspaceLoader; graph top=get_low_u16, captured Csc inputs=9, RTL preview pinned.");
    Console.WriteLine("PASS pointer-last publication; cancellation and mutated RTL preserved the prior manifest and readable last-good workspace.");
    Console.WriteLine("PASS corrupted published RTL was refused by the ordinary loader; Core producer receipt/admission was not claimed.");
    Console.WriteLine($"RUN={RunId} HWIR={CanonicalHwirSha} RTL={RtlSha} VERIFICATION={VerificationJoinSha}");
    Console.WriteLine($"MANIFEST={Path.Combine(sampleRoot, "studio.project.json")}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    return 1;
}

static async Task<PackageInputs> ReadInputsAsync(string coreRoot, string coreRun, string verificationRoot,
    string r6Root, string rtlRoot, string s0Root)
{
    _ = coreRoot;
    byte[] runManifest = await ReadPinnedAsync(Path.Combine(coreRun, "run-manifest.json"), RunManifestSha);
    byte[] cscCapture = await ReadPinnedAsync(Path.Combine(coreRun, "csc-inputs", "csc-input-capture.json"), CscCaptureSha);
    byte[] handoff = await ReadPinnedAsync(Path.Combine(coreRun, "candidate-handoff.json"), CandidateHandoffSha);
    byte[] s0Receipt = await ReadPinnedAsync(Path.Combine(s0Root, "verification-receipt.json"),
        "ce56a5db7d00e907fa5e7f5c707bc69ee0c53e927c61986394a68fd930071b7b");
    byte[] sourceBoundReceipt = await ReadPinnedAsync(Path.Combine(r6Root, "source-bound-canonical-r6-receipt.json"),
        "13569ac9d9f43f6ff5078abc606cf93a2ffb8703eb17451aa849c3e68f844b99");
    byte[] canonicalHwir = await ReadPinnedAsync(Path.Combine(r6Root, "GetLow.source-bound.canonical.hwir.json"), CanonicalHwirSha);
    byte[] emissionReceipt = await ReadPinnedAsync(Path.Combine(rtlRoot, "source-bound-canonical-r6-emission-receipt.json"),
        "a0c51012c58b5d0a86d5ee2f237a31a8e95e36e8a15e977e747cf9f4f154d24a");
    byte[] toolBridgeReceipt = await ReadPinnedAsync(Path.Combine(rtlRoot, "toolbridge-receipt.json"),
        "30ff67a02b62dd1da58057eb43ce629a09f47965895fae2befdb4abe58b3c300");
    byte[] rtl = await ReadPinnedAsync(Path.Combine(rtlRoot, "candidate.sv"), RtlSha);
    byte[] verificationReceipt = await ReadPinnedAsync(Path.Combine(rtlRoot, "verification", "verification", "verification-receipt.json"),
        "2223201501aaa27c1a4aa3b322ba2ed7c181bd01df41ab9cc7070b3768707159");
    byte[] verificationJoin = await ReadPinnedAsync(Path.Combine(rtlRoot, "verification", "verification", "independent-verification-join.json"), VerificationJoinSha);
    byte[] verifierProfile = await ReadPinnedAsync(Path.Combine(r6Root, "rtl-verifier-profile-r6.json"),
        "fc45dcc7af3736e8af08fcab9e5e4184ebc6899fd276b993465105e825ab3089");
    byte[] emitterProfile = await ReadPinnedAsync(Path.Combine(r6Root, "toolbridge-profile-r6.json"),
        "baaf3eeda25f6b8cb142d19b427d0ed7229af060e16a2252015f03e1a559fe1f");

    using JsonDocument manifestDoc = JsonDocument.Parse(runManifest);
    using JsonDocument cscDoc = JsonDocument.Parse(cscCapture);
    using JsonDocument handoffDoc = JsonDocument.Parse(handoff);
    using JsonDocument s0Doc = JsonDocument.Parse(s0Receipt);
    using JsonDocument sourceBoundDoc = JsonDocument.Parse(sourceBoundReceipt);
    using JsonDocument emissionDoc = JsonDocument.Parse(emissionReceipt);
    using JsonDocument toolReceiptDoc = JsonDocument.Parse(toolBridgeReceipt);
    using JsonDocument verificationDoc = JsonDocument.Parse(verificationReceipt);
    using JsonDocument joinDoc = JsonDocument.Parse(verificationJoin);
    Require(manifestDoc.RootElement.GetProperty("runId").GetString() == RunId, "run manifest identity");
    Require(handoffDoc.RootElement.GetProperty("status").GetString() == "CandidateOnly", "CandidateOnly handoff");
    Require(s0Doc.RootElement.GetProperty("status").GetString() == "CandidateOnly" &&
        s0Doc.RootElement.GetProperty("rtl").GetString() == "NotRun", "S0 scope remains CandidateOnly / RTL NotRun");
    Require(sourceBoundDoc.RootElement.GetProperty("qualification").GetString() == "CandidateOnly" &&
        sourceBoundDoc.RootElement.GetProperty("sourceToRtl").GetString() == "Unmapped" &&
        sourceBoundDoc.RootElement.GetProperty("sourceOriginRows").GetProperty("sourceRevisionDisposition").GetString() == "NotEstablished",
        "source-bound receipt limitations");
    Require(emissionDoc.RootElement.GetProperty("qualification").GetString() == "CandidateOnly" &&
        emissionDoc.RootElement.GetProperty("rtl").GetProperty("sha256").GetString() == RtlSha &&
        emissionDoc.RootElement.GetProperty("toolBridge").GetProperty("profileStatus").GetString() == "Proposed", "r6 emission identity and profile status");
    Require(toolReceiptDoc.RootElement.GetProperty("Qualification").GetString() == "CandidateOnly" &&
        toolReceiptDoc.RootElement.GetProperty("EffectiveMode").GetString() == "Prototype" &&
        toolReceiptDoc.RootElement.GetProperty("OutputSha256").GetString() == RtlSha, "ToolBridge receipt identity");
    Require(verificationDoc.RootElement.GetProperty("result").GetString() == "PASS-GETLOW-65536" &&
        verificationDoc.RootElement.GetProperty("candidateRtlSha256").GetString() == RtlSha, "r6 verifier receipt identity");
    Require(joinDoc.RootElement.GetProperty("verification").GetProperty("result").GetString() == "PASS-GETLOW-65536" &&
        joinDoc.RootElement.GetProperty("verification").GetProperty("mutation").GetString()!.Contains("refused", StringComparison.Ordinal), "r6 verifier join and mutation refusal");

    JsonElement sourceInputs = cscDoc.RootElement.GetProperty("sourceInputs");
    if (sourceInputs.ValueKind != JsonValueKind.Array || sourceInputs.GetArrayLength() != 9)
        throw new InvalidDataException("Fresh Csc input capture must contain exactly nine retained source inputs.");
    List<CapturedInput> captured = new(sourceInputs.GetArrayLength());
    foreach (JsonElement row in sourceInputs.EnumerateArray())
    {
        string relative = CanonicalSourcePath(row.GetProperty("Path").GetString()!);
        int length = row.GetProperty("bytes").GetInt32();
        string expectedSha = row.GetProperty("Sha256").GetString()!;
        byte[] bytes = await ReadPinnedAsync(Path.Combine(coreRun, "csc-inputs", relative), expectedSha);
        if (bytes.Length != length) throw new InvalidDataException("Captured Csc source length differs from its manifest: " + relative);
        captured.Add(new(relative, bytes, expectedSha));
    }
    if (captured.Count(x => !x.RelativePath.StartsWith("obj/", StringComparison.Ordinal)) != 7 ||
        captured.Count(x => x.RelativePath.StartsWith("obj/", StringComparison.Ordinal)) != 2)
        throw new InvalidDataException("The nine captured source inputs do not contain the expected seven authored and two build-generated compile inputs.");

    return new(runManifest, cscCapture, handoff, s0Receipt, sourceBoundReceipt, canonicalHwir, emissionReceipt,
        toolBridgeReceipt, rtl, verificationReceipt, verificationJoin, emitterProfile, verifierProfile, captured);
}

async Task PublishAsync(PackageInputs input, string outputRoot, CancellationToken cancellationToken,
    Func<CancellationToken, Task>? beforePointerCommit = null)
{
    cancellationToken.ThrowIfCancellationRequested();
    VerifyPackageInputs(input);
    Directory.CreateDirectory(outputRoot);
    string bundleId = "r6-" + RunId + "-" + Guid.NewGuid().ToString("N");
    string artifactRelativeRoot = "artifacts/" + bundleId;
    string stageRoot = Path.Combine(outputRoot, "artifacts", ".stage-" + bundleId);
    string committedArtifactRoot = Path.Combine(outputRoot, artifactRelativeRoot.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(stageRoot);

    var fileSpecs = new List<FileSpec>();
    AddCore("r6-run-manifest", "run-manifest.json", "application/json", input.RunManifest);
    AddCore("r6-csc-input-capture", "csc-input-capture.json", "application/json", input.CscCapture);
    AddCore("r6-candidate-handoff", "candidate-handoff.json", "application/json", input.CandidateHandoff);
    AddCore("r6-s0-replay-receipt", "s0-replay-receipt.json", "application/json", input.S0Receipt);
    AddCore("r6-source-bound-hwir-receipt", "source-bound-hwir-receipt.json", "application/json", input.SourceBoundReceipt);
    AddCore("r6-source-bound-hwir", "source-bound-hwir.json", "application/json", input.CanonicalHwir, HwirId, "hardwareIr", "application/json");
    AddCore("r6-emission-receipt", "source-bound-emission-receipt.json", "application/json", input.EmissionReceipt);
    AddCore("r6-toolbridge-receipt", "toolbridge-receipt.json", "application/json", input.ToolBridgeReceipt);
    AddCore("r6-emitter-profile", "emitter-profile.json", "application/json", input.EmitterProfile);
    AddCore("r6-verifier-profile", "verifier-profile.json", "application/json", input.VerifierProfile);
    AddCore("r6-rtl-verification-receipt", "rtl-verification-receipt.json", "application/json", input.VerificationReceipt);
    AddCore("r6-rtl-verification-join", "rtl-verification-join.json", "application/json", input.VerificationJoin);
    AddCore("r6-candidate-rtl", "candidate.sv", "text/x-systemverilog", input.RtlBytes, RtlId, "systemVerilog", "text/x-systemverilog");

    string sourceRelativeRoot = artifactRelativeRoot + "/captured-sources";
    List<object> sourceIdentities = [];
    List<object> capturedPayloads = [];
    for (int i = 0; i < input.CapturedInputs.Count; i++)
    {
        CapturedInput item = input.CapturedInputs[i];
        string relativePath = sourceRelativeRoot + "/" + item.RelativePath;
        string absolutePath = Path.GetFullPath(Path.Combine(outputRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!IsUnderRoot(outputRoot, absolutePath)) throw new InvalidDataException("Captured source path escapes the Studio bundle root.");
        string sourceId = "r6-source-" + i.ToString("D2") + "-" + SafeId(item.RelativePath);
        fileSpecs.Add(new(sourceId, "candidateRunProvenance", relativePath, "text/x-csharp", item.Bytes, item.Sha256,
            "captured-source-file", item.RelativePath));
        sourceIdentities.Add(new { path = absolutePath, sha256 = item.Sha256, length = item.Bytes.Length, relativePath = item.RelativePath });
        capturedPayloads.Add(new { path = absolutePath, bytes = Convert.ToBase64String(item.Bytes) });
    }

    byte[] inventoryBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "studio.local-source-inventory/v1",
        disposition = "incomplete-unqualified",
        project = "emu8080.Core.csproj (captured Csc inputs; local CandidateOnly projection)",
        configuration = "Release/net11.0",
        semanticReportSha256 = CscCaptureSha,
        capturedSourceFiles = sourceIdentities,
        symbols = Array.Empty<object>()
    }, options);
    string inventorySha = Sha(inventoryBytes);
    byte[] capturedSourcesBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.captured-sources/v1",
        inventorySha256 = inventorySha,
        files = capturedPayloads
    }, options);
    fileSpecs.Add(new(SourceInventoryId, "sourceInventory", artifactRelativeRoot + "/source-inventory.json", "application/json",
        inventoryBytes, inventorySha, "source-inventory", null));
    fileSpecs.Add(new(CapturedSourcesId, "capturedSources", artifactRelativeRoot + "/captured-sources.json", "application/json",
        capturedSourcesBytes, Sha(capturedSourcesBytes), "captured-sources", null));

    byte[] designSetBytes = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.studio-candidate-design-set/v1",
        qualification = "CandidateOnly",
        runId = RunId,
        designSetId = "r6-getlow",
        selectedTopModule = "get_low_u16",
        topModuleSource = "source-bound canonical HWIR topModule",
        modules = new[]
        {
            new
            {
                moduleId = "get_low_u16", top = true,
                hwir = new { artifactId = HwirId, sha256 = CanonicalHwirSha },
                rtl = new { artifactId = RtlId, sha256 = RtlSha, status = "CandidateOnly", mapping = "Unmapped" }
            }
        },
        sourceRevision = "NotEstablished",
        producerAdmission = "NotEstablished"
    }, options);
    fileSpecs.Add(new("r6-design-set", "candidateRunProvenance", artifactRelativeRoot + "/design-set.json", "application/json",
        designSetBytes, Sha(designSetBytes), "design-set", null));

    foreach (FileSpec spec in fileSpecs.Where(x => x.RelativePath.StartsWith(artifactRelativeRoot + "/", StringComparison.Ordinal)))
    {
        string path = Path.Combine(stageRoot, Path.GetRelativePath(Path.Combine(outputRoot, artifactRelativeRoot.Replace('/', Path.DirectorySeparatorChar)),
            Path.Combine(outputRoot, spec.RelativePath.Replace('/', Path.DirectorySeparatorChar))));
        await WriteImmutableAsync(path, spec.Bytes, spec.Sha256, cancellationToken);
    }

    byte[] transactionReceipt = BuildTransactionReceipt(input, inventoryBytes, capturedSourcesBytes, designSetBytes, fileSpecs);
    if (transactionReceipt.Length > MaximumReceiptBytes)
        throw new InvalidDataException("Studio candidate bundle transaction receipt exceeds 64 KiB.");
    string receiptRelative = artifactRelativeRoot + "/studio-candidate-bundle-receipt.json";
    fileSpecs.Add(new("r6-studio-candidate-bundle-receipt", "candidateRunProvenance", receiptRelative,
        "application/json", transactionReceipt, Sha(transactionReceipt), "studio-bundle-transaction-receipt", null));
    await WriteImmutableAsync(Path.Combine(stageRoot, "studio-candidate-bundle-receipt.json"), transactionReceipt,
        Sha(transactionReceipt), cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();

    Directory.CreateDirectory(Path.GetDirectoryName(committedArtifactRoot)!);
    Directory.Move(stageRoot, committedArtifactRoot);
    foreach (FileSpec spec in fileSpecs.Where(x => x.RelativePath.StartsWith(artifactRelativeRoot + "/", StringComparison.Ordinal)))
    {
        string finalPath = Path.Combine(outputRoot, spec.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(finalPath) || new FileInfo(finalPath).Length != spec.Bytes.Length || Sha(await File.ReadAllBytesAsync(finalPath, cancellationToken)) != spec.Sha256)
            throw new InvalidDataException("Committed candidate artifact differs from its staged bytes: " + spec.Id);
    }
    if (beforePointerCommit is not null) await beforePointerCommit(cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();

    var manifest = new
    {
        schemaVersion = "cwstudio.project/v1",
        projectId = "intel8080-r6-candidate",
        title = "Intel 8080 GetLow r6 — CandidateOnly",
        defaultGraphArtifactId = HwirId,
        artifacts = fileSpecs.Select(spec => new
        {
            id = spec.Id,
            kind = spec.Kind,
            relativePath = spec.RelativePath,
            mediaType = spec.MediaType,
            sha256 = spec.Sha256,
            byteLength = spec.Bytes.Length
        }).ToArray()
    };
    byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, options);
    string pointer = Path.Combine(outputRoot, "studio.project.json");
    string temporaryPointer = Path.Combine(outputRoot, ".studio.project.json." + Guid.NewGuid().ToString("N") + ".tmp");
    await File.WriteAllBytesAsync(temporaryPointer, manifestBytes, cancellationToken);
    cancellationToken.ThrowIfCancellationRequested();
    File.Move(temporaryPointer, pointer, overwrite: true);

    void AddCore(string id, string name, string mediaType, byte[] bytes,
        string? explicitId = null, string? kind = null, string? explicitMediaType = null)
    {
        string actualId = explicitId ?? id;
        string actualKind = kind ?? "candidateRunProvenance";
        string actualPath = artifactRelativeRoot + "/" + name;
        fileSpecs.Add(new(actualId, actualKind, actualPath, explicitMediaType ?? mediaType, bytes, Sha(bytes), id, null));
    }
}

byte[] BuildTransactionReceipt(PackageInputs input, byte[] inventory, byte[] capturedSources,
    byte[] designSet, IReadOnlyList<FileSpec> files)
{
    var pinnedFiles = files.Select(file => new
    {
        artifactId = file.Id,
        kind = file.Kind,
        relativePath = file.RelativePath,
        role = file.Role,
        sha256 = file.Sha256,
        byteLength = file.Bytes.Length
    }).ToArray();
    var receipt = new
    {
        schema = TransactionReceiptSchema,
        qualification = "CandidateOnly",
        status = "CandidateOnly",
        transactionType = "Studio-owned bundle integrity receipt; not a Core producer receipt",
        commitProtocol = "write immutable artifact set, then atomically replace studio.project.json as the last publication pointer",
        runId = RunId,
        requestSha256 = "1f45d3c73c566ad3e9d5d70a139ab8a871fb4960a8718ab4ef200e8b2eee2aa5",
        cscCaptureSha256 = CscCaptureSha,
        candidateHandoffSha256 = CandidateHandoffSha,
        sourceSnapshotSha256 = "66988f2a678119c513af14c995aa9c569d77fc5916e46e06c0eaba0a08400805",
        sourceRevision = "NotEstablished",
        requestedMode = "Prototype",
        effectiveMode = "Prototype",
        modeBindingToPreObservationRequest = "NotEstablished",
        producerAdmission = "NotEstablished",
        coreProducerReceipt = "EvidenceUnavailable",
        coreAtomicReceipt = "EvidenceUnavailable",
        sourceInventory = new { artifactId = SourceInventoryId, byteLength = inventory.Length, sha256 = Sha(inventory) },
        capturedSources = new { artifactId = CapturedSourcesId, byteLength = capturedSources.Length, sha256 = Sha(capturedSources) },
        designSet = new
        {
            artifactId = "r6-design-set", byteLength = designSet.Length, sha256 = Sha(designSet),
            designSetId = "r6-getlow", selectedTopModule = "get_low_u16",
            hwir = new { artifactId = HwirId, byteLength = input.CanonicalHwir.Length, canonicalSha256 = CanonicalHwirSha,
                candidateDesignDigest = "2584efebd7b1bc5143b2bfdbbde2904b24bb78a65a79f0189e0c3349148391a4",
                canonicalValidatorDigest = "098081c77a559e36a8d89b0e5ddea4a37e0a7b13410f0535efcbe78ec0876384" },
            rtl = new { artifactId = RtlId, byteLength = input.RtlBytes.Length, sha256 = RtlSha, status = "CandidateOnly",
                emitterProfileStatus = "Proposed", verifierProfileStatus = "Proposed" }
        },
        sourceToRtl = "Unmapped",
        independentVerification = new { result = "PASS-GETLOW-65536", vectors = 65536, qualification = "CandidateOnly" },
        sdkClosureComplete = false,
        generatorCallbacks = "NotEstablished",
        acceptedZeroOutput = "NotEstablished",
        publicationAndLoaderStatusBeforeThisStudioSmoke = "NotEstablished",
        files = pinnedFiles,
        limits = new[]
        {
            "This receipt binds bytes assembled into a Studio CandidateOnly workspace; it does not attest Core producer admission or a Core atomic receipt.",
            "The HLS producer receipt reader is not invoked or represented as accepted.",
            "SourceRevision remains NotEstablished; Source-to-RTL remains Unmapped.",
            "Prototype mode in the ToolBridge receipt does not establish a pre-observation Core request mode envelope."
        }
    };
    return JsonSerializer.SerializeToUtf8Bytes(receipt, new JsonSerializerOptions { WriteIndented = true });
}

static async Task<StudioWorkspaceSession> OpenRequiredAsync(string root)
{
    StudioLoadResult<StudioWorkspaceSession> result = await new StudioWorkspaceLoader()
        .OpenAsync(Path.Combine(root, "studio.project.json"));
    if (!result.Success || result.Value is null)
        throw new InvalidDataException("StudioWorkspaceLoader refused the r6 CandidateOnly bundle: " + result.Error);
    return result.Value;
}

static void ValidateLoadedSession(StudioWorkspaceSession session, PackageInputs input)
{
    Require(session.Graph.TopModuleId == "module:get_low_u16", "ordinary loader selected the source-bound HWIR top");
    Require(session.Graph.Trust == CircuitWeave.Studio.Contracts.StudioDocumentTrust.StructuralOnly,
        "ordinary loader retains structural-only graph trust");
    Require(session.SourceInventory?.CapturedSourceFiles?.Count == 9 && session.CapturedSourceTexts?.Count == 9,
        "all nine exact Csc source input byte sets are projected");
    Require(session.RtlPreviews?.SingleOrDefault(x => x.ArtifactId == RtlId)?.Sha256 == RtlSha,
        "exact r6 RTL preview is present");
    Require(session.CSharpHlsProducerReceipt is null && session.CSharpHlsDesignIndex is null,
        "no Core producer receipt/design index was fabricated");
    Require(input.RtlBytes.Length == 245, "exact r6 RTL length");
}

static void CheckTransactionReceipt(string root, PackageInputs input)
{
    using JsonDocument manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "studio.project.json")));
    JsonElement receiptPin = manifest.RootElement.GetProperty("artifacts").EnumerateArray()
        .Single(x => x.GetProperty("id").GetString() == "r6-studio-candidate-bundle-receipt");
    string receiptPath = Path.Combine(root, receiptPin.GetProperty("relativePath").GetString()!.Replace('/', Path.DirectorySeparatorChar));
    byte[] bytes = File.ReadAllBytes(receiptPath);
    Require(bytes.Length <= MaximumReceiptBytes, "Studio-owned receipt stays within 64 KiB");
    Require(Sha(bytes) == receiptPin.GetProperty("sha256").GetString(), "manifest pins the Studio-owned receipt bytes");
    using JsonDocument receipt = JsonDocument.Parse(bytes);
    JsonElement value = receipt.RootElement;
    Require(value.GetProperty("schema").GetString() == TransactionReceiptSchema &&
        value.GetProperty("qualification").GetString() == "CandidateOnly" &&
        value.GetProperty("sourceToRtl").GetString() == "Unmapped", "bounded receipt remains CandidateOnly / Unmapped");
    Require(value.GetProperty("coreProducerReceipt").GetString() == "EvidenceUnavailable" &&
        value.GetProperty("producerAdmission").GetString() == "NotEstablished", "Core producer receipt/admission is not claimed");
}

static async Task<byte[]> ReadPinnedAsync(string path, string expectedSha)
{
    byte[] bytes = await File.ReadAllBytesAsync(path);
    string actual = Sha(bytes);
    if (!string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Exact r6 artifact SHA mismatch: " + path);
    return bytes;
}

static void VerifyPackageInputs(PackageInputs input)
{
    static void Check(byte[] bytes, string expected, string label)
    {
        if (Sha(bytes) != expected) throw new InvalidDataException("Candidate input SHA mutation refused before publication: " + label);
    }
    Check(input.RunManifest, RunManifestSha, "run manifest");
    Check(input.CscCapture, CscCaptureSha, "Csc capture");
    Check(input.CandidateHandoff, CandidateHandoffSha, "candidate handoff");
    Check(input.CanonicalHwir, CanonicalHwirSha, "canonical HWIR");
    Check(input.RtlBytes, RtlSha, "RTL");
    Check(input.VerificationJoin, VerificationJoinSha, "independent RTL verification join");
    foreach (CapturedInput source in input.CapturedInputs)
        Check(source.Bytes, source.Sha256, "captured source " + source.RelativePath);
}

static async Task WriteImmutableAsync(string path, byte[] bytes, string sha, CancellationToken token)
{
    token.ThrowIfCancellationRequested();
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    if (File.Exists(path))
    {
        byte[] prior = await File.ReadAllBytesAsync(path, token);
        if (prior.Length != bytes.Length || Sha(prior) != sha)
            throw new InvalidDataException("Existing immutable Studio candidate artifact differs: " + path);
        return;
    }
    string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
    await File.WriteAllBytesAsync(temporary, bytes, token);
    token.ThrowIfCancellationRequested();
    File.Move(temporary, path);
}

static async Task CopyDirectoryAsync(string source, string destination)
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

static void RequirePointerUnchanged(string root, byte[] expected, string expectedSha, string scenario)
{
    byte[] actual = File.ReadAllBytes(Path.Combine(root, "studio.project.json"));
    Require(actual.AsSpan().SequenceEqual(expected) && Sha(actual) == expectedSha,
        "previous manifest pointer preserved after " + scenario);
}

static string CanonicalSourcePath(string value)
{
    string path = value.Replace('\\', '/');
    if (path.Length is < 1 or > 4096 || path.StartsWith('/') || path.Contains(':') ||
        path.Split('/').Any(part => part is "" or "." or ".."))
        throw new InvalidDataException("Unsafe Csc source input path.");
    return path;
}

static string SafeId(string value) => string.Concat(value.Select(ch => char.IsAsciiLetterOrDigit(ch) ? ch : '-'));
static bool IsUnderRoot(string root, string path) =>
    Path.GetFullPath(path).StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase);
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void Require(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("Check failed: " + label);
}

sealed record CapturedInput(string RelativePath, byte[] Bytes, string Sha256);
sealed record FileSpec(string Id, string Kind, string RelativePath, string MediaType, byte[] Bytes, string Sha256,
    string Role, string? SourceRelativePath);
sealed record PackageInputs(byte[] RunManifest, byte[] CscCapture, byte[] CandidateHandoff, byte[] S0Receipt,
    byte[] SourceBoundReceipt, byte[] CanonicalHwir, byte[] EmissionReceipt, byte[] ToolBridgeReceipt,
    byte[] RtlBytes, byte[] VerificationReceipt, byte[] VerificationJoin, byte[] EmitterProfile,
    byte[] VerifierProfile, IReadOnlyList<CapturedInput> CapturedInputs);
