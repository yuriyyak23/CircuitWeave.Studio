using System.Security.Cryptography;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.WaveformViewers;

if (args is ["--repairplan-f06-f18-reader-smoke"])
{
    RepairPlanF06F18ReaderSmoke.Run();
    return;
}

if (args is ["--producer-runtime-lock-v2-smoke"])
{
    await ProducerRuntimeLockV2Smoke.RunAsync();
    return;
}

if (args is ["--openroad-verified-activity-guard-smoke"])
{
    await VerifiedActivityGuardSmoke.RunAsync();
    await VerifiedActivityCompatibilitySmoke.RunAsync();
    await YosysRuntimeAdmissionSmoke.RunAsync();
    return;
}

if (args is ["--runtime-inventory-bounds-smoke"])
{
    await RuntimeInventoryBoundsSmoke.RunAsync();
    return;
}

static async Task RunHostProfileSchemaSmokeAsync()
{
    string root = Path.Combine(Path.GetTempPath(), "cw-host-profile-schema-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        string path = Path.Combine(root, "profile.json");
        foreach (string schema in new[] { CSharpHlsProducerLocalProfile.LocalSchema,
                     CSharpHlsProducerLocalProfile.LocalSchemaWithCaptureRuntime,
                     CSharpHlsProducerLocalProfile.LocalSchemaWithGeneratorRoute })
        {
            JsonObject profile = new() { ["schema"] = schema };
            foreach (string name in new[] { "distribution", "runtimeDirectory", "lockFilePath", "lockFileSha256",
                "sourceHead", "sourceSnapshotSha256", "firtoolWslPath", "firtoolSha256", "firtoolVersion",
                "firtoolRuntimeDirectory", "firtoolRuntimeLockPath", "firtoolRuntimeLockSha256",
                "bindDataLauncherPath", "bindDataLauncherSha256", "generatorRouteProfilePath",
                "generatorRouteProfileSha256" })
                profile[name] = "unused";
            if (schema != CSharpHlsProducerLocalProfile.LocalSchema)
                foreach (string name in new[] { "captureRuntimeDirectory", "captureRuntimeLockFilePath",
                    "captureRuntimeLockFileSha256" }) profile[name] = "unused";
            if (schema == CSharpHlsProducerLocalProfile.LocalSchemaWithGeneratorRoute)
                profile.Remove("generatorRouteProfileSha256");
            await File.WriteAllTextAsync(path, profile.ToJsonString());
            try
            {
                _ = await CSharpHlsProducerLocalProfile.ReadAsync(path);
                throw new Exception("Inconsistent host profile schema was accepted.");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("schema and field groups", StringComparison.Ordinal)) { }
        }
        Console.WriteLine("PASS host profile rejects inconsistent schema groups before referenced file access.");
    }
    finally { Directory.Delete(root, recursive: true); }
}

static async Task RunCaptureRuntimeLockSmokeAsync()
{
    string stageRoot = Path.Combine(Path.GetTempPath(), "cw-capture-runtime-lock-smoke-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(stageRoot);
    try
    {
        string runtimeRoot = Path.Combine(stageRoot, "dotnet");
        SortedDictionary<string, byte[]> runtimeFiles = new(StringComparer.Ordinal)
        {
            ["dotnet"] = [0x7f, (byte)'E', (byte)'L', (byte)'F', .. new byte[14], 0x3e, 0x00],
            ["sdk/11.0.100/MSBuild.dll"] = Encoding.UTF8.GetBytes("fixture-msbuild"),
            ["sdk/11.0.100/useSharedDesignerContext.txt"] = [],
            ["sdk/11.0.100/Sdks/Microsoft.NET.Sdk.targets"] = Encoding.UTF8.GetBytes("fixture-targets"),
            ["packs/Microsoft.NETCore.App.Ref/10.0.15/ref/net10.0/System.Runtime.dll"] = Encoding.UTF8.GetBytes("net10-ref"),
            ["packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0/System.Runtime.dll"] = Encoding.UTF8.GetBytes("net11-ref")
        };
        foreach ((string relative, byte[] bytes) in runtimeFiles)
        {
            string path = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
        }
        string lockPath = Path.Combine(stageRoot, "csharp-hls-capture-runtime-lock.json");
        var lockedFiles = runtimeFiles.Select(pair => new
        {
            path = pair.Key,
            bytes = pair.Value.Length,
            sha256 = Convert.ToHexString(SHA256.HashData(pair.Value)).ToLowerInvariant(),
            executable = pair.Key == "dotnet"
        }).ToArray();
        string treeSha = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(lockedFiles))).ToLowerInvariant();
        long runtimeTotalBytes = runtimeFiles.Values.Sum(bytes => (long)bytes.Length);
        byte[] acquisitionReceiptBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
            manifestSha256 = new string('b', 64), treeSha256 = treeSha,
            fileCount = runtimeFiles.Count, totalBytes = runtimeTotalBytes,
            archives = new[]
            {
                new { fileName = "dotnet-sdk-11.0.100-linux-x64.tar.gz", sha512 = new string('1', 128), memberCount = 1, expandedBytes = 1 },
                new { fileName = "dotnet-sdk-10.0.404-linux-x64.tar.gz", sha512 = new string('2', 128), memberCount = 1, expandedBytes = 1 }
            }
        });
        string acquisitionReceiptPath = Path.Combine(stageRoot, "csharp-hls-capture-runtime-acquisition-receipt.json");
        await File.WriteAllBytesAsync(acquisitionReceiptPath, acquisitionReceiptBytes);
        string acquisitionReceiptSha = Convert.ToHexString(SHA256.HashData(acquisitionReceiptBytes)).ToLowerInvariant();
        byte[] lockBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsCaptureRuntimeSnapshot.LockSchemaWithAcquisition,
            runtime = "dotnet-sdk-msbuild-reference-packs",
            rid = "linux-x64",
            sdkVersion = CSharpHlsCaptureRuntimeSnapshot.PinnedSdkVersion,
            referencePacks = new[]
            {
                new { targetFramework = "net10.0", version = "10.0.15", path = "packs/Microsoft.NETCore.App.Ref/10.0.15/ref/net10.0" },
                new { targetFramework = "net11.0", version = "11.0.0", path = "packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0" }
            },
            acquisition = new
            {
                schema = "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
                receiptFile = "csharp-hls-capture-runtime-acquisition-receipt.json",
                receiptSha256 = acquisitionReceiptSha, manifestSha256 = new string('b', 64),
                treeSha256 = treeSha, fileCount = runtimeFiles.Count,
                totalBytes = runtimeTotalBytes
            },
            fileCount = runtimeFiles.Count,
            totalBytes = runtimeTotalBytes,
            files = lockedFiles
        });
        await File.WriteAllBytesAsync(lockPath, lockBytes);
        string lockSha = Convert.ToHexString(SHA256.HashData(lockBytes)).ToLowerInvariant();
        CSharpHlsCaptureRuntimeProfile profile = new(runtimeRoot, lockPath, lockSha);
        CSharpHlsCaptureRuntimeSnapshot snapshot = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(profile);
        string stagedRoot = Path.Combine(stageRoot, "staged-dotnet");
        await snapshot.CopyToAsync(stagedRoot);
        CSharpHlsCaptureRuntimeSnapshot staged = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(
            profile with { RuntimeDirectory = stagedRoot });
        if (snapshot.IdentitySha256 != staged.IdentitySha256 || staged.FileCount != runtimeFiles.Count ||
            new FileInfo(Path.Combine(stagedRoot, "sdk/11.0.100/useSharedDesignerContext.txt")).Length != 0)
            throw new Exception("Capture runtime staging changed the locked image identity.");

        string launcherPath = Path.Combine(stageRoot, "cw-run-nobody-bind-data");
        byte[] launcher = Encoding.UTF8.GetBytes("fixture launcher");
        await File.WriteAllBytesAsync(launcherPath, launcher);
        string localProfilePath = Path.Combine(stageRoot, "csharp-hls-host-profile.json");
        string firtoolSha = "bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2";
        byte[] localProfileBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = CSharpHlsProducerLocalProfile.LocalSchemaWithCaptureRuntime,
            distribution = "Ubuntu-24.04",
            runtimeDirectory = Path.Combine(stageRoot, "producer-runtime"),
            lockFilePath = Path.Combine(stageRoot, "producer-lock.json"),
            lockFileSha256 = new string('a', 64),
            sourceHead = new string('b', 40),
            sourceSnapshotSha256 = new string('c', 64),
            firtoolWslPath = "/usr/local/bin/cw-firtool-1.160.0",
            firtoolSha256 = firtoolSha,
            firtoolVersion = "1.160.0",
            firtoolRuntimeDirectory = Path.Combine(stageRoot, "firtool-runtime"),
            firtoolRuntimeLockPath = Path.Combine(stageRoot, "firtool-lock.json"),
            firtoolRuntimeLockSha256 = new string('d', 64),
            bindDataLauncherPath = launcherPath,
            bindDataLauncherSha256 = Convert.ToHexString(SHA256.HashData(launcher)).ToLowerInvariant(),
            captureRuntimeDirectory = runtimeRoot,
            captureRuntimeLockFilePath = lockPath,
            captureRuntimeLockFileSha256 = lockSha
        });
        await File.WriteAllBytesAsync(localProfilePath, localProfileBytes);
        CSharpHlsProducerLocalProfile localProfile = await CSharpHlsProducerLocalProfile.ReadAsync(localProfilePath);
        CSharpHlsCaptureRuntimeSnapshot fromHostProfile = await CSharpHlsProducerHost.CaptureRuntimeSnapshotAsync(
            localProfile.ToRuntimeProfile());
        if (fromHostProfile.IdentitySha256 != snapshot.IdentitySha256)
            throw new Exception("Versioned Studio local profile did not preserve capture runtime identity.");

        bool wrongLockShaRefused = false;
        try
        {
            _ = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(profile with { LockFileSha256 = new string('0', 64) });
        }
        catch (InvalidDataException) { wrongLockShaRefused = true; }
        if (!wrongLockShaRefused) throw new Exception("Capture runtime accepted a mismatched external lock SHA.");

        string extraFile = Path.Combine(runtimeRoot, "unlisted.bin");
        await File.WriteAllTextAsync(extraFile, "unlisted");
        bool extraFileRefused = false;
        try { _ = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(profile); }
        catch (InvalidDataException) { extraFileRefused = true; }
        File.Delete(extraFile);
        if (!extraFileRefused) throw new Exception("Capture runtime lock accepted an unlisted file in its directory.");

        await File.AppendAllTextAsync(Path.Combine(runtimeRoot, "sdk/11.0.100/MSBuild.dll"), "mutated");
        string failedStage = Path.Combine(stageRoot, "failed-dotnet");
        bool changedFileRefused = false;
        try { await snapshot.CopyToAsync(failedStage); }
        catch (InvalidDataException) { changedFileRefused = true; }
        if (!changedFileRefused || Directory.Exists(failedStage))
            throw new Exception("Capture runtime staging accepted a file changed after lock validation or left partial output.");
        Console.WriteLine("PASS capture runtime lock verifies Linux SDK closure, SHA-pinned copy, wrong-lock, extra-file and mutation refusals.");
    }
    finally
    {
        string fullStage = Path.GetFullPath(stageRoot);
        if (!fullStage.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Capture runtime smoke cleanup path escaped the temp directory.");
        if (Directory.Exists(fullStage)) Directory.Delete(fullStage, recursive: true);
    }
}

static void RunProjectCaptureReceiptSmoke()
{
    string captureSha = new('a', 64), treeSha = new('b', 64), captureRuntimeSha = new('c', 64);
    string imageSha = new('d', 64), sourceSha = new('e', 64), systemSha = new('f', 64);
    string stdoutSha = new('1', 64), stderrSha = new('2', 64);
    byte[] request = Encoding.UTF8.GetBytes("""
        {"captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","configuration":"Debug","snapshot":{"targetFramework":"net10.0"}}
        """);
    CSharpHlsProjectCaptureHostReceipt receipt = new(
        "circuitweave.studio.csharp-hls-project-capture-host-receipt/v1", "nonce-1", "src/App.csproj",
        "C:\\project", treeSha, 1024, 3, captureSha, captureRuntimeSha, imageSha, sourceSha, systemSha,
        "net10.0", "Debug", "bounded-test-boundary", 0, stdoutSha, stderrSha, 512, 2, 16);
    CSharpHlsProducerRuntimeProfile profile = new("Ubuntu-24.04", "C:\\runtime", "C:\\lock.json",
        new string('0', 64), new string('0', 40), "/usr/local/bin/firtool", new string('0', 64), "1.160.0")
    { SourceSnapshotSha256 = sourceSha };
    string? digest = CSharpHlsProducerHost.ValidateProjectCaptureReceipt(request, profile,
        receipt, imageSha, sourceSha, systemSha);
    if (digest is not { Length: 64 } || !digest.All(Uri.IsHexDigit))
        throw new Exception("Matching project capture receipt did not produce a bounded SHA-256 identity.");
    string expectedDigest = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(receipt,
        new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }))).ToLowerInvariant();
    if (!string.Equals(digest, expectedDigest, StringComparison.Ordinal))
        throw new Exception("Project capture receipt digest differs from the exact camel-case receipt serialized into the publication envelope.");

    bool captureMismatchRefused = false;
    try
    {
        _ = CSharpHlsProducerHost.ValidateProjectCaptureReceipt(request, profile,
            receipt with { CaptureSha256 = new string('9', 64) }, imageSha, sourceSha, systemSha);
    }
    catch (InvalidDataException) { captureMismatchRefused = true; }
    if (!captureMismatchRefused)
        throw new Exception("Project capture receipt with a mismatched capture SHA was accepted.");
    Console.WriteLine("PASS project capture receipt binds request capture SHA, TFM/configuration and Core/WSL identities; mismatch refused.");
}

static void AssertCSharpHlsSourceHwirMappingEvidence(StudioWorkspaceSession session, bool exerciseSyntheticFixtures = true)
{
    StudioArtifactInspection mapInspection = session.Artifacts.Single(item =>
        item.Artifact.Id == CSharpHlsDesignIndexReader.LocationMapArtifactId &&
        item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
    StudioArtifactInspection indexInspection = session.Artifacts.Single(item =>
        item.Artifact.Id == CSharpHlsDesignIndexReader.ArtifactId &&
        item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
    byte[] indexBytes = File.ReadAllBytes(indexInspection.AbsolutePath);
    byte[] locationMapBytes = File.ReadAllBytes(mapInspection.AbsolutePath);
    JsonObject original = JsonNode.Parse(indexBytes)!.AsObject();
    JsonObject? partialRoot = original["roots"]!.AsArray().Select(item => item!.AsObject()).FirstOrDefault(root =>
        root["sourceHwirMappingStatus"]?.GetValue<string>() == "Partial" &&
        root["sourceHwirMappings"] is JsonArray mappings && mappings.Count > 0);
    if (session.CSharpHlsDesignIndex is null || partialRoot is null)
        throw new InvalidDataException("Studio loader did not admit a publication with a validated Partial source-to-HWIR mapping.");

    void AssertMalformedIndexRefused(string mutation, Action<JsonObject> mutate,
        bool omitSources = false, bool omitInventory = false, bool omitHwirBytes = false,
        Action<JsonObject, JsonObject>? mutateHwir = null)
    {
        JsonObject document = JsonNode.Parse(indexBytes)!.AsObject();
        JsonObject selected = document["roots"]!.AsArray().Select(item => item!.AsObject())
            .Single(root => root["rootId"]?.GetValue<string>() == partialRoot["rootId"]!.GetValue<string>());
        mutate(selected);
        string? tempHwirPath = null;
        StudioArtifactInspection? changedHwirInspection = null;
        if (mutateHwir is not null)
        {
            StudioArtifactInspection hwirInspection = session.Artifacts.Single(item => item.Artifact.Id ==
                selected["designArtifactId"]!.GetValue<string>() && item.Artifact.Kind == StudioArtifactKind.HardwareIr);
            JsonObject design = JsonNode.Parse(File.ReadAllBytes(hwirInspection.AbsolutePath))!.AsObject();
            mutateHwir(selected, design);
            byte[] changedHwirBytes = Encoding.UTF8.GetBytes(design.ToJsonString());
            string changedHwirSha = Convert.ToHexString(SHA256.HashData(changedHwirBytes)).ToLowerInvariant();
            selected["designArtifactSha256"] = changedHwirSha;
            selected["canonicalHwirSha256"] = changedHwirSha;
            foreach (JsonObject row in selected["sourceHwirMappings"]!.AsArray().Select(item => item!.AsObject()))
                row["canonicalHwirSha256"] = changedHwirSha;
            tempHwirPath = Path.Combine(Path.GetTempPath(), "cw-mutated-hwir-" + Guid.NewGuid().ToString("N") + ".json");
            File.WriteAllBytes(tempHwirPath, changedHwirBytes);
            StudioArtifactReference changedReference = hwirInspection.Artifact with
            { Sha256 = changedHwirSha, ByteLength = changedHwirBytes.Length };
            changedHwirInspection = hwirInspection with
            { Artifact = changedReference, AbsolutePath = tempHwirPath, ActualSha256 = changedHwirSha, ActualSize = changedHwirBytes.Length };
        }
        byte[] malformedBytes = Encoding.UTF8.GetBytes(document.ToJsonString());
        string malformedSha = Convert.ToHexString(SHA256.HashData(malformedBytes)).ToLowerInvariant();
        StudioArtifactReference malformedReference = indexInspection.Artifact with
        { Sha256 = malformedSha, ByteLength = malformedBytes.Length };
        StudioArtifactInspection malformedInspection = indexInspection with
        { Artifact = malformedReference, ActualSha256 = malformedSha, ActualSize = malformedBytes.Length };
        StudioArtifactInspection[] malformedArtifacts = session.Artifacts.Select(item =>
        {
            if (item == indexInspection) return malformedInspection;
            if (changedHwirInspection is not null && item.Artifact.Id == changedHwirInspection.Artifact.Id &&
                item.Artifact.Kind == changedHwirInspection.Artifact.Kind) return changedHwirInspection;
            if (omitHwirBytes && item.Artifact.Kind == StudioArtifactKind.HardwareIr)
                return item with { AbsolutePath = Path.Combine(Path.GetTempPath(), "cw-missing-hwir-" + Guid.NewGuid().ToString("N")) };
            return item;
        }).ToArray();
        bool refused = false;
        try
        {
            _ = CSharpHlsDesignIndexReader.Read(malformedBytes, malformedArtifacts, locationMapBytes,
                omitSources ? null : session.CapturedSourceTexts,
                session.RtlPreviews, omitInventory ? null : session.SourceInventory);
        }
        catch (Exception error) when (error is InvalidDataException or JsonException or IOException) { refused = true; }
        if (!refused)
            throw new InvalidDataException("Studio admitted source-to-HWIR mapping with " + mutation + ".");
        if (tempHwirPath is not null && File.Exists(tempHwirPath)) File.Delete(tempHwirPath);
    }

    AssertMalformedIndexRefused("a changed source span", root =>
    {
        JsonObject row = root["sourceHwirMappings"]!.AsArray()[0]!.AsObject();
        row["sourceSpanStart"] = row["sourceSpanStart"]!.GetValue<int>() + 1;
    });
    AssertMalformedIndexRefused("a coordinated unknown source member", root =>
    {
        JsonObject row = root["sourceHwirMappings"]!.AsArray()[0]!.AsObject();
        row["sourceSymbol"] = "emu8080.Core.Utils.DoesNotExist";
    }, mutateHwir: (root, design) =>
    {
        JsonObject row = root["sourceHwirMappings"]!.AsArray()[0]!.AsObject();
        JsonObject endpoint = FindHwirEndpoint(design, row["hwirElementKind"]!.GetValue<string>(),
            row["hwirElementId"]!.GetValue<string>());
        endpoint["origin"]!["member"] = "DoesNotExist";
    });
    AssertMalformedIndexRefused("the conservative Studio endpoint work bound", _ => { }, mutateHwir: (_, design) =>
    {
        JsonArray modules = design["modules"]!.AsArray();
        for (int moduleIndex = 0; moduleIndex < 13; moduleIndex++)
        {
            JsonArray nodes = new();
            for (int nodeIndex = 0; nodeIndex < 8192; nodeIndex++)
                nodes.Add(new JsonObject { ["id"] = $"bound-{moduleIndex:D2}-{nodeIndex:D4}" });
            modules.Add(new JsonObject { ["id"] = $"bound-module-{moduleIndex:D2}", ["nodes"] = nodes });
        }
    });
    AssertMalformedIndexRefused("Unmapped status with retained mapping rows", root =>
        root["sourceHwirMappingStatus"] = "Unmapped");
    AssertMalformedIndexRefused("Partial status with empty mapping rows", root =>
        root["sourceHwirMappings"]!.AsArray().Clear());
    AssertMalformedIndexRefused("missing captured source text", _ => { }, omitSources: true);
    AssertMalformedIndexRefused("missing captured source inventory", _ => { }, omitInventory: true);
    AssertMalformedIndexRefused("missing canonical HWIR bytes", _ => { }, omitHwirBytes: true);

    if (exerciseSyntheticFixtures)
    {
        AssertSyntheticMethodMapping("SyntheticZeroProbe", "", "namespace emu8080.Core\n{\n    public static class Utils\n    {\n        public static byte SyntheticZeroProbe() => 0;\n    }\n}",
            expectAdmitted: true);
        AssertSyntheticMethodMapping("SyntheticPairProbe", "System.Int32,System.Byte",
            "namespace emu8080.Core\n{\n    public static class Utils\n    {\n        public static byte SyntheticPairProbe(int first, byte second) => 0;\n    }\n}",
            expectAdmitted: true);
        AssertSyntheticMethodMapping("SyntheticPairProbe", "System.Int32,System.SByte",
            "namespace emu8080.Core\n{\n    public static class Utils\n    {\n        public static byte SyntheticPairProbe(int first, byte second) => 0;\n    }\n}",
            expectAdmitted: false);
    }

    void AssertSyntheticMethodMapping(string memberName, string metadataParameters, string syntheticSource,
        bool expectAdmitted)
    {
        JsonObject document = JsonNode.Parse(indexBytes)!.AsObject();
        JsonObject selected = document["roots"]!.AsArray().Select(item => item!.AsObject())
            .Single(root => root["rootId"]?.GetValue<string>() == partialRoot["rootId"]!.GetValue<string>());
        JsonObject row = selected["sourceHwirMappings"]!.AsArray()[0]!.AsObject().DeepClone().AsObject();
        JsonObject design = JsonNode.Parse(File.ReadAllBytes(session.Artifacts.Single(item => item.Artifact.Id ==
            selected["designArtifactId"]!.GetValue<string>() && item.Artifact.Kind == StudioArtifactKind.HardwareIr).AbsolutePath))!.AsObject();
        JsonObject endpoint = FindHwirEndpoint(design, row["hwirElementKind"]!.GetValue<string>(),
            row["hwirElementId"]!.GetValue<string>());
        JsonObject origin = endpoint["origin"]!.AsObject();
        string sourcePath = row["sourcePath"]!.GetValue<string>();
        string originType = origin["type"]!.GetValue<string>();
        string originAssembly = origin["assembly"]!.GetValue<string>();
        string sourceIdentity = new string('a', 64);
        byte[] sourceBytes = Encoding.UTF8.GetBytes(syntheticSource);
        string sourceSha = Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant();
        int declarationStart = syntheticSource.IndexOf("public static byte " + memberName, StringComparison.Ordinal);
        int methodEnd = syntheticSource.IndexOf(';', declarationStart);
        if (declarationStart < 0 || methodEnd < declarationStart)
            throw new InvalidDataException("Synthetic source mapping fixture has no complete method declaration.");
        int line = 1, column = 1;
        for (int i = 0; i < declarationStart; i++)
            if (syntheticSource[i] == '\n') { line++; column = 1; }
            else if (syntheticSource[i] != '\r') column++;
        int spanLength = methodEnd + 1 - declarationStart;
        string spanSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            syntheticSource.Substring(declarationStart, spanLength)))).ToLowerInvariant();
        string memberId = "M:" + originType + "." + memberName + "(" + metadataParameters + ")";

        origin["path"] = sourcePath;
        origin["member"] = memberName;
        origin["identityDigest"] = sourceIdentity;
        origin["role"] = "Primary";
        origin["spanStart"] = declarationStart;
        origin["spanLength"] = spanLength;
        origin["line"] = line;
        origin["column"] = column;
        row["sourceSha256"] = sourceSha;
        row["sourceSpanStart"] = declarationStart;
        row["sourceSpanLength"] = spanLength;
        row["sourceSpanSha256"] = spanSha;
        row["sourceLine"] = line;
        row["sourceColumn"] = column;
        row["sourceSymbol"] = originType + "." + memberName;
        row["sourceIdentitySha256"] = sourceIdentity;
        row["sourceRole"] = "Primary";
        selected["sourcePath"] = sourcePath;
        selected["sourceSha256"] = sourceSha;
        selected["symbolIdentitySha256"] = sourceIdentity;
        JsonArray mappings = selected["sourceHwirMappings"]!.AsArray();
        mappings.Clear();
        mappings.Add(row);

        byte[] hwirBytes = Encoding.UTF8.GetBytes(design.ToJsonString());
        string hwirSha = Convert.ToHexString(SHA256.HashData(hwirBytes)).ToLowerInvariant();
        selected["designArtifactSha256"] = hwirSha;
        selected["canonicalHwirSha256"] = hwirSha;
        row["canonicalHwirSha256"] = hwirSha;
        byte[] syntheticIndexBytes = Encoding.UTF8.GetBytes(document.ToJsonString());
        string indexSha = Convert.ToHexString(SHA256.HashData(syntheticIndexBytes)).ToLowerInvariant();

        StudioSourceInventory inventory = session.SourceInventory!;
        StudioSourceInventorySymbol[] sourceTypes = inventory.Symbols.Where(item => item.Assembly == originAssembly &&
            (item.Symbol == originType || item.Symbol == "global::" + originType)).Take(2).ToArray();
        if (sourceTypes.Length != 1)
            throw new InvalidDataException("Synthetic mapping fixture cannot resolve the captured source type.");
        string sourceFilePath = inventory.CapturedSourceFiles!.Single(file => file.RelativePath == sourcePath).Path;
        StudioSourceInventorySymbol[] symbols = inventory.Symbols.Select(item => item == sourceTypes[0]
            ? item with { Members = (item.Members ?? []).Append(new StudioSourceInventoryMember(memberId, "method", 0,
                [new StudioSourceInventoryMemberLocation(sourceFilePath, line, column)])).ToArray() }
            : item).ToArray();
        StudioCapturedSourceFile[] capturedFiles = inventory.CapturedSourceFiles!.Select(file => file.RelativePath == sourcePath
            ? file with { Sha256 = sourceSha, Length = sourceBytes.Length }
            : file).ToArray();
        StudioSourceInventory syntheticInventory = inventory with { Symbols = symbols, CapturedSourceFiles = capturedFiles };
        Dictionary<string, string> sourceTexts = new(session.CapturedSourceTexts!, StringComparer.Ordinal)
        { [sourceFilePath] = syntheticSource };

        string hwirTempPath = Path.Combine(Path.GetTempPath(), "cw-hwir-synthetic-signature-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllBytes(hwirTempPath, hwirBytes);
            StudioArtifactInspection hwirInspection = session.Artifacts.Single(item => item.Artifact.Id ==
                selected["designArtifactId"]!.GetValue<string>() && item.Artifact.Kind == StudioArtifactKind.HardwareIr);
            StudioArtifactInspection indexInspection = session.Artifacts.Single(item => item.Artifact.Id ==
                CSharpHlsDesignIndexReader.ArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
            StudioArtifactInspection syntheticHwir = hwirInspection with
            {
                Artifact = hwirInspection.Artifact with { Sha256 = hwirSha, ByteLength = hwirBytes.Length },
                AbsolutePath = hwirTempPath, ActualSha256 = hwirSha, ActualSize = hwirBytes.Length
            };
            StudioArtifactInspection syntheticIndexInspection = indexInspection with
            {
                Artifact = indexInspection.Artifact with { Sha256 = indexSha, ByteLength = syntheticIndexBytes.Length },
                ActualSha256 = indexSha, ActualSize = syntheticIndexBytes.Length
            };
            StudioArtifactInspection[] artifacts = session.Artifacts.Select(item => item == hwirInspection
                ? syntheticHwir : item == indexInspection ? syntheticIndexInspection : item).ToArray();
            bool admitted = false;
            string? refusal = null;
            try
            {
                _ = CSharpHlsDesignIndexReader.Read(syntheticIndexBytes, artifacts, locationMapBytes,
                    sourceTexts, session.RtlPreviews, syntheticInventory);
                admitted = true;
            }
            catch (Exception error) when (error is InvalidDataException or JsonException or IOException)
            { refusal = error.Message; }
            if (admitted != expectAdmitted)
                throw new InvalidDataException($"Studio {(admitted ? "admitted" : "refused")} synthetic source signature case {memberId}; expected admission={expectAdmitted}. Reader: {refusal}");
        }
        finally { if (File.Exists(hwirTempPath)) File.Delete(hwirTempPath); }
    }

    AssertDuplicateHwirPropertyRefused();

    void AssertDuplicateHwirPropertyRefused()
    {
        StudioArtifactInspection hwirInspection = session.Artifacts.Single(item =>
            item.Artifact.Kind == StudioArtifactKind.HardwareIr && item.Artifact.Id == partialRoot["designArtifactId"]!.GetValue<string>());
        byte[] sourceHwir = File.ReadAllBytes(hwirInspection.AbsolutePath);
        byte[] malformedHwir = Encoding.UTF8.GetBytes("{\"domain\":\"CircuitWeave/HWIR/canonical/v1\"," +
            Encoding.UTF8.GetString(sourceHwir.AsSpan(1)));
        string malformedHwirSha = Convert.ToHexString(SHA256.HashData(malformedHwir)).ToLowerInvariant();
        JsonObject document = JsonNode.Parse(indexBytes)!.AsObject();
        JsonObject selected = document["roots"]!.AsArray().Select(item => item!.AsObject())
            .Single(root => root["rootId"]?.GetValue<string>() == partialRoot["rootId"]!.GetValue<string>());
        selected["designArtifactSha256"] = malformedHwirSha;
        selected["canonicalHwirSha256"] = malformedHwirSha;
        foreach (JsonObject row in selected["sourceHwirMappings"]!.AsArray().Select(item => item!.AsObject()))
            row["canonicalHwirSha256"] = malformedHwirSha;
        byte[] malformedIndex = Encoding.UTF8.GetBytes(document.ToJsonString());
        string tempPath = Path.Combine(Path.GetTempPath(), "cw-duplicate-hwir-property-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            File.WriteAllBytes(tempPath, malformedHwir);
            StudioArtifactReference hwirReference = hwirInspection.Artifact with
            { Sha256 = malformedHwirSha, ByteLength = malformedHwir.Length };
            StudioArtifactInspection hwirArtifact = hwirInspection with
            { Artifact = hwirReference, AbsolutePath = tempPath, ActualSha256 = malformedHwirSha, ActualSize = malformedHwir.Length };
            StudioArtifactInspection[] artifacts = session.Artifacts.Select(item => item == hwirInspection ? hwirArtifact : item).ToArray();
            bool refused = false;
            try
            {
                _ = CSharpHlsDesignIndexReader.Read(malformedIndex, artifacts, locationMapBytes,
                    session.CapturedSourceTexts, session.RtlPreviews, session.SourceInventory);
            }
            catch (Exception error) when (error is InvalidDataException or JsonException or IOException) { refused = true; }
            if (!refused) throw new InvalidDataException("Studio admitted canonical HWIR containing a duplicate domain property.");
        }
        finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
    }

    static JsonObject FindHwirEndpoint(JsonObject design, string kind, string id)
    {
        foreach (JsonObject module in design["modules"]!.AsArray().Select(item => item!.AsObject()))
        {
            if (kind == "module" && module["id"]?.GetValue<string>() == id) return module;
            if (kind == "node")
            {
                string qualified = module["id"]!.GetValue<string>() + ":";
                foreach (JsonObject node in module["nodes"]!.AsArray().Select(item => item!.AsObject()))
                    if (qualified + node["id"]!.GetValue<string>() == id) return node;
            }
        }
        throw new InvalidDataException("Smoke fixture could not locate the selected HWIR endpoint.");
    }
}

if (args is ["--self-test-ram-contract"])
{
    const string policy = "add1,mul1";
    string request = new('a', 64), snapshot = new('b', 64), bir = new('c', 64), hwir = new('d', 64);
    if (StudioRamChannelCapacity.Parse(policy) != new StudioRamChannelCapacity(1, 1) ||
        new[] { "auto:1-2,1-2", "add1,mul1/add2,mul2", "add01,mul1", "add1,mul2147483648", "add1,mul1\0" }
            .Any(CSharpHlsRamAllocationReader.SupportsPhysicalPolicy))
        throw new InvalidDataException("RAM concrete capacity policy grammar drifted.");

    byte[] allocation = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.ram-allocation/v1", requestSha256 = request, snapshotSha256 = snapshot,
        hwirSha256 = hwir, rtlSha256 = (string?)null,
        allocation = new
        {
            birSha256 = bir, opcode = policy,
            phases = new[] { new { block = "b0", phase = 1, trueTarget = "b1" },
                new { block = "b1", phase = 2, trueTarget = "b0" } },
            banks = new[] { new { target = "memory", ordinal = 0, elements = 2 } },
            units = new[] { Unit("add"), Unit("mul") }
        },
        metrics = new { birSha256 = bir, hwirSha256 = hwir, sharedOpcode = policy,
            operations = 2, sharedUnits = 2, operandMuxes = 4, registers = 2 },
        channelPools = new[] { Pool("add"), Pool("mul") },
        multiCycleUnits = Array.Empty<object>()
    });
    byte[] lineage = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.ram-architecture-lineage/v1", profile = "hwp-clocked-transaction-fsm-v1",
        ramBirSha256 = bir, strategy = "TemporalSharing", sharedOpcode = policy,
        requestSha256 = request, snapshotSha256 = snapshot, hwirSha256 = hwir, rtlSha256 = (string?)null
    });
    var architecture = CSharpHlsRamAllocationReader.Read(allocation, lineage, request, snapshot, hwir, null, policy);
    if (architecture.Allocation.ChannelCapacity != new StudioRamChannelCapacity(1, 1) ||
        architecture.Allocation.ChannelPools is not [{ Opcode: "add" }, { Opcode: "mul" }])
        throw new InvalidDataException("RAM channel pools did not round-trip through the reader.");
    var modified = JsonNode.Parse(allocation)!.AsObject();
    modified["channelPools"]!.AsArray()[0]!["capacity"] = 2;
    try
    {
        _ = CSharpHlsRamAllocationReader.Read(Encoding.UTF8.GetBytes(modified.ToJsonString()),
            lineage, request, snapshot, hwir, null, policy);
        throw new Exception("RAM allocation accepted a changed channel pool.");
    }
    catch (InvalidDataException) { }

    var mapped = JsonNode.Parse(allocation)!.AsObject();
    mapped["executionMap"] = JsonNode.Parse("""
        {"schema":"circuitweave.ram-execution-map/v1","maximumEnabledEdges":5,"clock":"clk","enable":"enable",
         "resetDominatesHold":true,"phases":[
           {"phase":0,"block":null,"action":"SampleInputs","nextPhase":null},
           {"phase":1,"block":"b0","action":"CommitBlock","nextPhase":null},
           {"phase":2,"block":"b1","action":"CommitBlock","nextPhase":null}]}
        """);
    var loop = new JsonObject
    {
        ["schema"] = "circuitweave.ram-loop-bound/v1", ["requestSha256"] = request,
        ["snapshotSha256"] = snapshot, ["hwirSha256"] = hwir,
        ["loop"] = new JsonObject
        {
            ["birSha256"] = bir, ["maximumIterations"] = 1, ["maximumEnabledEdges"] = 5,
            ["entry"] = "b0", ["header"] = "b1", ["preheader"] = "b0", ["latch"] = "b1",
            ["phases"] = mapped["allocation"]!["phases"]!.DeepClone(),
            ["banks"] = mapped["allocation"]!["banks"]!.DeepClone()
        },
        ["architecture"] = mapped["metrics"]!.DeepClone(),
        ["inductionRegister"] = "induction", ["compareNode"] = "compare", ["incrementNode"] = "increment",
        ["completionEdge"] = "done", ["clock"] = "clk", ["enable"] = "enable",
        ["sharedUnits"] = new JsonArray("fu-add", "fu-mul")
    };
    StudioRamLoopWitness ReadWitness()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(mapped.ToJsonString());
        byte[] witness = JsonSerializer.SerializeToUtf8Bytes(new
        {
            certificate = loop,
            allocationSha256 = Convert.ToHexStringLower(SHA256.HashData(bytes)),
            architectureLineageSha256 = Convert.ToHexStringLower(SHA256.HashData(lineage))
        });
        return CSharpHlsRamLoopReader.Read(witness, bytes, lineage, 5);
    }
    if (ReadWitness().ExecutionMap?.Phases is not [{ Action: "SampleInputs" }, { Block: "b0" }, { Block: "b1" }])
        throw new InvalidDataException("RAM execution phase bindings did not round-trip.");
    mapped["executionMap"]!["phases"]![2]!["block"] = "b0";
    try
    {
        _ = ReadWitness();
        throw new Exception("RAM loop accepted a mismatched execution phase block with a refreshed digest.");
    }
    catch (InvalidDataException) { }

    byte[] backend = JsonSerializer.SerializeToUtf8Bytes(new
    {
        status = "BackendFailed", code = "CWHLS2018", diagnostics = new[] { new { Message = "Backend diagnostic" } },
        snapshotDigest = snapshot, requestSha256 = request, invocation = Guid.NewGuid(), hwirSha256 = hwir,
        checkpointSha256 = (string?)null, publication = "NotRun", verification = "NotRun"
    });
    if (CSharpHlsBackendFailureReader.TryRead(2, backend, request, null)?.SnapshotBinding !=
            StudioCSharpHlsFailureSnapshotBinding.ReportedOnly ||
        CSharpHlsBackendFailureReader.TryRead(2, backend, request, snapshot)?.SnapshotBinding !=
            StudioCSharpHlsFailureSnapshotBinding.MatchedExpected ||
        CSharpHlsBackendFailureReader.TryRead(2, backend, request, bir) is not null)
        throw new InvalidDataException("Backend failure snapshot pin classification drifted.");
    Console.WriteLine("PASS RAM concrete capacity, channel pools, execution mapping and backend failure identity binding.");
    return;

    static object Unit(string opcode) => new { id = "fu-" + opcode, width = 32, signed = true, opcode,
        uses = new[] { Use(opcode, 1), Use(opcode, 2) } };
    static object Use(string opcode, int phase) => new { result = $"{opcode}-{phase}", originalNode = $"original-{opcode}-{phase}",
        phase, left = "a", right = "b", consumers = Array.Empty<string>() };
    static object Pool(string opcode) => new { opcode, width = 32, signed = true, capacity = 1,
        peakConcurrentIssues = 1, channelIds = new[] { "fu-" + opcode } };
}

if (args.Length == 1 && args[0] == "--self-test-csharp-hls-producer-response")
{
    static byte[] Response(string schema, string artifactId = "csharp-hls-atomic-receipt",
        string sha256 = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", bool extra = false) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            status = "CandidateOnly", publication = "C:\\candidate\\studio.project.json",
            receipt = new { schema = "circuitweave.csharp-hls-receipt/v1" },
            atomicReceipt = extra
                ? (object)new { schema, artifactId, sha256, unexpected = true }
                : new { schema, artifactId, sha256 }
        });

    const string atomicV1 = "circuitweave.csharp-hls-atomic-receipt/v1";
    const string atomicV4 = "circuitweave.csharp-hls-atomic-receipt/v4";
    const string atomicV5 = "circuitweave.csharp-hls-atomic-receipt/v5";
    const string atomicV6 = "circuitweave.csharp-hls-atomic-receipt/v6";
    foreach (string supported in new[] { atomicV1, "circuitweave.csharp-hls-atomic-receipt/v2",
        "circuitweave.csharp-hls-atomic-receipt/v3", atomicV4, atomicV5, atomicV6 })
    {
        var parsed = CSharpHlsProducerHost.ReadProducerResponse(Response(supported));
        if (parsed.AtomicReceiptSha256 != new string('a', 64) || parsed.Publication != "C:\\candidate\\studio.project.json")
            throw new Exception($"Studio producer response parser did not preserve the supported {supported} atomic receipt pointer.");
    }

    foreach (byte[] invalid in new[]
    {
        Response("circuitweave.csharp-hls-atomic-receipt/v7"),
        Response(atomicV4, artifactId: "wrong-artifact"),
        Response(atomicV4, sha256: "not-a-sha256"),
        Response(atomicV4, extra: true),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Response(atomicV4))[..^1] + ",\"status\":\"CandidateOnly\"}"),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Response(atomicV4)).Replace(
            "\"receipt\":{", "\"receipt\":{\"schema\":\"shadow\",", StringComparison.Ordinal))
    })
    {
        bool refused = false;
        try { _ = CSharpHlsProducerHost.ReadProducerResponse(invalid); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new Exception("Studio producer response parser accepted an invalid atomic receipt pointer.");
    }
    Console.WriteLine("PASS producer response parser accepts atomic receipt v1-v6 and refuses unsupported/malformed pointers.");
    return;
}

if (args.Length == 2 && args[0] == "--csharp-hls-source-hwir-mapping-smoke")
{
    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(args[1]);
    if (!opened.Success || opened.Value is null)
        throw new InvalidDataException("Studio loader rejected the Source-to-HWIR smoke publication: " + opened.Error);
    AssertCSharpHlsSourceHwirMappingEvidence(opened.Value);
    Console.WriteLine("PASS ordinary Studio loader admitted Partial Source-to-HWIR rows and refused tampered/incomplete mapping evidence.");
    return;
}

if (args.Length == 2 && args[0] == "--validate-csharp-hls-source-hwir-mapping")
{
    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(args[1]);
    if (!opened.Success || opened.Value is null)
        throw new InvalidDataException("Studio loader rejected the Source-to-HWIR publication: " + opened.Error);
    AssertCSharpHlsSourceHwirMappingEvidence(opened.Value, exerciseSyntheticFixtures: false);
    Console.WriteLine("PASS ordinary Studio loader admitted the actual Source-to-HWIR rows and refused tampered/incomplete mapping evidence.");
    return;
}

static StudioWorkspaceSession ReplaceInspectionBytes(StudioWorkspaceSession session, string artifactId,
    StudioArtifactKind kind, byte[] bytes, string temporaryPath)
{
    File.WriteAllBytes(temporaryPath, bytes);
    StudioArtifactInspection original = session.Artifacts.Single(item => item.Artifact.Id == artifactId && item.Artifact.Kind == kind);
    string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    StudioArtifactReference replacementArtifact = original.Artifact with { Sha256 = sha, ByteLength = bytes.Length };
    StudioArtifactInspection replacementInspection = original with
    { Artifact = replacementArtifact, AbsolutePath = temporaryPath, ActualSha256 = sha, ActualSize = bytes.Length };
    return session with
    {
        Project = session.Project with
        {
            Artifacts = session.Project.Artifacts.Select(item => item.Id == artifactId && item.Kind == kind
                ? replacementArtifact : item).ToArray()
        },
        Artifacts = session.Artifacts.Select(item => item == original ? replacementInspection : item).ToArray()
    };
}

if (args.Length == 6 && args[0] == "--validate-csharp-hls-attachment-response")
{
    byte[] responseBytes = await File.ReadAllBytesAsync(args[2]);
    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(args[1]);
    if (!opened.Success || opened.Value is null)
        throw new InvalidDataException("Studio loader rejected the attached publication: " + opened.Error);
    StudioCSharpHlsPublicationAttachmentResponse attachment = CSharpHlsPublicationAttachmentResponseReader.Read(
        opened.Value, responseBytes, args[3], args[4], args[5]);
    if (attachment.Evidence.RtlMapping != "ExactLocationCandidate" || attachment.Evidence.RtlStatus != "CandidateOnly")
        throw new InvalidDataException("Attachment response promoted or weakened the checked candidate lineage state.");

    StudioArtifactInspection publicationEvidenceInspection = opened.Value.Artifacts.Single(item =>
        item.Artifact.Id == CSharpHlsPublicationEvidenceReader.ArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
    JsonObject publicationEvidenceJson = JsonNode.Parse(await File.ReadAllBytesAsync(publicationEvidenceInspection.AbsolutePath))!.AsObject();
    string proofArtifactId = publicationEvidenceJson["sourceHwirRtlEvidence"]!["artifactId"]!.GetValue<string>();
    StudioArtifactInspection proofInspection = opened.Value.Artifacts.Single(item =>
        item.Artifact.Id == proofArtifactId && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
    string mutationTag = Guid.NewGuid().ToString("N");
    string wrongPinPath = Path.Combine(Path.GetTempPath(), "cw-attach-v2-wrong-pin-" + mutationTag + ".json");
    string wrongHashPath = Path.Combine(Path.GetTempPath(), "cw-attach-v2-wrong-hash-" + mutationTag + ".json");
    string badStatusProofPath = Path.Combine(Path.GetTempPath(), "cw-attach-v2-bad-status-proof-" + mutationTag + ".json");
    string badStatusEvidencePath = Path.Combine(Path.GetTempPath(), "cw-attach-v2-bad-status-evidence-" + mutationTag + ".json");
    try
    {
        JsonObject wrongIdEvidence = (JsonObject)publicationEvidenceJson.DeepClone();
        wrongIdEvidence["sourceHwirRtlEvidence"]!["artifactId"] = "csharp-hls-source-hwir-rtl-evidence-unknown";
        StudioWorkspaceSession wrongIdSession = ReplaceInspectionBytes(opened.Value,
            CSharpHlsPublicationEvidenceReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
            Encoding.UTF8.GetBytes(wrongIdEvidence.ToJsonString()), wrongPinPath);
        bool wrongIdRefused = false;
        try { _ = CSharpHlsPublicationEvidenceReader.Read(wrongIdSession, args[3], args[4], args[5]); }
        catch (InvalidDataException) { wrongIdRefused = true; }
        if (!wrongIdRefused) throw new InvalidDataException("Studio accepted an unknown source/HWIR/RTL evidence artifact identity.");

        JsonObject wrongHashEvidence = (JsonObject)publicationEvidenceJson.DeepClone();
        wrongHashEvidence["sourceHwirRtlEvidence"]!["sha256"] = new string('0', 64);
        StudioWorkspaceSession wrongHashSession = ReplaceInspectionBytes(opened.Value,
            CSharpHlsPublicationEvidenceReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
            Encoding.UTF8.GetBytes(wrongHashEvidence.ToJsonString()), wrongHashPath);
        bool wrongHashRefused = false;
        try { _ = CSharpHlsPublicationEvidenceReader.Read(wrongHashSession, args[3], args[4], args[5]); }
        catch (InvalidDataException) { wrongHashRefused = true; }
        if (!wrongHashRefused) throw new InvalidDataException("Studio accepted a mismatched source/HWIR/RTL evidence artifact SHA.");

        JsonObject invalidProof = JsonNode.Parse(await File.ReadAllBytesAsync(proofInspection.AbsolutePath))!.AsObject();
        invalidProof["qualification"] = "TargetQualified";
        byte[] invalidProofBytes = Encoding.UTF8.GetBytes(invalidProof.ToJsonString());
        string invalidProofSha = Convert.ToHexString(SHA256.HashData(invalidProofBytes)).ToLowerInvariant();
        JsonObject statusEvidence = (JsonObject)publicationEvidenceJson.DeepClone();
        statusEvidence["sourceHwirRtlEvidence"]!["sha256"] = invalidProofSha;
        byte[] statusEvidenceBytes = Encoding.UTF8.GetBytes(statusEvidence.ToJsonString());
        StudioWorkspaceSession invalidStatusSession = ReplaceInspectionBytes(opened.Value,
            proofArtifactId, StudioArtifactKind.CandidateRunProvenance, invalidProofBytes, badStatusProofPath);
        invalidStatusSession = ReplaceInspectionBytes(invalidStatusSession,
            CSharpHlsPublicationEvidenceReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance, statusEvidenceBytes, badStatusEvidencePath);
        bool invalidStatusRefused = false;
        try { _ = CSharpHlsPublicationEvidenceReader.Read(invalidStatusSession, args[3], args[4], args[5]); }
        catch (InvalidDataException) { invalidStatusRefused = true; }
        if (!invalidStatusRefused) throw new InvalidDataException("Studio accepted proof evidence that claims target qualification.");
    }
    finally
    {
        foreach (string temporary in new[] { wrongPinPath, wrongHashPath, badStatusProofPath, badStatusEvidencePath })
            if (File.Exists(temporary)) File.Delete(temporary);
    }

    List<byte[]> mutations = new();
    JsonObject atomicPin = JsonNode.Parse(responseBytes)!.AsObject();
    atomicPin["atomicReceipt"]!["sha256"] = new string('0', 64);
    mutations.Add(Encoding.UTF8.GetBytes(atomicPin.ToJsonString()));
    JsonObject wrongMapping = JsonNode.Parse(responseBytes)!.AsObject();
    wrongMapping["rtl"]!["mapping"] = "Unmapped";
    mutations.Add(Encoding.UTF8.GetBytes(wrongMapping.ToJsonString()));
    JsonObject missingField = JsonNode.Parse(responseBytes)!.AsObject();
    missingField["verification"]!.AsObject().Remove("status");
    mutations.Add(Encoding.UTF8.GetBytes(missingField.ToJsonString()));
    string duplicateProperty = Encoding.UTF8.GetString(responseBytes).Replace(
        "\"status\":\"CandidateOnly\"", "\"status\":\"CandidateOnly\",\"status\":\"CandidateOnly\"", StringComparison.Ordinal);
    mutations.Add(Encoding.UTF8.GetBytes(duplicateProperty));
    foreach (byte[] mutation in mutations)
    {
        bool refused = false;
        try { _ = CSharpHlsPublicationAttachmentResponseReader.Read(opened.Value, mutation, args[3], args[4], args[5]); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidDataException("Studio accepted a malformed or tampered attach response.");
    }
    StudioArtifactInspection atomicInspection = opened.Value.Artifacts.Single(item =>
        item.Artifact.Id == "csharp-hls-atomic-receipt" && item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
    JsonObject inconsistentReceipt = JsonNode.Parse(await File.ReadAllBytesAsync(atomicInspection.AbsolutePath))!.AsObject();
    inconsistentReceipt["rootId"] = "response-root-mismatch";
    byte[] inconsistentBytes = Encoding.UTF8.GetBytes(inconsistentReceipt.ToJsonString());
    string inconsistentSha = Convert.ToHexString(SHA256.HashData(inconsistentBytes)).ToLowerInvariant();
    string inconsistentPath = Path.Combine(Path.GetTempPath(), "cw-attach-receipt-mutation-" + Guid.NewGuid().ToString("N") + ".json");
    try
    {
        await File.WriteAllBytesAsync(inconsistentPath, inconsistentBytes);
        StudioArtifactReference inconsistentArtifact = atomicInspection.Artifact with { Sha256 = inconsistentSha, ByteLength = inconsistentBytes.Length };
        StudioArtifactInspection inconsistentInspection = atomicInspection with
        { Artifact = inconsistentArtifact, AbsolutePath = inconsistentPath, ActualSha256 = inconsistentSha, ActualSize = inconsistentBytes.Length };
        StudioWorkspaceSession inconsistentSession = opened.Value with
        {
            Project = opened.Value.Project with
            {
                Artifacts = opened.Value.Project.Artifacts.Select(item => item.Id == inconsistentArtifact.Id && item.Kind == inconsistentArtifact.Kind
                    ? inconsistentArtifact : item).ToArray()
            },
            Artifacts = opened.Value.Artifacts.Select(item => item == atomicInspection ? inconsistentInspection : item).ToArray()
        };
        JsonObject inconsistentResponse = JsonNode.Parse(responseBytes)!.AsObject();
        inconsistentResponse["atomicReceipt"]!["sha256"] = inconsistentSha;
        bool mismatchRefused = false;
        try
        {
            _ = CSharpHlsPublicationAttachmentResponseReader.Read(inconsistentSession,
                Encoding.UTF8.GetBytes(inconsistentResponse.ToJsonString()), args[3], args[4], args[5]);
        }
        catch (InvalidDataException) { mismatchRefused = true; }
        if (!mismatchRefused) throw new InvalidDataException("Studio accepted an atomic receipt whose root binding disagrees with publication evidence.");
    }
    finally { if (File.Exists(inconsistentPath)) File.Delete(inconsistentPath); }
    bool oversizedRefused = false;
    try { _ = CSharpHlsPublicationAttachmentResponseReader.Read(opened.Value, new byte[CSharpHlsPublicationAttachmentResponseReader.MaximumResponseBytes + 1], args[3], args[4], args[5]); }
    catch (InvalidDataException) { oversizedRefused = true; }
    if (!oversizedRefused) throw new InvalidDataException("Studio accepted an oversized attach response.");
    bool producerReceiptRefused = false;
    try { _ = CSharpHlsProducerReceiptReader.Read(responseBytes, args[3], opened.Value, args[4], args[5], attachment.AtomicReceiptSha256); }
    catch (InvalidDataException) { producerReceiptRefused = true; }
    if (!producerReceiptRefused) throw new InvalidDataException("Post-attach response was incorrectly accepted as a producer execution receipt.");
    Console.WriteLine("PASS post-attach response loader gate; v3 unknown-ID, wrong-SHA and promoted-qualification mutations plus atomic-pin, root/evidence mismatch, mapping, missing, duplicate and oversized mutations refused; producer-receipt reader refused this non-producer response.");
    return;
}

if (args.Length == 7 && args[0] == "--validate-csharp-hls-atomic-receipt")
{
    byte[] stdoutBytes = await File.ReadAllBytesAsync(args[2]);
    using JsonDocument response = JsonDocument.Parse(stdoutBytes, new JsonDocumentOptions { MaxDepth = 32 });
    JsonElement responseRoot = response.RootElement;
    JsonElement atomicPointer = responseRoot.GetProperty("atomicReceipt");
    string pointerSchema = atomicPointer.GetProperty("schema").GetString() ?? "";
    string pointerArtifactId = atomicPointer.GetProperty("artifactId").GetString() ?? "";
    string pointerSha = atomicPointer.GetProperty("sha256").GetString() ?? "";
    if (responseRoot.GetProperty("status").GetString() != "CandidateOnly" ||
        pointerSchema is not ("circuitweave.csharp-hls-atomic-receipt/v1" or "circuitweave.csharp-hls-atomic-receipt/v2" or
            "circuitweave.csharp-hls-atomic-receipt/v3" or "circuitweave.csharp-hls-atomic-receipt/v4" or
            "circuitweave.csharp-hls-atomic-receipt/v5" or "circuitweave.csharp-hls-atomic-receipt/v6") ||
        pointerArtifactId != "csharp-hls-atomic-receipt" ||
        !string.Equals(pointerSha, args[6], StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Core stdout atomicReceipt pointer differs from the expected v1-v6 contract.");

    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(args[1]);
    if (!opened.Success || opened.Value is null)
        throw new InvalidDataException("Studio loader rejected the atomic-receipt publication: " + opened.Error);
    byte[] receiptBytes = Encoding.UTF8.GetBytes(responseRoot.GetProperty("receipt").GetRawText());
    StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(receiptBytes,
        args[3], opened.Value, args[4], args[5], pointerSha);
    if (!string.Equals(receipt.AtomicReceiptSha256, pointerSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Studio receipt reader did not preserve the manifest-verified atomic-receipt SHA.");
    if ((pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v4" or "circuitweave.csharp-hls-atomic-receipt/v5") &&
        (receipt.PublicationEvidence is not { RtlMapping: "Unmapped", RtlLocationMap: not null } ||
         opened.Value.CSharpHlsDesignIndex?.Roots.SingleOrDefault(root =>
             root.RootId == opened.Value.CSharpHlsDesignIndex.DefaultRootId) is not { RtlMapping: "Unmapped", ExactRtlLocation: null }))
        throw new InvalidDataException("Atomic receipt v4 did not admit CandidateOnly RTL with Unmapped source linkage.");
    if (pointerSchema == "circuitweave.csharp-hls-atomic-receipt/v6" &&
        (receipt.PublicationEvidence is not { Schema: CSharpHlsPublicationEvidenceReader.SchemaV4,
            RtlMapping: "ExactLocationCandidate", SourceHwirRtlEvidence: not null } ||
         opened.Value.CSharpHlsDesignIndex?.Roots.SingleOrDefault(root =>
             root.RootId == opened.Value.CSharpHlsDesignIndex.DefaultRootId) is not
             { RtlMapping: "ExactLocationCandidate", ExactRtlLocation: not null }))
        throw new InvalidDataException("Atomic receipt v6 did not admit proof-bound ExactLocationCandidate source linkage.");
    if ((pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v5" or "circuitweave.csharp-hls-atomic-receipt/v6") &&
        responseRoot.GetProperty("receipt").GetProperty("rtl").GetProperty("status").GetString() == "NotRun")
        await BackendEmissionPositivePathSmoke.AssertSyntheticBackendEmissionPositivePath(responseRoot, opened.Value, args[3], args[4], args[5]);
    bool mismatchedPointerRejected = false;
    try
    {
        _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], opened.Value,
            args[4], args[5], new string('0', 64));
    }
    catch (InvalidDataException) { mismatchedPointerRejected = true; }
    if (!mismatchedPointerRejected)
        throw new InvalidDataException("Studio receipt reader accepted a stdout pointer that differs from the manifest artifact SHA.");
    string mutationSummary = "";
    if (pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v2" or "circuitweave.csharp-hls-atomic-receipt/v3" or
        "circuitweave.csharp-hls-atomic-receipt/v4" or "circuitweave.csharp-hls-atomic-receipt/v5" or
        "circuitweave.csharp-hls-atomic-receipt/v6")
    {
        StudioArtifactInspection atomicInspection = opened.Value.Artifacts.Single(item =>
            item.Artifact.Id == "csharp-hls-atomic-receipt" &&
            item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
        JsonObject tamperedAtomic = JsonNode.Parse(await File.ReadAllBytesAsync(atomicInspection.AbsolutePath))!.AsObject();
        tamperedAtomic["rtlLocationMap"]!["sha256"] = new string('0', 64);
        byte[] tamperedBytes = Encoding.UTF8.GetBytes(tamperedAtomic.ToJsonString());
        string tamperedSha = Convert.ToHexString(SHA256.HashData(tamperedBytes));
        string tamperedPath = Path.Combine(Path.GetTempPath(), "cw-atomic-receipt-mutation-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            if (pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v3" or "circuitweave.csharp-hls-atomic-receipt/v4" or
        "circuitweave.csharp-hls-atomic-receipt/v5" or "circuitweave.csharp-hls-atomic-receipt/v6")
            {
                JsonObject v2Mutation = JsonNode.Parse(await File.ReadAllBytesAsync(atomicInspection.AbsolutePath))!.AsObject();
                v2Mutation["schema"] = "circuitweave.csharp-hls-atomic-receipt/v2";
                // Exercise the v2 immutability guard with the forbidden value. A
                // v3 receipt may legitimately carry Unmapped when no independent
                // source-to-RTL relation has been established.
                v2Mutation["rtlMapping"] = "ExactLocationCandidate";
                byte[] v2Bytes = Encoding.UTF8.GetBytes(v2Mutation.ToJsonString());
                string v2Sha = Convert.ToHexString(SHA256.HashData(v2Bytes));
                await File.WriteAllBytesAsync(tamperedPath, v2Bytes);
                StudioArtifactReference v2Artifact = atomicInspection.Artifact with
                { Sha256 = v2Sha.ToLowerInvariant(), ByteLength = v2Bytes.Length };
                StudioArtifactInspection v2Inspection = atomicInspection with
                { Artifact = v2Artifact, AbsolutePath = tamperedPath, ActualSha256 = v2Sha, ActualSize = v2Bytes.Length };
                StudioWorkspaceSession v2Session = opened.Value with
                {
                    Project = opened.Value.Project with
                    {
                        Artifacts = opened.Value.Project.Artifacts.Select(item => item.Id == v2Artifact.Id &&
                            item.Kind == v2Artifact.Kind ? v2Artifact : item).ToArray()
                    },
                    Artifacts = opened.Value.Artifacts.Select(item => item == atomicInspection ? v2Inspection : item).ToArray()
                };
                bool exactV2Refused = false;
                try
                {
                    _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], v2Session,
                        args[4], args[5], v2Sha);
                }
                catch (InvalidDataException) { exactV2Refused = true; }
                if (!exactV2Refused)
                    throw new InvalidDataException("Studio accepted ExactLocationCandidate in immutable atomic receipt v2.");
                mutationSummary = " and refused ExactLocationCandidate under atomic receipt v2";
                JsonObject v3Mutation = JsonNode.Parse(await File.ReadAllBytesAsync(atomicInspection.AbsolutePath))!.AsObject();
                v3Mutation["schema"] = "circuitweave.csharp-hls-atomic-receipt/v3";
                v3Mutation["rtlMapping"] = "ExactLocationCandidate";
                byte[] v3Bytes = Encoding.UTF8.GetBytes(v3Mutation.ToJsonString());
                string v3Sha = Convert.ToHexString(SHA256.HashData(v3Bytes));
                await File.WriteAllBytesAsync(tamperedPath, v3Bytes);
                StudioArtifactReference v3Artifact = atomicInspection.Artifact with
                { Sha256 = v3Sha.ToLowerInvariant(), ByteLength = v3Bytes.Length };
                StudioArtifactInspection v3Inspection = atomicInspection with
                { Artifact = v3Artifact, AbsolutePath = tamperedPath, ActualSha256 = v3Sha, ActualSize = v3Bytes.Length };
                StudioWorkspaceSession v3Session = opened.Value with
                {
                    Project = opened.Value.Project with
                    {
                        Artifacts = opened.Value.Project.Artifacts.Select(item => item.Id == v3Artifact.Id &&
                            item.Kind == v3Artifact.Kind ? v3Artifact : item).ToArray()
                    },
                    Artifacts = opened.Value.Artifacts.Select(item => item == atomicInspection ? v3Inspection : item).ToArray()
                };
                bool exactV3Refused = false;
                try
                {
                    _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], v3Session,
                        args[4], args[5], v3Sha);
                }
                catch (InvalidDataException) { exactV3Refused = true; }
                if (!exactV3Refused)
                    throw new InvalidDataException("Studio accepted ExactLocationCandidate in atomic receipt v3 without its v4 location-map contract.");
                mutationSummary += " and refused ExactLocationCandidate under atomic receipt v3 without verifier evidence";
                File.Delete(tamperedPath);
            }
            await File.WriteAllBytesAsync(tamperedPath, tamperedBytes);
            StudioArtifactReference tamperedArtifact = atomicInspection.Artifact with
            { Sha256 = tamperedSha.ToLowerInvariant(), ByteLength = tamperedBytes.Length };
            StudioArtifactInspection replacementInspection = atomicInspection with
            { Artifact = tamperedArtifact, AbsolutePath = tamperedPath, ActualSha256 = tamperedSha, ActualSize = tamperedBytes.Length };
            StudioWorkspaceSession tamperedSession = opened.Value with
            {
                Project = opened.Value.Project with
                {
                    Artifacts = opened.Value.Project.Artifacts.Select(item => item.Id == tamperedArtifact.Id &&
                        item.Kind == tamperedArtifact.Kind ? tamperedArtifact : item).ToArray()
                },
                Artifacts = opened.Value.Artifacts.Select(item => item == atomicInspection ? replacementInspection : item).ToArray()
            };
            bool mapPinMutationRefused = false;
            try
            {
                _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], tamperedSession,
                    args[4], args[5], tamperedSha);
            }
            catch (InvalidDataException) { mapPinMutationRefused = true; }
            if (!mapPinMutationRefused)
                throw new InvalidDataException("Studio receipt reader accepted an atomic RTL location-map pin that differs from the manifest artifact.");
            mutationSummary += " and refused a mutated RTL location-map pin";

            if (pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v4" or "circuitweave.csharp-hls-atomic-receipt/v5" or
                "circuitweave.csharp-hls-atomic-receipt/v6")
            {
                JsonObject missingMapPin = JsonNode.Parse(await File.ReadAllBytesAsync(atomicInspection.AbsolutePath))!.AsObject();
                missingMapPin.Remove("rtlLocationMap");
                byte[] missingMapBytes = Encoding.UTF8.GetBytes(missingMapPin.ToJsonString());
                string missingMapSha = Convert.ToHexString(SHA256.HashData(missingMapBytes));
                await File.WriteAllBytesAsync(tamperedPath, missingMapBytes);
                StudioArtifactReference missingMapArtifact = atomicInspection.Artifact with
                { Sha256 = missingMapSha.ToLowerInvariant(), ByteLength = missingMapBytes.Length };
                StudioArtifactInspection missingMapInspection = atomicInspection with
                { Artifact = missingMapArtifact, AbsolutePath = tamperedPath, ActualSha256 = missingMapSha, ActualSize = missingMapBytes.Length };
                StudioWorkspaceSession missingMapSession = opened.Value with
                {
                    Project = opened.Value.Project with
                    {
                        Artifacts = opened.Value.Project.Artifacts.Select(item => item.Id == missingMapArtifact.Id &&
                            item.Kind == missingMapArtifact.Kind ? missingMapArtifact : item).ToArray()
                    },
                    Artifacts = opened.Value.Artifacts.Select(item => item == atomicInspection ? missingMapInspection : item).ToArray()
                };
                bool missingMapRefused = false;
                try
                {
                    _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], missingMapSession,
                        args[4], args[5], missingMapSha);
                }
                catch (InvalidDataException) { missingMapRefused = true; }
                if (!missingMapRefused)
                    throw new InvalidDataException("Studio accepted atomic receipt v4 without its required RTL location-map pin.");
                mutationSummary += " and refused a missing v4 location-map pin";

                StudioArtifactInspection evidenceInspection = opened.Value.Artifacts.Single(item =>
                    item.Artifact.Id == CSharpHlsPublicationEvidenceReader.ArtifactId &&
                    item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
                JsonObject evidenceDocument = JsonNode.Parse(await File.ReadAllBytesAsync(evidenceInspection.AbsolutePath))!.AsObject();
                async Task AssertEvidenceMapPinMutationRefused(string label, Action<JsonObject> mutate)
                {
                    JsonObject changed = (JsonObject)evidenceDocument.DeepClone();
                    mutate(changed);
                    byte[] changedBytes = Encoding.UTF8.GetBytes(changed.ToJsonString());
                    string changedSha = Convert.ToHexString(SHA256.HashData(changedBytes));
                    await File.WriteAllBytesAsync(tamperedPath, changedBytes);
                    StudioArtifactReference changedArtifact = evidenceInspection.Artifact with
                    { Sha256 = changedSha.ToLowerInvariant(), ByteLength = changedBytes.Length };
                    StudioArtifactInspection changedInspection = evidenceInspection with
                    { Artifact = changedArtifact, AbsolutePath = tamperedPath, ActualSha256 = changedSha, ActualSize = changedBytes.Length };
                    StudioWorkspaceSession changedSession = opened.Value with
                    {
                        Project = opened.Value.Project with
                        {
                            Artifacts = opened.Value.Project.Artifacts.Select(item => item.Id == changedArtifact.Id &&
                                item.Kind == changedArtifact.Kind ? changedArtifact : item).ToArray()
                        },
                        Artifacts = opened.Value.Artifacts.Select(item => item == evidenceInspection ? changedInspection : item).ToArray()
                    };
                    bool refused = false;
                    try
                    {
                        _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], changedSession,
                            args[4], args[5], pointerSha);
                    }
                    catch (InvalidDataException) { refused = true; }
                    finally { if (File.Exists(tamperedPath)) File.Delete(tamperedPath); }
                    if (!refused)
                        throw new InvalidDataException("Studio accepted publication-evidence v3 with " + label + ".");
                }
                await AssertEvidenceMapPinMutationRefused("a missing RTL location-map pin", value => value.Remove("rtlLocationMap"));
                await AssertEvidenceMapPinMutationRefused("a mismatched RTL location-map pin", value =>
                    value["rtlLocationMap"]!["sha256"] = new string('0', 64));
                await AssertEvidenceMapPinMutationRefused("ExactLocationCandidate without independent source-to-RTL proof", value =>
                    value["rtlMapping"] = "ExactLocationCandidate");
                mutationSummary += " and refused missing/mismatched publication-evidence v3 map pins";
            }

            if (pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v5" or "circuitweave.csharp-hls-atomic-receipt/v6")
            {
                JsonObject atomicDocument = JsonNode.Parse(await File.ReadAllBytesAsync(atomicInspection.AbsolutePath))!.AsObject();
                JsonNode? emissionPinNode = atomicDocument["backendEmission"];
                bool candidateEmission = responseRoot.GetProperty("receipt").GetProperty("rtl").GetProperty("status").GetString() == "CandidateOnly";
                if (!candidateEmission)
                {
                    if (emissionPinNode is not null)
                        throw new InvalidDataException("Atomic receipt v5 must leave backendEmission null when RTL was not emitted.");
                    mutationSummary += " and preserved null backend-emission evidence for non-emitted RTL";
                }
                else
                {
                    bool sourceLinkValid = pointerSchema == "circuitweave.csharp-hls-atomic-receipt/v6"
                        ? receipt.PublicationEvidence is { RtlMapping: "ExactLocationCandidate", SourceHwirRtlEvidence: not null }
                        : receipt.PublicationEvidence is { RtlMapping: "Unmapped" };
                    if (emissionPinNode is not JsonObject emissionPin ||
                        emissionPin["artifactId"]?.GetValue<string>() != "csharp-hls-backend-emission-evidence")
                        throw new InvalidDataException("Atomic receipt v5 is missing its backend-emission artifact pin.");
                    StudioArtifactInspection emissionInspection = opened.Value.Artifacts.Single(item =>
                        item.Artifact.Id == "csharp-hls-backend-emission-evidence" &&
                        item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
                    JsonObject emissionDocument = JsonNode.Parse(await File.ReadAllBytesAsync(emissionInspection.AbsolutePath))!.AsObject();
                    if (emissionDocument["schema"]?.GetValue<string>() != "circuitweave.csharp-hls-backend-emission-evidence/v1" ||
                        emissionDocument["status"]?.GetValue<string>() != "CandidateOnly" ||
                        emissionDocument["rootId"]?.GetValue<string>() != atomicDocument["rootId"]?.GetValue<string>() ||
                        emissionDocument["rtl"]?["sha256"]?.GetValue<string>() != atomicDocument["rtl"]?["sha256"]?.GetValue<string>() ||
                        !sourceLinkValid)
                        throw new InvalidDataException("Studio admitted backend-emission evidence with an incomplete HWIR→RTL handoff or a source mapping unsupported by the receipt version.");

                    string emissionTempPath = Path.Combine(Path.GetTempPath(), "cw-backend-emission-mutation-" + Guid.NewGuid().ToString("N") + ".json");
                    string atomicTempPath = Path.Combine(Path.GetTempPath(), "cw-backend-emission-receipt-mutation-" + Guid.NewGuid().ToString("N") + ".json");
                    async Task AssertEmissionMutationRefused(string label, Action<JsonObject> mutate)
                    {
                        JsonObject changedEmission = (JsonObject)emissionDocument.DeepClone();
                        mutate(changedEmission);
                        byte[] changedEmissionBytes = Encoding.UTF8.GetBytes(changedEmission.ToJsonString());
                        string changedEmissionSha = Convert.ToHexString(SHA256.HashData(changedEmissionBytes)).ToLowerInvariant();
                        JsonObject changedAtomic = (JsonObject)atomicDocument.DeepClone();
                        changedAtomic["backendEmission"]!["sha256"] = changedEmissionSha;
                        byte[] changedAtomicBytes = Encoding.UTF8.GetBytes(changedAtomic.ToJsonString());
                        string changedAtomicSha = Convert.ToHexString(SHA256.HashData(changedAtomicBytes)).ToLowerInvariant();
                        await File.WriteAllBytesAsync(emissionTempPath, changedEmissionBytes);
                        await File.WriteAllBytesAsync(atomicTempPath, changedAtomicBytes);

                        StudioArtifactReference changedEmissionArtifact = emissionInspection.Artifact with
                        { Sha256 = changedEmissionSha, ByteLength = changedEmissionBytes.Length };
                        StudioArtifactInspection changedEmissionInspection = emissionInspection with
                        { Artifact = changedEmissionArtifact, AbsolutePath = emissionTempPath,
                            ActualSha256 = changedEmissionSha, ActualSize = changedEmissionBytes.Length };
                        StudioArtifactReference changedAtomicArtifact = atomicInspection.Artifact with
                        { Sha256 = changedAtomicSha, ByteLength = changedAtomicBytes.Length };
                        StudioArtifactInspection changedAtomicInspection = atomicInspection with
                        { Artifact = changedAtomicArtifact, AbsolutePath = atomicTempPath,
                            ActualSha256 = changedAtomicSha, ActualSize = changedAtomicBytes.Length };
                        StudioWorkspaceSession changedSession = opened.Value with
                        {
                            Project = opened.Value.Project with
                            {
                                Artifacts = opened.Value.Project.Artifacts.Select(item =>
                                    item.Id == changedEmissionArtifact.Id && item.Kind == changedEmissionArtifact.Kind
                                        ? changedEmissionArtifact
                                        : item.Id == changedAtomicArtifact.Id && item.Kind == changedAtomicArtifact.Kind
                                            ? changedAtomicArtifact : item).ToArray()
                            },
                            Artifacts = opened.Value.Artifacts.Select(item => item == emissionInspection
                                ? changedEmissionInspection : item == atomicInspection ? changedAtomicInspection : item).ToArray()
                        };
                        bool refused = false;
                        try
                        {
                            _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], changedSession,
                                args[4], args[5], changedAtomicSha);
                        }
                        catch (InvalidDataException) { refused = true; }
                        finally
                        {
                            if (File.Exists(emissionTempPath)) File.Delete(emissionTempPath);
                            if (File.Exists(atomicTempPath)) File.Delete(atomicTempPath);
                        }
                        if (!refused)
                            throw new InvalidDataException("Studio accepted backend-emission evidence with " + label + ".");
                    }

                    await AssertEmissionMutationRefused("a different root identity", value => value["rootId"] = "other-root");
                    await AssertEmissionMutationRefused("a different canonical HWIR digest", value => value["hwir"]!["sha256"] = new string('0', 64));
                    await AssertEmissionMutationRefused("a different RTL artifact digest", value => value["rtl"]!["sha256"] = new string('0', 64));
                    await AssertEmissionMutationRefused("a different firtool executable digest", value => value["firtoolSha256"] = new string('0', 64));
                    await AssertEmissionMutationRefused("an unknown field", value => value["unexpected"] = true);

                    JsonObject missingEmissionPinDocument = (JsonObject)atomicDocument.DeepClone();
                    missingEmissionPinDocument.Remove("backendEmission");
                    byte[] missingEmissionPinBytes = Encoding.UTF8.GetBytes(missingEmissionPinDocument.ToJsonString());
                    string missingEmissionPinSha = Convert.ToHexString(SHA256.HashData(missingEmissionPinBytes)).ToLowerInvariant();
                    await File.WriteAllBytesAsync(atomicTempPath, missingEmissionPinBytes);
                    StudioArtifactReference missingEmissionPinArtifact = atomicInspection.Artifact with
                    { Sha256 = missingEmissionPinSha, ByteLength = missingEmissionPinBytes.Length };
                    StudioArtifactInspection missingEmissionPinInspection = atomicInspection with
                    { Artifact = missingEmissionPinArtifact, AbsolutePath = atomicTempPath,
                        ActualSha256 = missingEmissionPinSha, ActualSize = missingEmissionPinBytes.Length };
                    StudioWorkspaceSession missingEmissionPinSession = opened.Value with
                    {
                        Project = opened.Value.Project with
                        {
                            Artifacts = opened.Value.Project.Artifacts.Select(item =>
                                item.Id == missingEmissionPinArtifact.Id && item.Kind == missingEmissionPinArtifact.Kind
                                    ? missingEmissionPinArtifact : item).ToArray()
                        },
                        Artifacts = opened.Value.Artifacts.Select(item => item == atomicInspection
                            ? missingEmissionPinInspection : item).ToArray()
                    };
                    bool missingEmissionPinRefused = false;
                    try
                    {
                        _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], missingEmissionPinSession,
                            args[4], args[5], missingEmissionPinSha);
                    }
                    catch (InvalidDataException) { missingEmissionPinRefused = true; }
                    finally { if (File.Exists(atomicTempPath)) File.Delete(atomicTempPath); }
                    if (!missingEmissionPinRefused)
                        throw new InvalidDataException("Studio accepted atomic receipt v5 without its required backend-emission pin.");

                    StudioArtifactReference[] withoutEmissionReferences = opened.Value.Project.Artifacts
                        .Where(item => item.Id != emissionInspection.Artifact.Id || item.Kind != emissionInspection.Artifact.Kind).ToArray();
                    StudioWorkspaceSession missingEmissionSession = opened.Value with
                    {
                        Project = opened.Value.Project with { Artifacts = withoutEmissionReferences },
                        Artifacts = opened.Value.Artifacts.Where(item => item != emissionInspection).ToArray()
                    };
                    bool missingEmissionRefused = false;
                    try
                    {
                        _ = CSharpHlsProducerReceiptReader.Read(receiptBytes, args[3], missingEmissionSession,
                            args[4], args[5], pointerSha);
                    }
                    catch (InvalidDataException) { missingEmissionRefused = true; }
                    if (!missingEmissionRefused)
                        throw new InvalidDataException("Studio accepted v5 backend-emission evidence missing from the loaded manifest.");
                    mutationSummary += " and refused mismatched root/HWIR/RTL/firtool evidence, unknown fields, and a missing manifest artifact";
                }
            }

            StudioArtifactInspection mapInspection = opened.Value.Artifacts.Single(item =>
                item.Artifact.Id == CSharpHlsDesignIndexReader.LocationMapArtifactId &&
                item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
            StudioArtifactInspection indexInspection = opened.Value.Artifacts.Single(item =>
                item.Artifact.Id == CSharpHlsDesignIndexReader.ArtifactId &&
                item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance);
            byte[] designIndexBytes = await File.ReadAllBytesAsync(indexInspection.AbsolutePath);
            byte[] locationMapBytes = await File.ReadAllBytesAsync(mapInspection.AbsolutePath);
            AssertCSharpHlsSourceHwirMappingEvidence(opened.Value);
            if (pointerSchema == "circuitweave.csharp-hls-atomic-receipt/v5" &&
                opened.Value.SourceInventory is { } sourceInventory)
            {
                StudioSourceInventoryMember? helper = sourceInventory.Symbols.SelectMany(symbol => symbol.Members ?? [])
                    .SingleOrDefault(member => member.Id.Contains("Helper.Add(", StringComparison.Ordinal) &&
                        member.Locations.Any(location => location.File.EndsWith("helper.cs", StringComparison.OrdinalIgnoreCase)));
                if (helper is null)
                {
                    mutationSummary += "; helper location mutation is fixture-specific and absent from this captured source inventory";
                }
                else
                {
                StudioSourceInventory WithHelper(StudioSourceInventoryMember replacement) => sourceInventory with
                {
                    Symbols = sourceInventory.Symbols.Select(symbol => symbol with
                    {
                        Members = symbol.Members?.Select(member => member == helper ? replacement : member).ToArray()
                    }).ToArray()
                };
                bool HelperMutationRefused(StudioSourceInventory changed)
                {
                    try
                    {
                        _ = CSharpHlsDesignIndexReader.Read(designIndexBytes, opened.Value.Artifacts,
                            locationMapBytes, opened.Value.CapturedSourceTexts, opened.Value.RtlPreviews, changed);
                        return false;
                    }
                    catch (Exception error) when (error is InvalidDataException or JsonException) { return true; }
                }
                if (HelperMutationRefused(sourceInventory))
                    throw new InvalidDataException("Studio rejected the valid body-expression inventory point inside a matched helper declaration.");
                StudioSourceInventoryMember outsideDeclaration = helper with
                { Locations = helper.Locations.Select(location => location.File.EndsWith("helper.cs", StringComparison.OrdinalIgnoreCase)
                    ? location with { Line = 4, Column = 1 } : location).ToArray() };
                if (!HelperMutationRefused(WithHelper(outsideDeclaration)))
                    throw new InvalidDataException("Studio accepted a helper inventory location outside its matched declaration/body.");
                StudioSourceInventoryMember wrongSignature = helper with
                { Id = helper.Id.Replace("System.UInt32,System.UInt32", "System.UInt32", StringComparison.Ordinal) };
                if (!HelperMutationRefused(WithHelper(wrongSignature)))
                    throw new InvalidDataException("Studio accepted a helper inventory location with a mismatched member signature.");
                mutationSummary += " and admitted a body-expression inventory point while refusing outside-declaration and wrong-signature locations";
                }
            }
            mutationSummary += " and validated Partial source-to-HWIR rows while refusing tampered, empty, Unmapped-with-rows and incomplete evidence";
            void AssertMalformedMapRefused(string mutation, Action<JsonObject> mutate)
            {
                JsonObject mapDocument = JsonNode.Parse(locationMapBytes)!.AsObject();
                JsonArray mapRows = mapDocument["roots"]!.AsArray();
                JsonObject? exactRow = mapRows.Select(item => item!.AsObject())
                    .FirstOrDefault(row => row["status"]?.GetValue<string>() == "ExactLocationCandidate");
                mutate(exactRow ?? mapRows[0]!.AsObject());
                byte[] malformedBytes = Encoding.UTF8.GetBytes(mapDocument.ToJsonString());
                string malformedSha = Convert.ToHexString(SHA256.HashData(malformedBytes)).ToLowerInvariant();
                StudioArtifactReference malformedReference = mapInspection.Artifact with
                { Sha256 = malformedSha, ByteLength = malformedBytes.Length };
                StudioArtifactInspection malformedInspection = mapInspection with
                { Artifact = malformedReference, ActualSha256 = malformedSha, ActualSize = malformedBytes.Length };
                StudioArtifactInspection[] malformedArtifacts = opened.Value.Artifacts.Select(item =>
                    item == mapInspection ? malformedInspection : item).ToArray();
                bool refused = false;
                try
                {
                    _ = CSharpHlsDesignIndexReader.Read(designIndexBytes, malformedArtifacts, malformedBytes,
                        opened.Value.CapturedSourceTexts, opened.Value.RtlPreviews, opened.Value.SourceInventory);
                }
                catch (Exception error) when (error is InvalidDataException or JsonException) { refused = true; }
                if (!refused)
                    throw new InvalidDataException("Studio admitted an atomic location-map row with " + mutation + ".");
            }
            AssertMalformedMapRefused("an unknown field", row => row["unexpectedField"] = "unbound");
            AssertMalformedMapRefused("ExactLocationCandidate without independent source-to-RTL proof", row => row["status"] = "ExactLocationCandidate");
            AssertMalformedMapRefused("a missing required nullable field", row => row.Remove("reason"));
            AssertMalformedMapRefused("a wrong-typed endpoint", row => row["sourceLine"] = "not-an-integer");
            if (pointerSchema is "circuitweave.csharp-hls-atomic-receipt/v4" or "circuitweave.csharp-hls-atomic-receipt/v5")
                AssertMalformedMapRefused("an unmapped row carrying exact endpoints", row => { row["status"] = "Unmapped"; row["sourceLine"] = 1; row["rtlLine"] = 1; });
            mutationSummary += " and refused unknown/missing/wrong-type RTL location-map row fields";
            JsonObject duplicateRootMap = JsonNode.Parse(locationMapBytes)!.AsObject();
            duplicateRootMap["roots"]!.AsArray().Add(duplicateRootMap["roots"]!.AsArray()[0]!.DeepClone());
            byte[] duplicateRootBytes = Encoding.UTF8.GetBytes(duplicateRootMap.ToJsonString());
            string duplicateRootSha = Convert.ToHexString(SHA256.HashData(duplicateRootBytes)).ToLowerInvariant();
            StudioArtifactReference duplicateRootReference = mapInspection.Artifact with
            { Sha256 = duplicateRootSha, ByteLength = duplicateRootBytes.Length };
            StudioArtifactInspection duplicateRootInspection = mapInspection with
            { Artifact = duplicateRootReference, ActualSha256 = duplicateRootSha, ActualSize = duplicateRootBytes.Length };
            bool duplicateRootRefused = false;
            try
            {
                _ = CSharpHlsDesignIndexReader.Read(designIndexBytes,
                    opened.Value.Artifacts.Select(item => item == mapInspection ? duplicateRootInspection : item).ToArray(),
                    duplicateRootBytes, opened.Value.CapturedSourceTexts, opened.Value.RtlPreviews, opened.Value.SourceInventory);
            }
            catch (Exception error) when (error is InvalidDataException or JsonException) { duplicateRootRefused = true; }
            if (!duplicateRootRefused)
                throw new InvalidDataException("Studio admitted an ambiguous RTL location map with a duplicate root row.");
            mutationSummary += " and refused an ambiguous duplicate-root location map";
        }
        finally { if (File.Exists(tamperedPath)) File.Delete(tamperedPath); }
    }
    Console.WriteLine("PASS Studio loader admitted atomic receipt " + pointerSchema[^2..] +
        " and matched request/producer/source/HWIR/RTL pins" + mutationSummary + " · " + pointerSha);
    return;
}

static void RunRequestBoundPolicySmoke()
{
    RunHostProfileSchemaSmokeAsync().GetAwaiter().GetResult();
    ContractRequestBoundPolicySmoke.Run();
    Console.WriteLine("PASS managed ContractRequestBoundPolicySmoke.");
}

if (args.Length == 1 && args[0] == "--csharp-hls-run-policy-smoke")
{
    RunRequestBoundPolicySmoke();
    CSharpHlsRunPolicySmoke.Run();
    BaseRunPolicyBoundaryMatrix.Run();
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-project-capture-receipt-smoke")
{
    RunProjectCaptureReceiptSmoke();
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-publication-source-binding-smoke")
{
    static string Hash(byte[] value) => Convert.ToHexString(SHA256.HashData(value));
    static byte[] Inventory(byte[] source, byte[] generated, string? captureSha) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.source-coverage-index/v1",
        disposition = "incomplete-unqualified",
        semanticReportSha256 = new string('d', 64),
        captureVerification = new
        {
            schema = "circuitweave.source-capture-check/v1",
            status = "producer-reported-listed-inputs-match",
            semanticReportSha256 = new string('d', 64),
            sourceCaptureSha256 = captureSha,
            projectGraphSha256 = new string('e', 64),
            rootProject = captureSha is null ? "not-captured" : "matched",
            scope = "bounded test fixture"
        },
        capturedSourceFiles = new[]
        {
            new { path = "/source/main.cs", sha256 = Hash(source), length = (long)source.Length, relativePath = "main.cs" }
        },
        generatedSourceFiles = new[]
        {
            new { path = "Generated.g.cs", sha256 = Hash(generated), length = (long)generated.Length,
                generator = "Fixture.Generator", hintName = "Generated.g.cs" }
        }
    });
    static byte[] Captured(byte[] inventory, byte[] source, byte[] generated, string? inventoryShaOverride = null) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.captured-sources/v1",
            inventorySha256 = inventoryShaOverride ?? Hash(inventory),
            files = new[] { new { path = "/source/main.cs", bytes = Convert.ToBase64String(source) } },
            generatedFiles = new[] { new { path = "Generated.g.cs", bytes = Convert.ToBase64String(generated) } }
        });
    static void ExpectRefusal(byte[] inventory, byte[] captured, string inventorySha, string? captureSha, string description)
    {
        bool refused = false;
        try { CSharpHlsPublicationEvidenceReader.ValidateSourceArtifactBindings(inventory, captured, inventorySha, captureSha); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidDataException("Source artifact binding accepted " + description + ".");
    }

    byte[] source = Encoding.UTF8.GetBytes("class Main {}\n");
    byte[] generated = Encoding.UTF8.GetBytes("class Generated {}\n");
    string captureSha = new string('a', 64);
    byte[] capturedInventory = Inventory(source, generated, captureSha);
    string inventorySha = Hash(capturedInventory);
    CSharpHlsPublicationEvidenceReader.ValidateSourceArtifactBindings(capturedInventory,
        Captured(capturedInventory, source, generated), inventorySha, captureSha);
    byte[] directInventory = Inventory(source, generated, null);
    string directInventorySha = Hash(directInventory);
    CSharpHlsPublicationEvidenceReader.ValidateSourceArtifactBindings(directInventory,
        Captured(directInventory, source, generated), directInventorySha, null);
    ExpectRefusal(capturedInventory, Captured(capturedInventory, source, generated, new string('b', 64)),
        inventorySha, captureSha, "a captured-sources inventory pin mismatch");
    ExpectRefusal(capturedInventory, Captured(capturedInventory, Encoding.UTF8.GetBytes("class Other {}\n"), generated),
        inventorySha, captureSha, "source bytes that differ from inventory");
    ExpectRefusal(capturedInventory, Captured(capturedInventory, source, Encoding.UTF8.GetBytes("class OtherGenerated {}\n")),
        inventorySha, captureSha, "generated-source bytes that differ from inventory");
    ExpectRefusal(capturedInventory, Captured(capturedInventory, source, generated), inventorySha,
        new string('c', 64), "a capture SHA different from publication evidence");
    ExpectRefusal(directInventory, Captured(directInventory, source, generated), directInventorySha,
        captureSha, "a direct request inventory without a capture identity");
    Console.WriteLine("PASS source inventory/captured bytes bind by exact inventory SHA, source/generated path and SHA rows, with capture-backed and direct-request identities.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-generator-attestation-detection-smoke")
{
    byte[] v11Nested = """{"schemaVersion":"circuitweave.csharp-hls-request/v11","snapshot":{"projectReferences":[{"generatorAttestation":{"keyId":"test"}}]}}"""u8.ToArray();
    byte[] v12Nested = Encoding.UTF8.GetBytes(
        "{\"schemaVersion\":\"circuitweave.csharp-hls-request/v12\",\"captureSha256\":\"" + new string('a', 64) +
        "\",\"snapshot\":{\"languageVersion\":\"15.0\",\"projectReferences\":[{" +
        "\"languageVersion\":\"13.0\",\"generatorAttestation\":{\"keyId\":\"test\"}}]}}");
    byte[] v12NoAttestation = """{"schemaVersion":"circuitweave.csharp-hls-request/v12","snapshot":{"projectReferences":[{"languageVersion":"13.0"}]}}"""u8.ToArray();
    byte[] v13Nested = Encoding.UTF8.GetBytes(
        "{\"schemaVersion\":\"circuitweave.csharp-hls-request/v13\",\"captureSha256\":\"" + new string('a', 64) +
        "\",\"snapshot\":{\"languageVersion\":\"15.0\",\"outputType\":\"Library\",\"projectReferences\":[{" +
        "\"languageVersion\":\"13.0\",\"outputType\":\"Exe\",\"generatorAttestation\":{\"keyId\":\"test\"}}]}}");
    byte[] v13NoAttestation = """{"schemaVersion":"circuitweave.csharp-hls-request/v13","snapshot":{"projectReferences":[{"outputType":"Exe"}]}}"""u8.ToArray();
    byte[] v14NoAttestation = """{"schemaVersion":"circuitweave.csharp-hls-request/v14","snapshot":{"projectReferences":[{"outputType":"Exe"}]}}"""u8.ToArray();
    JsonNode v14AttestedNode = JsonNode.Parse(v14NoAttestation)!;
    v14AttestedNode["snapshot"]!["projectReferences"]![0]!["generatorAttestation"] = new JsonObject { ["keyId"] = "test" };
    byte[] v14Nested = Encoding.UTF8.GetBytes(v14AttestedNode.ToJsonString());
    if (!HostRequestTestBoundary.RequiresAttestation(v11Nested) ||
        !HostRequestTestBoundary.RequiresAttestation(v12Nested) ||
        !HostRequestTestBoundary.RequiresAttestation(v13Nested) ||
        !HostRequestTestBoundary.RequiresAttestation(v14Nested) ||
        HostRequestTestBoundary.RequiresAttestation(v12NoAttestation) ||
        HostRequestTestBoundary.RequiresAttestation(v13NoAttestation) ||
        HostRequestTestBoundary.RequiresAttestation(v14NoAttestation))
        throw new InvalidDataException("Nested generator-attestation detection did not preserve v11-v13 semantics.");
    Console.WriteLine("PASS v11-v14 nested generator attestations are detected; requests without attestations remain unmarked.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-nuget-build-effect-scope-smoke")
{
    const string nuGetProfileJson = """
        {"schema":"circuitweave.csharp-hls-nuget-build-effects/v1","profileId":"microsoft-codeanalysis-analyzers-no-added-inputs-v1","packages":[{"packageId":"Microsoft.CodeAnalysis.Analyzers","packageVersion":"5.9.0","archiveSha256":"3a1ff7ec1de65781d47c9c60742f7163a4e9ce9c09c701cd8202ded9a20d4995","archiveSha512":"ktyaB3RA4bupvge2hEB02C8aezUvLXT/JXC5Mn4O7iFGRsp4d2+em4Vt/l+rl1GGB018oZZ3uv9xJjNXqzRFwQ==","propsSha256":"d25190a84a35458f89cf84cec195300b240062949de184bcee55fb17991b4f23","targetsSha256":"235e78ad1fc681ae0d8fe9da3e748a66339914c7be31a6aa39e86e51d22747ba"}],"ruleVersionProperties":[{"name":"MicrosoftCodeAnalysisAnalyzersRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersCorrectnessRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersLibraryRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCompatibilityRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCorrectnessRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDesignRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDocumentationRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisLocalizationRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisPerformanceRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion","value":""}],"treatWarningsAsErrors":"false","skipGlobalAnalyzerConfigForPackage":"","skipAddAllResxFilesAsAdditionalFiles":"","embeddedResourceCount":0,"status":"NoAdditionalInputs","addedAnalyzerConfigPaths":[],"addedAdditionalFilePaths":[]}
        """;
    string requestJson = """
        {"schemaVersion":"circuitweave.csharp-hls-request/v14","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","compileItemMode":"SdkDefaults","languageVersion":"13.0","outputType":"Library","sources":[{}],"metadataReferences":[{}],"projectReferences":[{"languageVersion":"15.0","outputType":"Exe","sources":[{}],"metadataReferences":[{}],"generatorInputs":{"nuGetBuildEffects":@PROFILE@},"projectReferences":[]}]}}
        """.Replace("@PROFILE@", nuGetProfileJson, StringComparison.Ordinal);
    byte[] request = Encoding.UTF8.GetBytes(requestJson);
    string summary = StudioCSharpHlsRequestCaptureScope.Describe(request);
    if (!summary.Contains("2 project node(s)", StringComparison.Ordinal))
        throw new InvalidDataException("Request v14 with an exact NuGet build-effect profile was not admitted by the bounded request scope.");

    JsonObject missingProfile = JsonNode.Parse(requestJson)!.AsObject();
    missingProfile["snapshot"]!["projectReferences"]![0]!["generatorInputs"] = null;
    bool missingProfileRefused = false;
    try { _ = StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(missingProfile.ToJsonString())); }
    catch (InvalidDataException) { missingProfileRefused = true; }
    JsonObject changedPin = JsonNode.Parse(requestJson)!.AsObject();
    changedPin["snapshot"]!["projectReferences"]![0]!["generatorInputs"]!["nuGetBuildEffects"]!["packages"]![0]!["archiveSha256"] = new string('0', 64);
    bool changedPinRefused = false;
    try { _ = StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(changedPin.ToJsonString())); }
    catch (InvalidDataException) { changedPinRefused = true; }
    byte[] v13Smuggling = Encoding.UTF8.GetBytes(requestJson.Replace("request/v14", "request/v13", StringComparison.Ordinal));
    bool oldSchemaRefused = false;
    try { _ = StudioCSharpHlsRequestCaptureScope.Describe(v13Smuggling); }
    catch (InvalidDataException) { oldSchemaRefused = true; }
    string captureJson = """
        {"schemaVersion":"circuitweave.csharp-hls-sdk-project-capture/v8","status":"CapturedSdkEvaluatedCompileItems","coverage":"ProjectEvaluated","targetFramework":"net11.0","configuration":"Debug","graphRoot":"/input/project","useSdkRoslynForCompanion":false,"snapshot":{"languageVersion":"13.0","outputType":"Library","sources":[{}],"metadataReferences":[{}],"projectReferences":[{"languageVersion":"15.0","outputType":"Exe","generatorInputs":{"nuGetBuildEffects":@PROFILE@},"projectReferences":[]}]}}
        """.Replace("@PROFILE@", nuGetProfileJson, StringComparison.Ordinal);
    byte[] capture = Encoding.UTF8.GetBytes(captureJson);
    _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(capture, "net11.0", "Debug", "/input/project");
    string v7SmugglingText = captureJson.Replace("capture/v8", "capture/v7", StringComparison.Ordinal);
    bool oldCaptureRefused = false;
    try { _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(Encoding.UTF8.GetBytes(v7SmugglingText), "net11.0", "Debug", "/input/project"); }
    catch (InvalidDataException) { oldCaptureRefused = true; }
    JsonObject missingCaptureProfile = JsonNode.Parse(captureJson)!.AsObject();
    missingCaptureProfile["snapshot"]!["projectReferences"]![0]!["generatorInputs"] = null;
    bool missingCaptureProfileRefused = false;
    try { _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(Encoding.UTF8.GetBytes(missingCaptureProfile.ToJsonString()), "net11.0", "Debug", "/input/project"); }
    catch (InvalidDataException) { missingCaptureProfileRefused = true; }
    if (!missingProfileRefused || !changedPinRefused || !oldSchemaRefused || !oldCaptureRefused || !missingCaptureProfileRefused)
        throw new InvalidDataException("Capture/request scope accepted a missing, changed or old-schema-smuggled NuGet profile.");
    Console.WriteLine("PASS capture v8/request v14 require the exact pinned no-added-input NuGet profile; missing, mutated and legacy-schema smuggling refuse.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-v15-project-node-scope-smoke")
{
    const string nodeProfileJson = """
        {"schema":"circuitweave.csharp-hls-nuget-build-effects/v1","profileId":"microsoft-codeanalysis-analyzers-no-added-inputs-v1","packages":[{"packageId":"Microsoft.CodeAnalysis.Analyzers","packageVersion":"5.9.0","archiveSha256":"3a1ff7ec1de65781d47c9c60742f7163a4e9ce9c09c701cd8202ded9a20d4995","archiveSha512":"ktyaB3RA4bupvge2hEB02C8aezUvLXT/JXC5Mn4O7iFGRsp4d2+em4Vt/l+rl1GGB018oZZ3uv9xJjNXqzRFwQ==","propsSha256":"d25190a84a35458f89cf84cec195300b240062949de184bcee55fb17991b4f23","targetsSha256":"235e78ad1fc681ae0d8fe9da3e748a66339914c7be31a6aa39e86e51d22747ba"}],"ruleVersionProperties":[{"name":"MicrosoftCodeAnalysisAnalyzersRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersCorrectnessRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersLibraryRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCompatibilityRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisCorrectnessRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDesignRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisDocumentationRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisLocalizationRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisPerformanceRulesVersion","value":""},{"name":"MicrosoftCodeAnalysisAnalyzersMicrosoftCodeAnalysisReleaseTrackingRulesVersion","value":""}],"treatWarningsAsErrors":"false","skipGlobalAnalyzerConfigForPackage":"","skipAddAllResxFilesAsAdditionalFiles":"","embeddedResourceCount":0,"status":"NoAdditionalInputs","addedAnalyzerConfigPaths":[],"addedAdditionalFilePaths":[]}
        """;
    string request = """
        {"schemaVersion":"circuitweave.csharp-hls-request/v15","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","targetFramework":"net11.0","compileItemMode":"SdkDefaults","languageVersion":"15.0","outputType":"Library","generatorInputs":{"nuGetBuildEffects":@PROFILE@},"sources":[{"path":"src/Root.cs"}],"metadataReferences":[{"path":"refs/net11.0/System.Runtime.dll"}],"projectReferences":[{"projectId":"p-child","targetFramework":"netstandard2.0","globalPropertiesToRemove":[],"languageVersion":"15.0","outputType":"Library","sources":[{"path":"src/Child.cs"}],"metadataReferences":[{"path":"refs/netstandard2.0/System.Runtime.dll"}],"projectReferences":[]}]}}
        """.Replace("@PROFILE@", nodeProfileJson, StringComparison.Ordinal);
    string scope = StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(request));
    if (!scope.Contains("2 project node(s)", StringComparison.Ordinal))
        throw new InvalidDataException("Request v15 with a netstandard child was not admitted.");

    string Capture(string schema, string nodeTfm, string globals, string referencePath) =>
        "{\"schemaVersion\":\"" + schema + "\",\"status\":\"CapturedSdkEvaluatedCompileItems\",\"coverage\":\"ProjectEvaluated\",\"targetFramework\":\"net11.0\",\"configuration\":\"Debug\",\"graphRoot\":\"/input/project\",\"useSdkRoslynForCompanion\":false,\"snapshot\":{\"targetFramework\":\"net11.0\",\"languageVersion\":\"15.0\",\"outputType\":\"Library\",\"generatorInputs\":{\"nuGetBuildEffects\":" + nodeProfileJson + "},\"sources\":[{}],\"metadataReferences\":[{\"path\":\"refs/net11.0/System.Runtime.dll\"}],\"projectReferences\":[{\"projectId\":\"p-child\",\"targetFramework\":\"" + nodeTfm + "\",\"globalPropertiesToRemove\":" + globals + ",\"languageVersion\":\"15.0\",\"outputType\":\"Library\",\"sources\":[{}],\"metadataReferences\":[{\"path\":\"" + referencePath + "\"}],\"projectReferences\":[]}]}}";
    _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(Encoding.UTF8.GetBytes(Capture(
        "circuitweave.csharp-hls-sdk-project-capture/v9", "netstandard2.0", "[]",
        "refs/netstandard2.0/System.Runtime.dll")), "net11.0", "Debug", "/input/project");

    bool Refused(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }
    JsonObject duplicateGlobal = JsonNode.Parse(request)!.AsObject();
    duplicateGlobal["snapshot"]!["projectReferences"]![0]!["globalPropertiesToRemove"] = new JsonArray("A", "A");
    JsonObject unsortedGlobal = JsonNode.Parse(request)!.AsObject();
    unsortedGlobal["snapshot"]!["projectReferences"]![0]!["globalPropertiesToRemove"] = new JsonArray("Z", "A");
    JsonObject missingGlobal = JsonNode.Parse(request)!.AsObject();
    missingGlobal["snapshot"]!["projectReferences"]![0]!.AsObject().Remove("globalPropertiesToRemove");
    JsonObject oldRequestSmuggling = JsonNode.Parse(request)!.AsObject();
    oldRequestSmuggling["schemaVersion"] = "circuitweave.csharp-hls-request/v14";
    bool oldRequestRefused = Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(
        Encoding.UTF8.GetBytes(oldRequestSmuggling.ToJsonString())));
    bool duplicateRefused = Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(
        Encoding.UTF8.GetBytes(duplicateGlobal.ToJsonString())));
    bool unsortedRefused = Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(
        Encoding.UTF8.GetBytes(unsortedGlobal.ToJsonString())));
    bool missingRefused = Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(
        Encoding.UTF8.GetBytes(missingGlobal.ToJsonString())));
    bool wrongReferenceRefused = Refused(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encoding.UTF8.GetBytes(Capture(
        "circuitweave.csharp-hls-sdk-project-capture/v9", "netstandard2.0", "[]",
        "refs/net11.0/System.Runtime.dll")), "net11.0", "Debug", "/input/project"));
    bool oldCaptureRefused = Refused(() => CSharpHlsProducerHost.ValidateCaptureEnvelope(Encoding.UTF8.GetBytes(Capture(
        "circuitweave.csharp-hls-sdk-project-capture/v8", "netstandard2.0", "[]",
        "refs/netstandard2.0/System.Runtime.dll")), "net11.0", "Debug", "/input/project"));
    if (!oldRequestRefused || !duplicateRefused || !unsortedRefused || !missingRefused ||
        !wrongReferenceRefused || !oldCaptureRefused)
        throw new InvalidDataException("Studio accepted invalid v15/v9 node TFMs, edge metadata or old-schema smuggling.");
    Console.WriteLine("PASS capture v9/request v15 accept a netstandard child with canonical incoming-edge metadata and refuse wrong-TFM references, malformed edge arrays and v8/v14 smuggling.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-v16-framework-profile-smoke")
{
    const string frameworkProfileJson = """
        {"schema":"circuitweave.csharp-hls-framework-reference-profile/v1","frameworkIdentifier":".NETStandard","packageId":"NETStandard.Library","packageVersion":"2.0.3","packageArchiveSha256":"3eb87644f79bcffb3c0331dbdac3c7837265f2cdf58a7bfd93e431776f77c9ba","packageArchiveSha512":"e78f0cea69c14895b1b089644077dbce8631a626055d96522f4d29e061d8bfc3e48aa1419e74faf265b998612c03f721f5f0cef4690f824150a5689764dee601","packageContentHash":"st47PosZSHrjECdjeIzZQbzivYBJFv6P2nv4cj2ypdI204DO+vZ7l5raGMiX4eXMJ53RfOIg+/s4DHVZ54Nu2A==","assetsSha256":"a79ea349c3a5954958013624d42172cf5465258def1dd2dbe7f6bc9084a3b82c","targetsSha256":"7a23f0ce3bed999c432e9f786855795dfba6533b4fb33bdaf387f32215f2060d","referenceClosureSha256":"d2da572aad845443c131ec98f479c78d672531e7f6d6c3704dfe93838a8c39f2","referenceCount":113,"referenceBytes":3803656}
        """;
    JsonObject request = JsonNode.Parse("""
        {"schemaVersion":"circuitweave.csharp-hls-request/v16","captureSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","snapshot":{"coverage":"ProjectEvaluated","targetFramework":"net11.0","compileItemMode":"SdkDefaults","languageVersion":"15.0","outputType":"Library","sources":[],"metadataReferences":[],"projectReferences":[{"projectId":"child","targetFramework":"netstandard2.0","globalPropertiesToRemove":[],"languageVersion":"15.0","outputType":"Library","frameworkReferenceProfile":@PROFILE@,"sources":[],"metadataReferences":[],"projectReferences":[]}]}}
        """.Replace("@PROFILE@", frameworkProfileJson, StringComparison.Ordinal))!.AsObject();

    bool Refused(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }
    _ = StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(request.ToJsonString()));
    JsonObject old = (JsonObject)request.DeepClone();
    old["schemaVersion"] = "circuitweave.csharp-hls-request/v15";
    JsonObject wrongTfm = (JsonObject)request.DeepClone();
    wrongTfm["snapshot"]!["projectReferences"]![0]!["targetFramework"] = "net11.0";
    JsonObject wrongPackage = (JsonObject)request.DeepClone();
    wrongPackage["snapshot"]!["projectReferences"]![0]!["frameworkReferenceProfile"]!["packageVersion"] = "2.0.4";
    JsonObject missing = (JsonObject)request.DeepClone();
    missing["snapshot"]!["projectReferences"]![0]!.AsObject().Remove("frameworkReferenceProfile");
    if (!Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(old.ToJsonString()))) ||
        !Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(wrongTfm.ToJsonString()))) ||
        !Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(wrongPackage.ToJsonString()))) ||
        !Refused(() => StudioCSharpHlsRequestCaptureScope.Describe(Encoding.UTF8.GetBytes(missing.ToJsonString())))
    ) throw new InvalidDataException("Request v16 accepted old-schema smuggling or invalid framework-reference profile association.");
    Console.WriteLine("PASS request v16 requires the pinned framework profile on netstandard2.0 nodes and rejects wrong TFM/package and v15 smuggling.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-capture-envelope-smoke")
{
    const string stagedGraphRoot = "/input/project";
    byte[] v6Capture = """
        {"schemaVersion":"circuitweave.csharp-hls-sdk-project-capture/v6","status":"CapturedSdkEvaluatedCompileItems","coverage":"ProjectEvaluated","targetFramework":"net11.0","configuration":"Debug","graphRoot":"/input/project","useSdkRoslynForCompanion":false,"snapshot":{"languageVersion":"13.0","sources":[{}],"metadataReferences":[{}],"projectReferences":[{"languageVersion":"15.0","projectReferences":[]}]}}
        """u8.ToArray();
    (int sourceCount, int metadataCount) = CSharpHlsProducerHost.ValidateCaptureEnvelope(
        v6Capture, "net11.0", "Debug", stagedGraphRoot);
    if (sourceCount != 1 || metadataCount != 1)
        throw new InvalidDataException("Capture envelope validator returned incorrect source/reference counts.");
    Console.WriteLine("PASS capture v6 binds staged graphRoot, false SDK Roslyn profile and typed root/node language versions.");

    byte[][] invalidCaptures =
    [
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v6Capture).Replace("\"graphRoot\":\"/input/project\"", "\"graphRoot\":\"/input/other\"", StringComparison.Ordinal)),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v6Capture).Replace("\"useSdkRoslynForCompanion\":false", "\"useSdkRoslynForCompanion\":true", StringComparison.Ordinal)),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v6Capture).Replace("\"languageVersion\":\"13.0\"", "\"languageVersion\":\"14.0\"", StringComparison.Ordinal)),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v6Capture).Replace("\"languageVersion\":\"15.0\"", "\"sources\":[]", StringComparison.Ordinal))
    ];
    foreach (byte[] invalidCapture in invalidCaptures)
    {
        bool refused = false;
        try { _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(invalidCapture, "net11.0", "Debug", stagedGraphRoot); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidDataException("Capture envelope validator accepted a wrong root, marker or language profile.");
    }
    Console.WriteLine("PASS capture v6 refuses graphRoot mismatch, true SDK Roslyn selection, unsupported root language and missing child language.");
    byte[] v5WithUntypedLanguage = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v6Capture)
        .Replace("sdk-project-capture/v6", "sdk-project-capture/v5", StringComparison.Ordinal));
    bool unversionedLanguageRefused = false;
    try { _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(v5WithUntypedLanguage, "net11.0", "Debug", stagedGraphRoot); }
    catch (InvalidDataException) { unversionedLanguageRefused = true; }
    if (!unversionedLanguageRefused)
        throw new InvalidDataException("Capture v5 accepted v6 languageVersion fields.");
    Console.WriteLine("PASS older capture schemas cannot carry v6-only project languageVersion fields.");
    byte[] v7Capture = """
        {"schemaVersion":"circuitweave.csharp-hls-sdk-project-capture/v7","status":"CapturedSdkEvaluatedCompileItems","coverage":"ProjectEvaluated","targetFramework":"net11.0","configuration":"Debug","graphRoot":"/input/project","useSdkRoslynForCompanion":false,"snapshot":{"languageVersion":"13.0","outputType":"Library","sources":[{}],"metadataReferences":[{}],"projectReferences":[{"languageVersion":"15.0","outputType":"Exe","projectReferences":[]}]}}
        """u8.ToArray();
    _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(v7Capture, "net11.0", "Debug", stagedGraphRoot);
    foreach (byte[] invalid in new[]
    {
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v7Capture).Replace("\"outputType\":\"Exe\"", "\"outputType\":\"WinExe\"", StringComparison.Ordinal)),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v7Capture).Replace(",\"outputType\":\"Exe\"", "", StringComparison.Ordinal)),
        Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(v7Capture).Replace("sdk-project-capture/v7", "sdk-project-capture/v6", StringComparison.Ordinal))
    })
    {
        bool refused = false;
        try { _ = CSharpHlsProducerHost.ValidateCaptureEnvelope(invalid, "net11.0", "Debug", stagedGraphRoot); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidDataException("Capture envelope accepted invalid or unversioned outputType.");
    }
    Console.WriteLine("PASS capture v7 requires Library/Exe outputType on root and child; unsupported values and v6 field smuggling refuse.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-generator-graph-classifier")
{
    byte[] graphCapture = Encoding.UTF8.GetBytes("""
        {"snapshot":{"generatorInputs":{"analyzers":[]},"projectReferences":[{"projectId":"child","generatorInputs":{"analyzers":[{"path":"analyzer.dll"}]},"projectReferences":[]}]}}
        """);
    if (CSharpHlsGeneratorRouteHost.ClassifyCapture(graphCapture) != CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph)
        throw new Exception("Analyzer-bearing ProjectReference was not classified for the Core-owned graph route.");
    JsonNode observed = JsonNode.Parse(graphCapture)!;
    observed["snapshot"]!["projectReferences"]![0]!["generatorObservation"] = new JsonObject();
    bool observedNodeRefused = false;
    try { _ = CSharpHlsGeneratorRouteHost.ClassifyCapture(Encoding.UTF8.GetBytes(observed.ToJsonString())); }
    catch (InvalidDataException) { observedNodeRefused = true; }
    if (!observedNodeRefused)
        throw new Exception("A ProjectReference whose generators were already observed was accepted for a new route.");
    JsonNode duplicate = JsonNode.Parse(graphCapture)!;
    duplicate["snapshot"]!["projectReferences"]![0]!["projectId"] = "";
    bool malformedIdRefused = false;
    try { _ = CSharpHlsGeneratorRouteHost.ClassifyCapture(Encoding.UTF8.GetBytes(duplicate.ToJsonString())); }
    catch (InvalidDataException) { malformedIdRefused = true; }
    if (!malformedIdRefused) throw new Exception("Malformed ProjectReference ID was accepted by route classification.");
    Console.WriteLine("PASS analyzer-bearing ProjectReference enters the Core graph route; pre-observed and malformed nodes fail closed.");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-generator-route-receipt-smoke")
{
    GeneratorRouteReceiptSmoke.Run();
    return;
}
if (args.Length == 1 && args[0] == "--csharp-hls-generator-observation-bundle-smoke")
{
    GeneratorObservationBundleSmoke.Run();
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-generator-route-lock-v2-smoke")
{
    await GeneratorRouteLockV2Smoke.RunAsync();
    return;
}

if (args.Length == 3 && args[0] == "--validate-csharp-hls-generator-route-profile")
{
    CSharpHlsGeneratorRouteProfile routeProfile = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(args[1], args[2]);
    CSharpHlsGeneratorRouteRuntimeSnapshot route = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(routeProfile);
    Console.WriteLine($"PASS generator route profile and installed lock · {route.Files.Count} files · {route.TotalBytes} bytes · runtime {route.IdentitySha256}");
    return;
}

if (args.Length == 1 && args[0] == "--csharp-hls-capture-runtime-lock-smoke")
{
    await RunCaptureRuntimeLockSmokeAsync();
    return;
}
if (args.Length == 4 && args[0] == "--validate-csharp-hls-capture-runtime")
{
    CSharpHlsCaptureRuntimeSnapshot snapshot = await CSharpHlsCaptureRuntimeSnapshot.CaptureAsync(
        new CSharpHlsCaptureRuntimeProfile(args[1], args[2], args[3]));
    Console.WriteLine($"PASS locked capture runtime v2/v3 · SDK {snapshot.SdkVersion} · {snapshot.FileCount} files · {snapshot.TotalBytes} bytes · identity {snapshot.IdentitySha256}");
    return;
}
if (args.Length is 4 or 5 && args[0] == "--csharp-hls-generator-capture-live-host")
{
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(args[1]);
    if (local.GeneratorRouteProfile is null)
        throw new InvalidDataException("Exact-capture generator smoke requires the pinned Core route profile.");
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "external-tools.local.json"));
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap runtime is missing.");
    byte[] capture = await File.ReadAllBytesAsync(args[2]);
    byte[] context = await File.ReadAllBytesAsync(args[3]);
    string captureSha = Convert.ToHexString(SHA256.HashData(capture)).ToLowerInvariant();
    string contextSha = Convert.ToHexString(SHA256.HashData(context)).ToLowerInvariant();
    CSharpHlsGeneratorRouteRun? route = await CSharpHlsGeneratorRouteHost.RunApprovedAsync(
        local.GeneratorRouteProfile, local.ToRuntimeProfile(), capture, context,
        preview => Task.FromResult<CSharpHlsGeneratorRouteApproval?>(preview.ApproveOnce()));
    if (route is null || !string.Equals(route.Receipt.CaptureSha256, captureSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Core route did not bind the exact supplied capture bytes.");
    await using CSharpHlsProducerRunPreview producerPreview = await CSharpHlsProducerHost.PrepareAsync(
        local.ToRuntimeProfile(), host, route.FinalRequestBytes, generatorRouteRun: route);
    await using CSharpHlsProducerRun run = await CSharpHlsProducerHost.RunAsync(
        producerPreview, producerPreview.ApproveOnce());
    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(run.PublicationPath);
    if (!opened.Success || opened.Value is null || opened.Value.SourceInventory is null ||
        opened.Value.CapturedSourceTexts is not { Count: > 0 } ||
        !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) ||
        !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog))
        throw new InvalidDataException("Studio loader refused exact-capture generator publication: " + opened.Error);
    StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
        run.ProducerReceipt, run.HostReceipt.RequestSha256, opened.Value,
        run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
        run.AtomicReceiptSha256);
    if (receipt.PublicationEvidence is null ||
        !string.Equals(receipt.CaptureSha256, route.Receipt.AttachedCaptureSha256, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(route.Receipt.FinalHlsRequestSha256, run.HostReceipt.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(run.HostReceipt.GeneratorRouteReceiptSha256,
            Convert.ToHexString(SHA256.HashData(route.ReceiptBytes)).ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Producer receipt did not bind the exact attached capture, request and route receipt.");
    string retainedBundle = "NotRetained";
    if (args.Length == 5)
    {
        string destination = SafeToolPaths.RequireCanonicalAbsolute(args[4]);
        DirectoryInfo? ancestor = new DirectoryInfo(destination);
        bool underCoreArtifacts = false;
        for (DirectoryInfo? current = ancestor; current is not null; current = current.Parent)
            if (string.Equals(current.Name, "artifacts", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(current.Parent?.Name, "CircuitWeave-main", StringComparison.OrdinalIgnoreCase))
                underCoreArtifacts = true;
        if (!underCoreArtifacts) throw new InvalidDataException("Retained live-route output must be placed under Core artifacts.");
        if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Retained output destination already exists.");
        string parent = Path.GetDirectoryName(destination)!;
        SafeToolPaths.CheckComponentsNoLinks(parent, directory: true);
        string staging = destination + ".staging-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(staging);
        try
        {
            string sourceRoot = Path.GetDirectoryName(run.PublicationPath)!;
            string copiedRoot = Path.Combine(staging, "publication");
            Directory.CreateDirectory(copiedRoot);
            foreach (CSharpHlsHostOutputFile item in run.HostReceipt.OutputFiles)
            {
                if (Path.IsPathRooted(item.RelativePath) || item.RelativePath.Contains('\\') ||
                    item.RelativePath.Split('/').Any(part => part is "" or "." or ".."))
                    throw new InvalidDataException("Host receipt contains an unsafe publication-relative path.");
                string sourcePath = Path.GetFullPath(Path.Combine(sourceRoot, item.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
                string copyPath = Path.GetFullPath(Path.Combine(copiedRoot, item.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
                if (!sourcePath.StartsWith(Path.GetFullPath(sourceRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    !copyPath.StartsWith(Path.GetFullPath(copiedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Publication copy escaped its bounded root.");
                SafeToolPaths.CheckComponentsNoLinks(sourcePath, directory: false);
                if ((File.GetAttributes(sourcePath) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Publication copy source became a reparse point after host inspection.");
                Directory.CreateDirectory(Path.GetDirectoryName(copyPath)!);
                await using FileStream input = new(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length != item.Bytes || input.Length > CSharpHlsProducerHost.MaximumPublicationBytes)
                    throw new InvalidDataException("Publication output changed or exceeded its pinned byte count during retention.");
                await using (FileStream output = new(copyPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    await input.CopyToAsync(output);
                    await output.FlushAsync();
                }
                await using FileStream verify = new(copyPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (!Convert.ToHexString(await SHA256.HashDataAsync(verify)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Retained publication file SHA differs from the host receipt.");
            }
            byte[] hostReceiptBytes = JsonSerializer.SerializeToUtf8Bytes(run.HostReceipt);
            byte[] producerReceiptBytes = run.ProducerReceipt.ToArray();
            byte[] producerResponseBytes = run.ProducerResponse.ToArray();
            byte[] routeReceiptBytes = route.ReceiptBytes.ToArray();
            string stdoutSha = Convert.ToHexString(SHA256.HashData(producerResponseBytes)).ToLowerInvariant();
            if (!stdoutSha.Equals(run.HostReceipt.StandardOutputSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Retained producer response bytes differ from the host-observed stdout SHA.");

            string sourceCapturePath = Path.GetFullPath(args[2]);
            string sourceContextPath = Path.GetFullPath(args[3]);
            byte[] currentSourceCapture = await File.ReadAllBytesAsync(sourceCapturePath);
            byte[] currentSourceContext = await File.ReadAllBytesAsync(sourceContextPath);
            if (currentSourceCapture.LongLength != capture.LongLength ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(currentSourceCapture), SHA256.HashData(capture)) ||
                currentSourceContext.LongLength != context.LongLength ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(currentSourceContext), SHA256.HashData(context)))
                throw new InvalidDataException("Retained generator-route source inputs changed after the route consumed their pinned bytes.");

            string attachedCaptureSha = Convert.ToHexString(SHA256.HashData(route.AttachedCaptureBytes)).ToLowerInvariant();
            string finalRequestSha = Convert.ToHexString(SHA256.HashData(route.FinalRequestBytes)).ToLowerInvariant();
            string routeReceiptSha = Convert.ToHexString(SHA256.HashData(routeReceiptBytes)).ToLowerInvariant();
            CSharpHlsGeneratorRouteReceipt hostRouteReceipt = run.HostReceipt.GeneratorRouteReceipt ??
                throw new InvalidDataException("Producer host receipt is missing the validated generator-route receipt.");
            byte[] hostRouteReceiptBytes = run.HostReceipt.GeneratorRouteReceiptBytes ??
                throw new InvalidDataException("Producer host receipt is missing the exact generator-route receipt bytes.");
            if (!attachedCaptureSha.Equals(route.AttachedCaptureSha256, StringComparison.OrdinalIgnoreCase) ||
                !attachedCaptureSha.Equals(route.Receipt.AttachedCaptureSha256, StringComparison.OrdinalIgnoreCase) ||
                !attachedCaptureSha.Equals(hostRouteReceipt.AttachedCaptureSha256, StringComparison.OrdinalIgnoreCase) ||
                !attachedCaptureSha.Equals(receipt.CaptureSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestSha.Equals(route.FinalRequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestSha.Equals(route.Receipt.FinalHlsRequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestSha.Equals(hostRouteReceipt.FinalHlsRequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestSha.Equals(run.HostReceipt.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestSha.Equals(receipt.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !routeReceiptSha.Equals(route.ReceiptSha256, StringComparison.OrdinalIgnoreCase) ||
                !routeReceiptSha.Equals(run.HostReceipt.GeneratorRouteReceiptSha256, StringComparison.OrdinalIgnoreCase) ||
                !routeReceiptSha.Equals(Convert.ToHexString(SHA256.HashData(hostRouteReceiptBytes)), StringComparison.OrdinalIgnoreCase) ||
                !hostRouteReceiptBytes.AsSpan().SequenceEqual(routeReceiptBytes) ||
                !route.Receipt.ProducerImageSha256.Equals(run.HostReceipt.ProducerImageSha256, StringComparison.OrdinalIgnoreCase) ||
                !route.Receipt.ProducerImageSha256.Equals(receipt.ProducerImageSha256, StringComparison.OrdinalIgnoreCase) ||
                !route.Receipt.ProducerSourceSnapshotSha256.Equals(run.HostReceipt.ProducerSourceSnapshotSha256, StringComparison.OrdinalIgnoreCase) ||
                !route.Receipt.ProducerSourceSnapshotSha256.Equals(receipt.ProducerSourceSnapshotSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Fresh generator-route input digests do not match the validated route receipt, producer receipt and host receipt.");

            static async Task<(long ByteLength, string Sha256)> WriteAndVerifyExactAsync(string path, byte[] bytes)
            {
                await using (FileStream output = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                    65536, FileOptions.WriteThrough))
                {
                    await output.WriteAsync(bytes);
                    await output.FlushAsync();
                    output.Flush(flushToDisk: true);
                }
                byte[] written = await File.ReadAllBytesAsync(path);
                if (written.LongLength != bytes.LongLength || !written.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("Staged generator-route evidence bytes differ from the validated in-memory bytes.");
                return (written.LongLength, Convert.ToHexString(SHA256.HashData(written)).ToLowerInvariant());
            }

            const string attachedCaptureRelativePath = "generator-route-inputs/attached-capture.json";
            const string finalRequestRelativePath = "generator-route-inputs/final-request.json";
            const string observationBundleRelativePath = "generator-route-observations/observation-bundle.zip";
            string routeInputsRoot = Path.Combine(staging, "generator-route-inputs");
            Directory.CreateDirectory(routeInputsRoot);
            (long attachedCaptureBytes, string attachedCaptureFileSha) = await WriteAndVerifyExactAsync(
                Path.Combine(routeInputsRoot, "attached-capture.json"), route.AttachedCaptureBytes);
            (long finalRequestBytes, string finalRequestFileSha) = await WriteAndVerifyExactAsync(
                Path.Combine(routeInputsRoot, "final-request.json"), route.FinalRequestBytes);
            string observationRoot = Path.Combine(staging, "generator-route-observations");
            Directory.CreateDirectory(observationRoot);
            (long observationBundleBytes, string observationBundleSha) = await WriteAndVerifyExactAsync(
                Path.Combine(observationRoot, "observation-bundle.zip"), route.ObservationBundleBytes);
            if (!attachedCaptureFileSha.Equals(attachedCaptureSha, StringComparison.OrdinalIgnoreCase) ||
                !attachedCaptureFileSha.Equals(route.Receipt.AttachedCaptureSha256, StringComparison.OrdinalIgnoreCase) ||
                !attachedCaptureFileSha.Equals(hostRouteReceipt.AttachedCaptureSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestFileSha.Equals(finalRequestSha, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestFileSha.Equals(run.HostReceipt.RequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !finalRequestFileSha.Equals(hostRouteReceipt.FinalHlsRequestSha256, StringComparison.OrdinalIgnoreCase) ||
                !observationBundleSha.Equals(route.ObservationBundleSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Staged generator-route evidence digests differ from the validated route and producer receipts.");
            byte[] routeInputEvidence = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.studio.generator-route-input-evidence/v1",
                sourceInputs = new
                {
                    capture = new { path = sourceCapturePath, byteLength = capture.LongLength, sha256 = captureSha },
                    semanticContext = new { path = sourceContextPath, byteLength = context.LongLength, sha256 = contextSha }
                },
                attachedCapture = new { path = attachedCaptureRelativePath, byteLength = attachedCaptureBytes, sha256 = attachedCaptureFileSha },
                finalRequest = new { path = finalRequestRelativePath, byteLength = finalRequestBytes, sha256 = finalRequestFileSha },
                routeReceipt = new { path = "generator-route-receipt.json", byteLength = routeReceiptBytes.LongLength, sha256 = routeReceiptSha },
                producerRequestSha256 = run.HostReceipt.RequestSha256,
                producerImageSha256 = run.HostReceipt.ProducerImageSha256,
                producerSourceSnapshotSha256 = run.HostReceipt.ProducerSourceSnapshotSha256
            }, new JsonSerializerOptions { WriteIndented = true });
            await WriteAndVerifyExactAsync(Path.Combine(staging, "generator-route-input-evidence.v1.json"), routeInputEvidence);
            byte[] routeInputEvidenceV2 = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.studio.generator-route-input-evidence/v2",
                priorEvidence = new
                {
                    path = "generator-route-input-evidence.v1.json",
                    byteLength = routeInputEvidence.LongLength,
                    sha256 = Convert.ToHexString(SHA256.HashData(routeInputEvidence)).ToLowerInvariant()
                },
                observationBundle = new
                {
                    path = observationBundleRelativePath,
                    byteLength = observationBundleBytes,
                    sha256 = observationBundleSha,
                    routeReceiptSha256 = routeReceiptSha,
                    stepCount = route.Receipt.Steps.Count,
                    signatureValidation = "Core attach-generated validated signed per-node attestations before the successful route receipt; Studio revalidated bundle contents against route-receipt SHA pins."
                }
            }, new JsonSerializerOptions { WriteIndented = true });
            (long routeInputEvidenceV2Bytes, string routeInputEvidenceV2Sha) = await WriteAndVerifyExactAsync(
                Path.Combine(staging, "generator-route-input-evidence.v2.json"), routeInputEvidenceV2);

            await File.WriteAllBytesAsync(Path.Combine(staging, "producer-response.stdout.json"), producerResponseBytes);
            await File.WriteAllBytesAsync(Path.Combine(staging, "producer-receipt.json"), producerReceiptBytes);
            await File.WriteAllBytesAsync(Path.Combine(staging, "host-receipt.json"), hostReceiptBytes);
            await File.WriteAllBytesAsync(Path.Combine(staging, "generator-route-receipt.json"), routeReceiptBytes);
            string copiedManifest = Path.Combine(copiedRoot, "studio.project.json");
            StudioLoadResult<StudioWorkspaceSession> copiedOpen = await new StudioWorkspaceLoader().OpenAsync(copiedManifest);
            if (!copiedOpen.Success || copiedOpen.Value is null)
                throw new InvalidDataException("Studio loader refused the retained copied publication: " + copiedOpen.Error);
            _ = CSharpHlsProducerReceiptReader.Read(
                producerReceiptBytes, run.HostReceipt.RequestSha256, copiedOpen.Value,
                run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
                run.AtomicReceiptSha256);
            string loaderReceiptPath = Path.Combine(staging, "loader-acceptance.v1.json");
            await LoaderAcceptanceReceiptSmoke.WriteAsync(
                loaderReceiptPath, copiedManifest,
                producerReceiptBytes, run.HostReceipt.RequestSha256, copiedOpen.Value,
                run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
                run.AtomicReceiptSha256, run.HostReceipt.OutputFiles);
            byte[] loaderReceiptBytes = await File.ReadAllBytesAsync(loaderReceiptPath);
            string loaderReceiptSha256 = Convert.ToHexString(SHA256.HashData(loaderReceiptBytes)).ToLowerInvariant();
            string copiedManifestSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(copiedManifest))).ToLowerInvariant();
            byte[] retainedEvidence = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.studio.csharp-hls-retained-live-handoff/v3",
                status = "CandidateOnly", requestSha256 = receipt.RequestSha256,
                captureSha256 = receipt.CaptureSha256, producerImageSha256 = receipt.ProducerImageSha256,
                producerSourceSnapshotSha256 = receipt.ProducerSourceSnapshotSha256,
                producerResponse = new { path = "producer-response.stdout.json", byteLength = producerResponseBytes.LongLength, sha256 = stdoutSha },
                producerReceipt = new { path = "producer-receipt.json", byteLength = producerReceiptBytes.LongLength, sha256 = Convert.ToHexString(SHA256.HashData(producerReceiptBytes)).ToLowerInvariant() },
                hostReceipt = new { path = "host-receipt.json", byteLength = hostReceiptBytes.LongLength, sha256 = Convert.ToHexString(SHA256.HashData(hostReceiptBytes)).ToLowerInvariant() },
                generatorRouteReceipt = new { path = "generator-route-receipt.json", byteLength = routeReceiptBytes.LongLength, sha256 = Convert.ToHexString(SHA256.HashData(routeReceiptBytes)).ToLowerInvariant() },
                generatorRouteInputEvidence = new { path = "generator-route-input-evidence.v2.json", byteLength = routeInputEvidenceV2Bytes, sha256 = routeInputEvidenceV2Sha },
                generatorObservationBundle = new { path = observationBundleRelativePath, byteLength = observationBundleBytes, sha256 = observationBundleSha, routeReceiptSha256 = routeReceiptSha },
                publication = new { manifestPath = "publication/studio.project.json", manifestSha256 = copiedManifestSha, snapshotSha256 = receipt.SnapshotSha256,
                    fileCount = run.HostReceipt.OutputFiles.Count, totalBytes = run.HostReceipt.OutputFiles.Sum(file => file.Bytes),
                    files = run.HostReceipt.OutputFiles.Select(file => new { path = "publication/" + file.RelativePath, file.Bytes, sha256 = file.Sha256 }).ToArray() },
                loaderReceipt = new { path = "loader-acceptance.v1.json", byteLength = loaderReceiptBytes.LongLength, sha256 = loaderReceiptSha256 },
                routeReceiptSha256 = run.HostReceipt.GeneratorRouteReceiptSha256,
                atomicReceiptSha256 = run.AtomicReceiptSha256,
                rtlStatus = receipt.PublicationEvidence!.RtlStatus, rtlMapping = receipt.PublicationEvidence.RtlMapping,
                verification = "NotRun", qualification = "CandidateOnly"
            }, new JsonSerializerOptions { WriteIndented = true });
            await WriteAndVerifyExactAsync(Path.Combine(staging, "retained-handoff.json"), retainedEvidence);
            Directory.Move(staging, destination);
            retainedBundle = destination;
        }
        catch
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            throw;
        }
    }
    else run.KeepPublication();
    Console.WriteLine("PASS exact capture SHA -> Core v2 generator route -> request/factory -> producer -> Studio loader · capture " +
        captureSha + " · attached " + route.Receipt.AttachedCaptureSha256 + " · request " + receipt.RequestSha256 +
        " · route receipt " + run.HostReceipt.GeneratorRouteReceiptSha256 + " · manifest " + receipt.ManifestSha256 +
        " · snapshot " + receipt.SnapshotSha256 + " · retained " + retainedBundle);
    return;
}
if (args.Length is 5 or 7 && args[0] == "--validate-csharp-hls-generator-route-runtime")
{
    bool provenanceRoute = args.Length == 7;
    CSharpHlsGeneratorRouteProfile routeProfile = new(
        provenanceRoute ? CSharpHlsGeneratorRouteHost.ProfileSchemaV2 : CSharpHlsGeneratorRouteHost.ProfileSchema,
        "Ubuntu", args[1], args[2], args[3], args[4],
        "C:\\pins.json", new string('0', 64), "C:\\trusted-public-key.pem", new string('0', 64),
        "smoke-key", "/sys/fs/cgroup", "/root/cw-roslyn/staging", "/etc/circuitweave",
        "/etc/cw-roslyn/generator-attestation-private.pem")
    {
        SourceHead = provenanceRoute ? args[5] : null,
        ProducerImageSha256 = provenanceRoute ? args[6] : null
    };
    CSharpHlsGeneratorRouteRuntimeSnapshot routeRuntime =
        await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(routeProfile);
    Console.WriteLine($"PASS complete locked Core generator-route root · {routeRuntime.Files.Count} files · {routeRuntime.TotalBytes} bytes · {routeRuntime.IdentitySha256}");
    return;
}
if (args.Length is 6 or 7 && args[0] == "--csharp-hls-project-capture-live-host")
{
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(args[1]);
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "external-tools.local.json"));
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap profile is missing.");
    CSharpHlsProjectCaptureRun? capture = await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(
        local.ToRuntimeProfile(), host, local.ToCaptureRuntimeProfile(), args[2], args[3], args[4], args[5],
        preview => Task.FromResult<CSharpHlsProjectCaptureApproval?>(preview.ApproveOnce()));
    if (capture is null || capture.CaptureBytes.Length != capture.HostReceipt.CaptureBytes ||
        !string.Equals(Convert.ToHexString(SHA256.HashData(capture.CaptureBytes)), capture.CaptureSha256,
            StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(capture.CaptureSha256, capture.HostReceipt.CaptureSha256, StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Live Core project capture did not return the exact host-receipted capture bytes.");
    if (args.Length == 7)
    {
        string captureOutputPath = Path.GetFullPath(args[6]);
        if (File.Exists(captureOutputPath) || Directory.Exists(captureOutputPath))
            throw new IOException("Requested capture output already exists.");
        await using FileStream captureOutput = new(captureOutputPath, FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough);
        await captureOutput.WriteAsync(capture.CaptureBytes);
        await captureOutput.FlushAsync();
    }
    Console.WriteLine($"PASS bounded project capture · {capture.HostReceipt.TargetFramework}/{capture.HostReceipt.Configuration} · {capture.HostReceipt.CapturedSourceCount} sources · capture {capture.CaptureSha256} · evaluator {capture.HostReceipt.CaptureRuntimeIdentitySha256}" +
        (args.Length == 7 ? " · frozen bytes " + Path.GetFullPath(args[6]) : ""));
    return;
}

if (args.Length == 1 && args[0] == "--intel8080-runtime-lock-smoke")
{
    await Intel8080RuntimeLockSmoke.RunAsync();
    return;
}
if (args.Length == 4 && args[0] == "--validate-intel8080-runtime")
{
    var verified = await Intel8080BridgeRuntimeLock.VerifyAsync(args[1], args[2], args[3]);
    Console.WriteLine($"PASS Intel8080 Bridge runtime: {verified.Files.Count} pinned files · lock {verified.LockSha256} · no executable launched.");
    return;
}
if (args.Length == 4 && args[0] == "--intel8080-receipt-smoke")
{
    await Intel8080ReceiptSmoke.RunAsync(args[1], args[2], args[3]);
    return;
}
if (args.Length == 7 && args[0] == "--intel8080-stage-smoke")
{
    await Intel8080StageSmoke.RunAsync(args[1], args[2], args[3], args[4], args[5], args[6]);
    return;
}
if (args.Length == 4 && args[0] == "--intel8080-envelope-smoke")
{
    await Intel8080EnvelopeSmoke.RunAsync(args[1], args[2], args[3]);
    return;
}
if (args.Length == 1 && args[0] == "--csharp-hls-receipt-toolchain-smoke")
{
    const string firtoolSha = "bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2";
    const string requestJson = """
        {"toolchain":{"sdkVersion":"11.0.100","languageVersion":"15.0","roslynVersion":"5.12.0.0","backendId":"circt","circtExecutablePath":"/usr/local/bin/cw-firtool-1.160.0","circtExecutableSha256":"bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2"}}
        """;
    const string goodReceiptJson = """
        {"schema":"circuitweave.csharp-hls-receipt/v1","toolchain":{"sdkVersion":"11.0.100","languageVersion":"15.0","roslynVersion":"5.12.0.0","backendId":"circt","firtoolVersion":"1.160.0","firtoolSha256":"bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2"},"rtl":{"status":"CandidateOnly","firtoolSha256":"bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2"}}
        """;
    CSharpHlsProducerRuntimeProfile testProfile = new("Ubuntu", "C:\\runtime", "C:\\lock.json",
        new string('a', 64), new string('b', 40), "/usr/local/bin/cw-firtool-1.160.0", firtoolSha, "1.160.0");
    byte[] requestBytes = Encoding.UTF8.GetBytes(requestJson);
    HostRequestTestBoundary.ValidateToolchain(requestBytes, testProfile);
    JsonObject wrongPathRequest = JsonNode.Parse(requestJson)!.AsObject();
    wrongPathRequest["toolchain"]!["circtExecutablePath"] = "/usr/local/libexec/circuitweave-p00/firtool-1.160.0/bin/firtool";
    bool wrongPathRejectedWithDetails = false;
    try
    {
        HostRequestTestBoundary.ValidateToolchain(
            Encoding.UTF8.GetBytes(wrongPathRequest.ToJsonString()), testProfile);
    }
    catch (InvalidDataException error)
    {
        wrongPathRejectedWithDetails = error.Message.Contains("/usr/local/libexec/circuitweave-p00/firtool-1.160.0/bin/firtool", StringComparison.Ordinal) &&
            error.Message.Contains("/usr/local/bin/cw-firtool-1.160.0", StringComparison.Ordinal);
    }
    if (!wrongPathRejectedWithDetails) throw new Exception("Mismatched Core firtool path was not refused with request and profile paths.");
    CSharpHlsProducerHost.ValidateProducerReceiptToolchain(Encoding.UTF8.GetBytes(goodReceiptJson), requestBytes, testProfile);
    JsonObject badReceipt = JsonNode.Parse(goodReceiptJson)!.AsObject();
    JsonObject badRtl = badReceipt["rtl"]?.AsObject() ?? throw new InvalidDataException("Test receipt omitted RTL.");
    badRtl["firtoolSha256"] = new string('0', 64);
    bool wrongRtlPinRejected = false;
    try
    {
        CSharpHlsProducerHost.ValidateProducerReceiptToolchain(
            Encoding.UTF8.GetBytes(badReceipt.ToJsonString()), requestBytes, testProfile);
    }
    catch (InvalidDataException) { wrongRtlPinRejected = true; }
    if (!wrongRtlPinRejected) throw new Exception("Mismatched Core RTL receipt firtool SHA was accepted.");
    Console.WriteLine("PASS Core request path mismatch names request and profile paths; receipt toolchain pin matches; mismatched RTL firtool SHA refused.");
    return;
}
if (args.Length == 4 && args[0] == "--csharp-hls-host-profile")
{
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(args[1]);
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(args[2]);
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL sandbox profile is missing.");
    byte[] request = await File.ReadAllBytesAsync(args[3]);
    byte[] projectAttestationRequest = Encoding.UTF8.GetBytes(
        "{\"schemaVersion\":\"circuitweave.csharp-hls-request/v11\",\"snapshot\":{" +
        "\"projectReferences\":[{\"generatorAttestation\":{\"keyId\":\"test\"}}]}}");
    bool nestedAttestationRequiresKey = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareAsync(local.ToRuntimeProfile() with
        {
            GeneratorAttestationPublicKeyPath = null,
            GeneratorAttestationPublicKeySha256 = null,
            GeneratorAttestationKeyId = null
        }, host, projectAttestationRequest);
    }
    catch (InvalidDataException error)
    {
        nestedAttestationRequiresKey = error.Message.Contains("generator attestation public key", StringComparison.Ordinal);
    }
    if (!nestedAttestationRequiresKey)
        throw new Exception("A v11 ProjectReference generator attestation was not recognized as requiring the pinned key.");
    Console.WriteLine("PASS v11 ProjectReference generator attestation requires the separately pinned trust key.");
    byte[] v12ProjectAttestationRequest = Encoding.UTF8.GetBytes(
        "{\"schemaVersion\":\"circuitweave.csharp-hls-request/v12\",\"captureSha256\":\"" + new string('a', 64) +
        "\",\"snapshot\":{\"languageVersion\":\"15.0\",\"projectReferences\":[{" +
        "\"languageVersion\":\"13.0\",\"generatorAttestation\":{\"keyId\":\"test\"}}]}}");
    bool v12NestedAttestationRequiresKey = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareAsync(local.ToRuntimeProfile() with
        {
            GeneratorAttestationPublicKeyPath = null,
            GeneratorAttestationPublicKeySha256 = null,
            GeneratorAttestationKeyId = null
        }, host, v12ProjectAttestationRequest);
    }
    catch (InvalidDataException error)
    {
        v12NestedAttestationRequiresKey = error.Message.Contains("generator attestation public key", StringComparison.Ordinal);
    }
    if (!v12NestedAttestationRequiresKey)
        throw new Exception("A v12 ProjectReference generator attestation was not recognized as requiring the pinned key.");
    Console.WriteLine("PASS v12 ProjectReference generator attestation requires the separately pinned trust key.");
    bool badPinRejected = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareAsync(local.ToRuntimeProfile() with
            { LockFileSha256 = new string('0', 64) }, host, request);
    }
    catch (InvalidDataException) { badPinRejected = true; }
    if (!badPinRejected) throw new Exception("Changed local Core runtime lock pin was accepted.");
    Console.WriteLine("PASS changed local Core runtime lock pin rejected before approval.");
    string lockPath = local.ToRuntimeProfile().LockFilePath!;
    JsonObject lockMutation = JsonNode.Parse(await File.ReadAllBytesAsync(lockPath))!.AsObject();
    if (lockMutation["schema"]?.GetValue<string>() == "circuitweave.csharp-hls-runtime-lock/v4")
    {
        string mutationPath = Path.Combine(Path.GetTempPath(), "cw-runtime-lock-v4-" + Guid.NewGuid().ToString("N") + ".json");
        async Task<bool> RejectLockMutationAsync(JsonObject mutation)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(mutation.ToJsonString());
            await File.WriteAllBytesAsync(mutationPath, bytes);
            try
            {
                _ = await CSharpHlsProducerRuntimeSnapshot.CaptureAsync(local.ToRuntimeProfile() with
                { LockFilePath = mutationPath, LockFileSha256 = Convert.ToHexString(SHA256.HashData(bytes)) });
                return false;
            }
            catch (InvalidDataException) { return true; }
            finally { File.Delete(mutationPath); }
        }
        JsonObject missingImage = (JsonObject)lockMutation.DeepClone();
        missingImage.Remove("producerImageSha256");
        if (!await RejectLockMutationAsync(missingImage))
            throw new Exception("Core v4 runtime lock without producerImageSha256 was accepted.");
        JsonObject mismatchedImage = (JsonObject)lockMutation.DeepClone();
        mismatchedImage["producerImageSha256"] = new string('0', 64);
        if (!await RejectLockMutationAsync(mismatchedImage))
            throw new Exception("Core v4 runtime lock with mismatched producerImageSha256 was accepted.");
        Console.WriteLine("PASS Core v4 runtime lock rejects missing or mismatched producerImageSha256.");
    }
    await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareAsync(
        local.ToRuntimeProfile(), host, request);
    Console.WriteLine("PASS local Core host profile, Core runtime, WSL runtime and 118-file firtool closure pinned · " +
        preview.RequestSha256 + " · " + preview.Boundary);
    return;
}
if (args.Length == 4 && args[0] == "--csharp-hls-capture-live-host")
{
    string localProfilePath = args[1];
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(localProfilePath);
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(localProfilePath))!, "external-tools.local.json"));
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap profile is missing.");
    byte[] capture = await File.ReadAllBytesAsync(args[2]);
    byte[] context = await File.ReadAllBytesAsync(args[3]);
    string captureSha = Convert.ToHexString(SHA256.HashData(capture)).ToLowerInvariant();
    CSharpHlsProducerRuntimeProfile producer = local.ToRuntimeProfile();
    JsonNode mismatchContext = JsonNode.Parse(context) ?? throw new InvalidDataException("Semantic context JSON is empty.");
    string captureConfiguration;
    using (JsonDocument captureDocument = JsonDocument.Parse(capture))
        captureConfiguration = captureDocument.RootElement.GetProperty("configuration").GetString() ?? "";
    mismatchContext["configuration"] = captureConfiguration == "Debug" ? "Release" : "Debug";
    bool mismatchedConfigurationRejected = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareFromCaptureAsync(producer, host, capture, captureSha,
            JsonSerializer.SerializeToUtf8Bytes(mismatchContext));
    }
    catch (InvalidDataException ex) when (ex.Message.Contains("configuration must match", StringComparison.Ordinal))
    { mismatchedConfigurationRejected = true; }
    if (!mismatchedConfigurationRejected)
        throw new InvalidDataException("Studio host accepted a semantic context from a different build configuration.");

    bool badCapturePinRejected = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareFromCaptureAsync(producer, host, capture,
            new string('0', 64), context);
    }
    catch (InvalidDataException) { badCapturePinRejected = true; }
    if (!badCapturePinRejected)
        throw new InvalidDataException("Studio host accepted a capture whose external SHA pin did not match.");

    byte[] largeContext = new byte[context.Length + 70 * 1024];
    context.CopyTo(largeContext, 0);
    Array.Fill(largeContext, (byte)' ', context.Length, largeContext.Length - context.Length);
    await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareFromCaptureAsync(
        producer, host, capture, captureSha, largeContext);
    byte[] coreFactoryRequest = await File.ReadAllBytesAsync(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[2]))!, "request-v10.json"));
    if (!string.Equals(Convert.ToHexString(SHA256.HashData(coreFactoryRequest)), preview.RequestSha256,
            StringComparison.OrdinalIgnoreCase))
        throw new InvalidDataException("Studio host factory output differs from the pinned Core request-from-capture result (host=" + preview.RequestSha256 + ", fixture=" + Convert.ToHexString(SHA256.HashData(coreFactoryRequest)) + ").");
    CSharpHlsProducerRun run = await CSharpHlsProducerHost.RunAsync(preview, preview.ApproveOnce());
    await using (run)
    {
        StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(run.PublicationPath);
        if (!opened.Success || opened.Value is null || opened.Value.SourceInventory is null ||
            opened.Value.CapturedSourceTexts is not { Count: > 0 } ||
            !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) ||
            !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog))
            throw new InvalidDataException("Studio loader refused capture-factory publication: " + opened.Error);
        StudioCSharpHlsDesignIndex designIndex = opened.Value.CSharpHlsDesignIndex ??
            throw new InvalidDataException("Studio loader did not admit the Core C# HLS design index.");
        bool hasLocationMap = opened.Value.Artifacts.Any(item =>
            item.Artifact.Id == CSharpHlsDesignIndexReader.LocationMapArtifactId);
        bool invalidLocation = designIndex.Roots.Any(root =>
            root.RtlMapping != "Unmapped" || root.ExactRtlLocation is not null);
        if (designIndex.Schema != CSharpHlsDesignIndexReader.SchemaV3 || !hasLocationMap || invalidLocation)
            throw new InvalidDataException("Studio publication did not retain a manifest-bound v3 location map with fail-closed Unmapped mappings: schema=" +
                designIndex.Schema + ", locationMap=" + hasLocationMap + ", mappings=" +
                string.Join(",", designIndex.Roots.Select(root => root.RtlMapping + (root.ExactRtlLocation is null ? "" : ":exact"))) + ".");
        StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
            run.ProducerReceipt, run.HostReceipt.RequestSha256, opened.Value,
            run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
            run.AtomicReceiptSha256);
        if (receipt.PublicationEvidence is null ||
            !string.Equals(receipt.CaptureSha256, captureSha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(receipt.ProducerImageSha256, run.HostReceipt.ProducerImageSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(receipt.ProducerSourceSnapshotSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
                StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Studio receipt did not bind the exact capture and Core runtime identities.");
        string publicationRoot = Directory.GetParent(Path.GetDirectoryName(run.PublicationPath)!)!.FullName;
        await File.WriteAllBytesAsync(Path.Combine(publicationRoot, "producer-receipt.json"), run.ProducerReceipt);
        run.KeepPublication();
        Console.WriteLine("PASS Core request-from-capture -> WSL producer -> Studio loader · capture " + captureSha +
            " · request " + preview.RequestSha256 + " · image " + run.HostReceipt.ProducerImageSha256 +
            " · source snapshot " + run.HostReceipt.ProducerSourceSnapshotSha256 +
            " · publication manifest " + run.HostReceipt.ManifestSha256 + " · Studio snapshot " + receipt.SnapshotSha256 +
            " · " + opened.Value.CapturedSourceTexts.Count + " source(s)");
    }
    return;
}
if (args.Length == 7 && args[0] == "--csharp-hls-generator-input-refusal-live-host")
{
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(args[1]);
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "external-tools.local.json"));
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap profile is missing.");
    byte[] context = await File.ReadAllBytesAsync(args[6]);
    CSharpHlsProjectCaptureRun? capture = await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(
        local.ToRuntimeProfile(), host, local.ToCaptureRuntimeProfile(), args[2], args[3], args[4], args[5],
        preview => Task.FromResult<CSharpHlsProjectCaptureApproval?>(preview.ApproveOnce()));
    if (capture is null) throw new InvalidDataException("Approved project capture unexpectedly cancelled.");
    bool refused = false;
    try
    {
        await using CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareFromCaptureAsync(
            local.ToRuntimeProfile(), host, capture.CaptureBytes, capture.CaptureSha256, context,
            projectCaptureReceipt: capture.HostReceipt);
    }
    catch (InvalidDataException error) when (error.Message.Contains("CWHLS1017", StringComparison.Ordinal))
    { refused = true; }
    if (!refused)
        throw new InvalidDataException("Capture with analyzer inputs and no generator observation did not fail closed with CWHLS1017.");
    Console.WriteLine("PASS analyzer-bearing capture without generated output or signed zero-output observation refused with CWHLS1017 · " + capture.CaptureSha256);
    return;
}
if (args.Length == 6 && args[0] == "--csharp-hls-project-capture-producer-live-host")
{
    string localProfilePath = Path.GetFullPath(args[1]);
    string projectRoot = Path.GetFullPath(args[2]);
    string projectRelativePath = args[3];
    string targetFramework = args[4];
    byte[] context = await File.ReadAllBytesAsync(args[5]);
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(localProfilePath);
    if (local.Schema != CSharpHlsProducerLocalProfile.LocalSchemaWithGeneratorRoute ||
        local.GeneratorRouteProfile is null)
        throw new InvalidDataException("Project capture smoke requires the pinned generator-route host profile v4.");
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(
        Path.Combine(Path.GetDirectoryName(localProfilePath)!, "external-tools.local.json"));
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap profile is missing.");

    bool approvalWasSkipped = false;
    try
    {
        _ = await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(local.ToRuntimeProfile(), host,
            local.ToCaptureRuntimeProfile(), projectRoot, "../outside.csproj", targetFramework, "Debug",
            _ => { approvalWasSkipped = true; return Task.FromResult<CSharpHlsProjectCaptureApproval?>(null); });
    }
    catch (InvalidDataException) { }
    if (approvalWasSkipped)
        throw new InvalidDataException("Project capture requested approval for a project path outside its selected read root.");
    Console.WriteLine("PASS project path outside selected root refused before approval.");

    CSharpHlsProjectCaptureRun? capture = await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(
        local.ToRuntimeProfile(), host, local.ToCaptureRuntimeProfile(), projectRoot, projectRelativePath,
        targetFramework, "Debug", preview => Task.FromResult<CSharpHlsProjectCaptureApproval?>(preview.ApproveOnce()));
    if (capture is null) throw new InvalidDataException("Approved Core project capture unexpectedly cancelled.");
    if (CSharpHlsGeneratorRouteHost.ClassifyCapture(capture.CaptureBytes) != CSharpHlsGeneratorRouteNeed.RequiredForRoot)
        throw new InvalidDataException("Live project route fixture did not capture root analyzer inputs.");
    JsonObject projectGraphCapture = JsonNode.Parse(capture.CaptureBytes)!.AsObject();
    projectGraphCapture["snapshot"]!["projectReferences"] = new JsonArray(new JsonObject
    {
        ["projectId"] = "route-child-fixture",
        ["generatorInputs"] = new JsonObject { ["analyzers"] = new JsonArray(new JsonObject { ["path"] = "analyzer.dll" }) },
        ["projectReferences"] = new JsonArray()
    });
    if (CSharpHlsGeneratorRouteHost.ClassifyCapture(Encoding.UTF8.GetBytes(projectGraphCapture.ToJsonString())) !=
        CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph)
        throw new InvalidDataException("Analyzer-bearing ProjectReference capture was not admitted to the pinned Core graph route.");
    projectGraphCapture["snapshot"]!["projectReferences"]![0]!["generatorObservation"] = new JsonObject();
    bool previouslyObservedNodeRefused = false;
    try
    {
        _ = CSharpHlsGeneratorRouteHost.ClassifyCapture(Encoding.UTF8.GetBytes(projectGraphCapture.ToJsonString()));
    }
    catch (InvalidDataException) { previouslyObservedNodeRefused = true; }
    if (!previouslyObservedNodeRefused)
        throw new InvalidDataException("ProjectReference generator node with existing observation was offered to a fresh route.");
    Console.WriteLine("PASS analyzer-bearing ProjectReference is routed as a Core graph and previously observed nodes refuse before route approval.");

    CSharpHlsGeneratorRouteRun? generatorRoute = await CSharpHlsGeneratorRouteHost.RunApprovedAsync(
        local.GeneratorRouteProfile, local.ToRuntimeProfile(), capture.CaptureBytes, context,
        preview => Task.FromResult<CSharpHlsGeneratorRouteApproval?>(preview.ApproveOnce()));
    if (generatorRoute is null) throw new InvalidDataException("Approved Core generator route unexpectedly cancelled.");

    await using CSharpHlsProducerRunPreview producerPreview = await CSharpHlsProducerHost.PrepareAsync(
        local.ToRuntimeProfile(), host, generatorRoute.FinalRequestBytes, CancellationToken.None,
        capture.HostReceipt, generatorRoute);
    CSharpHlsProducerRun run = await CSharpHlsProducerHost.RunAsync(
        producerPreview, producerPreview.ApproveOnce());
    await using (run)
    {
        StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(run.PublicationPath);
        if (!opened.Success || opened.Value is null || opened.Value.SourceInventory is null ||
            opened.Value.CapturedSourceTexts is not { Count: > 0 } ||
            !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) ||
            !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog))
            throw new InvalidDataException("Studio loader refused project-capture publication: " + opened.Error);
        StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
            run.ProducerReceipt, run.HostReceipt.RequestSha256, opened.Value,
            run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
            run.AtomicReceiptSha256);
        if (run.HostReceipt.ProjectCaptureReceipt is not { } captureReceipt ||
            run.HostReceipt.GeneratorRouteReceipt is not { } generatorReceipt ||
            run.HostReceipt.GeneratorRouteReceiptBytes is not { Length: > 0 } generatorReceiptBytes ||
            !string.Equals(run.HostReceipt.GeneratorRouteReceiptSha256,
                Convert.ToHexString(SHA256.HashData(generatorReceiptBytes)).ToLowerInvariant(), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(generatorReceipt.CaptureSha256, capture.CaptureSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(generatorReceipt.FinalHlsRequestSha256,
                Convert.ToHexString(SHA256.HashData(generatorRoute.FinalRequestBytes)).ToLowerInvariant(), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(captureReceipt.CaptureSha256, generatorReceipt.CaptureSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(generatorReceipt.AttachedCaptureSha256, receipt.CaptureSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(run.HostReceipt.ProjectCaptureReceiptSha256, Convert.ToHexString(SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(captureReceipt, new JsonSerializerOptions
                { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false }))).ToLowerInvariant(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Project capture receipt was not bound to the accepted producer publication.");
        run.KeepPublication();
        Console.WriteLine("PASS selected .csproj → pinned capture → one-use root generator route → producer → loader · " +
            captureReceipt.ProjectRelativePath + " · capture " + receipt.CaptureSha256 +
            " · route receipt " + run.HostReceipt.GeneratorRouteReceiptSha256 +
            " · request " + receipt.RequestSha256 + " · manifest " + receipt.ManifestSha256 +
            " · snapshot " + receipt.SnapshotSha256 + " · Sources " + opened.Value.CapturedSourceTexts.Count +
            " / HWIR " + opened.Value.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) +
            " / RTL " + opened.Value.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog));
    }
    return;
}
if (args.Length == 6 && args[0] == "--csharp-hls-project-graph-live-host")
{
    string localProfilePath = Path.GetFullPath(args[1]);
    string projectRoot = Path.GetFullPath(args[2]);
    byte[] context = await File.ReadAllBytesAsync(args[5]);
    CSharpHlsProducerLocalProfile local = await CSharpHlsProducerLocalProfile.ReadAsync(localProfilePath);
    CSharpHlsGeneratorRouteProfile routeProfile = local.GeneratorRouteProfile ??
        throw new InvalidDataException("Project graph smoke requires the pinned Core route profile.");
    ExternalToolProfile tools = await ExternalToolProfileReader.ReadAsync(
        Path.Combine(Path.GetDirectoryName(localProfilePath)!, "external-tools.local.json"));
    YosysWslRuntimeProfile host = tools.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap runtime is missing.");
    CSharpHlsProjectCaptureRun? capture = await CSharpHlsProducerHost.RunApprovedProjectCaptureAsync(
        local.ToRuntimeProfile(), host, local.ToCaptureRuntimeProfile(), projectRoot, args[3], args[4], "Debug",
        preview => Task.FromResult<CSharpHlsProjectCaptureApproval?>(preview.ApproveOnce()));
    if (capture is null || CSharpHlsGeneratorRouteHost.ClassifyCapture(capture.CaptureBytes) !=
        CSharpHlsGeneratorRouteNeed.RequiredForProjectGraph)
        throw new InvalidDataException("Fresh capture did not classify as an analyzer-bearing ProjectReference graph.");
    CSharpHlsGeneratorRouteRun? route = await CSharpHlsGeneratorRouteHost.RunApprovedAsync(
        routeProfile, local.ToRuntimeProfile(), capture.CaptureBytes, context,
        preview => Task.FromResult<CSharpHlsGeneratorRouteApproval?>(preview.ApproveOnce()));
    if (route is null || route.Receipt.Steps.Count < 2 ||
        route.Receipt.Steps[^1].ProjectId is not null ||
        route.Receipt.Steps.Take(route.Receipt.Steps.Count - 1).Any(step => step.ProjectId is null))
        throw new InvalidDataException("Core graph route did not report dependency-first ProjectReference steps followed by the root.");
    await using CSharpHlsProducerRunPreview producerPreview = await CSharpHlsProducerHost.PrepareAsync(
        local.ToRuntimeProfile(), host, route.FinalRequestBytes, projectCaptureReceipt: capture.HostReceipt,
        generatorRouteRun: route);
    await using CSharpHlsProducerRun run = await CSharpHlsProducerHost.RunAsync(
        producerPreview, producerPreview.ApproveOnce());
    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(run.PublicationPath);
    if (!opened.Success || opened.Value is null || opened.Value.SourceInventory is null ||
        opened.Value.CapturedSourceTexts is not { Count: > 0 } ||
        !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) ||
        !opened.Value.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog))
        throw new InvalidDataException("Studio loader refused ProjectReference graph publication: " + opened.Error);
    StudioCSharpHlsProducerReceipt receipt = CSharpHlsProducerReceiptReader.Read(
        run.ProducerReceipt, run.HostReceipt.RequestSha256, opened.Value,
        run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
        run.AtomicReceiptSha256);
    if (run.HostReceipt.ProjectCaptureReceipt?.CaptureSha256 != capture.CaptureSha256 ||
        run.HostReceipt.GeneratorRouteReceipt?.AttachedCaptureSha256 != route.Receipt.AttachedCaptureSha256 ||
        run.HostReceipt.GeneratorRouteReceipt?.Steps.Count != route.Receipt.Steps.Count ||
        run.HostReceipt.GeneratorRouteReceiptSha256 != route.ReceiptSha256 ||
        receipt.CaptureSha256 != route.Receipt.AttachedCaptureSha256 ||
        receipt.RequestSha256 != route.FinalRequestSha256)
        throw new InvalidDataException("Bounded producer receipt did not preserve the capture, per-node route and final-request lineage.");
    run.KeepPublication();
    Console.WriteLine("PASS ProjectReference graph capture → Core v2 per-node observation/attach → v10 request → producer → loader · " +
        string.Join(" → ", route.Receipt.Steps.Select(step => step.ProjectId ?? "<root>")) +
        " · capture " + capture.CaptureSha256 + " · attached " + route.Receipt.AttachedCaptureSha256 +
        " · request " + receipt.RequestSha256 + " · route receipt " + run.HostReceipt.GeneratorRouteReceiptSha256 +
        " · manifest " + receipt.ManifestSha256 + " · snapshot " + receipt.SnapshotSha256);
    return;
}
if (args.Length == 2 && args[0] == "--csharp-hls-root-switch")
{
    StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(args[1]);
    if (!opened.Success || opened.Value is null)
        throw new InvalidDataException("Studio loader refused multi-root publication: " + opened.Error);
    StudioWorkspaceSession accepted = opened.Value;
    StudioCSharpHlsDesignIndex index = accepted.CSharpHlsDesignIndex ??
        throw new InvalidDataException("Publication has no admitted C# HLS design index.");
    StudioCSharpHlsRoot[] candidates = index.Roots.Where(root =>
        root.Status == "CandidateHwirPublished" && root.HwirArtifactId is not null).ToArray();
    if (candidates.Length < 2)
        throw new InvalidDataException("Multi-root check needs at least two published HWIR roots.");
    foreach (StudioCSharpHlsRoot root in candidates.Take(2))
    {
        StudioLoadResult<StudioWorkspaceSession> selected = await CSharpHlsRootSelection.SelectAsync(
            accepted, root.RootId);
        if (!selected.Success || selected.Value is null || selected.Value.Graph is null ||
            selected.Value.Graph.Nodes.Count == 0 ||
            (root.RtlStatus == "CandidateOnly" && (selected.Value.RtlPreviews is not { Count: 1 } rtlPreviews ||
                rtlPreviews[0].ArtifactId != root.RtlArtifactId)))
            throw new InvalidDataException("Root selection did not bind the selected HWIR/RTL for " + root.RootId + ": " + selected.Error);
        Console.WriteLine("PASS selected root " + root.RootId + " · HWIR " + root.HwirArtifactId +
            " · RTL " + (root.RtlArtifactId ?? "none") + " · mapping " + root.RtlMapping);
    }
    StudioLoadResult<StudioWorkspaceSession> unknown = await CSharpHlsRootSelection.SelectAsync(
        accepted, "root:missing-csharp-hls-root");
    if (unknown.Success || unknown.Value is not null || accepted.CSharpHlsDesignIndex != index)
        throw new InvalidDataException("Unknown root did not fail while preserving the accepted publication.");
    Console.WriteLine("PASS unknown root refused; original accepted multi-root snapshot retained · " +
        index.Roots.Count + " roots · " + candidates.Length + " published");
    return;
}
if (args.Length == 11 && args[0] == "--csharp-hls-live-host")
{
    string runtimeRoot = Path.GetFullPath(args[2]);
    string lockPath = Path.Combine(runtimeRoot, "studio-runtime.lock.json");
    string firtoolRuntimeRoot = Path.GetFullPath(args[7]);
    string firtoolRuntimeLockPath = Path.GetFullPath(args[8]);
    string requestPath = Path.GetFullPath(args[10]);
    ExternalToolProfile external = await ExternalToolProfileReader.ReadAsync(args[1]);
    CSharpHlsProducerLocalProfile localHost = await CSharpHlsProducerLocalProfile.ReadAsync(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "csharp-hls-producer.local.json"));
    YosysWslRuntimeProfile system = external.YosysWslRuntime ??
        throw new InvalidDataException("Pinned WSL cgroup and bubblewrap runtime is missing.");
    CSharpHlsProducerRuntimeProfile producer = new(system.Distribution, runtimeRoot, lockPath,
        args[3], args[4], args[5], args[6], "1.160.0")
    {
        SourceSnapshotSha256 = localHost.SourceSnapshotSha256,
        FirtoolRuntimeDirectory = firtoolRuntimeRoot,
        FirtoolRuntimeLockPath = firtoolRuntimeLockPath,
        FirtoolRuntimeLockSha256 = args[9],
        BindDataLauncherPath = localHost.BindDataLauncherPath,
        BindDataLauncherSha256 = localHost.BindDataLauncherSha256,
        GeneratorAttestationPublicKeyPath = localHost.GeneratorAttestationPublicKeyPath,
        GeneratorAttestationPublicKeySha256 = localHost.GeneratorAttestationPublicKeySha256,
        GeneratorAttestationKeyId = localHost.GeneratorAttestationKeyId
    };
    byte[] request = await File.ReadAllBytesAsync(requestPath);
    bool stalePinRejected = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareAsync(producer with { LockFileSha256 = new string('0', 64) },
            system, request);
    }
    catch (InvalidDataException) { stalePinRejected = true; }
    if (!stalePinRejected) throw new Exception("Changed Core runtime lock pin was not refused before approval.");
    Console.WriteLine("PASS changed Core runtime lock pin refused before host staging.");
    bool staleFirtoolRuntimeRejected = false;
    try
    {
        _ = await CSharpHlsProducerHost.PrepareAsync(producer with { FirtoolRuntimeLockSha256 = new string('0', 64) },
            system, request);
    }
    catch (InvalidDataException) { staleFirtoolRuntimeRejected = true; }
    if (!staleFirtoolRuntimeRejected) throw new Exception("Changed firtool dependency lock pin was not refused before approval.");
    Console.WriteLine("PASS changed firtool dependency lock pin refused before host staging.");
    CSharpHlsProducerRunPreview preview = await CSharpHlsProducerHost.PrepareAsync(producer, system, request);
    try
    {
        CSharpHlsRunApproval approval = preview.ApproveOnce();
        await using CSharpHlsProducerRun run = await CSharpHlsProducerHost.RunAsync(preview, approval);
        using (JsonDocument coreReceipt = JsonDocument.Parse(run.ProducerReceipt))
        {
            JsonElement rtl = coreReceipt.RootElement.GetProperty("rtl");
            Console.WriteLine("CORE_RTL=" + rtl.GetProperty("status").GetString() + "/" +
                rtl.GetProperty("code").GetString() + ":" + rtl.GetProperty("message").GetString());
            JsonElement roots = coreReceipt.RootElement.GetProperty("designIndex").GetProperty("roots");
            foreach (JsonElement root in roots.EnumerateArray().Where(item => item.TryGetProperty("rtlStatus", out _)))
                Console.WriteLine("CORE_ROOT_RTL=" + root.GetProperty("rootId").GetString() + "/" +
                    root.GetProperty("rtlStatus").GetString() + "/" + root.GetProperty("rtlCode").GetString());
        }
        StudioLoadResult<StudioWorkspaceSession> opened = await new StudioWorkspaceLoader().OpenAsync(run.PublicationPath);
        if (!opened.Success || opened.Value is null)
            throw new InvalidDataException("Studio loader refused Core host publication: " + opened.Error);
        StudioWorkspaceSession session = opened.Value;
        if (session.SourceInventory is null || session.CapturedSourceTexts is not { Count: > 0 } ||
            !session.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) ||
            !session.Artifacts.Any(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog))
            throw new InvalidDataException("Studio loader did not admit Sources, HWIR and RTL in one publication snapshot. " +
                "sourceInventory=" + (session.SourceInventory is not null) + "; capturedSources=" +
                (session.CapturedSourceTexts?.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null") +
                "; kinds=" + string.Join(',', session.Artifacts.Select(item => item.Artifact.Kind).Distinct()) +
                "; sourceDiagnostics=" + string.Join(" | ", session.Diagnostics.Where(item =>
                    item.Contains("source", StringComparison.OrdinalIgnoreCase))));
        StudioCSharpHlsProducerReceipt producerReceipt = CSharpHlsProducerReceiptReader.Read(
            run.ProducerReceipt, preview.RequestSha256, session,
            run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
            run.AtomicReceiptSha256);
        bool atomicReceiptPointerMismatchRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(run.ProducerReceipt, preview.RequestSha256, session,
                run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
                new string('0', 64));
        }
        catch (InvalidDataException) { atomicReceiptPointerMismatchRejected = true; }
        if (!atomicReceiptPointerMismatchRejected)
            throw new InvalidDataException("Studio accepted an atomic receipt pointer whose SHA differs from the loaded manifest artifact.");
        bool producerImageMismatchRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(run.ProducerReceipt, preview.RequestSha256, session,
                new string('0', 64), run.HostReceipt.ProducerSourceSnapshotSha256, run.AtomicReceiptSha256);
        }
        catch (InvalidDataException) { producerImageMismatchRejected = true; }
        if (!producerImageMismatchRejected)
            throw new InvalidDataException("Studio accepted a Core producer receipt from a different runtime image.");
        JsonObject identityBoundReceipt = JsonNode.Parse(run.ProducerReceipt.ToArray())!.AsObject();
        identityBoundReceipt["captureSha256"] = new string('c', 64);
        identityBoundReceipt["producerImageSha256"] = new string('a', 64);
        identityBoundReceipt["producerSourceSnapshotSha256"] = new string('b', 64);
        byte[] identityBoundReceiptBytes = JsonSerializer.SerializeToUtf8Bytes(identityBoundReceipt);
        bool atomicIdentityMismatchRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(identityBoundReceiptBytes, preview.RequestSha256, session,
                run.HostReceipt.ProducerImageSha256, run.HostReceipt.ProducerSourceSnapshotSha256,
                run.AtomicReceiptSha256);
        }
        catch (InvalidDataException) { atomicIdentityMismatchRejected = true; }
        if (!atomicIdentityMismatchRejected)
            throw new InvalidDataException("Studio accepted a post-publication receipt whose capture and producer identities differ from atomic evidence.");
        JsonObject incompleteIdentityReceipt = JsonNode.Parse(identityBoundReceiptBytes)!.AsObject();
        incompleteIdentityReceipt.Remove("producerSourceSnapshotSha256");
        bool incompleteIdentityRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(JsonSerializer.SerializeToUtf8Bytes(incompleteIdentityReceipt),
                preview.RequestSha256, session, run.HostReceipt.ProducerImageSha256,
                run.HostReceipt.ProducerSourceSnapshotSha256, run.AtomicReceiptSha256);
        }
        catch (InvalidDataException) { incompleteIdentityRejected = true; }
        if (!incompleteIdentityRejected)
            throw new InvalidDataException("Studio receipt reader accepted an image identity without its source snapshot digest.");
        JsonObject malformedCaptureReceipt = JsonNode.Parse(identityBoundReceiptBytes)!.AsObject();
        malformedCaptureReceipt["captureSha256"] = "not-a-sha256";
        bool malformedCaptureRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(JsonSerializer.SerializeToUtf8Bytes(malformedCaptureReceipt),
                preview.RequestSha256, session, run.HostReceipt.ProducerImageSha256,
                run.HostReceipt.ProducerSourceSnapshotSha256, run.AtomicReceiptSha256);
        }
        catch (InvalidDataException) { malformedCaptureRejected = true; }
        if (!malformedCaptureRejected)
            throw new InvalidDataException("Studio receipt reader accepted a malformed capture SHA-256.");
        StudioLoadResult<StudioWorkspaceSession> selected = await CSharpHlsRootSelection.SelectAsync(
            session, session.CSharpHlsDesignIndex?.DefaultRootId ?? "");
        if (!selected.Success || selected.Value?.RtlPreviews is not { Count: 1 } ||
            string.IsNullOrWhiteSpace(selected.Value.RtlText))
            throw new InvalidDataException("Studio root selector did not open the default root's HWIR and RTL: " + selected.Error);
        StudioLoadResult<StudioWorkspaceSession> unknownRoot = await CSharpHlsRootSelection.SelectAsync(
            session, "root:missing-csharp-hls-root");
        if (unknownRoot.Success || unknownRoot.Value is not null ||
            unknownRoot.Error is not { Length: > 0 } || session.CSharpHlsDesignIndex?.DefaultRootId !=
                (selected.Value.CSharpHlsDesignIndex?.DefaultRootId))
            throw new InvalidDataException("Studio root selector did not fail closed for an unknown root without replacing the accepted snapshot.");
        bool badReceiptRejected = false;
        try
        {
            _ = CSharpHlsProducerReceiptReader.Read(run.ProducerReceipt,
                new string('0', 64), session, expectedAtomicReceiptSha256: run.AtomicReceiptSha256);
        }
        catch (InvalidDataException) { badReceiptRejected = true; }
        if (!badReceiptRejected) throw new InvalidDataException("Studio receipt reader accepted a different request SHA.");
        string publicationRoot = Directory.GetParent(Path.GetDirectoryName(run.PublicationPath)!)!.FullName;
        await File.WriteAllBytesAsync(Path.Combine(publicationRoot, "producer-receipt.json"),
            run.ProducerReceipt.ToArray());
        run.KeepPublication();
    Console.WriteLine("PASS Core producer ran in WSL cgroup v2 + closed bubblewrap filesystem · " +
            run.HostReceipt.OutputFiles.Count + " output files · loader source count " + session.CapturedSourceTexts.Count +
            " · HWIR " + session.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.HardwareIr) +
            " · RTL " + session.Artifacts.Count(item => item.Artifact.Kind == StudioArtifactKind.SystemVerilog) +
            " · receipt " + producerReceipt.RequestSha256 + " · firtool runtime " +
            run.HostReceipt.FirtoolRuntimeIdentitySha256 + " · manifest " + run.HostReceipt.ManifestSha256);
        Console.WriteLine("PASS Studio default root opened HWIR + RTL; unknown root and mismatched request SHA refused without replacing the accepted snapshot.");
        Console.WriteLine("PUBLICATION=" + run.PublicationPath);
        Console.WriteLine("PRODUCER_REQUEST_SHA256=" + run.HostReceipt.RequestSha256);
        Console.WriteLine("HOST_BOUNDARY=" + run.HostReceipt.Boundary);
        bool replayRejected = false;
        try { _ = await CSharpHlsProducerHost.RunAsync(preview, approval); }
        catch (UnauthorizedAccessException) { replayRejected = true; }
        if (!replayRejected) throw new Exception("Consumed C# HLS approval grant was reusable.");
        Console.WriteLine("PASS consumed approval grant refused on replay.");
    }
    finally { await preview.DisposeAsync(); }
    return;
}

if (args.Length == 4 && args[0] == "--opensta-wsl-experiment")
{
    ExternalToolProfile staProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    OpenStaWslRuntimeProfile runtime = staProfile.OpenStaWslRuntime ?? throw new InvalidDataException("Missing pinned OpenSTA runtime.");
    YosysWslRuntimeProfile cgroup = staProfile.YosysWslRuntime ?? throw new InvalidDataException("Missing pinned cgroup helper runtime.");
    OpenRoadWslRuntimeProfile sandbox = staProfile.OpenRoadWslRuntime ?? throw new InvalidDataException("Missing pinned bubblewrap runtime.");
    OpenStaSampleExperimentProfile experiment = staProfile.OpenStaSampleExperiment ?? throw new InvalidDataException("Missing pinned OpenSTA sample inputs.");
    OpenStaWslRuntimeSnapshot snapshot = await OpenStaWslRuntimeSnapshot.CaptureAsync(runtime);
    Console.WriteLine("PASS OpenSTA runtime lock and files · " + snapshot.Files.Count + " files · " + snapshot.TotalBytes + " bytes · identity " + snapshot.Profile.IdentitySha256);
    byte[] source = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner deniedRunner = new();
    OpenStaWslTimingResult denied = await new OpenStaWslTimingRun(deniedRunner).RunAsync(runtime, cgroup, sandbox, experiment,
        experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: false);
    if (denied.Status != ToolRunStatus.Blocked || deniedRunner.Results.Count != 0) throw new Exception("OpenSTA launched without explicit consent.");
    RecordingToolProcessRunner mismatchRunner = new();
    byte[] changedSource = [.. source]; changedSource[0] ^= 1;
    OpenStaWslTimingResult mismatch = await new OpenStaWslTimingRun(mismatchRunner).RunAsync(runtime, cgroup, sandbox, experiment,
        experiment.ArtifactId, experiment.Top, changedSource, sourceSha, userApproved: true);
    if (mismatch.Status != ToolRunStatus.Blocked || mismatchRunner.Results.Count != 0) throw new Exception("Mismatched OpenSTA source launched a process.");
    RecordingToolProcessRunner missingRunner = new();
    OpenStaWslTimingResult missing = await new OpenStaWslTimingRun(missingRunner).RunAsync(runtime with
        { RuntimeDirectory = Path.Combine(Path.GetTempPath(), "cw-opensta-missing-" + Guid.NewGuid().ToString("N")) },
        cgroup, sandbox, experiment, experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: true);
    if (missing.Status != ToolRunStatus.Blocked || missingRunner.Results.Count != 0) throw new Exception("Missing OpenSTA runtime did not fail closed before process launch.");
    Console.WriteLine("PASS approval refusal, altered-source refusal and unavailable-runtime refusal without process launch.");
    string substExe = Path.Combine(Environment.SystemDirectory, "subst.exe");
    string? unusedDrive = new[] { "Z:", "Y:", "X:", "W:" }.FirstOrDefault(drive => !Directory.Exists(drive + "\\"));
    if (unusedDrive is null) throw new Exception("No unused drive letter is available for the OpenSTA alias probe.");
    async Task CheckOpenStaDriveAliasAsync(string target, OpenStaWslRuntimeProfile staProfile,
        YosysWslRuntimeProfile cgroupProfile, OpenRoadWslRuntimeProfile sandboxProfile,
        OpenStaSampleExperimentProfile sampleExperiment, string probeName)
    {
        ProcessStartInfo mapInfo = new(substExe); mapInfo.ArgumentList.Add(unusedDrive); mapInfo.ArgumentList.Add(target);
        using (Process map = Process.Start(mapInfo) ?? throw new InvalidOperationException("Could not start SUBST."))
        { await map.WaitForExitAsync(); if (map.ExitCode != 0) throw new Exception("SUBST mapping failed for " + probeName + "."); }
        try
        {
            RecordingToolProcessRunner aliasRunner = new();
            string aliasRoot = unusedDrive + "\\";
            if (probeName == "OpenSTA runtime") staProfile = staProfile with { RuntimeDirectory = aliasRoot };
            else if (probeName == "OpenSTA lock") staProfile = staProfile with { LockFilePath = aliasRoot + Path.GetFileName(staProfile.LockFilePath) };
            else if (probeName == "cgroup helper runtime") cgroupProfile = cgroupProfile with { RuntimeDirectory = aliasRoot };
            else if (probeName == "bubblewrap runtime") sandboxProfile = sandboxProfile with { RuntimeDirectory = aliasRoot };
            else if (probeName == "bubblewrap lock") sandboxProfile = sandboxProfile with { LockFilePath = aliasRoot + Path.GetFileName(sandboxProfile.LockFilePath) };
            else if (probeName == "bubblewrap Liberty") sandboxProfile = sandboxProfile with { LibertyPath = aliasRoot + Path.GetFileName(sandboxProfile.LibertyPath) };
            else if (probeName == "bubblewrap technology LEF") sandboxProfile = sandboxProfile with { TechnologyLefPath = aliasRoot + Path.GetFileName(sandboxProfile.TechnologyLefPath) };
            else if (probeName == "bubblewrap cell LEF") sandboxProfile = sandboxProfile with { CellLefPath = aliasRoot + Path.GetFileName(sandboxProfile.CellLefPath) };
            else if (probeName == "sample netlist") sampleExperiment = sampleExperiment with { NetlistPath = aliasRoot + Path.GetFileName(sampleExperiment.NetlistPath) };
            else if (probeName == "sample Liberty") sampleExperiment = sampleExperiment with { LibertyPath = aliasRoot + Path.GetFileName(sampleExperiment.LibertyPath) };
            else if (probeName == "sample SDC") sampleExperiment = sampleExperiment with { SdcPath = aliasRoot + Path.GetFileName(sampleExperiment.SdcPath) };
            OpenStaWslTimingResult aliasResult = await new OpenStaWslTimingRun(aliasRunner).RunAsync(
                staProfile, cgroupProfile, sandboxProfile, sampleExperiment, sampleExperiment.ArtifactId,
                sampleExperiment.Top, source, sourceSha, userApproved: true);
            if (aliasResult.Status != ToolRunStatus.Blocked || aliasRunner.Launches.Count != 0)
                throw new Exception("OpenSTA accepted an aliased " + probeName + " path: " + aliasResult.Status + " " + aliasResult.Message);
            Console.WriteLine("PASS OpenSTA SUBST alias refused before process launch · " + probeName + ".");
        }
        finally
        {
            ProcessStartInfo unmapInfo = new(substExe); unmapInfo.ArgumentList.Add("/D"); unmapInfo.ArgumentList.Add(unusedDrive);
            using Process unmap = Process.Start(unmapInfo) ?? throw new InvalidOperationException("Could not remove SUBST fixture.");
            await unmap.WaitForExitAsync(); if (unmap.ExitCode != 0) throw new Exception("SUBST cleanup failed for " + probeName + ".");
        }
    }
    await CheckOpenStaDriveAliasAsync(runtime.RuntimeDirectory, runtime, cgroup, sandbox, experiment, "OpenSTA runtime");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(runtime.LockFilePath)!, runtime, cgroup, sandbox, experiment, "OpenSTA lock");
    await CheckOpenStaDriveAliasAsync(cgroup.RuntimeDirectory, runtime, cgroup, sandbox, experiment, "cgroup helper runtime");
    await CheckOpenStaDriveAliasAsync(sandbox.RuntimeDirectory, runtime, cgroup, sandbox, experiment, "bubblewrap runtime");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(sandbox.LockFilePath)!, runtime, cgroup, sandbox, experiment, "bubblewrap lock");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(sandbox.LibertyPath)!, runtime, cgroup, sandbox, experiment, "bubblewrap Liberty");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(sandbox.TechnologyLefPath)!, runtime, cgroup, sandbox, experiment, "bubblewrap technology LEF");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(sandbox.CellLefPath)!, runtime, cgroup, sandbox, experiment, "bubblewrap cell LEF");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(experiment.NetlistPath)!, runtime, cgroup, sandbox, experiment, "sample netlist");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(experiment.LibertyPath)!, runtime, cgroup, sandbox, experiment, "sample Liberty");
    await CheckOpenStaDriveAliasAsync(Path.GetDirectoryName(experiment.SdcPath)!, runtime, cgroup, sandbox, experiment, "sample SDC");
    string junctionPath = Path.Combine(Path.GetTempPath(), "cw-opensta-junction-" + Guid.NewGuid().ToString("N"));
    try
    {
        string escapedJunction = junctionPath.Replace("'", "''", StringComparison.Ordinal);
        string escapedTarget = runtime.RuntimeDirectory.Replace("'", "''", StringComparison.Ordinal);
        string junctionCommand = "$ErrorActionPreference='Stop'; New-Item -ItemType Junction -Path '" + escapedJunction +
            "' -Target '" + escapedTarget + "' | Out-Null";
        ProcessStartInfo junctionInfo = new(Path.Combine(Environment.SystemDirectory, "WindowsPowerShell\\v1.0\\powershell.exe"))
        { UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true };
        junctionInfo.ArgumentList.Add("-NoProfile"); junctionInfo.ArgumentList.Add("-NonInteractive");
        junctionInfo.ArgumentList.Add("-Command"); junctionInfo.ArgumentList.Add(junctionCommand);
        using (Process createJunction = Process.Start(junctionInfo) ?? throw new InvalidOperationException("Could not start junction fixture helper."))
        {
            if (!createJunction.WaitForExit(15000)) { createJunction.Kill(entireProcessTree: true); throw new TimeoutException("OpenSTA junction fixture helper timed out."); }
            string junctionError = createJunction.StandardError.ReadToEnd();
            if (createJunction.ExitCode != 0) throw new Exception("Could not create OpenSTA junction fixture: " + junctionError);
        }
        RecordingToolProcessRunner junctionRunner = new();
        OpenStaWslTimingResult junctionResult = await new OpenStaWslTimingRun(junctionRunner).RunAsync(
            runtime with { RuntimeDirectory = junctionPath }, cgroup, sandbox, experiment,
            experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: true);
        if (junctionResult.Status != ToolRunStatus.Blocked || junctionRunner.Launches.Count != 0)
            throw new Exception("OpenSTA accepted a junction-backed runtime root: " + junctionResult.Status + " " + junctionResult.Message);
        Console.WriteLine("PASS OpenSTA directory-junction runtime path refused before process launch.");
    }
    finally
    {
        if (Directory.Exists(junctionPath)) Directory.Delete(junctionPath);
    }
    string symlinkPath = Path.Combine(Path.GetTempPath(), "cw-opensta-symlink-" + Guid.NewGuid().ToString("N"));
    bool symlinkCreated = false;
    try
    {
        try
        {
            Directory.CreateSymbolicLink(symlinkPath, runtime.RuntimeDirectory);
            symlinkCreated = true;
        }
        catch (UnauthorizedAccessException ex)
        {
            Console.WriteLine("NOTRUN OpenSTA symbolic-link fixture: host denied unprivileged link creation (" + ex.GetType().Name + ": " + ex.Message + ").");
        }
        catch (IOException ex) when (ex.HResult == unchecked((int)0x80070005) || ex.HResult == unchecked((int)0x80070522))
        {
            Console.WriteLine("NOTRUN OpenSTA symbolic-link fixture: host denied unprivileged link creation (" + ex.GetType().Name + ": " + ex.Message + ").");
        }
        if (symlinkCreated)
        {
            if ((File.GetAttributes(symlinkPath) & FileAttributes.ReparsePoint) == 0)
                throw new IOException("The OpenSTA symbolic-link fixture lacks its reparse-point attribute.");
            RecordingToolProcessRunner symlinkRunner = new();
            OpenStaWslTimingResult symlinkResult = await new OpenStaWslTimingRun(symlinkRunner).RunAsync(
                runtime with { RuntimeDirectory = symlinkPath }, cgroup, sandbox, experiment,
                experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: true);
            if (symlinkResult.Status != ToolRunStatus.Blocked || symlinkRunner.Launches.Count != 0)
                throw new Exception("OpenSTA accepted a symbolic-link-backed runtime root: " + symlinkResult.Status + " " + symlinkResult.Message);
            Console.WriteLine("PASS OpenSTA symbolic-link runtime path refused before process launch.");
        }
    }
    finally
    {
        if (symlinkCreated && Directory.Exists(symlinkPath)) Directory.Delete(symlinkPath);
    }
    string ancestorFixture = Path.Combine(Path.GetTempPath(), "cw-opensta-ancestor-race-" + Guid.NewGuid().ToString("N"));
    string displacedFixture = ancestorFixture + ".original";
    string outsideFixture = Path.Combine(Path.GetTempPath(), "cw-opensta-ancestor-target-" + Guid.NewGuid().ToString("N"));
    string stageBase = Path.Combine(ancestorFixture, "parent", "workspace");
    string outsideStageBase = Path.Combine(outsideFixture, "parent", "workspace");
    string stageDirectoryName = "stage-" + Guid.NewGuid().ToString("N");
    string raceStagePath = Path.Combine(stageBase, stageDirectoryName);
    string outsideStagePath = Path.Combine(outsideStageBase, stageDirectoryName);
    string parentJunction = Path.Combine(ancestorFixture, "parent-alias");
    Directory.CreateDirectory(stageBase);
    Directory.CreateDirectory(outsideStagePath);
    bool ancestorSwapped = false;
    try
    {
        RecordingToolProcessRunner ancestorRunner = new();
        DirectoryInfo CreateRaceStage()
        {
            Directory.CreateDirectory(raceStagePath);
            return new DirectoryInfo(raceStagePath);
        }
        void SwapStageAncestorAfterCheck(string checkedPath)
        {
            if (!ancestorSwapped && string.Equals(checkedPath, raceStagePath, StringComparison.OrdinalIgnoreCase))
            {
                Directory.Move(ancestorFixture, displacedFixture);
                ProcessStartInfo createAlias = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardError = true, RedirectStandardOutput = true,
                    Arguments = "/d /c mklink /J \"" + ancestorFixture + "\" \"" + outsideFixture + "\""
                };
                using Process create = Process.Start(createAlias) ?? throw new InvalidOperationException("Could not start OpenSTA ancestor-junction fixture.");
                if (!create.WaitForExit(5000)) { create.Kill(entireProcessTree: true); throw new TimeoutException("OpenSTA ancestor-junction fixture timed out."); }
                if (create.ExitCode != 0 || (File.GetAttributes(ancestorFixture) & FileAttributes.ReparsePoint) == 0)
                    throw new IOException("Could not create OpenSTA ancestor-junction fixture: " + create.StandardError.ReadToEnd() + create.StandardOutput.ReadToEnd());
                ancestorSwapped = true;
            }
        }
        bool cleanupRefused = false;
        try
        {
            _ = await new OpenStaWslTimingRun(ancestorRunner,
                enforceGuestCgroup: true, testOnlyStageFactory: CreateRaceStage,
                testOnlyAfterPathCheck: SwapStageAncestorAfterCheck).RunAsync(
                    runtime, cgroup, sandbox, experiment, experiment.ArtifactId, experiment.Top,
                    source, sourceSha, userApproved: true);
        }
        catch (WslCleanupUnconfirmedException) { cleanupRefused = true; }
        if (!ancestorSwapped || !cleanupRefused || ancestorRunner.Launches.Count != 0 ||
            !Directory.Exists(outsideStagePath))
            throw new Exception("OpenSTA stage-ancestor junction swap was not refused with typed cleanup failure, or WSL launched, or outside stage was removed.");
        Console.WriteLine("PASS OpenSTA ancestor above private stage base swapped after path-check; no WSL launch, unsafe cleanup refused and outside stage retained.");
    }
    finally
    {
        if (Directory.Exists(ancestorFixture) && (File.GetAttributes(ancestorFixture) & FileAttributes.ReparsePoint) != 0)
            Directory.Delete(ancestorFixture, recursive: false);
        if (Directory.Exists(displacedFixture) && !Directory.Exists(ancestorFixture))
            Directory.Move(displacedFixture, ancestorFixture);
        if (Directory.Exists(raceStagePath)) Directory.Delete(raceStagePath, recursive: true);
        if (Directory.Exists(ancestorFixture)) Directory.Delete(ancestorFixture, recursive: true);
        if (Directory.Exists(outsideFixture)) Directory.Delete(outsideFixture, recursive: true);
    }
    async Task CheckConfiguredPathJunctionAsync(string targetDirectory, string? childName, bool directory, string label)
    {
        string fixtureRoot = Path.Combine(Path.GetTempPath(), "cw-opensta-path-junction-" + Guid.NewGuid().ToString("N"));
        string link = Path.Combine(fixtureRoot, "target");
        Directory.CreateDirectory(fixtureRoot);
        try
        {
            ProcessStartInfo mklink = new(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true,
                Arguments = "/d /c mklink /J \"" + link + "\" \"" + targetDirectory + "\""
            };
            using (Process create = Process.Start(mklink) ?? throw new InvalidOperationException("Could not start path-junction helper."))
            {
                if (!create.WaitForExit(5000)) { create.Kill(entireProcessTree: true); throw new TimeoutException("Path-junction helper timed out."); }
                if (create.ExitCode != 0 || (File.GetAttributes(link) & FileAttributes.ReparsePoint) == 0)
                    throw new IOException("Could not create path-junction fixture " + label + ": " + create.StandardError.ReadToEnd() + create.StandardOutput.ReadToEnd());
            }
            string candidate = childName is null ? link : Path.Combine(link, childName);
            bool denied = false;
            try { SafeToolPaths.CheckComponentsNoLinks(candidate, directory); }
            catch (IOException ex) when (ex.Message.Contains("Reparse point or symbolic link rejected", StringComparison.Ordinal))
            { denied = true; }
            if (!denied) throw new Exception("Configured path validator accepted a junction for " + label + ".");
            Console.WriteLine("PASS configured path validator refused directory-junction component · " + label + ".");
        }
        finally
        {
            if (Directory.Exists(link)) Directory.Delete(link, recursive: false);
            if (Directory.Exists(fixtureRoot)) Directory.Delete(fixtureRoot, recursive: false);
        }
    }
    await CheckConfiguredPathJunctionAsync(runtime.RuntimeDirectory, null, true, "OpenSTA runtime root");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(runtime.LockFilePath)!, Path.GetFileName(runtime.LockFilePath), false, "OpenSTA lock file");
    await CheckConfiguredPathJunctionAsync(cgroup.RuntimeDirectory, null, true, "cgroup helper runtime root");
    await CheckConfiguredPathJunctionAsync(sandbox.RuntimeDirectory, null, true, "bubblewrap runtime root");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(sandbox.LockFilePath)!, Path.GetFileName(sandbox.LockFilePath), false, "bubblewrap lock file");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(sandbox.LibertyPath)!, Path.GetFileName(sandbox.LibertyPath), false, "bubblewrap Liberty");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(sandbox.TechnologyLefPath)!, Path.GetFileName(sandbox.TechnologyLefPath), false, "bubblewrap technology LEF");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(sandbox.CellLefPath)!, Path.GetFileName(sandbox.CellLefPath), false, "bubblewrap cell LEF");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(experiment.NetlistPath)!, Path.GetFileName(experiment.NetlistPath), false, "sample netlist");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(experiment.LibertyPath)!, Path.GetFileName(experiment.LibertyPath), false, "sample Liberty");
    await CheckConfiguredPathJunctionAsync(Path.GetDirectoryName(experiment.SdcPath)!, Path.GetFileName(experiment.SdcPath), false, "sample SDC");
    async Task<(OpenStaWslTimingResult Result, bool StageRemoved, string CleanupOutput)> RunOpenStaFaultProbeAsync(
        string label, string script, TimeSpan? wall = null, long? memory = null)
    {
        RecordingToolProcessRunner probeRunner = new();
        List<string> cleanupOutput = [];
        OpenStaWslTimingRun probe = new(probeRunner, enforceGuestCgroup: true,
            testOnlyScript: script, testOnlyWallBudget: wall, testOnlyMemoryLimitBytes: memory,
            testOnlyCleanupOutputObserver: cleanupOutput.Add);
        OpenStaWslTimingResult result = await probe.RunAsync(runtime, cgroup, sandbox, experiment,
            experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: true);
        string? stage = probeRunner.Launches.FirstOrDefault()?.WorkingDirectory;
        bool removed = stage is not null && !Directory.Exists(stage);
        if (!removed) throw new Exception("OpenSTA " + label + " probe did not remove its staging directory.");
        if (cleanupOutput.Count != 1 || !cleanupOutput[0].Contains("cgroup-oom-kill=", StringComparison.Ordinal))
            throw new Exception("OpenSTA " + label + " probe did not report a confirmed cgroup cleanup counter.");
        return (result, removed, cleanupOutput[0]);
    }
    (OpenStaWslTimingResult outputProbe, _, _) = await RunOpenStaFaultProbeAsync(
        "output cap", "puts [string repeat X 300000]\nexit\n");
    if (outputProbe.Status != ToolRunStatus.OutputLimitExceeded)
        throw new Exception("OpenSTA oversized-output probe was not capped: " + outputProbe.Status + " " + outputProbe.Message);
    Console.WriteLine("PASS live OpenSTA output cap · oversized guest output withheld · staging removed.");
    (OpenStaWslTimingResult wallProbe, _, _) = await RunOpenStaFaultProbeAsync(
        "wall timeout", "while {1} {}\n", TimeSpan.FromSeconds(3));
    if (wallProbe.Status != ToolRunStatus.Blocked || !wallProbe.Message.Contains("3-second host wall limit", StringComparison.Ordinal))
        throw new Exception("OpenSTA CPU-bound probe did not fail closed at wall cap: " + wallProbe.Status + " " + wallProbe.Message);
    Console.WriteLine("PASS live OpenSTA CPU-bound wall limit · cgroup cleanup returned successfully · staging removed.");
    (OpenStaWslTimingResult memoryProbe, _, string memoryCleanup) = await RunOpenStaFaultProbeAsync(
        "memory cap", "set pressure [string repeat X 268435456]\nputs [string length $pressure]\nexit\n",
        TimeSpan.FromSeconds(15), 128L * 1024 * 1024);
    Match oomMatch = Regex.Match(memoryCleanup, @"(?m)^cgroup-oom-kill=(?<count>\d+)$");
    if (memoryProbe.Status != ToolRunStatus.Blocked || !oomMatch.Success ||
        !int.TryParse(oomMatch.Groups["count"].Value, out int oomKills) || oomKills < 1)
        throw new Exception("OpenSTA memory-pressure probe returned a result: " + memoryProbe.Status + " " + memoryProbe.Message);
    Console.WriteLine("PASS live OpenSTA 128 MiB cgroup memory cap · oom_kill=" + oomKills + " · no result admitted · cgroup cleanup returned successfully · staging removed.");
    List<string> refusedStagedMutation = [];
    OpenStaWslTimingRun runner = new(new BoundedProcessRunner(), enforceGuestCgroup: true,
        testOnlyBeforeLaunch: stagedFiles =>
        {
            foreach (string path in stagedFiles)
            {
                bool deniedWrite = false;
                try
                {
                    using FileStream mutation = new(path, FileMode.Open, FileAccess.Write, FileShare.None);
                    mutation.WriteByte(0x43);
                }
                catch (IOException) { deniedWrite = true; }
                catch (UnauthorizedAccessException) { deniedWrite = true; }
                if (!deniedWrite) throw new InvalidDataException("OpenSTA staged-input write lease did not deny mutation: " + Path.GetFileName(path));
                refusedStagedMutation.Add(Path.GetFileName(path));
            }
        });
    OpenStaWslTimingResult first = await runner.RunAsync(runtime, cgroup, sandbox, experiment,
        experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: true);
    if (first.Status != ToolRunStatus.CompletedUnqualified || refusedStagedMutation.Count != 4 ||
        !refusedStagedMutation.Contains("mapped.v") || !refusedStagedMutation.Contains("sky130hd_tt.lib") ||
        !refusedStagedMutation.Contains("experiment.sdc") || !refusedStagedMutation.Contains("run.tcl"))
        throw new Exception("OpenSTA staged collateral mutation was not refused before launch for every pinned input.");
    Console.WriteLine("PASS OpenSTA staged-input mutation refused under live read leases · netlist, Liberty, SDC and Tcl.");
    OpenStaWslTimingRun repeatRunner = new();
    OpenStaWslTimingResult second = await repeatRunner.RunAsync(runtime, cgroup, sandbox, experiment,
        experiment.ArtifactId, experiment.Top, source, sourceSha, userApproved: true);
    if (first.Status != ToolRunStatus.CompletedUnqualified || second.Status != ToolRunStatus.CompletedUnqualified ||
        first.TimingReportSha256 != second.TimingReportSha256 || first.WorstSlackNs != second.WorstSlackNs ||
        first.WorstSlackNs != -0.07898 || first.Startpoint != "b[1]" || first.Endpoint != "result[31]")
        throw new Exception("Repeated isolated OpenSTA UI-provider experiment was not byte/metric stable: status=" + first.Status + "/" + second.Status + " slack=" + first.WorstSlackNs + "/" + second.WorstSlackNs + " path=" + first.Startpoint + "->" + first.Endpoint + "/" + second.Startpoint + "->" + second.Endpoint + " report=" + first.TimingReportSha256 + "/" + second.TimingReportSha256 + " messages=" + first.Message + " / " + second.Message);
    await File.WriteAllTextAsync(args[3], first.TimingReport ?? "", new UTF8Encoding(false));
    Console.WriteLine("PASS explicit isolated OpenSTA repeat · slack=" + first.WorstSlackNs + " ns · path=" + first.Startpoint + " -> " + first.Endpoint +
        " · report SHA-256=" + first.TimingReportSha256 + " · " + args[3]);
    return;
}

if (args.Length == 5 && args[0] == "--icarus-wsl-experiment")
{
    await IcarusExperimentReplay.RunAsync(args);
    return;
}

if ((args.Length is 5 or 6) && args[0] == "--icarus-wsl-wall-timeout-probe")
{
    await IcarusExperimentReplay.RunWallTimeoutProbeAsync(args);
    return;
}

if (args.Length == 5 && args[0] == "--icarus-wsl-production-cpu-limit-probe")
{
    await IcarusExperimentReplay.RunProductionCpuLimitProbeAsync(args);
    return;
}

if (args.Length == 5 && args[0] == "--icarus-wsl-production-memory-cap-probe")
{
    await IcarusExperimentReplay.RunProductionMemoryCapProbeAsync(args);
    return;
}

if (args.Length == 5 && args[0] == "--icarus-wsl-cpu-quota-probe")
{
    await IcarusExperimentReplay.RunCpuQuotaProbeAsync(args);
    return;
}

if (args.Length == 5 && args[0] == "--icarus-core-activity")
{
    await IcarusExperimentReplay.RunCoreActivityAsync(args);
    return;
}

if (args.Length == 2 && args[0] == "--yosys-wsl-wall-timeout-probe")
{
    ExternalToolProfile timeoutProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = timeoutProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL Yosys runtime.");
    const int xorStages = 400_000;
    const string top = "yosys_wall_timeout_probe";
    string sourceText = "module " + top + "(input [63:0] a, input seed, output y);\n" +
        "localparam integer N = " + xorStages + ";\nwire [N:0] chain;\nassign chain[0] = seed;\n" +
        "genvar i;\ngenerate for (i=0; i<N; i=i+1) begin: stages\n" +
        "assign chain[i+1] = chain[i] ^ a[i % 64];\nend endgenerate\nassign y = chain[N];\nendmodule\n";
    byte[] source = Encoding.UTF8.GetBytes(sourceText);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    YosysLiveTimeoutProbeRunner yosysTimeoutRunner = new(runtime.Distribution);
    DateTimeOffset started = DateTimeOffset.UtcNow;
    YosysWslStructuralResult result = await new YosysWslStructuralRun(yosysTimeoutRunner,
        2 * 1024 * 1024, YosysWslTestProbe.WallTimeout, enforceGuestCgroup: true,
        wallBudget: TimeSpan.FromSeconds(20)).RunAsync(runtime, "yosys_wall_timeout_probe.sv", source,
        sourceSha, top, userApproved: true);
    double elapsedMilliseconds = (DateTimeOffset.UtcNow - started).TotalMilliseconds;
    bool cleanupConfirmed = yosysTimeoutRunner.CleanupCalls == 2 &&
        yosysTimeoutRunner.CleanupExitCodes.Count == 2 && yosysTimeoutRunner.CleanupExitCodes.All(code => code == 0) &&
        yosysTimeoutRunner.CleanupErrors.All(string.IsNullOrEmpty) &&
        yosysTimeoutRunner.CleanupOutput.Contains("cgroup-oom-kill=0", StringComparison.Ordinal);
    bool stageRemoved = yosysTimeoutRunner.AnalysisWorkingDirectory is { } stage && !Directory.Exists(stage);
    bool guestProcessExited = yosysTimeoutRunner.ObservedWslProcessExited();
    if (result.Status != ToolRunStatus.Blocked || result.Json is not null || result.JsonSha256 is not null ||
        !result.Message.Contains("20-second wall limit", StringComparison.Ordinal) ||
        !yosysTimeoutRunner.ObservedPinnedYosys || !cleanupConfirmed || !guestProcessExited || !stageRemoved)
    {
        string phases = "observedYosys=" + yosysTimeoutRunner.ObservedPinnedYosys +
            "; lastGuestProbe=" + yosysTimeoutRunner.LastGuestProbe +
            "; cleanupCalls=" + yosysTimeoutRunner.CleanupCalls +
            "; cleanupExitCodes=" + string.Join(",", yosysTimeoutRunner.CleanupExitCodes) +
            "; cleanupErrors=" + string.Join(" || ", yosysTimeoutRunner.CleanupErrors) +
            "; cleanup=" + yosysTimeoutRunner.CleanupOutput +
            "; guestWslExited=" + guestProcessExited + "; stageRemoved=" + stageRemoved;
        throw new Exception("The live product Yosys guest did not fail closed on wall timeout: " +
            result.Status + " · " + result.Message + " · phases=" + phases);
    }
    string profileSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(args[1])));
    string resultsDirectory = Path.Combine(Directory.GetCurrentDirectory(), "samples", "HybridCPU",
        "physical-experiment", "results");
    Directory.CreateDirectory(resultsDirectory);
    string receiptPath = Path.Combine(resultsDirectory, "yosys-live-wall-timeout-" +
        DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".json");
    var receipt = new
    {
        schema = "circuitweave.studio.yosys-live-wall-timeout-probe/v1",
        completedAtUtc = DateTimeOffset.UtcNow,
        profileSha256 = profileSha,
        artifactId = "yosys_wall_timeout_probe.sv",
        top,
        sourceSha256 = sourceSha,
        sourceBytes = source.Length,
        generatedXorStages = xorStages,
        yosysVersion = runtime.ExpectedVersionOutput,
        yosysExecutableSha256 = runtime.FileSha256["usr/bin/yosys"],
        yosysRuntimeIdentitySha256 = runtime.IdentitySha256,
        wallBudgetSeconds = 20,
        cgroupLimits = new { memoryMaxBytes = 4L * 1024 * 1024 * 1024, memorySwapMaxBytes = 0,
            pidsMax = 64, cpuMax = "200000 100000" },
        elapsedMilliseconds,
        outcome = result.Status.ToString(),
        resultAdmitted = result.Json is not null,
        observedPinnedYosysProcess = yosysTimeoutRunner.ObservedPinnedYosys,
        observedWslProcessExited = guestProcessExited,
        cgroupCleanupConfirmed = cleanupConfirmed,
        cleanupCalls = yosysTimeoutRunner.CleanupCalls,
        cleanupExitCodes = yosysTimeoutRunner.CleanupExitCodes,
        cleanupOutput = yosysTimeoutRunner.CleanupOutput.Trim(),
        stageRemoved,
        message = result.Message
    };
    await File.WriteAllTextAsync(receiptPath, JsonSerializer.Serialize(receipt,
        new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine, new UTF8Encoding(false));
    Console.WriteLine("PASS live pinned Yosys production wall timeout · observed real Yosys process · 20 s cap · " +
        "cgroup cleanup and WSL exit confirmed · no JSON admitted · receipt=" + receiptPath);
    return;
}

if (args.Length == 5 && args[0] == "--openroad-wsl-core-power-experiment")
{
    await OpenRoadPowerExperimentReplay.RunAsync(args);
    return;
}

if ((args.Length == 5 || args.Length == 7) && args[0] == "--openroad-wsl-route-experiment")
{
    await OpenRoadPowerExperimentReplay.RunRoutingExperimentAsync(args);
    return;
}

if (args.Length == 4 && args[0] == "--openroad-wsl-core-power-cancel-probe")
{
    await OpenRoadPowerExperimentReplay.RunCancellationProbeAsync(args);
    return;
}

if (args.Length == 2 && args[0] == "--verify-openroad-power-activity")
{
    await OpenRoadPowerExperimentReplay.RunActivityReaderProbeAsync(args);
    return;
}

if (args.Length == 5 && args[0] == "--verify-openroad-producer-candidate")
{
    try
    {
        await OpenRoadCandidateReceiptVerifier.VerifyAsync(args);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
        JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or
        FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("BLOCKED · OpenROAD Core-candidate receipt verification failed: " + ex.Message);
        Environment.ExitCode = 2;
    }
    return;
}

if ((args.Length == 2 || args.Length == 4 && args[2] == "--core-publication") &&
    args[0] == "--verify-nextpnr-wsl-experiment")
{
    try
    {
        bool coreCandidateVerification = args.Length == 4;
        string runDirectory = Path.GetFullPath(args[1]);
        string experimentDirectory = Path.GetDirectoryName(Path.GetDirectoryName(runDirectory) ?? string.Empty) ??
            throw new InvalidDataException("Experiment run directory is too shallow.");
        string resultsRoot = Path.GetFullPath(Path.Combine(experimentDirectory, "results"));
        if (!Path.GetDirectoryName(runDirectory)!.Equals(resultsRoot, StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(runDirectory).StartsWith("nextpnr-product-host-", StringComparison.Ordinal))
            throw new InvalidDataException("Run receipt is outside the sample nextpnr results layout.");
        SafeToolPaths.CheckComponentsNoLinks(resultsRoot, directory: true);
        SafeToolPaths.CheckComponentsNoLinks(runDirectory, directory: true);
        string[] expectedNames = ["netlist.json", "receipt.json", "report.json", "result.asc"];
        string[] actualNames = Directory.EnumerateFileSystemEntries(runDirectory)
            .Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray()!;
        if (!actualNames.SequenceEqual(expectedNames, StringComparer.Ordinal))
            throw new InvalidDataException("Run directory file set differs from the fixed four-file receipt contract.");
        foreach (string name in expectedNames)
            SafeToolPaths.CheckComponentsNoLinks(Path.Combine(runDirectory, name), directory: false);

        string receiptPath = Path.Combine(runDirectory, "receipt.json");
        await using FileStream receiptStream = new(receiptPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (receiptStream.Length is < 1 or > 64 * 1024)
            throw new InvalidDataException("Run receipt exceeds its 64 KiB verifier limit.");
        byte[] receiptBytes = new byte[(int)receiptStream.Length];
        await receiptStream.ReadExactlyAsync(receiptBytes);
        if (receiptStream.ReadByte() != -1)
            throw new InvalidDataException("Run receipt changed while it was being read.");
        using JsonDocument receipt = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions { MaxDepth = 16 });
        JsonElement root = receipt.RootElement;
        static string RequiredString(JsonElement parent, string name) =>
            parent.GetProperty(name).GetString() is { Length: > 0 } value ? value :
                throw new InvalidDataException("Receipt field is missing or empty: " + name);
        string receiptArtifactId = RequiredString(root, "artifactId");
        string receiptTop = RequiredString(root, "top");
        string receiptSourceSha = RequiredString(root, "sourceSha256");
        if (RequiredString(root, "schema") != "circuitweave.studio.nextpnr-wsl-experiment-receipt/v1" ||
            RequiredString(root, "status") != ToolRunStatus.CompletedUnqualified.ToString() ||
            RequiredString(root, "qualification") != "CompletedUnqualified; lineage Unmapped; board fit/timing/power/signoff NotRun" ||
            (coreCandidateVerification
                ? receiptArtifactId != "rtl-000" || receiptTop != "scalar_addw" ||
                    receiptSourceSha != "7441544CBC2585A63DFCDE4EB17F8EB420E3B6708D1D6321FEB0304716F9D07C"
                : receiptArtifactId != "sample-rtl-candidate" || receiptTop != "scalar_addw_preview" ||
                    receiptSourceSha != "DDA2DA1CF022C84A18C56BA05DBB85DFBCB8372ACB9110C3537878133D3F4ED4") ||
            RequiredString(root, "netlistSha256") != RequiredString(root.GetProperty("artifacts").GetProperty("netlist"), "sha256"))
            throw new InvalidDataException("Receipt provenance or qualification fields are inconsistent with the selected nextpnr experiment.");
        string sampleRoot = Directory.GetParent(experimentDirectory)?.FullName ??
            throw new InvalidDataException("Sample root is unavailable for current-pin verification.");
        string currentProfilePath = Path.Combine(sampleRoot, "external-tools.local.json");
        SafeToolPaths.CheckComponentsNoLinks(currentProfilePath, directory: false);
        string sourcePath;
        if (coreCandidateVerification)
        {
            string publicationPath = Path.GetFullPath(args[3]);
            SafeToolPaths.CheckComponentsNoLinks(publicationPath, directory: false);
            string publicationRoot = Path.GetDirectoryName(publicationPath) ??
                throw new InvalidDataException("Core publication path has no parent directory.");
            using JsonDocument publication = JsonDocument.Parse(await File.ReadAllBytesAsync(publicationPath),
                new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement rootArtifact = publication.RootElement.GetProperty("artifacts").EnumerateArray()
                .SingleOrDefault(item => item.GetProperty("id").GetString() == "rtl-000");
            if (rootArtifact.ValueKind != JsonValueKind.Object ||
                rootArtifact.GetProperty("kind").GetString() != "systemVerilog" ||
                !string.Equals(rootArtifact.GetProperty("sha256").GetString(), receiptSourceSha, StringComparison.OrdinalIgnoreCase) ||
                rootArtifact.GetProperty("byteLength").GetInt64() != 394)
                throw new InvalidDataException("Core publication does not bind the exact expected rtl-000 candidate.");
            string relativePath = rootArtifact.GetProperty("relativePath").GetString() ??
                throw new InvalidDataException("Core rtl-000 path is missing.");
            sourcePath = Path.GetFullPath(Path.Combine(publicationRoot, relativePath));
            if (!SafeToolPaths.IsWithin(publicationRoot, sourcePath))
                throw new InvalidDataException("Core rtl-000 path escapes its publication root.");
        }
        else sourcePath = Path.Combine(sampleRoot, "scalar_addw.sample.sv");
        SafeToolPaths.CheckComponentsNoLinks(sourcePath, directory: false);
        static async Task<(byte[] Bytes, string Sha256)> ReadBoundedRegularFileAsync(string path, int maximumBytes)
        {
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length is < 1 || stream.Length > maximumBytes)
                throw new InvalidDataException("Pinned verification input exceeds its byte limit: " + Path.GetFileName(path));
            byte[] bytes = new byte[(int)stream.Length];
            await stream.ReadExactlyAsync(bytes);
            if (stream.ReadByte() != -1)
                throw new InvalidDataException("Pinned verification input changed while read: " + Path.GetFileName(path));
            return (bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        }
        (byte[] Bytes, string Sha256) localProfile = await ReadBoundedRegularFileAsync(currentProfilePath, 1024 * 1024);
        (byte[] Bytes, string Sha256) localSource = await ReadBoundedRegularFileAsync(sourcePath, 1024 * 1024);
        if (!string.Equals(localProfile.Sha256, RequiredString(root, "profileSha256"), StringComparison.Ordinal) ||
            !string.Equals(localSource.Sha256, RequiredString(root, "sourceSha256"), StringComparison.Ordinal))
            throw new InvalidDataException("Receipt profile/source digests differ from the current local sample inputs.");
        ExternalToolProfile currentProfile = await ExternalToolProfileReader.ReadAsync(currentProfilePath);
        YosysWslRuntimeProfile currentYosysProfile = currentProfile.YosysWslRuntime ??
            throw new InvalidDataException("Current sample profile omits the pinned WSL Yosys runtime.");
        NextpnrWslRuntimeProfile currentNextpnrProfile = currentProfile.NextpnrWslRuntime ??
            throw new InvalidDataException("Current sample profile omits the pinned Linux nextpnr runtime.");
        YosysWslRuntimeSnapshot currentYosys = await YosysWslRuntimeSnapshot.CaptureAsync(currentYosysProfile);
        NextpnrWslRuntimeSnapshot currentNextpnr = await NextpnrWslRuntimeSnapshot.CaptureAsync(currentNextpnrProfile);
        JsonElement receiptYosys = root.GetProperty("yosys");
        JsonElement receiptNextpnr = root.GetProperty("nextpnr");
        if (!string.Equals(RequiredString(receiptYosys, "version"), currentYosysProfile.ExpectedVersionOutput, StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptYosys, "executableSha256"), currentYosys.FileSha256["usr/bin/yosys"], StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptYosys, "runtimeIdentitySha256"), currentYosys.IdentitySha256, StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptNextpnr, "version"), currentNextpnrProfile.ExpectedVersion, StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptNextpnr, "executableSha256"), currentNextpnr.FileSha256["usr/bin/nextpnr-ice40"], StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptNextpnr, "runtimeLockSha256"), currentNextpnrProfile.LockFileSha256, StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptNextpnr, "runtimeIdentitySha256"), currentNextpnr.IdentitySha256, StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptNextpnr, "hx8kChipDatabaseSha256"),
                currentNextpnr.FileSha256["usr/share/nextpnr/ice40/chipdb-8k.bin"], StringComparison.Ordinal))
            throw new InvalidDataException("Receipt tool/runtime identities differ from the current pinned profile and runtime bytes.");
        JsonElement parameters = root.GetProperty("parameters");
        if (RequiredString(parameters, "device") != "iCE40 HX8K candidate" ||
            RequiredString(parameters, "package") != "CT256" || parameters.GetProperty("seed").GetInt32() != 1 ||
            parameters.GetProperty("threads").GetInt32() != 1 ||
            RequiredString(parameters, "pcf") is not ("empty; all top-level ports unconstrained and automatically placed" or
                "empty; all 128 IOs unconstrained and automatically placed") ||
            parameters.GetProperty("pythonHookPathsPassed").GetBoolean())
            throw new InvalidDataException("Receipt target/flow settings do not match the fixed boardless experiment.");
        JsonElement artifacts = root.GetProperty("artifacts");
        Dictionary<string, byte[]> captured = new(StringComparer.Ordinal);
        foreach ((string key, string expectedFile) in new[]
                 { ("netlist", "netlist.json"), ("asc", "result.asc"), ("report", "report.json") })
        {
            JsonElement artifact = artifacts.GetProperty(key);
            if (RequiredString(artifact, "file") != expectedFile ||
                !Regex.IsMatch(RequiredString(artifact, "sha256"), @"\A[0-9A-F]{64}\z"))
                throw new InvalidDataException("Receipt artifact name or SHA is malformed: " + key);
            long expectedLength = artifact.GetProperty("length").GetInt64();
            if (expectedLength is < 1 or > 1024 * 1024)
                throw new InvalidDataException("Receipt artifact length exceeds its 1 MiB bound: " + key);
            string path = Path.Combine(runDirectory, expectedFile);
            await using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length != expectedLength)
                throw new InvalidDataException("Saved artifact length differs from its receipt: " + key);
            byte[] bytes = new byte[(int)expectedLength];
            await stream.ReadExactlyAsync(bytes);
            if (stream.ReadByte() != -1 || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),
                    RequiredString(artifact, "sha256"), StringComparison.Ordinal))
                throw new InvalidDataException("Saved artifact SHA-256 differs from its receipt: " + key);
            captured.Add(key, bytes);
        }
        string receiptNetlistSha = RequiredString(root, "netlistSha256");
        if (!Regex.IsMatch(RequiredString(root, "profileSha256"), @"\A[0-9A-F]{64}\z") ||
            !Regex.IsMatch(RequiredString(root, "sourceSha256"), @"\A[0-9A-F]{64}\z") ||
            !string.Equals(receiptNetlistSha, RequiredString(artifacts.GetProperty("netlist"), "sha256"), StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptYosys, "jsonSha256"), receiptNetlistSha, StringComparison.Ordinal) ||
            !string.Equals(RequiredString(receiptNextpnr, "pcfSha256"),
                "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855", StringComparison.Ordinal) ||
            !Regex.IsMatch(RequiredString(receiptNextpnr, "runtimeIdentitySha256"), @"\A[0-9A-F]{64}\z") ||
            !Regex.IsMatch(RequiredString(receiptNextpnr, "runtimeLockSha256"), @"\A[0-9A-F]{64}\z") ||
            !Regex.IsMatch(RequiredString(receiptNextpnr, "hx8kChipDatabaseSha256"), @"\A[0-9A-F]{64}\z"))
            throw new InvalidDataException("Receipt tool/runtime/netlist/PCF identities are inconsistent or malformed.");

        using JsonDocument report = JsonDocument.Parse(captured["report"], new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement reportRoot = report.RootElement;
        JsonElement utilization = reportRoot.GetProperty("utilization");
        foreach ((string cell, int capacity) in new[] { ("ICESTORM_LC", 7680), ("SB_IO", 256),
                     ("ICESTORM_RAM", 32), ("ICESTORM_PLL", 2), ("SB_GB", 8), ("SB_WARMBOOT", 1) })
        {
            JsonElement resource = utilization.GetProperty(cell);
            int used = resource.GetProperty("used").GetInt32();
            if (resource.GetProperty("available").GetInt32() != capacity || used < 0 || used > capacity)
                throw new InvalidDataException("Raw report has invalid fixed HX8K candidate utilization: " + cell);
        }
        if (coreCandidateVerification &&
            (utilization.GetProperty("ICESTORM_LC").GetProperty("used").GetInt32() != 34 ||
             utilization.GetProperty("SB_IO").GetProperty("used").GetInt32() != 192 ||
             utilization.GetProperty("ICESTORM_RAM").GetProperty("used").GetInt32() != 0 ||
             utilization.GetProperty("ICESTORM_PLL").GetProperty("used").GetInt32() != 0))
            throw new InvalidDataException("Core candidate HX8K utilization does not match the captured Yosys/nextpnr result.");
        if (reportRoot.GetProperty("fmax").EnumerateObject().Any())
            throw new InvalidDataException("Boardless report unexpectedly contains a clock/fmax result.");
        if (!Encoding.ASCII.GetString(captured["asc"].AsSpan(0, Math.Min(128, captured["asc"].Length)))
                .StartsWith(".comment from next-pnr", StringComparison.Ordinal) || captured["asc"].Length <= 512 * 1024)
            throw new InvalidDataException("Saved ASC does not match the bounded iCE40 experiment format.");
        Console.WriteLine("PASS untrusted nextpnr receipt integrity · " + receiptArtifactId + " · 3 bounded artifacts match SHA/length · " +
            "current source/profile/runtime/tool/chipdb pins match · HX8K candidate utilization verified · " +
            "no fmax/timing evidence · lineage remains Unmapped");
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
        JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or
        FormatException or OverflowException or NotSupportedException)
    {
        Console.Error.WriteLine("BLOCKED · nextpnr receipt/artifact verification failed: " + ex.Message);
        Environment.ExitCode = 2;
    }
    return;
}

if (args.Length is 4 or 5 && args[0] == "--nextpnr-wsl-experiment")
{
    string nextpnrExperimentProfilePath = Path.GetFullPath(args[1]);
    ExternalToolProfile nextpnrExperimentProfile = await ExternalToolProfileReader.ReadAsync(nextpnrExperimentProfilePath);
    byte[] profileBytes = await File.ReadAllBytesAsync(nextpnrExperimentProfilePath);
    string nextpnrExperimentProfileSha = Convert.ToHexString(SHA256.HashData(profileBytes));
    YosysWslRuntimeProfile yosysRuntime = nextpnrExperimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL Yosys runtime.");
    NextpnrWslRuntimeProfile nextpnrRuntime = nextpnrExperimentProfile.NextpnrWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned Linux nextpnr experiment runtime.");
    byte[] source = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    string artifactId = args.Length == 5 ? args[4] : "sample-rtl-candidate";
    using CancellationTokenSource cancellation = new();
    ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };
    Console.CancelKeyPress += cancelHandler;
    string? runDirectory = null;
    bool keepRun = false;
    bool yosysHostInvoked = false;
    try
    {
        NextpnrWslRuntimeSnapshot nextpnrSnapshot = await NextpnrWslRuntimeSnapshot.CaptureAsync(
            nextpnrRuntime, cancellation.Token);
        yosysHostInvoked = true;
        YosysWslStructuralResult yosys = await new YosysWslStructuralRun().RunAsync(
            yosysRuntime, artifactId, source, sourceSha, args[3], userApproved: true,
            cancellation.Token, YosysWslAnalysisMode.Ice40HxSynthesis);
        if (yosys.Status != ToolRunStatus.CompletedUnqualified || yosys.Json is null ||
            yosys.JsonSha256 is null || yosys.ToolSha256 is null || yosys.RuntimeIdentitySha256 is null)
            throw new InvalidOperationException("Pinned Yosys HX synthesis did not complete: " + yosys.Status + " · " + yosys.Message);

        byte[] netlist = Encoding.UTF8.GetBytes(yosys.Json);
        NextpnrWslPhysicalResult nextpnr = await new NextpnrWslPhysicalRun().RunAsync(
            nextpnrRuntime, yosysRuntime, artifactId, args[3], sourceSha, netlist,
            yosys.JsonSha256, userApproved: true, cancellation.Token);
        if (nextpnr.Status != ToolRunStatus.CompletedUnqualified || nextpnr.AscBytes is null ||
            nextpnr.ReportJson is null || nextpnr.AscSha256 is null || nextpnr.ReportSha256 is null ||
            nextpnr.ToolSha256 is null || nextpnr.RuntimeIdentitySha256 is null || nextpnr.PcfSha256 is null)
            throw new InvalidOperationException("Pinned nextpnr HX8K run did not complete: " + nextpnr.Status + " · " + nextpnr.Message);
        byte[] netlistDigest = SHA256.HashData(netlist);
        byte[] ascDigest = SHA256.HashData(nextpnr.AscBytes);
        byte[] reportBytes = Encoding.UTF8.GetBytes(nextpnr.ReportJson);
        byte[] reportDigest = SHA256.HashData(reportBytes);
        if (netlist.Length > 1024 * 1024 || nextpnr.AscBytes.Length is < 1 or > 1024 * 1024 ||
            reportBytes.Length is < 1 or > 1024 * 1024 || nextpnrSnapshot.IdentitySha256 != nextpnr.RuntimeIdentitySha256 ||
            !CryptographicOperations.FixedTimeEquals(netlistDigest, Convert.FromHexString(yosys.JsonSha256)) ||
            !CryptographicOperations.FixedTimeEquals(ascDigest, Convert.FromHexString(nextpnr.AscSha256)) ||
            !CryptographicOperations.FixedTimeEquals(reportDigest, Convert.FromHexString(nextpnr.ReportSha256)))
            throw new InvalidDataException("Refusing to persist a nextpnr run whose captured bytes exceed bounds or differ from their reported identities.");

        string sampleRoot = Path.GetDirectoryName(nextpnrExperimentProfilePath) ??
            throw new InvalidDataException("The local profile has no containing sample directory.");
        string resultsRoot = Path.GetFullPath(Path.Combine(sampleRoot, "physical-experiment", "results"));
        SafeToolPaths.CheckComponentsNoLinks(resultsRoot, directory: true);
        string runName = "nextpnr-product-host-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..8];
        runDirectory = Path.Combine(resultsRoot, runName);
        Directory.CreateDirectory(runDirectory);
        SafeToolPaths.CheckComponentsNoLinks(runDirectory, directory: true);

        byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.studio.nextpnr-wsl-experiment-receipt/v1",
            status = nextpnr.Status.ToString(),
            message = nextpnr.Message,
            artifactId = nextpnr.ArtifactId,
            top = nextpnr.Top,
            profileSha256 = nextpnrExperimentProfileSha,
            parameters = new { device = "iCE40 HX8K candidate", package = "CT256", seed = 1, threads = 1,
                pcf = "empty; all top-level ports unconstrained and automatically placed", pythonHookPathsPassed = false },
            sourceSha256 = nextpnr.SourceSha256,
            netlistSha256 = nextpnr.NetlistSha256,
            yosys = new { version = yosys.ToolVersion, executableSha256 = yosys.ToolSha256,
                runtimeIdentitySha256 = yosys.RuntimeIdentitySha256, jsonSha256 = yosys.JsonSha256 },
            nextpnr = new { version = nextpnrRuntime.ExpectedVersion, executableSha256 = nextpnr.ToolSha256,
                runtimeLockSha256 = nextpnrRuntime.LockFileSha256,
                runtimeIdentitySha256 = nextpnr.RuntimeIdentitySha256,
                hx8kChipDatabaseSha256 = nextpnrSnapshot.FileSha256["usr/share/nextpnr/ice40/chipdb-8k.bin"],
                pcfSha256 = nextpnr.PcfSha256 },
            artifacts = new
            {
                netlist = new { file = "netlist.json", length = netlist.Length, sha256 = yosys.JsonSha256 },
                asc = new { file = "result.asc", length = nextpnr.AscBytes.Length, sha256 = nextpnr.AscSha256 },
                report = new { file = "report.json", length = reportBytes.Length, sha256 = nextpnr.ReportSha256 }
            },
            qualification = "CompletedUnqualified; lineage Unmapped; board fit/timing/power/signoff NotRun"
        }, new JsonSerializerOptions { WriteIndented = true });

        await using (FileStream stream = new(Path.Combine(runDirectory, "netlist.json"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None)) await stream.WriteAsync(netlist, cancellation.Token);
        await using (FileStream stream = new(Path.Combine(runDirectory, "result.asc"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None)) await stream.WriteAsync(nextpnr.AscBytes, cancellation.Token);
        await using (FileStream stream = new(Path.Combine(runDirectory, "report.json"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None)) await stream.WriteAsync(reportBytes, cancellation.Token);
        await using (FileStream stream = new(Path.Combine(runDirectory, "receipt.json"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None)) await stream.WriteAsync(receiptBytes, cancellation.Token);
        using JsonDocument report = JsonDocument.Parse(reportBytes, new JsonDocumentOptions { MaxDepth = 32 });
        JsonElement utilization = report.RootElement.GetProperty("utilization");
        int lutUsed = utilization.GetProperty("ICESTORM_LC").GetProperty("used").GetInt32();
        int lutAvailable = utilization.GetProperty("ICESTORM_LC").GetProperty("available").GetInt32();
        int ioUsed = utilization.GetProperty("SB_IO").GetProperty("used").GetInt32();
        int ioAvailable = utilization.GetProperty("SB_IO").GetProperty("available").GetInt32();
        keepRun = true;
        Console.WriteLine("PASS explicit pinned Yosys HX→nextpnr product-host experiment · top=" + nextpnr.Top +
            " · source=" + nextpnr.SourceSha256 + " · netlist=" + nextpnr.NetlistSha256 +
            " · ICESTORM_LC=" + lutUsed + "/" + lutAvailable +
            " · SB_IO=" + ioUsed + "/" + ioAvailable +
            " · ASC=" + nextpnr.AscSha256 + " · report=" + nextpnr.ReportSha256 +
            " · status=CompletedUnqualified · lineage=Unmapped · artifacts=" + runDirectory);
    }
    catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
    {
        Console.Error.WriteLine("CANCELLED · replay stopped; incomplete result artifacts will be removed.");
        Environment.ExitCode = 130;
        return;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine((yosysHostInvoked
            ? "BLOCKED/FAILED · replay did not produce a complete result; inspect the Yosys/nextpnr host outcome. "
            : "BLOCKED · pinned nextpnr runtime preflight failed before invoking Yosys or nextpnr. ") +
            ex.GetType().Name + ": " + ex.Message);
        Environment.ExitCode = 2;
        return;
    }
    finally
    {
        Console.CancelKeyPress -= cancelHandler;
        if (!keepRun && runDirectory is not null && Directory.Exists(runDirectory))
        {
            string resultsRoot = Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(nextpnrExperimentProfilePath) ?? throw new InvalidDataException("Profile path has no sample root."),
                "physical-experiment", "results"));
            SafeToolPaths.CheckComponentsNoLinks(resultsRoot, directory: true);
            SafeToolPaths.CheckComponentsNoLinks(runDirectory, directory: true);
            if (!SafeToolPaths.IsWithin(resultsRoot, runDirectory) ||
                !Path.GetFileName(runDirectory).StartsWith("nextpnr-product-host-", StringComparison.Ordinal))
                throw new InvalidDataException("Refusing to clean a nextpnr run directory outside the sample results root.");
            Directory.Delete(runDirectory, recursive: true);
        }
    }
    return;
}

if (args.Length is 5 or 6 && args[0] == "--openroad-wsl-experiment")
{
    bool hasArtifactId = args.Length == 6;
    string experimentArtifactId = hasArtifactId ? args[3] : "sample-rtl-candidate";
    string experimentTop = args[hasArtifactId ? 4 : 3];
    string experimentReportPath = args[hasArtifactId ? 5 : 4];
    ExternalToolProfile experimentProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile yosysRuntime = experimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL Yosys runtime.");
    OpenRoadWslRuntimeProfile openRoadRuntime = experimentProfile.OpenRoadWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL OpenROAD runtime/collateral.");
    OpenRoadWslRuntimeSnapshot openRoadSnapshot = await OpenRoadWslRuntimeSnapshot.CaptureAsync(openRoadRuntime);
    YosysWslRuntimeSnapshot yosysSnapshot = await YosysWslRuntimeSnapshot.CaptureAsync(
        yosysRuntime with { Distribution = openRoadRuntime.Distribution }, includeSky130HdLiberty: true);
    Console.WriteLine("PASS OpenROAD profile/runtime snapshot · " + openRoadSnapshot.Files.Count +
        " OpenROAD files · " + openRoadSnapshot.TotalBytes + " bytes · Yosys runtime " + yosysSnapshot.IdentitySha256);
    byte[] source = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner approvalProbe = new();
    OpenRoadWslPhysicalResult denied = await new OpenRoadWslPhysicalRun(approvalProbe).RunAsync(
        yosysRuntime, openRoadRuntime, experimentArtifactId, experimentTop, source, sourceSha,
        userApproved: false);
    if (denied.Status != ToolRunStatus.Blocked || approvalProbe.Results.Count != 0)
        throw new Exception("OpenROAD ran without explicit consent.");
    Console.WriteLine("PASS OpenROAD consent refusal produced no process launch.");
    RecordingToolProcessRunner missingOpenRoadRunner = new();
    OpenRoadWslRuntimeProfile missingOpenRoadRuntime = openRoadRuntime with
    {
        RuntimeDirectory = Path.Combine(Path.GetTempPath(), "cw-openroad-missing-" + Guid.NewGuid().ToString("N"))
    };
    OpenRoadWslPhysicalResult missingOpenRoad = await new OpenRoadWslPhysicalRun(missingOpenRoadRunner)
        .RunAsync(yosysRuntime, missingOpenRoadRuntime, experimentArtifactId, experimentTop, source, sourceSha,
            userApproved: true);
    if (missingOpenRoad.Status != ToolRunStatus.Blocked || missingOpenRoadRunner.Results.Count != 0)
        throw new Exception("OpenROAD missing pinned runtime did not fail closed before process launch.");
    Console.WriteLine("PASS missing pinned OpenROAD runtime blocks with no process launch.");
    RecordingToolProcessRunner mismatchedOpenRoadRunner = new();
    OpenRoadWslRuntimeProfile mismatchedOpenRoadRuntime = openRoadRuntime with
    { IdentitySha256 = new string('0', 64) };
    OpenRoadWslPhysicalResult mismatchedOpenRoad = await new OpenRoadWslPhysicalRun(mismatchedOpenRoadRunner)
        .RunAsync(yosysRuntime, mismatchedOpenRoadRuntime, experimentArtifactId, experimentTop, source, sourceSha,
            userApproved: true);
    if (mismatchedOpenRoad.Status != ToolRunStatus.Blocked || mismatchedOpenRoadRunner.Results.Count != 0)
        throw new Exception("OpenROAD runtime identity mismatch did not fail closed before process launch.");
    Console.WriteLine("PASS mismatched pinned OpenROAD runtime identity blocks with no process launch.");
    RecordingToolProcessRunner processRunner = new();
    OpenRoadWslPhysicalRun runner = new(processRunner);
    OpenRoadWslPhysicalResult first = await runner.RunAsync(yosysRuntime, openRoadRuntime,
        experimentArtifactId, experimentTop, source, sourceSha, userApproved: true);
    OpenRoadWslPhysicalResult second = await runner.RunAsync(yosysRuntime, openRoadRuntime,
        experimentArtifactId, experimentTop, source, sourceSha, userApproved: true);
    string openRoadLaunchText = string.Join(" ", processRunner.Launches
        .SelectMany(launch => launch.Arguments));
    if (first.Status != ToolRunStatus.CompletedUnqualified || second.Status != ToolRunStatus.CompletedUnqualified ||
        first.SourceSha256 != sourceSha || first.NetlistSha256 != second.NetlistSha256 ||
        first.MetricsSha256 != second.MetricsSha256 || first.CellAreaUm2 != second.CellAreaUm2 ||
        first.TimingConstraintsSha256 != second.TimingConstraintsSha256 ||
        first.TimingReportSha256 != second.TimingReportSha256 ||
        first.ExperimentalWorstPathSlackNs != second.ExperimentalWorstPathSlackNs ||
        first.ExperimentalWorstPathSlackNs is null ||
        first.CellCount != second.CellCount || first.PlacedCellCount != first.CellCount || first.PlacementFailures != 0 ||
        !openRoadLaunchText.Contains("--size 67108864 --tmpfs /tmp", StringComparison.Ordinal) ||
        !openRoadLaunchText.Contains("--size 67108864 --tmpfs /output", StringComparison.Ordinal) ||
        first.OpenRoadRuntimeIdentitySha256 != openRoadRuntime.IdentitySha256)
        throw new Exception("Pinned OpenROAD host experiment failed or was not repeatable: " +
            first.Status + " / " + first.Message + " · " + second.Status + " / " + second.Message +
            " · process calls=" + processRunner.Results.Count + " · last output=" +
            string.Join("\n", processRunner.Results.TakeLast(4).Select(result =>
                "exit=" + result.ExitCode + " stdout-tail=" + result.StdoutText[^Math.Min(result.StdoutText.Length, 5000)..] +
                " stderr=" + result.StderrText[..Math.Min(result.StderrText.Length, 3000)])));
    string reportRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!,
        "physical-experiment", "asic", "results"));
    string sampleSdcPath = Path.Combine(reportRoot, "..", "experimental-virtual-clock.sdc");
    byte[] sampleSdcBytes = await File.ReadAllBytesAsync(sampleSdcPath);
    string sampleSdcSha256 = Convert.ToHexString(SHA256.HashData(sampleSdcBytes));
    string rtlText = Encoding.UTF8.GetString(source);
    string startPort = first.ExperimentalStartpoint?.Split('[', 2)[0] ?? "";
    string endPort = first.ExperimentalEndpoint?.Split('[', 2)[0] ?? "";
    if (sampleSdcSha256 != first.TimingConstraintsSha256 ||
        string.IsNullOrWhiteSpace(startPort) || string.IsNullOrWhiteSpace(endPort) ||
        !Regex.IsMatch(rtlText, @"\b" + Regex.Escape(startPort) + @"\b") ||
        !Regex.IsMatch(rtlText, @"\b" + Regex.Escape(endPort) + @"\b"))
        throw new Exception("Product timing assumptions differ from the saved sample SDC or OpenSTA returned a path outside the selected RTL interface.");
    string reportPath = SafeToolPaths.RequireCanonicalAbsolute(Path.GetFullPath(experimentReportPath));
    string reportDirectory = Path.GetDirectoryName(reportPath) ?? throw new InvalidDataException("OpenROAD report has no directory.");
    SafeToolPaths.CheckComponentsNoLinks(reportDirectory, directory: true);
    if (!SafeToolPaths.IsWithin(reportRoot, reportPath)) throw new InvalidDataException("OpenROAD report must remain under the sample ASIC results folder.");
    byte[] reportBytes = JsonSerializer.SerializeToUtf8Bytes(new { first, second }, new JsonSerializerOptions { WriteIndented = true });
    await using (FileStream report = new(reportPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        await report.WriteAsync(reportBytes);
    string reportSha = Convert.ToHexString(SHA256.HashData(reportBytes));
    Console.WriteLine("PASS explicit pinned Yosys→OpenROAD host experiment · artifact=" + experimentArtifactId + " · top=" + experimentTop +
        " · cells=" + first.CellCount + " placed=" + first.PlacedCellCount + " failures=" + first.PlacementFailures +
        " · mapped cell area=" + first.CellAreaUm2 + " µm² · test core=" + first.CoreAreaUm2 +
        " µm² · utilization=" + first.UtilizationPercent + "% · source=" + sourceSha +
        " · netlist=" + first.NetlistSha256 + " · metrics=" + first.MetricsSha256 +
        " · experiment WNS=" + first.ExperimentalWorstPathSlackNs + " ns · SDC=" + first.TimingConstraintsSha256 +
        " · timing report=" + first.TimingReportSha256 + " · report=" + reportSha +
        " · target timing acceptance/routing/power/signoff NotRun · lineage Unmapped");
    return;
}

if (args.Length == 2 && args[0] == "--refresh-yosys-wsl-runtime-pins")
{
    string runtimeProfileFullPath = Path.GetFullPath(args[1]);
    JsonNode document = JsonNode.Parse(await File.ReadAllTextAsync(runtimeProfileFullPath)) ??
        throw new InvalidDataException("WSL runtime profile is empty.");
    JsonObject runtimeNode = document["yosysWslRuntime"]?.AsObject() ??
        throw new InvalidDataException("WSL runtime profile is missing.");
    string runtimeRoot = Path.GetFullPath(runtimeNode["runtimeDirectory"]?.GetValue<string>() ??
        throw new InvalidDataException("WSL runtime directory is missing."));
    JsonObject pins = new();
    string[] pinKeys = YosysWslRuntimeSnapshot.RequiredFileKeys
        .Concat(YosysWslRuntimeSnapshot.OptionalFileKeys.Where(relative => File.Exists(Path.Combine(
            runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar)))))
        .OrderBy(relative => relative, StringComparer.Ordinal).ToArray();
    foreach (string relative in pinKeys)
    {
        string file = Path.Combine(runtimeRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        SafeToolPaths.CheckComponentsNoLinks(file, directory: false);
        await using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if ((stream.Length < 1 && !relative.StartsWith("usr/share/yosys/", StringComparison.Ordinal)) ||
            stream.Length > YosysWslRuntimeSnapshot.MaximumFileBytes)
            throw new InvalidDataException("WSL runtime file is outside its bounded pin size: " + relative);
        pins[relative] = Convert.ToHexString(await SHA256.HashDataAsync(stream));
    }
    string identity = YosysWslRuntimeSnapshot.ComputeIdentity(pins.ToDictionary(
        x => x.Key, x => x.Value?.GetValue<string>() ?? "", StringComparer.Ordinal));
    runtimeNode["fileSha256"] = pins;
    runtimeNode["identitySha256"] = identity;
    JsonSerializerOptions jsonOptions = new() { WriteIndented = true };
    jsonOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
    await File.WriteAllTextAsync(runtimeProfileFullPath, document.ToJsonString(jsonOptions) + "\n", new UTF8Encoding(false));

    string lockPath = Path.Combine(Path.GetDirectoryName(runtimeProfileFullPath)!, "yosys-wsl-runtime.lock.json");
    string[] runtimeLockInventory = Directory.GetFiles(runtimeRoot, "*", SearchOption.AllDirectories);
    Array.Sort(runtimeLockInventory, StringComparer.Ordinal);
    List<object> lockEntries = [];
    foreach (string file in runtimeLockInventory)
    {
        FileInfo info = new(file);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("WSL runtime lock refuses reparse-point files.");
        string relative = Path.GetRelativePath(runtimeRoot, file).Replace(Path.DirectorySeparatorChar, '/');
        await using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.Read,
            65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        lockEntries.Add(new { path = relative, length = stream.Length,
            sha256 = Convert.ToHexString(await SHA256.HashDataAsync(stream)) });
    }
    await File.WriteAllTextAsync(lockPath,
        JsonSerializer.Serialize(lockEntries, jsonOptions) + "\n", new UTF8Encoding(false));
    Console.WriteLine("PASS refreshed pinned WSL Yosys helper/runtime identity · " +
        pins.Count + " product files · " + runtimeLockInventory.Length + " locked files · " + identity);
    return;
}

if (args.Length == 2 && args[0] == "--wsl-cgroup-boundary-probe")
{
    ExternalToolProfile cgroupProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = cgroupProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL helper runtime.");
    YosysWslRuntimeSnapshot snapshot = await YosysWslRuntimeSnapshot.CaptureAsync(runtime);
    DirectoryInfo stage = Directory.CreateTempSubdirectory("cw-cgroup-boundary-");
    try
    {
        string stagedRuntime = Path.Combine(stage.FullName, "runtime");
        Directory.CreateDirectory(stagedRuntime);
        foreach ((string relative, string expectedSha) in snapshot.FileSha256)
        {
            string sourcePath = Path.Combine(snapshot.RuntimeDirectory,
                relative.Replace('/', Path.DirectorySeparatorChar));
            string stagedPath = Path.Combine(stagedRuntime, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(stagedPath)!);
            File.Copy(sourcePath, stagedPath);
            await using FileStream stream = new(stagedPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            string observedSha = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            if (!string.Equals(observedSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Staged cgroup boundary runtime differs from its pin: " + relative);
        }
        string full = Path.GetFullPath(stagedRuntime);
        string drive = Path.GetPathRoot(full) ?? throw new InvalidDataException("Runtime has no drive root.");
        string runtimeWsl = "/mnt/" + char.ToLowerInvariant(drive[0]) + "/" + full[3..].Replace('\\', '/');
        string libraryWsl = runtimeWsl + "/usr/lib/x86_64-linux-gnu";
        string loaderWsl = libraryWsl + "/ld-linux-x86-64.so.2";
        string dashWsl = runtimeWsl + "/usr/bin/dash";
        string probe = "uid= gid= groups= caps=; while read -r key value rest; do case \"$key\" in " +
            "Uid:) uid=$value ;; Gid:) gid=$value ;; Groups:) groups=$value ;; CapEff:) caps=$value ;; esac; done " +
            "< /proc/self/status; IFS=: read -r hierarchy controllers path < /proc/self/cgroup; " +
            "group=/sys/fs/cgroup$path; read -r memory < $group/memory.max; read -r swap < $group/memory.swap.max; " +
            "read -r pids < $group/pids.max; read -r cpu < $group/cpu.max; read -r oom < $group/memory.oom.group; " +
            "printf 'uid=%s gid=%s groups=%s caps=%s memory=%s swap=%s pids=%s cpu=%s oom=%s\\n' " +
            "\"$uid\" \"$gid\" \"$groups\" \"$caps\" \"$memory\" \"$swap\" \"$pids\" \"$cpu\" \"$oom\"";
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot,
            ["PATH"] = Path.Combine(systemRoot, "System32")
        };
        ToolProcessResult boundary = await WslCgroupProcessRunner.RunAsync(new BoundedProcessRunner(),
            Path.Combine(systemRoot, "System32", "wsl.exe"), runtime.Distribution,
            runtimeWsl, loaderWsl, libraryWsl, dashWsl,
            [loaderWsl, "--library-path", libraryWsl, dashWsl, "-c", probe],
            stage.FullName, environment, 4096, TimeSpan.FromSeconds(10), CancellationToken.None);
        const string expected = "uid=65534 gid=65534 groups= caps=0000000000000000 " +
            "memory=4294967296 swap=0 pids=64 cpu=200000 100000 oom=1";
        if (boundary.ExitCode != 0 || boundary.OutputTruncated || boundary.StderrText.Length != 0 ||
            boundary.StdoutText.Trim() != expected)
            throw new Exception("WSL guest cgroup boundary probe failed: exit=" + boundary.ExitCode +
                " · stdout=" + boundary.StdoutText + " · stderr=" + boundary.StderrText);
        Console.WriteLine("PASS pinned WSL root bootstrap/cgroup/setpriv boundary · " + expected +
            " · root cleanup confirmed before return");
    }
    finally { stage.Delete(recursive: true); }
    return;
}
if (args.Length == 2 && args[0] == "--wsl-runtime-junction-probe")
{
    ExternalToolProfile junctionProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = junctionProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL Yosys runtime.");
    string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
        throw new InvalidOperationException("Windows system root is unavailable.");
    string tempRoot = Path.Combine(Path.GetTempPath(), "cw-yosys-junction-" + Guid.NewGuid().ToString("N"));
    string junctionPath = Path.Combine(tempRoot, "runtime");
    Directory.CreateDirectory(tempRoot);
    try
    {
        ProcessStartInfo createJunction = new(Path.Combine(systemRoot, "System32", "cmd.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        createJunction.Arguments = "/d /c mklink /J \"" + junctionPath + "\" \"" +
            runtime.RuntimeDirectory + "\"";
        using (Process process = Process.Start(createJunction) ??
            throw new InvalidOperationException("Could not create the local junction fixture."))
        {
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            if (process.ExitCode != 0 ||
                (File.GetAttributes(junctionPath) & FileAttributes.ReparsePoint) == 0)
                throw new IOException("Could not create the unprivileged NTFS directory-junction fixture; exit=" +
                    process.ExitCode + " · " +
                    await process.StandardError.ReadToEndAsync().ConfigureAwait(false) +
                    await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false));
        }

        try
        {
            await YosysWslRuntimeSnapshot.CaptureAsync(runtime with { RuntimeDirectory = junctionPath });
        }
        catch (IOException ex) when (ex.Message.Contains("Reparse point or symbolic link rejected",
            StringComparison.Ordinal))
        {
            Console.WriteLine("PASS pinned Yosys runtime snapshot rejected an unprivileged NTFS junction before WSL launch");
            return;
        }
        throw new Exception("Pinned Yosys runtime snapshot accepted a directory junction.");
    }
    finally
    {
        if (Directory.Exists(junctionPath)) Directory.Delete(junctionPath, recursive: false);
        if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: false);
    }
}
if (args.Length == 2 && args[0] == "--wsl-cgroup-live-cleanup-failure-probe")
{
    ExternalToolProfile liveCgroupProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile liveRuntime = liveCgroupProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL helper runtime.");
    YosysWslRuntimeSnapshot snapshot = await YosysWslRuntimeSnapshot.CaptureAsync(liveRuntime);
    DirectoryInfo stage = Directory.CreateTempSubdirectory("cw-cgroup-live-cleanup-");
    try
    {
        string stagedRuntime = Path.Combine(stage.FullName, "runtime");
        Directory.CreateDirectory(stagedRuntime);
        foreach ((string relative, string expectedSha) in snapshot.FileSha256)
        {
            string sourcePath = Path.Combine(snapshot.RuntimeDirectory,
                relative.Replace('/', Path.DirectorySeparatorChar));
            string stagedPath = Path.Combine(stagedRuntime, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(stagedPath)!);
            File.Copy(sourcePath, stagedPath);
            await using FileStream stream = new(stagedPath, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            string observedSha = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            if (!string.Equals(observedSha, expectedSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Staged live cleanup runtime differs from its pin: " + relative);
        }

        string full = Path.GetFullPath(stagedRuntime);
        string drive = Path.GetPathRoot(full) ?? throw new InvalidDataException("Runtime has no drive root.");
        string runtimeWsl = "/mnt/" + char.ToLowerInvariant(drive[0]) + "/" + full[3..].Replace('\\', '/');
        string libraryWsl = runtimeWsl + "/usr/lib/x86_64-linux-gnu";
        string loaderWsl = libraryWsl + "/ld-linux-x86-64.so.2";
        string dashWsl = runtimeWsl + "/usr/bin/dash";
        string helperWsl = runtimeWsl + "/usr/bin/cw-cgroup-dir";
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot,
            ["PATH"] = Path.Combine(systemRoot, "System32")
        };
        LiveCgroupCleanupFailureRunner runner = new(liveRuntime.Distribution, loaderWsl,
            libraryWsl, dashWsl, helperWsl);
        bool refusedAfterGuestSuccess = false;
        try
        {
            _ = await WslCgroupProcessRunner.RunAsync(runner,
                Path.Combine(systemRoot, "System32", "wsl.exe"), liveRuntime.Distribution,
                runtimeWsl, loaderWsl, libraryWsl, dashWsl,
                [loaderWsl, "--library-path", libraryWsl, dashWsl, "-c", "printf 'guest-success\\n'"],
                stage.FullName, environment, 1024, TimeSpan.FromSeconds(15), CancellationToken.None);
        }
        catch (WslCleanupUnconfirmedException ex) when (ex.Message.Contains(
            "cleanup could not be confirmed", StringComparison.Ordinal))
        { refusedAfterGuestSuccess = true; }
        finally { await runner.RecoverInjectedCgroupAsync(CancellationToken.None); }

        if (!runner.NestedCgroupCreated || !refusedAfterGuestSuccess || runner.GroupPath is not null)
            throw new Exception("Live cgroup cleanup failure was not observed as a refused result followed by verified cleanup.");
        Console.WriteLine("PASS live cgroup cleanup failure after a success-shaped guest result was refused; " +
            "injected child cgroup was removed and parent cleanup verified");
    }
    finally { stage.Delete(recursive: true); }
    return;
}
if (args.Length >= 3 && args[0] == "--yosys-wsl-device-alias-probe")
{
    ExternalToolProfile aliasProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = aliasProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL Yosys runtime.");
    byte[] source = Encoding.UTF8.GetBytes("module alias_probe(input a, output y); assign y=a; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    HashSet<int> wslBefore = Process.GetProcessesByName("wsl").Select(process => process.Id).ToHashSet();
    foreach (string aliasPath in args.Skip(2))
    {
        NoLaunchProbeRunner runner = new();
        YosysWslStructuralResult result = await new YosysWslStructuralRun(runner).RunAsync(
            runtime with { RuntimeDirectory = aliasPath }, "alias_probe.sv", source, sourceSha,
            "alias_probe", userApproved: true);
        if (result.Status != ToolRunStatus.Blocked || result.Json is not null || runner.InvocationCount != 0)
            throw new Exception("Yosys did not refuse a filesystem/device alias before WSL launch: " + aliasPath);
        Console.WriteLine("PASS Yosys rejected filesystem/device alias before process launch: " + aliasPath);
    }
    int[] newWsl = Process.GetProcessesByName("wsl").Select(process => process.Id)
        .Where(pid => !wslBefore.Contains(pid)).ToArray();
    if (newWsl.Length != 0)
        throw new Exception("Device-path refusal unexpectedly started WSL: " + string.Join(",", newWsl));
    return;
}
if (args.Length == 1 && args[0] == "--wsl-cgroup-cleanup-failure-probe")
{
    CgroupCleanupFailureRunner cleanupRunner = new();
    try
    {
        await WslCgroupProcessRunner.RunAsync(cleanupRunner, "wsl.exe", "Ubuntu", "/runtime",
            "/runtime/loader", "/runtime/lib", "/runtime/dash", ["/runtime/tool"], ".",
            new Dictionary<string, string>(), 1024, TimeSpan.FromSeconds(5), CancellationToken.None);
    }
    catch (WslCleanupUnconfirmedException ex) when (ex.Message.Contains("cleanup could not be confirmed", StringComparison.Ordinal))
    {
        if (cleanupRunner.Calls != 2)
            throw new Exception("Cleanup failure did not follow a guest invocation and cleanup attempt.");
        Console.WriteLine("PASS cgroup cleanup failure raises typed WslCleanupUnconfirmedException after success-shaped guest output");
        return;
    }
    throw new Exception("Cgroup supervisor accepted a run when root cleanup failed.");
}
if (args.Length == 1 && args[0] == "--wsl-cgroup-unavailable-probe")
{
    CgroupUnavailableRunner unavailableRunner = new();
    ToolProcessResult unavailable = await WslCgroupProcessRunner.RunAsync(unavailableRunner, "wsl.exe", "Ubuntu", "/runtime",
        "/runtime/loader", "/runtime/lib", "/runtime/dash", ["/runtime/yosys", "-p", "test"], ".",
        new Dictionary<string, string>(), 1024, TimeSpan.FromSeconds(5), CancellationToken.None);
    string bootstrap = unavailableRunner.Launches.First().Arguments.Last();
    if (unavailable.ExitCode != 125 || unavailableRunner.Launches.Count != 2 ||
        !bootstrap.Contains("|| exit 125", StringComparison.Ordinal) ||
        bootstrap.IndexOf("|| exit 125", StringComparison.Ordinal) >
            bootstrap.IndexOf("cw-run-nobody", StringComparison.Ordinal))
        throw new Exception("Unavailable cgroup did not return before privilege drop/EDA launch.");
    Console.WriteLine("PASS unavailable cgroup/controller returns nonzero before cw-run-nobody/EDA; absent-group cleanup confirmed");
    return;
}
if (args.Length == 2 && args[0] == "--wsl-cgroup-physical-experiment")
{
    ExternalToolProfile experimentProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile experimentYosysRuntime = experimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The profile has no pinned WSL Yosys runtime.");
    NextpnrWslRuntimeProfile experimentNextpnrRuntime = experimentProfile.NextpnrWslRuntime ??
        throw new InvalidDataException("The profile has no pinned WSL nextpnr runtime.");
    string rtlPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!, "scalar_addw.sample.sv");
    byte[] rtl = await File.ReadAllBytesAsync(rtlPath);
    string rtlSha = Convert.ToHexString(SHA256.HashData(rtl));
    RecordingToolProcessRunner cgroupRun = new();
    YosysWslStructuralResult synthesis = await new YosysWslStructuralRun(cgroupRun,
        2 * 1024 * 1024, YosysWslTestProbe.None, enforceGuestCgroup: true).RunAsync(
        experimentYosysRuntime, "scalar_addw.sample.sv", rtl, rtlSha, "scalar_addw_preview",
        userApproved: true, analysisMode: YosysWslAnalysisMode.Ice40HxSynthesis);
    if (synthesis.Status != ToolRunStatus.CompletedUnqualified || synthesis.Json is null ||
        synthesis.SourceSha256 != rtlSha || synthesis.ToolSha256 != experimentYosysRuntime.FileSha256["usr/bin/yosys"] ||
        !synthesis.Message.Contains(WslCgroupProcessRunner.BoundaryDescription, StringComparison.Ordinal))
        throw new Exception("Yosys cgroup product run failed: " + synthesis.Status + " · " + synthesis.Message +
            " · guest phases=" + string.Join(" || ", cgroupRun.Results.Select((x, i) => "phase" + i + " exit=" +
                x.ExitCode + " stdout=" + x.StdoutText[..Math.Min(x.StdoutText.Length, 180)] +
                " stderr=" + x.StderrText[..Math.Min(x.StderrText.Length, 260)])) +
            " · launch args=" + string.Join(" ## ", cgroupRun.Launches.Select(x => string.Join(" | ", x.Arguments))));
    byte[] netlist = Encoding.UTF8.GetBytes(synthesis.Json);
    RecordingToolProcessRunner nextpnrRun = new();
    NextpnrWslPhysicalResult physical = await new NextpnrWslPhysicalRun(nextpnrRun,
        enforceGuestCgroup: true).RunAsync(
        experimentNextpnrRuntime, experimentYosysRuntime, "scalar_addw.sample.sv",
        "scalar_addw_preview", rtlSha, netlist, synthesis.JsonSha256!, userApproved: true);
    if (physical.Status != ToolRunStatus.CompletedUnqualified || physical.AscBytes is null ||
        physical.ReportJson is null || physical.SourceSha256 != rtlSha || physical.NetlistSha256 != synthesis.JsonSha256 ||
        !physical.Message.Contains(WslCgroupProcessRunner.BoundaryDescription, StringComparison.Ordinal))
        throw new Exception("nextpnr cgroup product run failed: " + physical.Status + " · " + physical.Message);
    string nextpnrLaunch = string.Join("\n", nextpnrRun.Launches.SelectMany(x => x.Arguments)) + "\n" +
        string.Join("\n", nextpnrRun.Launches.SelectMany(x => x.Environment.Select(kv => kv.Key + "=" + kv.Value)));
    string[] hookFlags = ["--pre-pack", "--post-pack", "--pre-place", "--post-place", "--pre-route",
        "--post-route", "--python"];
    if (nextpnrRun.Launches.Count < 2 ||
        hookFlags.Any(flag => nextpnrLaunch.Contains(flag, StringComparison.OrdinalIgnoreCase)) ||
        nextpnrLaunch.Contains(".py", StringComparison.OrdinalIgnoreCase) ||
        !nextpnrLaunch.Contains("--unshare-all", StringComparison.Ordinal) ||
        !nextpnrLaunch.Contains("--cap-drop", StringComparison.Ordinal) ||
        !nextpnrLaunch.Contains("/stage/netlist.json", StringComparison.Ordinal) ||
        !nextpnrLaunch.Contains("/stage/boardless-unconstrained.pcf", StringComparison.Ordinal) ||
        !nextpnrLaunch.Contains("/usr/share/nextpnr", StringComparison.Ordinal) ||
        nextpnrLaunch.Contains("PYTHONPATH=", StringComparison.OrdinalIgnoreCase))
        throw new Exception("nextpnr fixed-route Python-hook/sandbox launch qualification failed.");
    Console.WriteLine("PASS product Yosys→nextpnr cgroup execution · source=" + rtlSha +
        " · yosys=" + synthesis.ToolSha256 + " · netlist=" + synthesis.JsonSha256 +
        " · ASC=" + physical.AscSha256 + " · report=" + physical.ReportSha256 +
        " · fixed route has no hook flags/path or Python env override · only staged netlist/PCF inputs · " +
        "CompletedUnqualified · each WSL cgroup cleanup confirmed");
    return;
}

if (args.Length >= 3 && args[0] == "--pipe-fixture")
{
    await PipeLifecycleSmoke.RunChildAsync(args[1], args[2], args.Length >= 4 ? args[3] : null);
    return;
}
if (args.Length == 1 && args[0] == "--graphviz-runtime-smoke")
{
    await GraphvizRuntimeSmoke.RunAsync();
    return;
}
if (args.Length == 2 && args[0] == "--inspect-iverilog-runtime")
{
    IverilogRuntimeSnapshot runtime = await IverilogRuntimeSnapshot.CaptureAsync(args[1]);
    Console.WriteLine($"Icarus package support-tree: {runtime.FileSha256.Count} files · {runtime.IdentitySha256} · no executable launched.");
    return;
}
if (args.Length == 2 && args[0] == "--inspect-nextpnr-runtime")
{
    Stopwatch timer = Stopwatch.StartNew();
    NextpnrIce40RuntimeSnapshot runtime = await NextpnrIce40RuntimeSnapshot.CaptureAsync(args[1]);
    timer.Stop();
    Console.WriteLine($"nextpnr passive package inventory: {runtime.FileSha256.Count} static files + " +
        $"{runtime.Python.FileCount} embedded Python files / {runtime.Python.TotalBytes} bytes · " +
        $"{timer.Elapsed.TotalMilliseconds:F1} ms · {runtime.IdentitySha256} · no executable launched.");
    return;
}
if (args.Length == 1 && args[0] == "--iverilog-runtime-smoke")
{
    await IverilogRuntimeSmoke.RunAsync();
    return;
}
if (args.Length == 1 && args[0] == "--example-profile-smoke")
{
    ExternalToolExampleSmoke.Run();
    return;
}
if (args.Length == 4 && args[0] == "--yosys-wsl-experiment")
{
    if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Private EDA stage ACL probe requires Windows.");
    DirectoryInfo privateStageProbe = PrivateWindowsToolStage.Create("cw-acl-probe-");
    try
    {
        string expectedStageRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CircuitWeaveStudio", "private-stages");
        if (!privateStageProbe.FullName.StartsWith(expectedStageRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase))
            throw new Exception("Private EDA stage was not created under LocalAppData.");
    }
    finally { privateStageProbe.Delete(recursive: true); }

    ExternalToolProfile experimentProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = experimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    YosysWslRuntimeSnapshot snapshot = await YosysWslRuntimeSnapshot.CaptureAsync(runtime);
    byte[] source = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    var runner = new YosysWslStructuralRun(processRunner);
    YosysWslStructuralResult refused = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: false);
    if (refused.Status != ToolRunStatus.Blocked || refused.Json is not null)
        throw new Exception("WSL Yosys launch was not refused without explicit approval.");
    using CancellationTokenSource cancelled = new();
    cancelled.Cancel();
    YosysWslStructuralResult cancellation = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true, cancelled.Token);
    if (cancellation.Status != ToolRunStatus.Cancelled || cancellation.Json is not null)
        throw new Exception("Pre-cancelled WSL Yosys action did not refuse execution.");
    string substitutedSha = new string(sourceSha[0] == '0' ? '1' : '0', 64);
    YosysWslStructuralResult substitutedInput = await runner.RunAsync(runtime,
        "scalar_addw.sample.sv", source, substitutedSha, args[3], userApproved: true);
    if (substitutedInput.Status != ToolRunStatus.Blocked || substitutedInput.Json is not null)
        throw new Exception("WSL Yosys accepted input bytes that differ from the captured SHA.");
    FixedOutputToolRunner wrongWslIdentityRunner = new("uid=0 gid=0 groups=0 caps=000001ffffffffff\n");
    YosysWslStructuralResult wrongWslIdentity = await new YosysWslStructuralRun(wrongWslIdentityRunner)
        .RunAsync(runtime, "scalar_addw.sample.sv", source, sourceSha, args[3], userApproved: true);
    if (wrongWslIdentity.Status != ToolRunStatus.Blocked || wrongWslIdentity.Json is not null ||
        wrongWslIdentityRunner.Count != 1 || wrongWslIdentityRunner.LastWorkingDirectory is null ||
        Directory.Exists(wrongWslIdentityRunner.LastWorkingDirectory) ||
        !wrongWslIdentityRunner.LastArguments.Contains("--user") ||
        !wrongWslIdentityRunner.LastArguments.Contains("nobody") ||
        wrongWslIdentityRunner.LastArguments.Any(x => x.Contains("bwrap", StringComparison.OrdinalIgnoreCase) ||
            x.Contains("yosys -", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("WSL host did not fail closed and clean staging for a non-pinned execution identity.");
    YosysWslStructuralResult first = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true);
    YosysWslStructuralResult second = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true);
    if (first.Status != ToolRunStatus.CompletedUnqualified || second.Status != ToolRunStatus.CompletedUnqualified ||
        first.Json is null || first.JsonSha256 != second.JsonSha256 ||
        first.SourceSha256 != sourceSha || first.RuntimeIdentitySha256 != snapshot.IdentitySha256 ||
        first.ToolSha256 != snapshot.FileSha256["usr/bin/yosys"])
        throw new Exception("Pinned WSL Yosys sample action failed or was not reproducible: " +
            first.Status + " / " + first.Message + " · " + second.Status + " / " + second.Message);
    if (string.IsNullOrWhiteSpace(first.Json))
        throw new Exception("WSL Yosys returned empty structural JSON.");
    string[] launchedCommands = processRunner.Launches
        .Select(x => string.Join(" ", x.Arguments)).ToArray();
    if (launchedCommands.Length != 6 ||
        processRunner.Launches.Any(x => !x.WorkingDirectory.StartsWith(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CircuitWeaveStudio", "private-stages") + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase)) ||
        processRunner.Launches.Any(x => x.MaximumOutputBytesPerStream > 1024 * 1024) ||
        processRunner.Launches.Where((_, index) => index % 3 != 0)
            .Any(x => x.MaximumOutputBytesPerStream != 1024 * 1024) ||
        processRunner.Launches.Where((_, index) => index % 3 != 0).Any(x =>
            !string.Join(" ", x.Arguments).Contains("ulimit -v 2097152", StringComparison.Ordinal)) ||
        launchedCommands.Count(x => x.Contains("/usr/bin/prlimit --nproc=64", StringComparison.Ordinal)) != 2 ||
        processRunner.Results.Where((_, index) => index % 3 == 0)
            .Any(x => x.StdoutText.Trim() != "uid=65534 gid=65534 groups=65534 caps=0000000000000000") ||
        processRunner.Launches.Any(x => !x.Arguments.Contains("--user") || !x.Arguments.Contains("nobody")))
        throw new Exception("Product-host default memory, output, or process-count limits are not in the fixed invocation.");
    using JsonDocument netlist = JsonDocument.Parse(first.Json);
    JsonElement module = netlist.RootElement.GetProperty("modules").GetProperty(args[3]);
    int cells = module.GetProperty("cells").EnumerateObject().Count();
    Console.WriteLine("PASS WSL Yosys " + first.ToolVersion + " · top " + args[3] +
        " · generic cells " + cells + " · JSON SHA-256 " + first.JsonSha256 +
        " · Yosys SHA-256 " + first.ToolSha256 + " · runtime " + first.RuntimeIdentitySha256 +
        " · StructuralOnly · verification NotRun");
    return;
}
if (args.Length == 4 && args[0] == "--yosys-wsl-ice40-experiment")
{
    ExternalToolProfile experimentProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = experimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    YosysWslRuntimeSnapshot snapshot = await YosysWslRuntimeSnapshot.CaptureAsync(runtime);
    byte[] source = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralRun runner = new(processRunner);
    YosysWslStructuralResult first = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true,
        analysisMode: YosysWslAnalysisMode.Ice40HxSynthesis);
    YosysWslStructuralResult second = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true,
        analysisMode: YosysWslAnalysisMode.Ice40HxSynthesis);
    if (first.Status != ToolRunStatus.CompletedUnqualified || first.AnalysisMode != YosysWslAnalysisMode.Ice40HxSynthesis ||
        first.Json is null || first.JsonSha256 != second.JsonSha256 ||
        first.SourceSha256 != sourceSha || first.RuntimeIdentitySha256 != snapshot.IdentitySha256 ||
        first.ToolSha256 != snapshot.FileSha256["usr/bin/yosys"])
        throw new Exception("Pinned WSL iCE40-HX synthesis failed or was not reproducible: " +
            first.Status + " / " + first.Message + " · " + second.Status + " / " + second.Message +
            " · raw=" + string.Join("\n", processRunner.Results.Select(x =>
                x.StdoutText + x.StderrText).Where(x => x.Length != 0).Select(x => x[..Math.Min(x.Length, 320)])));
    using JsonDocument netlist = JsonDocument.Parse(first.Json);
    JsonElement cells = netlist.RootElement.GetProperty("modules").GetProperty(args[3]).GetProperty("cells");
    Dictionary<string, int> counts = new(StringComparer.Ordinal);
    foreach (JsonProperty cell in cells.EnumerateObject())
    {
        string type = cell.Value.GetProperty("type").GetString() ??
            throw new InvalidDataException("Mapped iCE40 cell type is missing.");
        counts[type] = counts.GetValueOrDefault(type) + 1;
    }
    if (counts.GetValueOrDefault("SB_LUT4") != 32 || counts.GetValueOrDefault("SB_CARRY") != 31 ||
        counts.Keys.Any(x => x is not "SB_LUT4" and not "SB_CARRY"))
        throw new Exception("Unexpected iCE40-HX mapped cell inventory: " +
            JsonSerializer.Serialize(counts));
    Console.WriteLine("PASS pinned WSL Yosys iCE40-HX mapping · " + args[3] +
        " · SB_LUT4=32 · SB_CARRY=31 · registers=0 · JSON SHA-256 " + first.JsonSha256 +
        " · source " + sourceSha + " · runtime " + snapshot.IdentitySha256 +
        " · StructuralOnly · package/PCF/P&R NotRun");
    return;
}
if (args.Length is 4 or 5 && args[0] == "--yosys-wsl-sky130-area-experiment")
{
    ExternalToolProfile experimentProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = experimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    if (!runtime.FileSha256.ContainsKey(YosysWslRuntimeSnapshot.Sky130HdLibertyKey))
        throw new InvalidDataException("The selected profile has no pinned SKY130 HD Liberty library.");
    YosysWslRuntimeSnapshot snapshot = await YosysWslRuntimeSnapshot.CaptureAsync(runtime,
        includeSky130HdLiberty: true);
    byte[] source = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralRun runner = new(processRunner);
    YosysWslStructuralResult first = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true,
        analysisMode: YosysWslAnalysisMode.Sky130HdAreaEstimation);
    YosysWslStructuralResult second = await runner.RunAsync(runtime, "scalar_addw.sample.sv",
        source, sourceSha, args[3], userApproved: true,
        analysisMode: YosysWslAnalysisMode.Sky130HdAreaEstimation);
    if (first.Status != ToolRunStatus.CompletedUnqualified ||
        first.AnalysisMode != YosysWslAnalysisMode.Sky130HdAreaEstimation || first.Json is null ||
        first.JsonSha256 != second.JsonSha256 || first.CellArea is not > 0 || first.CellAreaUnit != "µm²" ||
        first.SourceSha256 != sourceSha || first.RuntimeIdentitySha256 != snapshot.IdentitySha256 ||
        first.TechnologyLibrarySha256 != snapshot.FileSha256[YosysWslRuntimeSnapshot.Sky130HdLibertyKey] ||
        first.ToolSha256 != snapshot.FileSha256["usr/bin/yosys"])
        throw new Exception("Pinned WSL Yosys SKY130 HD Liberty mapping failed or was not reproducible: " +
            first.Status + " / " + first.Message + " · " + second.Status + " / " + second.Message +
            " · raw=" + string.Join("\n", processRunner.Results.Select((x, i) => "phase" + i + " exit=" +
                x.ExitCode + " stdout=" + x.StdoutText[..Math.Min(x.StdoutText.Length, 1800)] +
                " stderr=" + x.StderrText[..Math.Min(x.StderrText.Length, 1800)])));
    using JsonDocument report = JsonDocument.Parse(first.Json);
    JsonElement modules = report.RootElement.GetProperty("modules");
    JsonElement statModule = modules.TryGetProperty(args[3], out JsonElement module)
        ? module : modules.GetProperty("\\" + args[3]);
    JsonElement cells = statModule.GetProperty("num_cells_by_type");
    if (args.Length == 5)
    {
        string reportRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[1]))!,
            "physical-experiment", "asic"));
        string reportPath = SafeToolPaths.RequireCanonicalAbsolute(Path.GetFullPath(args[4]));
        string reportDirectory = Path.GetDirectoryName(reportPath) ??
            throw new InvalidDataException("SKY130 statistics report has no parent directory.");
        SafeToolPaths.CheckComponentsNoLinks(reportDirectory, directory: true);
        if (!SafeToolPaths.IsWithin(reportRoot, reportPath))
            throw new InvalidDataException("SKY130 statistics report must stay under the sample ASIC experiment directory.");
        await File.WriteAllTextAsync(reportPath, first.Json, new UTF8Encoding(false));
        if (Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(reportPath))) != first.JsonSha256)
            throw new InvalidDataException("Persisted SKY130 statistics report does not match the run SHA.");
        Console.WriteLine("Persisted Yosys Liberty statistics: " + reportPath);
    }
    Console.WriteLine("PASS pinned WSL Yosys SKY130 HD area mapping · top=" + args[3] +
        " · cellArea=" + first.CellArea.Value.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) +
        " " + first.CellAreaUnit + " · cellTypes=" + cells.EnumerateObject().Count() +
        " · source=" + sourceSha + " · liberty=" + first.TechnologyLibrarySha256 +
        " · stats=" + first.JsonSha256 + " · Yosys=" + first.ToolSha256 +
        " · runtime=" + first.RuntimeIdentitySha256 +
        " · pre-placement; timing/power/P&R/signoff NotRun");
    return;
}
if (args.Length == 7 && args[0] == "--nextpnr-wsl-experiment")
{
    ExternalToolProfile nextpnrExperimentProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    NextpnrWslRuntimeProfile nextpnr = nextpnrExperimentProfile.NextpnrWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL nextpnr runtime pin.");
    YosysWslRuntimeProfile sandbox = nextpnrExperimentProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL bubblewrap runtime.");
    byte[] netlist = await File.ReadAllBytesAsync(args[2]);
    string sourceSha = args[3];
    string top = args[4];
    string netlistSha = args[5];
    NextpnrWslPhysicalRun runner = new();
    NextpnrWslPhysicalResult refused = await runner.RunAsync(nextpnr, sandbox,
        "scalar_addw.sample.sv", top, sourceSha, netlist, netlistSha, userApproved: false);
    if (refused.Status != ToolRunStatus.Blocked || refused.AscSha256 is not null)
        throw new Exception("nextpnr action was not refused without explicit user approval.");
    using (CancellationTokenSource cancelled = new())
    {
        cancelled.Cancel();
        NextpnrWslPhysicalResult preCancelled = await runner.RunAsync(nextpnr, sandbox,
            "scalar_addw.sample.sv", top, sourceSha, netlist, netlistSha, userApproved: true,
            cancellationToken: cancelled.Token);
        if (preCancelled.Status != ToolRunStatus.Cancelled || preCancelled.AscSha256 is not null)
            throw new Exception("Pre-cancelled nextpnr action did not refuse execution.");
    }
    string changedSha = new('0', 64);
    NextpnrWslPhysicalResult staleInput = await runner.RunAsync(nextpnr, sandbox,
        "scalar_addw.sample.sv", top, sourceSha, netlist, changedSha, userApproved: true);
    if (staleInput.Status != ToolRunStatus.Blocked || staleInput.AscSha256 is not null)
        throw new Exception("nextpnr accepted a Yosys netlist that differed from its captured SHA.");
    NoLaunchProbeRunner noIsolationRunner = new();
    NextpnrWslRuntimeProfile unavailableRuntime = nextpnr with
    {
        RuntimeDirectory = Path.Combine(Path.GetTempPath(), "cw-missing-nextpnr-runtime-" + Guid.NewGuid().ToString("N"))
    };
    NextpnrWslPhysicalResult unavailableIsolation = await new NextpnrWslPhysicalRun(noIsolationRunner).RunAsync(
        unavailableRuntime, sandbox, "scalar_addw.sample.sv", top, sourceSha, netlist, netlistSha,
        userApproved: true);
    if (unavailableIsolation.Status != ToolRunStatus.Blocked || unavailableIsolation.AscBytes is not null ||
        noIsolationRunner.InvocationCount != 0)
        throw new Exception("nextpnr isolation/runtime unavailability did not fail closed before process launch.");
    Console.WriteLine("PASS unavailable pinned nextpnr isolation runtime · Blocked before any process launch");

    NextpnrWslRuntimeSnapshot snapshot = await NextpnrWslRuntimeSnapshot.CaptureAsync(nextpnr);
    string tempRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "CircuitWeaveStudio", "private-stages");
    HashSet<string> stagesBeforeCancel = Directory.GetDirectories(tempRoot, "cw-nextpnr-wsl-*", SearchOption.TopDirectoryOnly)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    using CancellationTokenSource inFlightCancellation = new();
    bool nextpnrInputWriteRefused = false;
    bool nextpnrInputRenameRefused = false;
    bool nextpnrInputDirectorySwapRefused = false;
    bool nextpnrRuntimeWriteRefused = false;
    bool nextpnrRuntimeRenameRefused = false;
    bool nextpnrRuntimeDirectorySwapRefused = false;
    BoundedProcessRunner cancellingRunner = new(launch =>
    {
        if (launch.Arguments.Any(x => x.Contains("--hx8k", StringComparison.Ordinal)))
        {
            string stagedInput = Path.Combine(launch.WorkingDirectory, "input", "netlist.json");
            try
            {
                using FileStream replacement = new(stagedInput, FileMode.Open, FileAccess.Write, FileShare.None);
            }
            catch (IOException) { nextpnrInputWriteRefused = true; }
            catch (UnauthorizedAccessException) { nextpnrInputWriteRefused = true; }
            try { File.Move(stagedInput, stagedInput + ".substitute"); }
            catch (IOException) { nextpnrInputRenameRefused = true; }
            catch (UnauthorizedAccessException) { nextpnrInputRenameRefused = true; }
            string inputDirectory = Path.GetDirectoryName(stagedInput)!;
            try { Directory.Move(inputDirectory, inputDirectory + ".substitute"); }
            catch (IOException) { nextpnrInputDirectorySwapRefused = true; }
            catch (UnauthorizedAccessException) { nextpnrInputDirectorySwapRefused = true; }
            string stagedRuntime = Path.Combine(launch.WorkingDirectory,
                "nextpnr-runtime", "usr", "bin", "nextpnr-ice40");
            try
            {
                using FileStream replacement = new(stagedRuntime, FileMode.Open, FileAccess.Write, FileShare.None);
            }
            catch (IOException) { nextpnrRuntimeWriteRefused = true; }
            catch (UnauthorizedAccessException) { nextpnrRuntimeWriteRefused = true; }
            try { File.Move(stagedRuntime, stagedRuntime + ".substitute"); }
            catch (IOException) { nextpnrRuntimeRenameRefused = true; }
            catch (UnauthorizedAccessException) { nextpnrRuntimeRenameRefused = true; }
            string runtimeDirectory = Path.Combine(launch.WorkingDirectory, "nextpnr-runtime");
            try { Directory.Move(runtimeDirectory, runtimeDirectory + ".substitute"); }
            catch (IOException) { nextpnrRuntimeDirectorySwapRefused = true; }
            catch (UnauthorizedAccessException) { nextpnrRuntimeDirectorySwapRefused = true; }
            inFlightCancellation.CancelAfter(TimeSpan.FromMilliseconds(75));
        }
    });
    NextpnrWslPhysicalResult cancelledDuringProcess = await new NextpnrWslPhysicalRun(cancellingRunner).RunAsync(
        nextpnr, sandbox, "scalar_addw.sample.sv", top, sourceSha, netlist, netlistSha,
        userApproved: true, cancellationToken: inFlightCancellation.Token);
    string[] newStagesAfterCancel = Directory.GetDirectories(tempRoot, "cw-nextpnr-wsl-*", SearchOption.TopDirectoryOnly)
        .Where(x => !stagesBeforeCancel.Contains(x)).ToArray();
    if (cancelledDuringProcess.Status != ToolRunStatus.Cancelled || cancelledDuringProcess.AscBytes is not null ||
        newStagesAfterCancel.Length != 0 || !nextpnrInputWriteRefused || !nextpnrInputRenameRefused ||
        !nextpnrInputDirectorySwapRefused || !nextpnrRuntimeWriteRefused || !nextpnrRuntimeRenameRefused ||
        !nextpnrRuntimeDirectorySwapRefused)
        throw new Exception("In-flight nextpnr cancellation did not clean the isolated stage: " +
            cancelledDuringProcess.Status + " · new stages=" + newStagesAfterCancel.Length +
            " · staged write refused=" + nextpnrInputWriteRefused + " · file rename refused=" +
            nextpnrInputRenameRefused + " · directory substitution refused=" + nextpnrInputDirectorySwapRefused);

    NextpnrWslPhysicalResult first = await runner.RunAsync(nextpnr, sandbox,
        "scalar_addw.sample.sv", top, sourceSha, netlist, netlistSha, userApproved: true);
    NextpnrWslPhysicalResult second = await runner.RunAsync(nextpnr, sandbox,
        "scalar_addw.sample.sv", top, sourceSha, netlist, netlistSha, userApproved: true);
    if (first.Status != ToolRunStatus.CompletedUnqualified || second.Status != ToolRunStatus.CompletedUnqualified ||
        first.ArtifactId != "scalar_addw.sample.sv" || first.Top != top || first.SourceSha256 != sourceSha ||
        first.NetlistSha256 != netlistSha || first.RuntimeIdentitySha256 != snapshot.IdentitySha256 ||
        first.ToolSha256 != snapshot.FileSha256["usr/bin/nextpnr-ice40"] || first.PcfSha256 !=
        "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855" ||
        first.AscSha256 != second.AscSha256 || first.ReportSha256 != second.ReportSha256 || first.ReportJson is null ||
        first.AscBytes is null || first.AscBytes.Length > 1024 * 1024 ||
        Convert.ToHexString(SHA256.HashData(first.AscBytes)) != first.AscSha256)
        throw new Exception("Pinned WSL nextpnr experiment failed or was not reproducible: " +
            first.Status + " · " + first.Message + " · second=" + second.Status + " · " + second.Message);
    using JsonDocument report = JsonDocument.Parse(first.ReportJson);
    JsonElement utilization = report.RootElement.GetProperty("utilization");
        if ((args.Length == 4 && (utilization.GetProperty("ICESTORM_LC").GetProperty("used").GetInt32() != 34 ||
            utilization.GetProperty("SB_IO").GetProperty("used").GetInt32() != 128)) ||
        report.RootElement.GetProperty("fmax").EnumerateObject().Any())
        throw new Exception("Unexpected boardless nextpnr HX8K report metrics.");
    await File.WriteAllBytesAsync(args[6], first.AscBytes);
    string savedReport = Path.ChangeExtension(args[6], ".report.json");
    await File.WriteAllTextAsync(savedReport, first.ReportJson);
    Console.WriteLine("PASS product-host nextpnr in-flight Cancel · staged input and pinned runtime write/file rename/directory substitution refused · " +
        "process-tree stopped · no captured ASC · temp stage removed");
    Console.WriteLine("PASS isolated product-host nextpnr P&R · artifact=scalar_addw.sample.sv · HX8K candidate / CT256 · " + top +
        " · ICESTORM_LC=34/7680 · SB_IO=128/256 · all IO unconstrained · no clock/fmax · repeat ASC " +
        first.AscSha256 + " · report " + first.ReportSha256 + " · runtime " + snapshot.IdentitySha256 +
        " · unqualified / Unmapped");
    return;
}
if (args.Length == 3 && args[0] == "--yosys-wsl-path-alias-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    const string existingHostFile = "Users/Yuriy/Desktop/CircuitWeave-Studio-main/samples/HybridCPU/scalar_addw.sample.sv";
    string[] aliases =
    [
        "/mnt/c/" + existingHostFile,
        "/mnt/C/" + existingHostFile,
        "//mnt/c/" + existingHostFile,
        "C:/" + existingHostFile
    ];
    foreach (string outsidePath in aliases)
    {
        byte[] source = Encoding.UTF8.GetBytes("`include \"" + outsidePath + "\"\n" +
            "module outside_probe(input a, output y); assign y = a; endmodule\n");
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        YosysWslStructuralResult result = await new YosysWslStructuralRun().RunAsync(runtime,
            "outside-include-probe.sv", source, sourceSha, args[2], userApproved: true);
        if (result.Status != ToolRunStatus.Blocked || result.Json is not null)
            throw new Exception("Outside-staging include alias was not refused: " + outsidePath);
        Console.WriteLine("PASS outside include alias refused · " + outsidePath + " · no JSON/content returned");
    }
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-broad-acl-include-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    string hostFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        "System32", "drivers", "etc", "hosts");
    if (!File.Exists(hostFile))
        throw new FileNotFoundException("The broad-ACL Windows hosts fixture is unavailable.", hostFile);
    string? driveRoot = Path.GetPathRoot(Path.GetFullPath(hostFile));
    if (driveRoot is null || driveRoot.Length != 3 || driveRoot[1] != ':' || driveRoot[2] != '\\')
        throw new InvalidDataException("The Windows hosts fixture is not on a local drive.");
    string wslHostFile = "/mnt/" + char.ToLowerInvariant(driveRoot[0]) + "/" +
        Path.GetFullPath(hostFile)[3..].Replace('\\', '/');
    byte[] source = Encoding.UTF8.GetBytes("`include \"" + wslHostFile + "\"\n" +
        "module broad_acl_probe(input a, output y); assign y = a; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner,
        2 * 1024 * 1024, YosysWslTestProbe.None, enforceGuestCgroup: true).RunAsync(
        runtime, "broad-acl-probe.sv", source, sourceSha, "broad_acl_probe", userApproved: true);
    ToolProcessResult? analysisProcess = processRunner.Results.Count >= 4 ? processRunner.Results[^2] : null;
    string rawToolOutput = (analysisProcess?.StdoutText ?? "") + "\n" + (analysisProcess?.StderrText ?? "");
    if (result.Status != ToolRunStatus.Blocked || result.Json is not null ||
        !rawToolOutput.Contains("Can't open include file", StringComparison.OrdinalIgnoreCase) ||
        processRunner.Results.Count != 5)
        throw new Exception("The product WSL host did not prove denial of the broad-ACL outside include: " +
            result.Status + " · " + result.Message + " · process results=" + processRunner.Results.Count +
            " · captured output=" + rawToolOutput[..Math.Min(rawToolOutput.Length, 280)]);
    Console.WriteLine("PASS product WSL/bwrap refused the outside include from the Windows hosts file " +
        "(ACL grants All Application Packages and All Restricted Application Packages read access) · no JSON/content returned");
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-output-cap-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    const int width = 8000;
    StringBuilder rtl = new();
    rtl.Append("module output_cap_probe(input [").Append(width - 1)
        .Append(":0] a, b, output [").Append(width - 1)
        .Append(":0] y); genvar i; generate for(i=0; i<")
        .Append(width).Append("; i=i+1) begin assign y[i] = a[i] ^ b[i]; end endgenerate endmodule\n");
    byte[] source = Encoding.UTF8.GetBytes(rtl.ToString());
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    YosysWslStructuralResult result = await new YosysWslStructuralRun().RunAsync(runtime,
        "output-cap-probe.sv", source, sourceSha, "output_cap_probe", userApproved: true);
    if (result.Status != ToolRunStatus.OutputLimitExceeded || result.Json is not null)
        throw new Exception("WSL Yosys output cap did not reject the oversized structural result: " +
            result.Status + " · " + result.Message);
    Console.WriteLine("PASS product host output cap · status " + result.Status +
        " · captured JSON refused · source bytes " + source.Length);
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-memory-cap-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    const int width = 512_000;
    byte[] source = Encoding.UTF8.GetBytes("module memory_cap_probe(input [" + (width - 1) +
        ":0] a, b, output [" + (width - 1) + ":0] y); assign y = a ^ b; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner, 96 * 1024)
        .RunAsync(runtime, "memory-cap-probe.sv", source, sourceSha, "memory_cap_probe",
            userApproved: true);
    ToolProcessResult? analysis = processRunner.Results.LastOrDefault();
    string diagnostic = (analysis?.StdoutText ?? "") + "\n" + (analysis?.StderrText ?? "");
    if (processRunner.Results.Count != 3 || result.Status != ToolRunStatus.Blocked || result.Json is not null ||
        !(diagnostic.Contains("Cannot allocate memory", StringComparison.OrdinalIgnoreCase) ||
          diagnostic.Contains("std::bad_alloc", StringComparison.OrdinalIgnoreCase) ||
          diagnostic.Contains("virtual memory exhausted", StringComparison.OrdinalIgnoreCase)))
        throw new Exception("The product WSL host did not demonstrate its injected 96 MiB analysis address-space cap: " +
            "calls=" + processRunner.Results.Count + " · status=" + result.Status + " · " +
            diagnostic[..Math.Min(diagnostic.Length, 320)]);
    Console.WriteLine("PASS product-host analysis RLIMIT_AS probe · 96 MiB per-process address space refused generated " +
        width + "-bit XOR design · no JSON · no output-limit substitution");
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-production-memory-cap-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    const int width = 12_000_000;
    byte[] source = Encoding.UTF8.GetBytes("module production_memory_cap_probe(input [" + (width - 1) +
        ":0] a, b, output [" + (width - 1) + ":0] y); assign y = a ^ b; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner,
        2 * 1024 * 1024, YosysWslTestProbe.MemoryLimit, enforceGuestCgroup: true).RunAsync(runtime,
        "production-memory-cap-probe.sv", source, sourceSha, "production_memory_cap_probe",
        userApproved: true);
    ToolProcessResult? analysis = processRunner.Results.Count >= 4 ? processRunner.Results[^2] : null;
    string diagnostic = (analysis?.StdoutText ?? "") + "\n" + (analysis?.StderrText ?? "");
    bool memoryRefusal = diagnostic.Contains("Cannot allocate memory", StringComparison.OrdinalIgnoreCase) ||
        diagnostic.Contains("std::bad_alloc", StringComparison.OrdinalIgnoreCase) ||
        diagnostic.Contains("virtual memory exhausted", StringComparison.OrdinalIgnoreCase);
    bool stageRemoved = processRunner.Launches.Count == 5 &&
        !Directory.Exists(processRunner.Launches[3].WorkingDirectory);
    if (processRunner.Results.Count != 5 || result.Status != ToolRunStatus.Blocked || result.Json is not null ||
        analysis?.ExitCode == 0 || !memoryRefusal || !stageRemoved)
        throw new Exception("The production 2 GiB Yosys address-space boundary was not directly observed: " +
            "calls=" + processRunner.Results.Count + " · status=" + result.Status + " · exit=" +
            analysis?.ExitCode + " · stageRemoved=" + stageRemoved + " · " +
            diagnostic[..Math.Min(diagnostic.Length, 360)]);
    Console.WriteLine("PASS production product-host RLIMIT_AS stress · 2 GiB per-process ceiling refused generated " +
        width + "-bit XOR during elaboration/stat before JSON/output capture · stage removed · no JSON");
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-aggregate-memory-cap-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned WSL Yosys runtime pin.");
    const int width = 12_000_000;
    byte[] source = Encoding.UTF8.GetBytes("module aggregate_memory_cap_probe(input [" + (width - 1) +
        ":0] a, b, output [" + (width - 1) + ":0] y); assign y = a ^ b; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner,
        2 * 1024 * 1024, YosysWslTestProbe.MemoryLimit, enforceGuestCgroup: true,
        guestMemoryLimitBytes: 64L * 1024 * 1024).RunAsync(runtime,
        "aggregate-memory-cap-probe.sv", source, sourceSha, "aggregate_memory_cap_probe",
        userApproved: true);
    ToolProcessResult? analysis = processRunner.Results.Count >= 4 ? processRunner.Results[^2] : null;
    string cleanup = processRunner.Results.LastOrDefault()?.StdoutText ?? "";
    Match oomKilled = Regex.Match(cleanup, @"cgroup-oom-kill=(\d+)");
    bool stageRemoved = processRunner.Launches.Count == 5 &&
        !Directory.Exists(processRunner.Launches[3].WorkingDirectory);
    if (processRunner.Results.Count != 5 || result.Status != ToolRunStatus.Blocked || result.Json is not null ||
        analysis?.ExitCode == 0 || !oomKilled.Success || int.Parse(oomKilled.Groups[1].Value) < 1 || !stageRemoved)
        throw new Exception("The 64 MiB WSL aggregate memory cgroup did not kill/refuse the generated Yosys workload: " +
            "calls=" + processRunner.Results.Count + " · exit=" + analysis?.ExitCode +
            " · cleanup=" + cleanup + " · stageRemoved=" + stageRemoved + " · " + result.Message);
    Console.WriteLine("PASS product-host aggregate WSL memory boundary · generated 12M-bit XOR exceeded 64 MiB test cgroup · " +
        "memory.events oom_kill=" + oomKilled.Groups[1].Value + " · Blocked/no JSON · stage and group cleanup confirmed");
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-production-aggregate-memory-cap-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    const int width = 12_000_000;
    byte[] source = Encoding.UTF8.GetBytes("module production_aggregate_cap_probe(input [" + (width - 1) +
        ":0] a, b, output [" + (width - 1) + ":0] y); assign y = a ^ b; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    RecordingToolProcessRunner processRunner = new();
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner,
        2 * 1024 * 1024, YosysWslTestProbe.AggregateMemoryLimit, enforceGuestCgroup: true).RunAsync(runtime,
        "production-aggregate-memory-cap-probe.sv", source, sourceSha, "production_aggregate_cap_probe",
        userApproved: true);
    ToolProcessResult? analysis = processRunner.Results.Count >= 4 ? processRunner.Results[^2] : null;
    string cleanup = processRunner.Results.LastOrDefault()?.StdoutText ?? "";
    Match oomKilled = Regex.Match(cleanup, @"cgroup-oom-kill=(\d+)");
    string[] groupPaths = processRunner.Launches
        .Select(x => x.Arguments.LastOrDefault() ?? "")
        .Select(x => Regex.Match(x, @"group=(/sys/fs/cgroup/cw-studio-[0-9a-f]{32})"))
        .Where(x => x.Success).Select(x => x.Groups[1].Value)
        .Distinct(StringComparer.Ordinal).ToArray();
    bool groupRemoved = false;
    if (groupPaths.Length == 2)
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidOperationException("Windows system root is unavailable.");
        Dictionary<string, string> cleanupEnvironment = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot,
            ["PATH"] = Path.Combine(systemRoot, "System32")
        };
        ToolLaunchSpec verifyCleanup = new(Path.Combine(systemRoot, "System32", "wsl.exe"),
            Environment.CurrentDirectory,
            ["-d", "Ubuntu", "--user", "root", "--exec", "/usr/bin/dash", "-c",
                string.Join(" && ", groupPaths.Select(x => "test ! -e '" + x + "'"))],
            cleanupEnvironment, 1024, "", 0);
        ToolProcessResult cleanupVerification = await new BoundedProcessRunner().RunAsync(
            verifyCleanup, CancellationToken.None);
        groupRemoved = cleanupVerification.ExitCode == 0;
    }
    bool stageRemoved = processRunner.Launches.Count == 5 &&
        !Directory.Exists(processRunner.Launches[3].WorkingDirectory);
    if (processRunner.Results.Count != 5 || result.Status != ToolRunStatus.Blocked || result.Json is not null ||
        analysis?.ExitCode == 0 || !oomKilled.Success || int.Parse(oomKilled.Groups[1].Value) < 1 ||
        !groupRemoved || !stageRemoved)
        throw new Exception("The production 4 GiB aggregate cgroup did not kill/refuse four concurrent Yosys workloads: " +
            "calls=" + processRunner.Results.Count + " · exit=" + analysis?.ExitCode +
            " · analysis output=" + analysis?.StdoutText + " · analysis error=" + analysis?.StderrText +
            " · cleanup=" + cleanup + " · groupRemoved=" + groupRemoved +
            " · groupIds=" + groupPaths.Length +
            " · exits=" + string.Join(",", processRunner.Results.Select(x => x.ExitCode)) +
            " · cleanupScript=" + processRunner.Launches.ElementAtOrDefault(4)?.Arguments.LastOrDefault() +
            " · stageRemoved=" + stageRemoved + " · " + result.Message +
            " · command=" + string.Join(" | ", processRunner.Launches.ElementAtOrDefault(3)?.Arguments ?? []));
    Console.WriteLine("PASS production product-host aggregate WSL memory boundary · four concurrent Yosys 12M-bit elaborations " +
        "exceeded 4 GiB cgroup · memory.events oom_kill=" + oomKilled.Groups[1].Value +
        " · Blocked/no JSON · stage and group cleanup confirmed");
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-process-cap-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    RecordingToolProcessRunner processRunner = new();
    byte[] source = Encoding.UTF8.GetBytes("module process_cap_probe(input a, output y); assign y=a; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner,
        2 * 1024 * 1024, YosysWslTestProbe.ProcessCountLimit, enforceGuestCgroup: true).RunAsync(runtime,
        "process-cap-probe.sv", source, sourceSha, "process_cap_probe", userApproved: true);
    ToolProcessResult? analysis = processRunner.Results.Count >= 4 ? processRunner.Results[^2] : null;
    string output = analysis?.StdoutText ?? "";
    bool reportedLimit = Regex.IsMatch(output, @"(?m)^Max processes\s+64\s+64\s+processes\s*$");
    bool forkRefused = (analysis?.StderrText ?? "").Contains("Cannot fork", StringComparison.OrdinalIgnoreCase);
    string[] launches = processRunner.Launches.Select(x => string.Join(" ", x.Arguments)).ToArray();
    if (processRunner.Results.Count != 5 || analysis?.ExitCode == 0 || !reportedLimit || !forkRefused ||
        processRunner.Results[0].StdoutText.Trim() != "uid=65534 gid=65534 groups=65534 caps=0000000000000000" ||
        result.Status != ToolRunStatus.Blocked || result.Json is not null ||
        launches.Length != 5 || !launches[3].Contains("--nproc=64", StringComparison.Ordinal) ||
        !launches[3].Contains("process-count-probe.sh", StringComparison.Ordinal) ||
        !processRunner.Launches[0].Arguments.Contains("nobody") ||
        processRunner.Launches.Skip(1).Any(x => !x.Arguments.Contains("root")))
        throw new Exception("The bounded product-host RLIMIT_NPROC probe did not produce a valid observation: " +
            result.Status + " · exit=" + analysis?.ExitCode + " · " +
            (analysis?.StderrText ?? "") + output[..Math.Min(output.Length, 320)]);
    ToolLaunchSpec cleanupLaunch = new(executablePath: processRunner.Launches[1].ExecutablePath,
        workingDirectory: Environment.CurrentDirectory,
        arguments: ["-d", runtime.Distribution, "--user", "nobody", "--exec", "/usr/bin/pgrep", "-af",
            "process-count-child.sh"], environment: processRunner.Launches[1].Environment,
        maximumOutputBytesPerStream: 1024 * 1024, executableSha256: "", maximumInputBytes: 0);
    ToolProcessResult cleanupCheck = await new BoundedProcessRunner().RunAsync(cleanupLaunch,
        CancellationToken.None);
    if (cleanupCheck.ExitCode != 1 || cleanupCheck.StandardOutput.Length != 0 || cleanupCheck.StandardError.Length != 0)
        throw new Exception("The product-host PID namespace left a process-count probe child after fork refusal: " +
            cleanupCheck.ExitCode + " · " + cleanupCheck.StdoutText + cleanupCheck.StderrText);
    Console.WriteLine("PASS bounded product-host RLIMIT_NPROC probe · soft/hard limit 64 · fork refused at ceiling · " +
        "PID namespace cleanup left no child · " + output.Replace("\n", " · ", StringComparison.Ordinal).Trim() +
        " · no JSON");
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-missing-isolation-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    DirectoryInfo emptyRuntime = Directory.CreateTempSubdirectory("cw-yosys-missing-isolation-");
    try
    {
        YosysWslRuntimeProfile unavailable = runtime with { RuntimeDirectory = emptyRuntime.FullName };
        NoLaunchProbeRunner processRunner = new();
        byte[] source = Encoding.UTF8.GetBytes("module isolation_probe(input a, output y); assign y=a; endmodule\n");
        string sourceSha = Convert.ToHexString(SHA256.HashData(source));
        YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner).RunAsync(
            unavailable, "isolation_probe.sv", source, sourceSha, "isolation_probe", userApproved: true);
        if (result.Status != ToolRunStatus.Blocked || result.Json is not null || processRunner.InvocationCount != 0)
            throw new Exception("WSL Yosys did not fail closed before process launch without the pinned sandbox runtime.");
        Console.WriteLine("PASS missing pinned WSL/bubblewrap runtime · Blocked before any process launch");
    }
    finally
    {
        try { Directory.Delete(emptyRuntime.FullName, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    return;
}
if (args.Length == 2 && args[0] == "--yosys-wsl-inflight-cancel-probe")
{
    ExternalToolProfile probeProfile = await ExternalToolProfileReader.ReadAsync(args[1]);
    YosysWslRuntimeProfile runtime = probeProfile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no WSL Yosys runtime pin.");
    using CancellationTokenSource cancellation = new();
    int processStarts = 0;
    bool stagedWriteRefused = false;
    bool stagedRenameRefused = false;
    bool stagedDirectorySubstitutionRefused = false;
    bool runtimeWriteRefused = false;
    bool runtimeRenameRefused = false;
    bool runtimeDirectorySubstitutionRefused = false;
    BoundedProcessRunner processRunner = new(launch =>
    {
        if (Interlocked.Increment(ref processStarts) == 4)
        {
            string stagedInput = Path.Combine(launch.WorkingDirectory, "stage", "input.sv");
            try
            {
                using FileStream replacement = new(stagedInput, FileMode.Open, FileAccess.Write, FileShare.None);
            }
            catch (IOException) { stagedWriteRefused = true; }
            try { File.Move(stagedInput, stagedInput + ".substitute"); }
            catch (IOException) { stagedRenameRefused = true; }
            string stagedDirectory = Path.GetDirectoryName(stagedInput)!;
            string displacedDirectory = stagedDirectory + ".substitute";
            bool stageDirectoryMoveSucceeded = false;
            try
            {
                Directory.Move(stagedDirectory, displacedDirectory);
                stageDirectoryMoveSucceeded = true;
                Directory.CreateDirectory(stagedDirectory);
                File.WriteAllText(Path.Combine(stagedDirectory, "input.sv"),
                    "module cancel_probe(input a,b, output y); assign y=a^b; endmodule\n");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            stagedDirectorySubstitutionRefused = !stageDirectoryMoveSucceeded;
            string stagedRuntime = Path.Combine(launch.WorkingDirectory, "runtime", "usr", "bin", "yosys");
            try
            {
                using FileStream replacement = new(stagedRuntime, FileMode.Open, FileAccess.Write, FileShare.None);
            }
            catch (IOException) { runtimeWriteRefused = true; }
            catch (UnauthorizedAccessException) { runtimeWriteRefused = true; }
            try { File.Move(stagedRuntime, stagedRuntime + ".substitute"); }
            catch (IOException) { runtimeRenameRefused = true; }
            catch (UnauthorizedAccessException) { runtimeRenameRefused = true; }
            string runtimeDirectory = Path.Combine(launch.WorkingDirectory, "runtime");
            try { Directory.Move(runtimeDirectory, runtimeDirectory + ".substitute"); }
            catch (IOException) { runtimeDirectorySubstitutionRefused = true; }
            catch (UnauthorizedAccessException) { runtimeDirectorySubstitutionRefused = true; }
            cancellation.CancelAfter(TimeSpan.FromMilliseconds(1500));
        }
    });
    const int width = 100000;
    byte[] source = Encoding.UTF8.GetBytes("module cancel_probe(input [" + (width - 1) +
        ":0] a, b, output [" + (width - 1) +
        ":0] y); genvar i; generate for(i=0; i<" + width +
        "; i=i+1) begin assign y[i] = a[i] ^ b[i]; end endgenerate endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(source));
    YosysWslStructuralResult result = await new YosysWslStructuralRun(processRunner,
        2 * 1024 * 1024, YosysWslTestProbe.None, enforceGuestCgroup: true).RunAsync(
        runtime, "cancel-probe.sv", source, sourceSha, "cancel_probe", userApproved: true,
        cancellation.Token);
    if (processStarts < 5 || result.Status != ToolRunStatus.Cancelled || result.Json is not null ||
        !stagedWriteRefused || !stagedRenameRefused || !stagedDirectorySubstitutionRefused ||
        !runtimeWriteRefused || !runtimeRenameRefused || !runtimeDirectorySubstitutionRefused)
        throw new Exception("In-flight cancellation did not stop the active WSL Yosys action: starts=" +
            processStarts + " · status=" + result.Status + " · write refused=" + stagedWriteRefused +
            " · rename refused=" + stagedRenameRefused + " · directory substitution refused=" +
            stagedDirectorySubstitutionRefused + " · runtime write/rename/directory refused=" +
            runtimeWriteRefused + "/" + runtimeRenameRefused + "/" + runtimeDirectorySubstitutionRefused +
            " · " + result.Message);
    Console.WriteLine("PASS in-flight cancellation after cgroup-supervised WSL Yosys invocation start · " +
        processStarts + " launcher/cleanup processes observed · staged input and pinned runtime write/file rename/directory substitution refused · " +
        "root cgroup cleanup confirmed · no JSON returned");
    return;
}

int assertions = 0;
void Check(bool value, string caseName)
{
    assertions++;
    if (!value) throw new Exception("FAIL: " + caseName);
    Console.WriteLine("PASS: " + caseName);
}
void Reject(Action action, string name)
{
    try { action(); }
    catch (ArgumentException) { Check(true, name); return; }
    catch (UnauthorizedAccessException) { Check(true, name); return; }
    Check(false, name);
}

if (args.Length == 2 && args[0] == "--validate-profile")
{
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    foreach (ExternalToolProfileEntry pin in loaded.Tools)
    {
        DeclaredExecutableObservation executable = await DeclaredExecutableInspector.InspectPinnedAsync(
            pin.ExecutablePath, pin.ExecutableSha256);
        Check(executable.WindowsX64Pe,
            $"configured {pin.Id} executable matches its SHA-256 pin and is native x64 PE");
    }
    Console.WriteLine("Pinned executable bytes: " + loaded.Tools.Count + " profile entries matched · no executable launched.");
    ExternalToolProfileEntry? nextpnrPin = loaded.Tools.SingleOrDefault(x => x.Id == "nextpnr-ice40");
    if (nextpnrPin is not null)
    {
        NextpnrIce40TargetDataProfile targetData = loaded.NextpnrIce40TargetData ??
            throw new InvalidDataException("nextpnr-ice40 candidate HX8K data pins are missing.");
        NextpnrIce40TargetDataSnapshot capturedTargetData = await NextpnrIce40TargetDataSnapshot.CaptureAsync(
            nextpnrPin.ExecutablePath);
        Check(capturedTargetData.Matches(targetData),
            "configured nextpnr-ice40 HX8K chip database/timing pins match their current files");
        Console.WriteLine("HX8K candidate data identity: " + capturedTargetData.IdentitySha256 + " · no EDA executable launched.");
        NextpnrIce40RuntimeProfile runtimeProfile = loaded.NextpnrIce40Runtime ??
            throw new InvalidDataException("nextpnr-ice40 bounded runtime inventory pins are missing.");
        NextpnrIce40RuntimeSnapshot capturedRuntime = await NextpnrIce40RuntimeSnapshot.CaptureAsync(
            nextpnrPin.ExecutablePath);
        Check(capturedRuntime.Matches(runtimeProfile),
            "configured nextpnr-ice40 runtime inventory pins match the executable, DLL dependencies, and Qt plugin tree");
        Console.WriteLine("Bounded runtime inventory identity: " + capturedRuntime.IdentitySha256 + " · " +
            capturedRuntime.FileSha256.Count + " files · no EDA executable launched.");
        using (CancellationTokenSource midSnapshotCancellation = new())
        {
            Task<NextpnrIce40RuntimeSnapshot> pendingCapture = NextpnrIce40RuntimeSnapshot.CaptureAsync(
                nextpnrPin.ExecutablePath, midSnapshotCancellation.Token);
            midSnapshotCancellation.CancelAfter(TimeSpan.FromMilliseconds(10));
            bool cancelledDuringCapture = false;
            try { _ = await pendingCapture; }
            catch (OperationCanceledException) when (midSnapshotCancellation.IsCancellationRequested)
            { cancelledDuringCapture = true; }
            Check(cancelledDuringCapture,
                "nextpnr bounded channel snapshot honors cancellation while walking and hashing the pinned runtime");
        }
    }
    var veribleTool = loaded.Tools.Single(x => x.Id == "verible");
    var veribleFormatTool = loaded.Tools.Single(x => x.Id == "verible-format");
    var veribleObservation = await DeclaredExecutableInspector.InspectPinnedAsync(
        veribleTool.ExecutablePath, veribleTool.ExecutableSha256);
    var veribleFormatObservation = await DeclaredExecutableInspector.InspectPinnedAsync(
        veribleFormatTool.ExecutablePath, veribleFormatTool.ExecutableSha256);
    Check(veribleObservation.WindowsX64Pe && veribleFormatObservation.WindowsX64Pe &&
          Path.GetFileName(veribleTool.ExecutablePath).Equals("verible-verilog-lint.exe", StringComparison.OrdinalIgnoreCase) &&
          Path.GetFileName(veribleFormatTool.ExecutablePath).Equals("verible-verilog-format.exe", StringComparison.OrdinalIgnoreCase) &&
          string.Equals(Path.GetDirectoryName(veribleTool.ExecutablePath), Path.GetDirectoryName(veribleFormatTool.ExecutablePath), StringComparison.OrdinalIgnoreCase) &&
          veribleTool.Version == veribleFormatTool.Version,
        "configured Verible lint and formatter pins are current native x64 siblings with one version pin");
    Console.WriteLine("Verible version pin: " + veribleTool.Version + " · formatter SHA-256: " +
        veribleFormatObservation.Sha256 + " · no executable launched.");
    var gtkTool = loaded.Tools.Single(x => x.Id == "gtkwave");
    var gtkRuntime = loaded.GtkWaveRuntime ?? throw new InvalidDataException("GTKWave runtime profile missing.");
    var captured = await GtkWaveRuntimeSnapshot.CaptureAsync(gtkTool.ExecutablePath, gtkRuntime.LibraryDirectory);
    Check(captured.FileSha256.Count == gtkRuntime.FileSha256.Count &&
          captured.FileSha256.All(x => gtkRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
              string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
          string.Equals(captured.IdentitySha256, gtkRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase),
        "configured GTKWave EXE and runtime DLL pins match current local files");
    var yosysTool = loaded.Tools.Single(x => x.Id == "oss-cad-suite");
    var yosysRuntime = loaded.YosysRuntime ?? throw new InvalidDataException("Yosys runtime profile missing.");
    var capturedYosys = await YosysWindowsInstallation.CaptureAsync(yosysTool.ExecutablePath, yosysRuntime.LibraryDirectory);
    Check(capturedYosys.FileSha256.Count == yosysRuntime.FileSha256.Count &&
          capturedYosys.FileSha256.All(x => yosysRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
              string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
          string.Equals(capturedYosys.IdentitySha256, yosysRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase),
        "configured Yosys EXE and eight fixed dependency pins match current local files");
    Check(yosysRuntime.ExpectedVersion == "0.70+368",
        "configured Yosys expected version is loaded from the startup profile");
    var circtTool = loaded.Tools.Single(x => x.Id == "circt");
    var circtRuntime = loaded.CirctRuntime ?? throw new InvalidDataException("CIRCT runtime profile missing.");
    var capturedCirct = await CirctRuntimeSnapshot.CaptureAsync(circtTool.ExecutablePath, circtRuntime.LibraryDirectory);
    Check(capturedCirct.FileSha256.Count == circtRuntime.FileSha256.Count &&
          capturedCirct.FileSha256.All(x => circtRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
              string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
          string.Equals(capturedCirct.IdentitySha256, circtRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase),
        "configured CIRCT executable and direct DLL identity match current local files");
    var firtoolTool = loaded.Tools.SingleOrDefault(x => x.Id == "circt-firtool");
    if (firtoolTool is not null)
    {
        var firtoolRuntime = loaded.CirctFirtoolRuntime ??
            throw new InvalidDataException("Separate CIRCT firtool runtime profile missing.");
        var capturedFirtool = await CirctFirtoolRuntimeSnapshot.CaptureAsync(
            firtoolTool.ExecutablePath, firtoolRuntime.LibraryDirectory);
        Check(firtoolTool.Version == CirctFirtoolVersionProbe.ExpectedRelease &&
              Path.GetFileName(firtoolTool.ExecutablePath).Equals("firtool.exe", StringComparison.OrdinalIgnoreCase) &&
              capturedFirtool.FileSha256.Count == firtoolRuntime.FileSha256.Count &&
              capturedFirtool.FileSha256.All(x => firtoolRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
                  string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
              string.Equals(capturedFirtool.IdentitySha256, firtoolRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase),
            "configured firtool identity is separate, exact-version pinned and matches its direct DLL snapshot");
        Console.WriteLine("CIRCT firtool runtime identity: " + capturedFirtool.IdentitySha256 + " · no executable launched.");
        var firtoolHost = ExternalToolHostSession.Create(loaded,
            Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        Check(firtoolHost.Registry.TryGet(CirctFirtoolVersionProbe.ProviderId, out var registeredFirtool) &&
              registeredFirtool.VersionPin == CirctFirtoolVersionProbe.ExpectedRelease &&
              registeredFirtool.Actions.Count == 1 &&
              registeredFirtool.Actions["version"].ExactArguments.SequenceEqual(["--version"]),
            "validated local profile registers only the separate fixed --version firtool action without launching it");
    }
    var iverilogTool = loaded.Tools.SingleOrDefault(x => x.Id == "iverilog");
    if (iverilogTool is not null)
    {
        var iverilogRuntime = loaded.IverilogRuntime ??
            throw new InvalidDataException("Icarus profile pin is missing its package support-tree map.");
        var capturedIverilog = await IverilogRuntimeSnapshot.CaptureAsync(iverilogTool.ExecutablePath);
        Check(iverilogTool.Version == "2026-11-10" &&
              Path.GetFileName(iverilogTool.ExecutablePath).Equals("iverilog.exe", StringComparison.OrdinalIgnoreCase) &&
              SafeToolPaths.Equal(iverilogRuntime.SuiteRoot,
                  Directory.GetParent(Path.GetDirectoryName(iverilogTool.ExecutablePath)!)!.FullName) &&
              capturedIverilog.FileSha256.Count == iverilogRuntime.FileSha256.Count &&
              capturedIverilog.FileSha256.TryGetValue("bin/iverilog.exe", out string? iverilogExeSha256) &&
              string.Equals(iverilogExeSha256, iverilogTool.ExecutableSha256, StringComparison.OrdinalIgnoreCase) &&
              capturedIverilog.FileSha256.All(x => iverilogRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
                  string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
              string.Equals(capturedIverilog.IdentitySha256, iverilogRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
              iverilogRuntime.ExpectedVersion == IverilogVersionProbe.CandidateVersion,
            "configured Icarus package pin and support-tree map match current local files");
        var iverilogHost = ExternalToolHostSession.Create(loaded,
            Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        Check(iverilogHost.Registry.TryGet(IverilogVersionProbe.ProviderId, out var registeredIverilog) &&
              registeredIverilog.Actions.Count == 2 &&
              registeredIverilog.Actions["version"].ExactArguments.SequenceEqual(["-V"]) &&
              registeredIverilog.Actions[IverilogSyntaxCheck.CompileAction.Id].ExactArguments
                  .SequenceEqual(["-g2012", "-tnull", "input.sv"]),
            "validated Icarus profile registers fixed version and compile-only actions without launching either");
        Console.WriteLine("Icarus support-tree identity: " + capturedIverilog.IdentitySha256 +
            " · " + capturedIverilog.FileSha256.Count + " pinned files · no executable launched.");
    }
    var vvpTool = loaded.Tools.SingleOrDefault(x => x.Id == "vvp");
    if (vvpTool is not null)
    {
        var vvpRuntime = loaded.VvpRuntime ??
            throw new InvalidDataException("vvp profile pin is missing its runtime dependency map.");
        var capturedVvp = await VvpRuntimeSnapshot.CaptureAsync(
            vvpTool.ExecutablePath, vvpRuntime.LibraryDirectory);
        Check(vvpTool.Version == "2026-11-10" &&
              Path.GetFileName(vvpTool.ExecutablePath).Equals("vvp.exe", StringComparison.OrdinalIgnoreCase) &&
              SafeToolPaths.Equal(vvpRuntime.BinDirectory, Path.GetDirectoryName(vvpTool.ExecutablePath)!) &&
              capturedVvp.FileSha256.Count == vvpRuntime.FileSha256.Count &&
              capturedVvp.FileSha256.TryGetValue("bin/vvp.exe", out string? vvpExeSha256) &&
              string.Equals(vvpExeSha256, vvpTool.ExecutableSha256, StringComparison.OrdinalIgnoreCase) &&
              capturedVvp.FileSha256.All(x => vvpRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
                  string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
              string.Equals(capturedVvp.IdentitySha256, vvpRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
              vvpRuntime.ExpectedVersion == VvpVersionProbe.CandidateVersion,
            "configured vvp pin and fixed runtime DLL map match current local files");
        var configuredVvpHost = ExternalToolHostSession.Create(loaded,
            Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        Check(configuredVvpHost.Registry.TryGet(VvpVersionProbe.ProviderId, out var registeredVvp) &&
              registeredVvp.Actions.Count == 1 &&
              registeredVvp.Actions["version"].ExactArguments.SequenceEqual(["-V"]),
            "validated vvp profile registers only fixed -V without launching it");
        Console.WriteLine("vvp runtime identity: " + capturedVvp.IdentitySha256 +
            " · " + capturedVvp.FileSha256.Count + " pinned files · no executable launched.");
    }
    var verilatorTool = loaded.Tools.SingleOrDefault(x => x.Id == "verilator");
    if (verilatorTool is not null)
    {
        var verilatorRuntime = loaded.VerilatorRuntime ??
            throw new InvalidDataException("Verilator profile pin is missing its direct suite runtime map.");
        var capturedVerilator = await VerilatorRuntimeSnapshot.CaptureAsync(verilatorTool.ExecutablePath);
        Check(verilatorTool.Version == "2026-11-10" &&
              Path.GetFileName(verilatorTool.ExecutablePath).Equals("verilator_bin.exe", StringComparison.OrdinalIgnoreCase) &&
              SafeToolPaths.Equal(verilatorRuntime.BinDirectory, capturedVerilator.BinDirectory) &&
              SafeToolPaths.Equal(verilatorRuntime.LibraryDirectory, capturedVerilator.LibraryDirectory) &&
              capturedVerilator.FileSha256.Count == verilatorRuntime.FileSha256.Count &&
              capturedVerilator.FileSha256.All(x => verilatorRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
                  string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
              string.Equals(capturedVerilator.IdentitySha256, verilatorRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase) &&
              verilatorRuntime.ExpectedVersion == VerilatorVersionProbe.CandidateVersion,
            "configured Verilator package pin and direct suite DLL map match current local files");
        var verilatorHost = ExternalToolHostSession.Create(loaded,
            Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
        Check(verilatorHost.Registry.TryGet(VerilatorVersionProbe.ProviderId, out var registeredVerilator) &&
              registeredVerilator.Actions.Count == 1 &&
              registeredVerilator.Actions["version"].ExactArguments.SequenceEqual(["--version"]),
            "validated Verilator profile registers only fixed --version without launching it");
        System.Diagnostics.Stopwatch toolCenterTimer = System.Diagnostics.Stopwatch.StartNew();
        var toolCenter = await ExternalToolStartupSettingsLoader.LoadForToolCenterAsync(
            Path.GetDirectoryName(loaded.InstallationReportPath), args[1]);
        toolCenterTimer.Stop();
        Check(!toolCenter.NeedsSetup && toolCenter.Problem is null &&
              toolCenter.NextpnrRuntimeInventoryDeferred &&
              toolCenter.Profile?.Tools.Any(x => x.Id == "nextpnr-ice40") == true,
            "Tool Center profile load defers only nextpnr's large runtime inventory and keeps the configured pin uninspected");
        Console.WriteLine($"Tool Center profile load: {loaded.Tools.Count} configured tools · {toolCenterTimer.Elapsed.TotalMilliseconds:F1} ms · nextpnr runtime will be fully revalidated before its fixed action · no executable launched.");
        System.Diagnostics.Stopwatch startupTimer = System.Diagnostics.Stopwatch.StartNew();
        var startup = await ExternalToolStartupSettingsLoader.LoadAsync(
            Path.GetDirectoryName(loaded.InstallationReportPath), args[1]);
        startupTimer.Stop();
        Check(!startup.NeedsSetup && startup.Problem is null && !startup.NextpnrRuntimeInventoryDeferred,
            "full startup/diagnostic validation still captures the complete nextpnr runtime inventory without launching tools");
        Console.WriteLine($"Profile startup validation: {loaded.Tools.Count} configured tools · {startupTimer.Elapsed.TotalMilliseconds:F1} ms · no executable launched.");
        Console.WriteLine("Verilator direct DLL identity: " + capturedVerilator.IdentitySha256 +
            " · " + capturedVerilator.FileSha256.Count + " pinned files · no executable launched.");
    }
    Console.WriteLine("GTKWave version pin: " + gtkTool.Version + " · no executable launched.");
    Console.WriteLine("CIRCT runtime identity: " + capturedCirct.IdentitySha256 + " · no executable launched.");
    return;
}
if (args.Length == 2 && args[0] == "--probe-circt")
{
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    CirctVersionProbeReceipt probe = await new CirctVersionProbe(session).RunAsync(userApproved: true);
    Console.WriteLine(probe.Diagnostic);
    Console.WriteLine(probe.CapturedOutput);
    if (!probe.MatchesExpected) throw new InvalidDataException("CIRCT version probe did not match the profile pin.");
    return;
}
if (args.Length == 2 && args[0] == "--probe-circt-firtool")
{
    // This opt-in CLI mode is a user action. It exposes only the fixed, bounded
    // version inspection and reports the result as unqualified metadata.
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    CirctFirtoolVersionProbeReceipt probe = await new CirctFirtoolVersionProbe(session)
        .RunAsync(userApproved: true);
    Console.WriteLine(probe.Diagnostic);
    Console.WriteLine("UNQUALIFIED · fixed firtool --version only; no source or project action.");
    Console.WriteLine(probe.CapturedOutput);
    if (!probe.MatchesExpected) throw new InvalidDataException("CIRCT firtool version probe did not match the profile pin.");
    return;
}
if (args.Length == 2 && args[0] == "--probe-yosys")
{
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    YosysVersionProbeReceipt probe = await new YosysVersionProbe(session).RunAsync(userApproved: true);
    Console.WriteLine(probe.Diagnostic);
    Console.WriteLine(probe.CapturedOutput);
    if (!probe.MatchesExpected) throw new InvalidDataException("Yosys version probe did not match the profile pin.");
    return;
}
if (args.Length == 2 && args[0] == "--probe-vvp")
{
    // Opt-in fixed version action only. This never compiles or runs a simulation.
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    VvpVersionProbeReceipt probe = await new VvpVersionProbe(session).RunAsync(userApproved: true);
    Console.WriteLine(probe.Diagnostic);
    Console.WriteLine("UNQUALIFIED · fixed vvp -V only; Icarus compilation/simulation not invoked.");
    Console.WriteLine(probe.CapturedOutput);
    if (!probe.MatchesExpected) throw new InvalidDataException("vvp version probe did not match the profile pin.");
    return;
}
if (args.Length == 2 && args[0] == "--probe-slang-version")
{
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    SlangVersionProbeReceipt probe = await new SlangVersionProbe(session).RunAsync(userApproved: true);
    Console.WriteLine(probe.Diagnostic);
    Console.WriteLine(probe.CapturedOutput);
    if (!probe.MatchesExpected) throw new InvalidDataException("Slang version probe did not match the profile pin.");
    return;
}
if (args.Length == 3 && args[0] == "--probe-verible")
{
    if (args[2] is not ("verible" or "verible-format"))
        throw new ArgumentException("Choose exactly 'verible' or 'verible-format'.");
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    VeribleVersionProbeReceipt probe = await new VeribleVersionProbe(session)
        .RunAsync(args[2], userApproved: true);
    Console.WriteLine(probe.Diagnostic);
    Console.WriteLine(probe.CapturedOutput);
    if (!probe.MatchesExpected)
        throw new InvalidDataException("Verible version did not match its profile pin.");
    return;
}
if (args.Length == 2 && args[0] == "--run-verible-adapters")
{
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var lintTool = loaded.Tools.Single(x => x.Id == "verible");
    var formatTool = loaded.Tools.Single(x => x.Id == "verible-format");
    var session = ExternalToolHostSession.Create(loaded,
        Path.TrimEndingDirectorySeparator(Path.GetTempPath()));
    var sourceDirectory = Directory.CreateTempSubdirectory("cw-verible-host-smoke-");
    var sourcePath = Path.Combine(sourceDirectory.FullName, "host-bridge-smoke.sv");
    const string sourceText = "module host_bridge_smoke(input logic a, output logic y);assign y=~a;endmodule\n";
    try
    {
        await File.WriteAllTextAsync(sourcePath, sourceText, new UTF8Encoding(false));
        var lint = VeribleLint.CreateForHostSession(session);
        var lintDenied = await lint.RunAsync(new VeriblePin(lintTool.ExecutablePath,
            lintTool.Version, lintTool.ExecutableSha256), sourcePath, userApproved: false);
        Check(lintDenied.Status == ToolRunStatus.Blocked,
            "shared Verible lint adapter refuses without explicit approval");
        var lintResult = await lint.RunAsync(new VeriblePin(lintTool.ExecutablePath,
            lintTool.Version, lintTool.ExecutableSha256), sourcePath, userApproved: true);
        Check(lintResult.Status == ToolRunStatus.CompletedUnqualified && lintResult.SourceSha256 is not null,
            "pinned Verible lint completes on an immutable staged source via the shared bridge");

        var formatter = VeribleFormat.CreateForHostSession(session);
        var formatDenied = await formatter.RunAsync(new VeriblePin(formatTool.ExecutablePath,
            formatTool.Version, formatTool.ExecutableSha256), sourcePath, userApproved: false);
        Check(formatDenied.Status == ToolRunStatus.Blocked,
            "shared Verible formatter refuses without explicit approval");
        var formatResult = await formatter.RunAsync(new VeriblePin(formatTool.ExecutablePath,
            formatTool.Version, formatTool.ExecutableSha256), sourcePath, userApproved: true);
        Check(formatResult.Status == ToolRunStatus.CompletedUnqualified && formatResult.Preview is not null &&
              formatResult.Preview.Contains("module host_bridge_smoke", StringComparison.Ordinal) &&
              await File.ReadAllTextAsync(sourcePath) == sourceText,
            "pinned Verible formatter returns a preview and leaves the selected source unchanged");
        Console.WriteLine("Pinned Verible lint/formatter used their fixed AppContainer actions through the shared host registry/bridge; outputs remain UNQUALIFIED.");
    }
    finally
    {
        if (File.Exists(sourcePath)) File.Delete(sourcePath);
        sourceDirectory.Delete();
    }
    return;
}
if (args.Length == 2 && args[0] == "--validate-circt-runtime")
{
    var loaded = await ExternalToolProfileReader.ReadAsync(args[1]);
    var circtTool = loaded.Tools.Single(x => x.Id == "circt");
    var circtRuntime = loaded.CirctRuntime ?? throw new InvalidDataException("CIRCT runtime profile missing.");
    var captured = await CirctRuntimeSnapshot.CaptureAsync(circtTool.ExecutablePath, circtRuntime.LibraryDirectory);
    Check(captured.FileSha256.Count == circtRuntime.FileSha256.Count &&
          captured.FileSha256.All(x => circtRuntime.FileSha256.TryGetValue(x.Key, out var pin) &&
              string.Equals(pin, x.Value, StringComparison.OrdinalIgnoreCase)) &&
          string.Equals(captured.IdentitySha256, circtRuntime.IdentitySha256, StringComparison.OrdinalIgnoreCase),
        "configured CIRCT executable and direct DLL identity match current local files");
    Console.WriteLine("CIRCT identity: " + captured.IdentitySha256 + " · files: " + captured.FileSha256.Count + " · no executable launched.");
    return;
}
if (args.Length == 1 && args[0] == "--validate-startup")
{
    string inspectionRoot = Path.Combine(Path.GetTempPath(), "cw-startup-inspection-" + Guid.NewGuid().ToString("N"));
    string inspectionProfile = Path.Combine(inspectionRoot, "external-tools.local.json");
    var missingFirstRun = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
        inspectionRoot, inspectionProfile);
    Check(missingFirstRun.NeedsSetup && !missingFirstRun.CreatedProfile && missingFirstRun.Profile is null &&
          missingFirstRun.Problem is not null && !Directory.Exists(inspectionRoot),
        "passive startup validation reports an absent profile without recovery or scaffold creation");
    var startup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync();
    if (startup.Problem is not null || startup.DownloadReportProblem is not null || startup.NeedsSetup)
        Console.WriteLine($"Startup diagnostics: setup={startup.NeedsSetup}; profileProblem={startup.Problem}; downloadProblem={startup.DownloadReportProblem}; report={startup.ReportPath}; download={startup.DownloadReportPath}");
    Check(startup.Profile?.GtkWaveRuntime is not null && startup.Profile.YosysRuntime?.ExpectedVersion == "0.70+368" &&
          startup.Profile.CirctRuntime is not null &&
          startup.Profile.VerilatorRuntime is not null &&
          startup.Profile.IverilogRuntime?.ExpectedVersion == IverilogVersionProbe.CandidateVersion &&
          startup.Profile.VvpRuntime?.ExpectedVersion == VvpVersionProbe.CandidateVersion &&
          startup.Profile.Tools.Any(x => x.Id == "gtkwave") &&
          startup.Profile.Tools.Any(x => x.Id == "verilator") &&
          startup.Profile.Tools.Any(x => x.Id == "iverilog") &&
          startup.Profile.Tools.Any(x => x.Id == "vvp") &&
          startup.Profile.ExecutionLimits?.Count == 11 &&
          startup.Profile.ExecutionLimits["nextpnr-ice40"] is { MaximumDurationMilliseconds: 15_000,
              MaximumOutputBytesPerStream: 16 * 1024, MaximumInputBytes: 1_024,
              MaximumArtifactBytes: 1 * 1024 * 1024 } &&
          startup.Declarations.Count > 0 && startup.Problem is null && !startup.NeedsSetup &&
          startup.DownloadReportPath.Length > 0 && startup.DownloadedArtifacts.Count > 0 &&
          startup.DownloadReportState == ExternalDownloadReportState.Loaded,
        "current startup discovery loads GTKWave/Yosys/CIRCT/Icarus/vvp/Verilator pins, install declarations and download metadata");
    Console.WriteLine("Profile: " + startup.ProfilePath + " · declarations: " + startup.Declarations.Count +
        " · downloaded artifact records: " + startup.DownloadedArtifacts.Count +
        " · no recovery, profile creation or EDA executable launch.");
    return;
}

// BASE: run both synthetic request-bound and boundary suites in the default full smoke.
if (args.Length == 0)
{
    RunRequestBoundPolicySmoke();
    BaseRunPolicyBoundaryMatrix.Run();
}

await PipeLifecycleSmoke.RunAsync();
assertions += await IverilogRuntimeSmoke.RunAsync();
assertions += ExternalToolExampleSmoke.Run();
assertions += await PinnedRuntimeLeaseSmoke.RunAsync();
using var fixture = new ToolFixture();
string nextpnrPackage = Path.Combine(fixture.Root, "nextpnr-fixture");
string nextpnrBin = Directory.CreateDirectory(Path.Combine(nextpnrPackage, "bin")).FullName;
string nextpnrLib = Directory.CreateDirectory(Path.Combine(nextpnrPackage, "lib")).FullName;
string nextpnrPython = Directory.CreateDirectory(Path.Combine(nextpnrLib, "python3.11", "encodings")).Parent!.FullName;
await File.WriteAllTextAsync(Path.Combine(nextpnrPython, "encodings", "fixture.pyc"), "python runtime fixture; never executed");
await File.WriteAllTextAsync(Path.Combine(nextpnrPython, "site.py"), "python runtime fixture; never executed");
string nextpnrIcebox = Directory.CreateDirectory(Path.Combine(nextpnrPackage, "share", "icebox")).FullName;
string nextpnrExecutable = Path.Combine(nextpnrBin, "nextpnr-ice40.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Smoke process path unavailable."),
    nextpnrExecutable, overwrite: true); // Valid PE bytes for the executor hash preflight; the stub runner never executes them.
foreach (string runtimeKey in NextpnrIce40RuntimeSnapshot.RequiredFileKeys.Where(x => x.StartsWith("lib/", StringComparison.Ordinal)))
{
    string runtimeFile = Path.Combine(nextpnrPackage,
        runtimeKey.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(runtimeFile)!);
    await File.WriteAllTextAsync(runtimeFile, "passive runtime fixture; never executed");
}
NextpnrIce40RuntimeSnapshot nextpnrRuntimeSnapshot = await NextpnrIce40RuntimeSnapshot.CaptureAsync(nextpnrExecutable);
NextpnrIce40RuntimeProfile nextpnrRuntimeProfile = new(nextpnrRuntimeSnapshot.SuiteRoot,
    nextpnrRuntimeSnapshot.FileSha256, nextpnrRuntimeSnapshot.IdentitySha256,
    nextpnrRuntimeSnapshot.Python.LibraryDirectory, nextpnrRuntimeSnapshot.Python.IdentitySha256,
    nextpnrRuntimeSnapshot.Python.FileCount, nextpnrRuntimeSnapshot.Python.TotalBytes);
Check(nextpnrRuntimeSnapshot.FileSha256.Count == 50 && nextpnrRuntimeSnapshot.Matches(nextpnrRuntimeProfile),
    "nextpnr runtime snapshot binds the exact bounded DLL and Qt plugin inventory without executing it");
Dictionary<string, string> malformedNextpnrRuntimePins = nextpnrRuntimeSnapshot.FileSha256
    .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
malformedNextpnrRuntimePins["lib/Qt6Core.dll"] = "not-a-sha256";
NextpnrIce40RuntimeProfile malformedNextpnrRuntimeProfile = new(nextpnrRuntimeSnapshot.SuiteRoot,
    malformedNextpnrRuntimePins, nextpnrRuntimeSnapshot.IdentitySha256,
    nextpnrRuntimeSnapshot.Python.LibraryDirectory, nextpnrRuntimeSnapshot.Python.IdentitySha256,
    nextpnrRuntimeSnapshot.Python.FileCount, nextpnrRuntimeSnapshot.Python.TotalBytes);
Check(!nextpnrRuntimeSnapshot.Matches(malformedNextpnrRuntimeProfile),
    "nextpnr runtime snapshot refuses malformed public runtime pins without throwing");
NextpnrIce40RuntimeProfile inconsistentNextpnrRuntimeProfile = new(nextpnrRuntimeSnapshot.SuiteRoot,
    nextpnrRuntimeSnapshot.FileSha256, new string('0', 64),
    nextpnrRuntimeSnapshot.Python.LibraryDirectory, nextpnrRuntimeSnapshot.Python.IdentitySha256,
    nextpnrRuntimeSnapshot.Python.FileCount, nextpnrRuntimeSnapshot.Python.TotalBytes);
Check(!nextpnrRuntimeSnapshot.Matches(inconsistentNextpnrRuntimeProfile),
    "nextpnr runtime snapshot refuses pins whose package identity is inconsistent");
var fixtureNextpnrPin = new ExternalToolProfileEntry("nextpnr-ice40", "fixture-package",
    nextpnrExecutable, nextpnrRuntimeSnapshot.FileSha256["bin/nextpnr-ice40.exe"]);
bool mutateNextpnrPythonAfterLaunch = false;
var nextpnrHostRunner = new StubRunner(async (launch, _) =>
{
    Check(launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal) &&
          launch.AppContainerInputTree is null && launch.StandardInput is null,
        "nextpnr version action carries only fixed argv, no source/input tree or stdin");
    if (mutateNextpnrPythonAfterLaunch)
        await File.AppendAllTextAsync(Path.Combine(nextpnrPython, "site.py"), "changed-after-run");
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes("nextpnr-ice40 fixture CLI"), [], false);
});
ExternalToolHostSession nextpnrHost = ExternalToolHostSession.Create(
    new ExternalToolProfile("fixture", [fixtureNextpnrPin], NextpnrIce40Runtime: nextpnrRuntimeProfile),
    fixture.Root, nextpnrHostRunner);
NextpnrIce40VersionProbe nextpnrProbe = new(nextpnrHost);
NextpnrIce40VersionProbeReceipt refusedNextpnrVersion = await nextpnrProbe.RunAsync(userApproved: false);
Check(refusedNextpnrVersion.Status == ToolRunStatus.Blocked && nextpnrHostRunner.Count == 0,
    "nextpnr version probe refuses without explicit approval before invoking runner");
NextpnrIce40VersionProbeReceipt observedNextpnrVersion = await nextpnrProbe.RunAsync(userApproved: true);
Check(observedNextpnrVersion.Status == ToolRunStatus.CompletedUnqualified &&
      observedNextpnrVersion.CapturedOutput.Contains("fixture CLI", StringComparison.Ordinal) &&
      observedNextpnrVersion.RuntimeIdentitySha256 == nextpnrRuntimeProfile.IdentitySha256 &&
      nextpnrHostRunner.Count == 1 &&
      nextpnrHostRunner.Last is { MaximumOutputBytesPerStream: 16 * 1024, MaximumInputBytes: 1_024 },
    "explicit nextpnr version probe returns unqualified output through one approved fixed action (" +
    observedNextpnrVersion.Status + ": " + observedNextpnrVersion.Diagnostic +
    "; runner calls=" + nextpnrHostRunner.Count + ")");
Dictionary<string, string> staleNextpnrPins = new(nextpnrRuntimeProfile.FileSha256, StringComparer.Ordinal);
staleNextpnrPins["lib/Qt6Core.dll"] = new string('A', 64);
NextpnrIce40RuntimeProfile staleNextpnrProfile = new(nextpnrRuntimeProfile.SuiteRoot,
    staleNextpnrPins, nextpnrRuntimeProfile.IdentitySha256,
    nextpnrRuntimeProfile.PythonLibraryDirectory, nextpnrRuntimeProfile.PythonTreeIdentitySha256,
    nextpnrRuntimeProfile.PythonFileCount, nextpnrRuntimeProfile.PythonTotalBytes);
StubRunner staleNextpnrRunner = new((_, _) =>
    throw new Exception("Stale nextpnr runtime must be rejected before the runner."));
ExternalToolHostSession staleNextpnrHost = ExternalToolHostSession.Create(
    new ExternalToolProfile("fixture", [fixtureNextpnrPin], NextpnrIce40Runtime: staleNextpnrProfile),
    fixture.Root, staleNextpnrRunner);
NextpnrIce40VersionProbeReceipt staleNextpnrResult = await new NextpnrIce40VersionProbe(staleNextpnrHost)
    .RunAsync(userApproved: true);
Check(staleNextpnrResult.Status == ToolRunStatus.Blocked && staleNextpnrRunner.Count == 0,
    "nextpnr version probe refuses stale runtime pins before executor callback");
StubRunner malformedNextpnrRunner = new((_, _) =>
    throw new Exception("Malformed nextpnr runtime must be refused before the runner."));
ExternalToolHostSession malformedNextpnrHost = ExternalToolHostSession.Create(
    new ExternalToolProfile("fixture", [fixtureNextpnrPin], NextpnrIce40Runtime: malformedNextpnrRuntimeProfile),
    fixture.Root, malformedNextpnrRunner);
NextpnrIce40VersionProbeReceipt malformedNextpnrResult = await new NextpnrIce40VersionProbe(malformedNextpnrHost)
    .RunAsync(userApproved: true);
Check(malformedNextpnrResult.Status == ToolRunStatus.Blocked && malformedNextpnrRunner.Count == 0,
    "approved nextpnr host refuses malformed public runtime pins before executor callback");
using (CancellationTokenSource cancelledNextpnrProbe = new())
{
    cancelledNextpnrProbe.Cancel();
    NextpnrIce40VersionProbeReceipt cancelledNextpnr = await nextpnrProbe.RunAsync(
        userApproved: true, cancelledNextpnrProbe.Token);
    Check(cancelledNextpnr.Status == ToolRunStatus.Cancelled && nextpnrHostRunner.Count == 1,
        "nextpnr version probe honors cancellation before process launch");
}
mutateNextpnrPythonAfterLaunch = true;
NextpnrIce40VersionProbeReceipt changedDuringNextpnr = await nextpnrProbe.RunAsync(userApproved: true);
mutateNextpnrPythonAfterLaunch = false;
await File.WriteAllTextAsync(Path.Combine(nextpnrPython, "site.py"), "python runtime fixture; never executed");
Check(changedDuringNextpnr.Status == ToolRunStatus.Blocked && nextpnrHostRunner.Count == 2,
    "nextpnr version probe blocks a runtime mutation during action before returning unqualified output");
string pythonFixtureHash = new string('A', 64);
bool nextpnrPythonAliasRejected = false;
try
{
    _ = NextpnrPythonRuntimeSnapshot.ComputeIdentity(new Dictionary<string, (long Length, string Sha256)>
    {
        ["Pkg/module.pyc"] = (1, pythonFixtureHash), ["pkg/module.pyc"] = (1, pythonFixtureHash)
    });
}
catch (InvalidDataException) { nextpnrPythonAliasRejected = true; }
Check(nextpnrPythonAliasRejected, "nextpnr Python tree identity rejects case-colliding module paths");
bool nextpnrPythonFileOverflowRejected = false;
try
{
    _ = NextpnrPythonRuntimeSnapshot.ComputeIdentity(new Dictionary<string, (long Length, string Sha256)>
    {
        ["oversized.pyc"] = (NextpnrPythonRuntimeSnapshot.MaximumFileBytes + 1, pythonFixtureHash)
    });
}
catch (InvalidDataException) { nextpnrPythonFileOverflowRejected = true; }
Check(nextpnrPythonFileOverflowRejected, "nextpnr Python tree identity rejects a per-file size overflow");
bool nextpnrPythonNegativeLengthRejected = false;
try
{
    _ = NextpnrPythonRuntimeSnapshot.ComputeIdentity(new Dictionary<string, (long Length, string Sha256)>
    {
        ["negative-length.pyc"] = (-1, pythonFixtureHash)
    });
}
catch (InvalidDataException) { nextpnrPythonNegativeLengthRejected = true; }
Check(nextpnrPythonNegativeLengthRejected,
    "nextpnr Python tree identity rejects a negative caller-supplied file length");
bool nextpnrPythonAggregateOverflowRejected = false;
try
{
    Dictionary<string, (long Length, string Sha256)> overLimitPythonTree = Enumerable.Range(0, 6)
        .ToDictionary(i => $"module{i}.pyc",
            _ => (NextpnrPythonRuntimeSnapshot.MaximumFileBytes, pythonFixtureHash), StringComparer.Ordinal);
    _ = NextpnrPythonRuntimeSnapshot.ComputeIdentity(overLimitPythonTree);
}
catch (InvalidDataException) { nextpnrPythonAggregateOverflowRejected = true; }
Check(nextpnrPythonAggregateOverflowRejected, "nextpnr Python tree identity rejects aggregate byte overflow");
bool nextpnrPythonFileCountOverflowRejected = false;
try
{
    Dictionary<string, (long Length, string Sha256)> overLimitPythonCount = Enumerable.Range(0,
        NextpnrPythonRuntimeSnapshot.MaximumFileCount + 1).ToDictionary(i => $"f{i}.pyc",
            _ => (1L, pythonFixtureHash), StringComparer.Ordinal);
    _ = NextpnrPythonRuntimeSnapshot.ComputeIdentity(overLimitPythonCount);
}
catch (InvalidDataException) { nextpnrPythonFileCountOverflowRejected = true; }
Check(nextpnrPythonFileCountOverflowRejected, "nextpnr Python tree identity rejects file-count overflow");
string nextpnrPythonFixture = Path.Combine(nextpnrPython, "site.py");
string nextpnrPythonOriginal = await File.ReadAllTextAsync(nextpnrPythonFixture);
await File.WriteAllTextAsync(nextpnrPythonFixture, nextpnrPythonOriginal + "changed");
NextpnrIce40RuntimeSnapshot changedNextpnrPython = await NextpnrIce40RuntimeSnapshot.CaptureAsync(nextpnrExecutable);
Check(!changedNextpnrPython.Matches(nextpnrRuntimeProfile),
    "nextpnr runtime profile becomes stale when an embedded Python file changes");
await File.WriteAllTextAsync(nextpnrPythonFixture, nextpnrPythonOriginal);
string nextpnrPythonLinkFixture = Path.Combine(nextpnrPython, "linked-module.pyc");
bool nextpnrPythonLinkCreated = false;
try
{
    File.CreateSymbolicLink(nextpnrPythonLinkFixture, nextpnrPythonFixture);
    nextpnrPythonLinkCreated = true;
    bool reparseRejected = false;
    try { await NextpnrPythonRuntimeSnapshot.CaptureAsync(nextpnrExecutable); }
    catch (IOException) { reparseRejected = true; }
    Check(reparseRejected, "nextpnr Python tree snapshot rejects a symbolic-link file");
}
catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
{
    Console.WriteLine("SKIP nextpnr Python symbolic-link negative (host privilege unavailable)");
}
finally
{
    if (nextpnrPythonLinkCreated) File.Delete(nextpnrPythonLinkFixture);
}
string nextpnrPluginRootFixture = Path.Combine(nextpnrLib, "qt6", "plugins");
string unexpectedNextpnrPlugin = Path.Combine(nextpnrPluginRootFixture, "platforms", "unlocked.dll");
await File.WriteAllTextAsync(unexpectedNextpnrPlugin, "unlocked plugin fixture");
bool unexpectedNextpnrPluginRejected = false;
try { await NextpnrIce40RuntimeSnapshot.CaptureAsync(nextpnrExecutable); }
catch (InvalidDataException) { unexpectedNextpnrPluginRejected = true; }
Check(unexpectedNextpnrPluginRejected,
    "nextpnr runtime snapshot rejects additions to the dynamic Qt plugin tree");
File.Delete(unexpectedNextpnrPlugin);
string unexpectedNextpnrPluginDirectory = Path.Combine(nextpnrPluginRootFixture, "unlocked");
Directory.CreateDirectory(unexpectedNextpnrPluginDirectory);
bool unexpectedNextpnrPluginDirectoryRejected = false;
try { await NextpnrIce40RuntimeSnapshot.CaptureAsync(nextpnrExecutable); }
catch (InvalidDataException) { unexpectedNextpnrPluginDirectoryRejected = true; }
Check(unexpectedNextpnrPluginDirectoryRejected,
    "nextpnr runtime snapshot rejects unexpected empty plugin directories");
Directory.Delete(unexpectedNextpnrPluginDirectory);
using (CancellationTokenSource cancelledNextpnrRuntime = new())
{
    cancelledNextpnrRuntime.Cancel();
    bool rejected = false;
    try { await NextpnrIce40RuntimeSnapshot.CaptureAsync(nextpnrExecutable, cancelledNextpnrRuntime.Token); }
    catch (OperationCanceledException) { rejected = true; }
    Check(rejected, "nextpnr runtime snapshot honors cancellation before package hashing");
}
string chipdbFixture = Path.Combine(nextpnrIcebox, NextpnrIce40TargetDataSnapshot.ChipDatabaseFile);
string timingFixture = Path.Combine(nextpnrIcebox, NextpnrIce40TargetDataSnapshot.TimingFile);
await File.WriteAllTextAsync(chipdbFixture, "candidate HX8K database bytes");
await File.WriteAllTextAsync(timingFixture, "candidate HX8K timing bytes");
NextpnrIce40TargetDataSnapshot nextpnrDataSnapshot = await NextpnrIce40TargetDataSnapshot.CaptureAsync(nextpnrExecutable);
NextpnrIce40TargetDataProfile nextpnrDataProfile = new(nextpnrDataSnapshot.IceboxDirectory,
    nextpnrDataSnapshot.FileSha256, nextpnrDataSnapshot.IdentitySha256);
Check(nextpnrDataSnapshot.FileSha256.Count == 2 && nextpnrDataSnapshot.Matches(nextpnrDataProfile),
    "nextpnr-ice40 target snapshot pins only HX8K chip database and timing files");
Dictionary<string, string> malformedNextpnrPins = nextpnrDataSnapshot.FileSha256
    .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
malformedNextpnrPins[NextpnrIce40TargetDataSnapshot.TimingFile] = "not-a-sha256";
NextpnrIce40TargetDataProfile malformedNextpnrDataProfile = new(nextpnrDataSnapshot.IceboxDirectory,
    malformedNextpnrPins, nextpnrDataSnapshot.IdentitySha256);
Check(!nextpnrDataSnapshot.Matches(malformedNextpnrDataProfile),
    "nextpnr-ice40 target snapshot refuses malformed public profile pins without throwing");
Dictionary<string, string> inconsistentNextpnrPins = nextpnrDataSnapshot.FileSha256
    .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
inconsistentNextpnrPins[NextpnrIce40TargetDataSnapshot.TimingFile] = new string('0', 64);
NextpnrIce40TargetDataProfile inconsistentNextpnrDataProfile = new(nextpnrDataSnapshot.IceboxDirectory,
    inconsistentNextpnrPins, nextpnrDataSnapshot.IdentitySha256);
Check(!nextpnrDataSnapshot.Matches(inconsistentNextpnrDataProfile),
    "nextpnr-ice40 target snapshot refuses an aggregate identity inconsistent with its file pins");
SortedDictionary<string, string> mutableNextpnrPins = new(StringComparer.Ordinal);
foreach (KeyValuePair<string, string> pin in nextpnrDataSnapshot.FileSha256)
    mutableNextpnrPins.Add(pin.Key, pin.Value);
NextpnrIce40TargetDataProfile immutableNextpnrProfile = new(nextpnrDataSnapshot.IceboxDirectory,
    mutableNextpnrPins, nextpnrDataSnapshot.IdentitySha256);
mutableNextpnrPins[NextpnrIce40TargetDataSnapshot.TimingFile] = new string('0', 64);
bool readOnlyNextpnrPins = false;
try { ((IDictionary<string, string>)immutableNextpnrProfile.FileSha256).Add("unexpected", new string('1', 64)); }
catch (NotSupportedException) { readOnlyNextpnrPins = true; }
Check(immutableNextpnrProfile.FileSha256[NextpnrIce40TargetDataSnapshot.TimingFile] ==
      nextpnrDataSnapshot.FileSha256[NextpnrIce40TargetDataSnapshot.TimingFile] &&
      immutableNextpnrProfile.FileSha256.Count == 2 && readOnlyNextpnrPins,
    "nextpnr-ice40 profile defensively copies and exposes a read-only candidate data map");
await File.WriteAllTextAsync(timingFixture, "changed candidate HX8K timing bytes");
NextpnrIce40TargetDataSnapshot changedNextpnrData = await NextpnrIce40TargetDataSnapshot.CaptureAsync(nextpnrExecutable);
Check(!changedNextpnrData.Matches(nextpnrDataProfile),
    "nextpnr-ice40 target snapshot detects changed timing data");
await File.WriteAllTextAsync(timingFixture, "candidate HX8K timing bytes");
using (CancellationTokenSource cancelledNextpnrData = new())
{
    cancelledNextpnrData.Cancel();
    try
    {
        await NextpnrIce40TargetDataSnapshot.CaptureAsync(nextpnrExecutable, cancelledNextpnrData.Token);
        Check(false, "nextpnr-ice40 target data snapshot honors cancellation");
    }
    catch (OperationCanceledException)
    { Check(true, "nextpnr-ice40 target data snapshot honors cancellation"); }
}
File.Delete(timingFixture);
try
{
    await NextpnrIce40TargetDataSnapshot.CaptureAsync(nextpnrExecutable);
    Check(false, "nextpnr-ice40 target data snapshot rejects missing timing data");
}
catch (IOException)
{ Check(true, "nextpnr-ice40 target data snapshot rejects missing timing data"); }
using (FileStream oversizedTiming = File.Create(timingFixture))
    oversizedTiming.SetLength(NextpnrIce40TargetDataSnapshot.MaximumFileBytes + 1);
try
{
    await NextpnrIce40TargetDataSnapshot.CaptureAsync(nextpnrExecutable);
    Check(false, "nextpnr-ice40 target data snapshot rejects a file over the size bound");
}
catch (InvalidDataException)
{ Check(true, "nextpnr-ice40 target data snapshot rejects a file over the size bound"); }
await File.WriteAllTextAsync(timingFixture, "candidate HX8K timing bytes");

var pythonRoot = Directory.CreateDirectory(Path.Combine(fixture.Root, "python-inventory"));
var venvRoot = Directory.CreateDirectory(Path.Combine(fixture.Root, "venv-inventory"));
await File.WriteAllTextAsync(Path.Combine(pythonRoot.FullName, "python.exe"), "base");
await File.WriteAllTextAsync(Path.Combine(venvRoot.FullName, "pyvenv.cfg"), "venv");
var scriptsDirectory = Directory.CreateDirectory(Path.Combine(venvRoot.FullName, "Scripts"));
var pythonExecutable = Path.Combine(scriptsDirectory.FullName, "python.exe");
await File.WriteAllTextAsync(pythonExecutable, "synthetic interpreter bytes; never executed");
var metadataDirectory = Directory.CreateDirectory(Path.Combine(venvRoot.FullName, "Lib", "site-packages", "fusesoc-2.4.7.dist-info"));
var metadataPath = Path.Combine(metadataDirectory.FullName, "METADATA");
await File.WriteAllTextAsync(metadataPath, "Metadata-Version: 2.3\nName: fusesoc\nVersion: 2.4.7\n\nDescription\n");
var edalizeMetadata = Path.Combine(Directory.CreateDirectory(Path.Combine(venvRoot.FullName,
    "Lib", "site-packages", "edalize-0.6.8.dist-info")).FullName, "METADATA");
await File.WriteAllTextAsync(edalizeMetadata, "Metadata-Version: 2.3\nName: edalize\nVersion: 0.6.8\n\n");
var peakrdlMetadata = Path.Combine(Directory.CreateDirectory(Path.Combine(venvRoot.FullName,
    "Lib", "site-packages", "peakrdl-1.5.0.dist-info")).FullName, "METADATA");
await File.WriteAllTextAsync(peakrdlMetadata, "Metadata-Version: 2.3\nName: peakrdl\nVersion: 1.5.0\n\n");
var pythonSnapshot = await PythonRuntimeSnapshot.CaptureAsync(pythonRoot.FullName, venvRoot.FullName);
Check(pythonSnapshot.FileSha256.Count == 6 && pythonSnapshot.IdentitySha256.Length == 64,
    "Python inventory captures both explicitly selected trees");
var packages = await PythonPackageInventory.ReadAsync(pythonSnapshot);
Check(packages.Count == 3 && packages.Any(x => x.Name == "fusesoc" && x.Version == "2.4.7") &&
      packages.Any(x => x.Name == "edalize" && x.Version == "0.6.8") && packages.Any(x => x.Name == "peakrdl" && x.Version == "1.5.0"),
    "package metadata read without Python execution");
var declaration = new InstalledToolDeclaration("python-eda", "venv", "installed-dev-only", "Python 3.15.2",
    venvRoot.FullName, pythonExecutable, "fusesoc==2.4.7, edalize==0.6.8, peakrdl==1.5.0",
    ExecutableSha256: pythonSnapshot.FileSha256["venv/Scripts/python.exe"]);
var packageReview = await PythonEdaPackageInspector.InspectAsync(declaration, pythonSnapshot);
Check(packageReview.State == PythonEdaPackageSetState.DeclaredPackagesMatchObserved && packageReview.Requirements.Count == 3 &&
      packageReview.Requirements.All(x => x.Matches) && !packageReview.GrantsLaunchCapability,
    "Python EDA declared direct package pins match the captured dev-only venv without granting launch");
var venvOnlySnapshot = await PythonRuntimeSnapshot.CaptureVenvAsync(venvRoot.FullName);
var venvOnlyReview = await PythonEdaPackageInspector.InspectAsync(declaration, venvOnlySnapshot);
await venvOnlySnapshot.RequireCurrentAsync();
Check(venvOnlyReview.State == PythonEdaPackageSetState.DeclaredPackagesMatchObserved && venvOnlyReview.Requirements.Count == 3 &&
      venvOnlySnapshot.BaseDirectory is null,
    "self-contained development venv can be inventoried without a fabricated separate Python root");
var absentPackage = await PythonEdaPackageInspector.InspectAsync(declaration with
    { Requirements = declaration.Requirements + ", absent-package==1.0" }, pythonSnapshot);
Check(absentPackage.State == PythonEdaPackageSetState.DeclaredPackagesMissing &&
      absentPackage.Requirements.Count(x => x.ObservedVersion is null) == 1 && !absentPackage.GrantsLaunchCapability,
    "Python EDA missing direct package is reported without launch capability");
var versionMismatch = await PythonEdaPackageInspector.InspectAsync(declaration with
    { Requirements = declaration.Requirements.Replace("fusesoc==2.4.7", "fusesoc==2.4", StringComparison.Ordinal) }, pythonSnapshot);
Check(versionMismatch.State == PythonEdaPackageSetState.DeclaredPackageVersionMismatch &&
      versionMismatch.Requirements.Single(x => x.Name == "fusesoc").ObservedVersion == "2.4.7" &&
      !versionMismatch.GrantsLaunchCapability,
    "Python EDA wrong direct package version is reported as a mismatch");
var wrongPythonHash = await PythonEdaPackageInspector.InspectAsync(declaration with
    { ExecutableSha256 = new string('0', 64) }, pythonSnapshot);
Check(wrongPythonHash.State == PythonEdaPackageSetState.DeclarationMismatch,
    "Python EDA declaration executable hash mismatch is not treated as current");
if (OperatingSystem.IsWindows())
{
    var caseVariantPath = await PythonEdaPackageInspector.InspectAsync(declaration with
        { DeclaredExecutable = declaration.DeclaredExecutable.Replace("Scripts", "sCRIPTS", StringComparison.Ordinal) }, pythonSnapshot);
    Check(caseVariantPath.State == PythonEdaPackageSetState.DeclaredPackagesMatchObserved,
        "Windows Python EDA declaration paths compare using Windows path case rules");
}
var renamedDeclaration = await PythonEdaPackageInspector.InspectAsync(declaration with { Id = "other-tool" }, pythonSnapshot);
Check(renamedDeclaration.State == PythonEdaPackageSetState.NotDeveloperOnly,
    "non-python-eda declaration cannot claim the Python EDA package set");
var unpinnedDeclaration = await PythonEdaPackageInspector.InspectAsync(declaration with
    { Requirements = "fusesoc>=2.4.7" }, pythonSnapshot);
Check(unpinnedDeclaration.State == PythonEdaPackageSetState.DeclarationMismatch,
    "Python EDA range requirement is not misreported as an exact version match");
using (var cancelledPackageInspection = new CancellationTokenSource())
{
    cancelledPackageInspection.Cancel();
    try
    {
        await PythonEdaPackageInspector.InspectAsync(declaration, pythonSnapshot, cancelledPackageInspection.Token);
        Check(false, "Python EDA package inspection honors cancellation");
    }
    catch (OperationCanceledException) { Check(true, "Python EDA package inspection honors cancellation"); }
}
await File.WriteAllTextAsync(metadataPath, "Name: changed\nVersion: 2.4\n\n");
try { await PythonPackageInventory.ReadAsync(pythonSnapshot); Check(false, "stale package metadata rejected"); }
catch (InvalidDataException) { Check(true, "stale package metadata rejected"); }
try { await PythonEdaPackageInspector.InspectAsync(declaration, pythonSnapshot); Check(false, "stale dev venv package status rejected"); }
catch (InvalidDataException) { Check(true, "stale dev venv package status rejected"); }
await File.WriteAllTextAsync(metadataPath, "Metadata-Version: 2.3\nName: fusesoc\nVersion: 2.4.7\n\nDescription\n");
using (var cancelledPackages = new CancellationTokenSource())
{
    cancelledPackages.Cancel();
    try { await PythonPackageInventory.ReadAsync(pythonSnapshot, cancelledPackages.Token); Check(false, "package metadata cancellation"); }
    catch (OperationCanceledException) { Check(true, "package metadata cancellation"); }
}
await pythonSnapshot.RequireCurrentAsync();
var matchingPython = await pythonSnapshot.CompareCurrentAsync();
Check(matchingPython.Added == 0 && matchingPython.Removed == 0 && matchingPython.Changed == 0,
    "unchanged Python inventory has no differences");
await File.WriteAllTextAsync(Path.Combine(venvRoot.FullName, "extra.py"), "changed");
try { await pythonSnapshot.RequireCurrentAsync(); Check(false, "added Python file rejected"); }
catch (InvalidDataException) { Check(true, "added Python file rejected"); }
File.Delete(Path.Combine(pythonRoot.FullName, "python.exe"));
await File.WriteAllTextAsync(Path.Combine(venvRoot.FullName, "pyvenv.cfg"), "different");
var pythonDiff = await pythonSnapshot.CompareCurrentAsync();
Check(pythonDiff.Added == 1 && pythonDiff.Removed == 1 && pythonDiff.Changed == 1 &&
      pythonDiff.Examples.Any(x => x.Path == "venv/extra.py" && x.Change == "added") &&
      pythonDiff.Examples.Any(x => x.Path == "python/python.exe" && x.Change == "removed") &&
      pythonDiff.Examples.Any(x => x.Path == "venv/pyvenv.cfg" && x.Change == "changed"),
    "Python inventory comparison reports added, removed and modified files");
try { await PythonRuntimeSnapshot.CaptureAsync(pythonRoot.FullName, pythonRoot.FullName); Check(false, "overlapping Python roots rejected"); }
catch (ArgumentException) { Check(true, "overlapping Python roots rejected"); }
using (var cancelInventory = new CancellationTokenSource())
{
    cancelInventory.Cancel();
    try { await PythonRuntimeSnapshot.CaptureAsync(pythonRoot.FullName, venvRoot.FullName, cancelInventory.Token); Check(false, "Python inventory cancellation"); }
    catch (OperationCanceledException) { Check(true, "Python inventory cancellation"); }
}
var argv = new[] { "-Tsvg", "literal file with spaces", "quote\"inside", ";$(touch nope)", "", @"C:\with\slashes" };
var action = new ApprovedToolAction("render", "studio.tools.execute", argv,
    TimeSpan.FromSeconds(1), maximumOutputBytesPerStream: 12);
var provider = fixture.Provider(action);
var registry = new ApprovedToolRegistry([provider]);
var mock = new StubRunner((_, _) => Task.FromResult(new ToolProcessResult(0,
    Encoding.UTF8.GetBytes("hello"), [], false)));
var bridge = new ApprovedToolBridge(registry, mock);
var req = fixture.Request(argv);

var noPermission = await bridge.Executor.RunAsync(req);
Check(noPermission.ExitCode == -1 && noPermission.DiagnosticSummary.StartsWith("Blocked") && mock.Count == 0,
    "no approval: IStudioToolExecutor fails closed");
bridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
var pass = await bridge.Executor.RunDetailedAsync(req);
Check(pass.Status == ToolRunStatus.CompletedUnqualified && pass.ExitCode == 0 &&
    pass.Diagnostic.Contains("hardware verification NOT RUN") && mock.Count == 1,
    "approved invocation remains UNQUALIFIED / NOT RUN");
Check(pass.ExecutableSha256 == fixture.FileSha && pass.ArtifactSha256 == HexSha("hello") &&
    pass.CapturedStdoutSha256 == pass.ArtifactSha256 && pass.InvocationSha256?.Length == 64,
    "SHA-256 pins, deterministic byte integrity and receipt identity");
Check(mock.Last?.ExecutablePath == fixture.Executable &&
    mock.Last.Arguments.SequenceEqual(argv) &&
    mock.Last.Environment.Count == 1 && mock.Last.Environment["LANG"] == "C" &&
    !mock.Last.Environment.ContainsKey("PATH"),
    "native argv array preserves Windows/Unix quoting and does not inherit PATH");
var stdinAction = new ApprovedToolAction("stdin", "studio.tools.execute", ["-Tsvg"],
    TimeSpan.FromSeconds(1), maximumOutputBytesPerStream: 12, maximumInputBytes: 32);
var stdinProvider = fixture.Provider(stdinAction);
var stdinBridge = new ApprovedToolBridge(new ApprovedToolRegistry([stdinProvider]), mock);
byte[] dotInput = Encoding.UTF8.GetBytes("digraph { a -> b }\n");
var stdinRequest = fixture.Request(stdinAction.ExactArguments) with { StandardInput = dotInput };
Reject(() => stdinBridge.ApprovalGate.ApproveOnce(stdinRequest with
    { StandardInput = new byte[33] }, "stdin", "studio.tools.execute"),
    "oversized standard input cannot receive approval");
stdinBridge.ApprovalGate.ApproveOnce(stdinRequest, "stdin", "studio.tools.execute");
var stdinReceipt = await stdinBridge.Executor.RunDetailedAsync(stdinRequest);
Check(stdinReceipt.Status == ToolRunStatus.CompletedUnqualified &&
    mock.Last?.StandardInput?.SequenceEqual(dotInput) == true,
    "approved bounded standard input reaches process runner");
var changedInput = stdinRequest with { StandardInput = Encoding.UTF8.GetBytes("different") };
Check((await stdinBridge.Executor.RunDetailedAsync(changedInput)).Status == ToolRunStatus.Blocked,
    "approval is bound to exact standard input bytes");
Check((await stdinBridge.Executor.RunDetailedAsync(stdinRequest)).Status == ToolRunStatus.Blocked,
    "standard input approval is one use");
string[] mutableArguments = ["-Tsvg"];
byte[] mutableInput = Encoding.UTF8.GetBytes("original");
var mutableRequest = fixture.Request(mutableArguments) with { StandardInput = mutableInput };
var privateRequest = ToolInvocationDigest.Snapshot(mutableRequest);
stdinBridge.ApprovalGate.ApproveOnce(mutableRequest, "stdin", "studio.tools.execute");
mutableArguments[0] = "-Tpng";
mutableInput[0] = (byte)'X';
Check(privateRequest.Arguments.SequenceEqual(["-Tsvg"]) &&
      Encoding.UTF8.GetString(privateRequest.StandardInput!) == "original",
    "request snapshot owns argv and standard input bytes");
Check((await stdinBridge.Executor.RunDetailedAsync(mutableRequest)).Status == ToolRunStatus.Blocked,
    "mutating argv and input after approval cannot authorize changed invocation");
stdinBridge.Executor.RevokePendingApproval(privateRequest);
Check((await bridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked && mock.Count == 2,
    "approval can only be consumed once");
bridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
var repeat = await bridge.Executor.RunDetailedAsync(req);
Check(repeat.InvocationSha256 == pass.InvocationSha256 && repeat.ArtifactSha256 == pass.ArtifactSha256,
    "same pinned invocation has deterministic digests");

// Approvals expire, cannot launch after expiry and must be renewable without a dummy RunAsync.
var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
var expiringBridge = new ApprovedToolBridge(registry, mock, clock);
expiringBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
clock.Advance(TimeSpan.FromSeconds(61));
expiringBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
Check((await expiringBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.CompletedUnqualified,
    "expired permission can be renewed by a fresh explicit approval");
expiringBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
clock.Advance(TimeSpan.FromSeconds(61));
var previousRuns = mock.Count;
Check((await expiringBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked &&
    mock.Count == previousRuns, "expired permission cannot execute");

Reject(() => bridge.ApprovalGate.ApproveOnce(req, null!, "studio.tools.execute"),
    "null action cannot grant execution");
Reject(() => bridge.ApprovalGate.ApproveOnce(req with { ToolId = null! },
    "render", "studio.tools.execute"), "null tool ID cannot grant execution");
Reject(() => bridge.ApprovalGate.ApproveOnce(req, "render", "wrong.permission"),
    "permission mismatch denied");
Reject(() => bridge.ApprovalGate.ApproveOnce(req with { Arguments = [.. argv, "--extra"] },
    "render", "studio.tools.execute"), "extra argv refused");
Reject(() => bridge.ApprovalGate.ApproveOnce(req with { Timeout = TimeSpan.FromSeconds(2) },
    "render", "studio.tools.execute"), "timeout escalation refused");
Reject(() => bridge.ApprovalGate.ApproveOnce(req with { Workspace = Path.GetTempPath() },
    "render", "studio.tools.execute"), "unapproved workspace outside trusted root refused");
Reject(() => bridge.ApprovalGate.ApproveOnce(req, "not-an-action", "studio.tools.execute"),
    "unregistered action refused");
Check((await bridge.Executor.RunDetailedAsync(req with { ToolId = "from-project-metadata" })).Status ==
    ToolRunStatus.Blocked, "unknown project-supplied provider cannot auto-start");

var gtkTokenAction = new ApprovedToolAction("open", "waveform-open", ["--open-token", "{token}"],
    TimeSpan.FromSeconds(5), argumentPolicy: ApprovedToolArgumentPolicy.GtkWavePreviewToken);
var gtkTokenProvider = new ApprovedToolProvider("gtkwave", "4.0.0", fixture.FileSha,
    fixture.InstallRoot, fixture.Executable, fixture.WorkRoot, [gtkTokenAction]);
var gtkTokenRunner = new FixedOutputToolRunner("started");
var gtkTokenBridge = new ApprovedToolBridge(new ApprovedToolRegistry([gtkTokenProvider]), gtkTokenRunner);
string gtkToken = new string('A', 64);
var gtkTokenRequest = new StudioToolRequest("gtkwave", ["--open-token", gtkToken],
    fixture.WorkRoot, TimeSpan.FromSeconds(5));
gtkTokenBridge.ApprovalGate.ApproveOnce(gtkTokenRequest, "open", "waveform-open");
var gtkTokenReceipt = await gtkTokenBridge.Executor.RunDetailedAsync(gtkTokenRequest);
Check(gtkTokenReceipt.Status == ToolRunStatus.CompletedUnqualified &&
      gtkTokenRunner.LastArguments.SequenceEqual(["--open-token", gtkToken]),
    "GTKWave closed token policy binds the opaque argv to one-use approval and invocation");
int afterGtkTokenRun = gtkTokenRunner.Count;
Check((await gtkTokenBridge.Executor.RunDetailedAsync(gtkTokenRequest with
      { Arguments = ["--open-token", new string('B', 64)] })).Status == ToolRunStatus.Blocked &&
      (await gtkTokenBridge.Executor.RunDetailedAsync(gtkTokenRequest)).Status == ToolRunStatus.Blocked &&
      gtkTokenRunner.Count == afterGtkTokenRun,
    "GTKWave preview token approval cannot be changed or replayed");
Reject(() => gtkTokenBridge.ApprovalGate.ApproveOnce(gtkTokenRequest with
    { Arguments = ["--open-token", Path.Combine(fixture.WorkRoot, "wave.vcd")] }, "open", "waveform-open"),
    "GTKWave preview argument policy rejects paths");
Reject(() => new ApprovedToolProvider("not-gtkwave", "4.0.0", fixture.FileSha,
    fixture.InstallRoot, fixture.Executable, fixture.WorkRoot, [gtkTokenAction]),
    "GTKWave token argument policy cannot be assigned to another provider");

using (var handoffCancel = new CancellationTokenSource())
{
    var handedOffRunner = new StubRunner((_, _) =>
    {
        handoffCancel.Cancel();
        return Task.FromResult(new ToolProcessResult(0, Encoding.UTF8.GetBytes("viewer started"), [], false,
            StartedAndRunning: true));
    });
    var handoffBridge = new ApprovedToolBridge(new ApprovedToolRegistry([gtkTokenProvider]), handedOffRunner);
    handoffBridge.ApprovalGate.ApproveOnce(gtkTokenRequest, "open", "waveform-open");
    var handedOffReceipt = await handoffBridge.Executor.RunDetailedAsync(gtkTokenRequest, handoffCancel.Token);
    Check(handedOffReceipt.Status == ToolRunStatus.CompletedUnqualified && handedOffReceipt.StartedAndRunning,
        "committed GTKWave handoff survives late cancellation");
}
using (var cleanupCancel = new CancellationTokenSource())
{
    var cleanupRunner = new StubRunner((_, _) =>
    {
        cleanupCancel.Cancel();
        return Task.FromException<ToolProcessResult>(new ToolCleanupUnconfirmedException("test-only cleanup"));
    });
    var cleanupBridge = new ApprovedToolBridge(registry, cleanupRunner);
    cleanupBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
    var cleanupReceipt = await cleanupBridge.Executor.RunDetailedAsync(req, cleanupCancel.Token);
    Check(cleanupReceipt.Status == ToolRunStatus.CleanupUnconfirmed && cleanupReceipt.ArtifactSha256 is null,
        "provider cleanup refusal survives cancellation without admitted artifact");
}

// Provider-owned GTKWave monitor lifecycle: synthetic tasks, no native launch.
var viewerLifetime = new GtkWaveJobLifetime();
var monitorStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var monitorCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var monitorRelease = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
Check(viewerLifetime.TryTrack(async stop =>
{
    using var registration = stop.Register(() => monitorCancelled.TrySetResult());
    monitorStarted.TrySetResult();
    return await monitorRelease.Task;
}), "viewer monitor registered");
await monitorStarted.Task;
Task<bool> viewerDrain = viewerLifetime.StopAsync();
await monitorCancelled.Task;
Check(!viewerDrain.IsCompleted && !viewerLifetime.TryTrack(_ => Task.FromResult(true)),
    "viewer shutdown rejects handoff and waits for monitor return");
monitorRelease.SetResult(false);
Check(!await viewerDrain && viewerLifetime.CleanupUnconfirmed, "viewer cleanup refusal persists");
Check(!await viewerLifetime.StopAsync(), "repeat drain preserves refusal");
var cleanViewerLifetime = new GtkWaveJobLifetime();
Check(cleanViewerLifetime.TryTrack(_ => Task.FromResult(true)), "clean viewer monitor registered");
Check(await cleanViewerLifetime.StopAsync() && !cleanViewerLifetime.CleanupUnconfirmed, "clean monitor receipt");
var faultedViewerLifetime = new GtkWaveJobLifetime();
Check(faultedViewerLifetime.TryTrack(_ => Task.FromException<bool>(new IOException("fixture"))), "faulted monitor registered");
Check(!await faultedViewerLifetime.StopAsync() && faultedViewerLifetime.CleanupUnconfirmed, "monitor fault fails closed");

var evilPath = Path.Combine(fixture.Root, "malicious-path");
Directory.CreateDirectory(evilPath);
var oldPath = Environment.GetEnvironmentVariable("PATH");
try
{
    Environment.SetEnvironmentVariable("PATH", evilPath);
    bridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
    await bridge.Executor.RunDetailedAsync(req);
    Check(mock.Last?.ExecutablePath == fixture.Executable && !mock.Last.Environment.ContainsKey("PATH"),
        "manipulated PATH cannot alter executable selection");
}
finally { Environment.SetEnvironmentVariable("PATH", oldPath); }

Reject(() => new ApprovedToolProvider("bad\n", "1.0", fixture.FileSha, fixture.InstallRoot,
    fixture.Executable, fixture.WorkRoot, [action]), "provider ID with trailing newline is rejected");
Reject(() => new ApprovedToolProvider("bad", "1.0\n", fixture.FileSha, fixture.InstallRoot,
    fixture.Executable, fixture.WorkRoot, [action]), "version with trailing newline is rejected");
Reject(() => new ApprovedToolRegistry([(ApprovedToolProvider)null!]), "null provider rejected");
Reject(() => new ApprovedToolProvider("bad", "1.0", fixture.FileSha,
    fixture.InstallRoot, fixture.Executable, fixture.WorkRoot, [(ApprovedToolAction)null!]),
    "null action rejected");
Reject(() => new ApprovedToolProvider("bad", "1.0", "", fixture.InstallRoot,
    fixture.Executable, fixture.WorkRoot, [action]), "missing SHA pin rejected");
Reject(() => new ApprovedToolProvider("bad", "", fixture.FileSha, fixture.InstallRoot,
    fixture.Executable, fixture.WorkRoot, [action]), "missing version pin rejected");
Reject(() => new ApprovedToolProvider("bad", "1.0", fixture.FileSha, fixture.InstallRoot,
    "relative-tool.exe", fixture.WorkRoot, [action]), "relative executable rejected");
Reject(() => new ApprovedToolProvider("bad", "1.0", fixture.FileSha, fixture.InstallRoot,
    Path.Combine(fixture.WorkRoot, "outside.exe"), fixture.WorkRoot, [action]),
    "executable outside install root rejected");
Reject(() => new ApprovedToolProvider("bad", "1.0", fixture.FileSha, fixture.InstallRoot,
    Path.Combine(fixture.InstallRoot, "bad.cmd"), fixture.WorkRoot, [action]),
    "shell/PowerShell/batch executable refused");
if (OperatingSystem.IsWindows())
{
    Reject(() => new ApprovedToolProvider("bad", "1.0", fixture.FileSha, fixture.InstallRoot,
        fixture.Executable + ":hidden.exe", fixture.WorkRoot, [action]),
        "Windows alternate data stream executable refused before launch");
    Reject(() => new ApprovedToolProvider("bad", "1.0", fixture.FileSha, fixture.InstallRoot,
        fixture.Executable, fixture.WorkRoot + ":hidden", [action]),
        "Windows alternate data stream working root refused");
}
Reject(() => fixture.Provider(action, new Dictionary<string, string> { ["PATH"] = evilPath }),
    "PATH environment override denied");
Reject(() => fixture.Provider(action, new Dictionary<string, string> { ["LD_PRELOAD"] = "evil.so" }),
    "dynamic loader injection denied");

var badPin = new ApprovedToolProvider("fake", "1.2.3", new string('0', 64),
    fixture.InstallRoot, fixture.Executable, fixture.WorkRoot, [action]);
var badBridge = new ApprovedToolBridge(new ApprovedToolRegistry([badPin]), mock);
badBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
int beforeBad = mock.Count;
Check((await badBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked && mock.Count == beforeBad,
    "mismatched SHA blocks process before runner");

var outputAction = new ApprovedToolAction("emit", "studio.tools.execute", ["output.bin"],
    TimeSpan.FromSeconds(1), outputFileName: "output.bin", maximumArtifactBytes: 16);
var artifactBridge = new ApprovedToolBridge(new ApprovedToolRegistry([fixture.Provider(outputAction)]),
    new StubRunner((spec, _) =>
    {
        File.WriteAllBytes(Path.Combine(spec.WorkingDirectory, "output.bin"), [1, 2, 3, 4]);
        return Task.FromResult(new ToolProcessResult(0, [], [], false));
    }));
var outputReq = fixture.Request(["output.bin"]);
artifactBridge.ApprovalGate.ApproveOnce(outputReq, "emit", "studio.tools.execute");
var outputReceipt = await artifactBridge.Executor.RunDetailedAsync(outputReq);
Check(outputReceipt.Status == ToolRunStatus.CompletedUnqualified &&
    outputReceipt.ArtifactSha256 == Convert.ToHexString(SHA256.HashData([1, 2, 3, 4])),
    "fixed output artifact hashed after successful run");
artifactBridge.ApprovalGate.ApproveOnce(outputReq, "emit", "studio.tools.execute");
Check((await artifactBridge.Executor.RunDetailedAsync(outputReq)).Status == ToolRunStatus.Blocked,
    "stale output path cannot be mistaken for current command output");

// A dangling symlink at the destination must block *before* a provider starts.
var danglingAction = new ApprovedToolAction("dangling", "studio.tools.execute", ["dangling.bin"],
    TimeSpan.FromSeconds(1), outputFileName: "dangling.bin");
var danglingPath = Path.Combine(fixture.WorkRoot, "dangling.bin");
try
{
    File.CreateSymbolicLink(danglingPath, Path.Combine(fixture.Root, "missing-target.bin"));
    var danglingBridge = new ApprovedToolBridge(
        new ApprovedToolRegistry([fixture.Provider(danglingAction)]), mock);
    var danglingRequest = fixture.Request(["dangling.bin"]);
    danglingBridge.ApprovalGate.ApproveOnce(danglingRequest, "dangling", "studio.tools.execute");
    var previous = mock.Count;
    Check((await danglingBridge.Executor.RunDetailedAsync(danglingRequest)).Status == ToolRunStatus.Blocked &&
        mock.Count == previous, "dangling output symlink is rejected before process launch");
}
catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
{
    Console.WriteLine("SKIP: platform disallows creating a dangling symbolic link");
}

var growingAction = new ApprovedToolAction("grow", "studio.tools.execute", ["growing.bin"],
    TimeSpan.FromSeconds(1), outputFileName: "growing.bin", maximumArtifactBytes: 16);
var growingRunner = new StubRunner(async (spec, ct) =>
{
    File.WriteAllBytes(Path.Combine(spec.WorkingDirectory, "growing.bin"), new byte[17]);
    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
    return new ToolProcessResult(0, [], [], false);
});
var growingBridge = new ApprovedToolBridge(new ApprovedToolRegistry([fixture.Provider(growingAction)]),
    growingRunner);
var growingRequest = fixture.Request(["growing.bin"]);
growingBridge.ApprovalGate.ApproveOnce(growingRequest, "grow", "studio.tools.execute");
var growingReceipt = await growingBridge.Executor.RunDetailedAsync(growingRequest);
Check(growingReceipt.Status == ToolRunStatus.OutputLimitExceeded &&
    growingReceipt.ArtifactSha256 is null && growingRunner.SawCancellation,
    "output artifact size watchdog cancels a still-running provider");
File.Delete(Path.Combine(fixture.WorkRoot, "growing.bin"));

var truncatedRunner = new StubRunner((_, _) => Task.FromResult(new ToolProcessResult(0,
    Encoding.UTF8.GetBytes(new string('x', 30)), [], false)));
var truncatedBridge = new ApprovedToolBridge(registry, truncatedRunner);
truncatedBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
var truncated = await truncatedBridge.Executor.RunDetailedAsync(req);
Check(truncated.Status == ToolRunStatus.OutputLimitExceeded && truncated.OutputTruncated &&
    truncated.ArtifactSha256 is null && truncated.ExitCode == -1,
    "over-limit stdout is not qualified as a complete digest");

var exitedBridge = new ApprovedToolBridge(registry,
    new StubRunner((_, _) => Task.FromResult(new ToolProcessResult(9, [], Encoding.UTF8.GetBytes("parse error"), false))));
exitedBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
var failedReceipt = await exitedBridge.Executor.RunDetailedAsync(req);
Check(failedReceipt.Status == ToolRunStatus.ProcessFailed && failedReceipt.CapturedStderr == "parse error" &&
    failedReceipt.ArtifactSha256 is null, "nonzero exit retains bounded stderr without qualifying an artifact");

var timeoutRunner = new StubRunner(async (_, ct) =>
{
    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
    return new ToolProcessResult(0, [], [], false);
});
var timeoutBridge = new ApprovedToolBridge(registry, timeoutRunner);
var shortReq = req with { Timeout = TimeSpan.FromMilliseconds(30) };
timeoutBridge.ApprovalGate.ApproveOnce(shortReq, "render", "studio.tools.execute");
Check((await timeoutBridge.Executor.RunDetailedAsync(shortReq)).Status == ToolRunStatus.TimedOut &&
    timeoutRunner.SawCancellation, "bounded execution timeout propagates to process runner");

var configuredLimitRunner = new StubRunner(async (_, ct) =>
{
    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
    return new ToolProcessResult(0, [], [], false);
});
var configuredLimits = new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal)
{
    ["fake"] = new(30, 4, 1, 8)
};
var configuredLimitBridge = new ApprovedToolBridge(registry, configuredLimitRunner, executionLimits: configuredLimits);
var configuredReq = req with { Timeout = TimeSpan.FromSeconds(1) };
configuredLimitBridge.ApprovalGate.ApproveOnce(configuredReq, "render", "studio.tools.execute");
Check((await configuredLimitBridge.Executor.RunDetailedAsync(configuredReq)).Status == ToolRunStatus.TimedOut &&
      configuredLimitRunner.SawCancellation && configuredLimitRunner.Last?.MaximumOutputBytesPerStream == 4 &&
      configuredLimitRunner.Last?.MaximumInputBytes == 1,
    "machine-local limits tighten deadline, output and input caps in the shared bridge");
var formatProvider = new ApprovedToolProvider("verible-format", "1.2.3", fixture.FileSha,
    fixture.InstallRoot, fixture.Executable, fixture.WorkRoot, [action]);
var formatRunner = new StubRunner((_, _) => Task.FromResult(new ToolProcessResult(0,
    Encoding.UTF8.GetBytes("123456"), [], false)));
var formatLimits = new Dictionary<string, ApprovedToolExecutionLimits>(StringComparer.Ordinal)
{ ["verible"] = new(100, 4, 1, 8) };
var formatBridge = new ApprovedToolBridge(new ApprovedToolRegistry([formatProvider]), formatRunner,
    executionLimits: formatLimits);
var formatRequest = configuredReq with { ToolId = "verible-format" };
formatBridge.ApprovalGate.ApproveOnce(formatRequest, "render", "studio.tools.execute");
Check((await formatBridge.Executor.RunDetailedAsync(formatRequest)).Status == ToolRunStatus.OutputLimitExceeded &&
      formatRunner.Last?.MaximumOutputBytesPerStream == 4,
    "Verible formatter internal provider ID inherits the shared verible profile cap");
Reject(() => new ApprovedToolBridge(registry, executionLimits: new Dictionary<string, ApprovedToolExecutionLimits>
    { ["fake"] = new(300_001, 4, 1, 8) }), "machine-local limit above host hard ceiling rejected");

var uncooperativeRunner = new StubRunner(async (_, _) =>
{
    await Task.Delay(90); // Deliberately ignores the cancellation token and returns a fake success.
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes("late success"), [], false);
});
var uncooperativeBridge = new ApprovedToolBridge(registry, uncooperativeRunner);
uncooperativeBridge.ApprovalGate.ApproveOnce(shortReq, "render", "studio.tools.execute");
var lateSuccess = await uncooperativeBridge.Executor.RunDetailedAsync(shortReq);
Check(lateSuccess.Status == ToolRunStatus.TimedOut && lateSuccess.ArtifactSha256 is null,
    "late process success cannot bypass the shared execution deadline");

var cancellationBridge = new ApprovedToolBridge(registry, timeoutRunner);
cancellationBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
using (var cancel = new CancellationTokenSource())
{
    cancel.CancelAfter(30);
    Check((await cancellationBridge.Executor.RunDetailedAsync(req, cancel.Token)).Status == ToolRunStatus.Cancelled,
        "explicit cancellation propagates to process runner");
}

var childStopped = false;
var childRunner = new StubRunner(async (_, ct) =>
{
    try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
    finally { childStopped = true; } // simulated runaway child attached to runner cancellation
    return new ToolProcessResult(0, [], [], false);
});
var childBridge = new ApprovedToolBridge(registry, childRunner);
childBridge.ApprovalGate.ApproveOnce(shortReq, "render", "studio.tools.execute");
Check((await childBridge.Executor.RunDetailedAsync(shortReq)).Status == ToolRunStatus.TimedOut && childStopped,
    "mock child process runaway is cancelled with bounded runner token");

var alias = Path.Combine(fixture.InstallRoot, "symlink-tool" + (OperatingSystem.IsWindows() ? ".exe" : ""));
try
{
    File.CreateSymbolicLink(alias, fixture.Executable);
    var linked = new ApprovedToolProvider("fake", "1.2.3", fixture.FileSha,
        fixture.InstallRoot, alias, fixture.WorkRoot, [action]);
    var linkedBridge = new ApprovedToolBridge(new ApprovedToolRegistry([linked]), mock);
    linkedBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
    beforeBad = mock.Count;
    Check((await linkedBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked &&
        mock.Count == beforeBad, "symlink executable denied before launch");
}
catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
{
    Console.WriteLine("SKIP: symlink creation not supported by this CI runner");
}

var script = Path.Combine(fixture.InstallRoot, "looks-native");
File.WriteAllText(script, "#!/bin/sh\necho malicious\n");
var scriptBridge = new ApprovedToolBridge(new ApprovedToolRegistry([
    new ApprovedToolProvider("fake", "1.2.3", HexSha("#!/bin/sh\necho malicious\n"),
        fixture.InstallRoot, script, fixture.WorkRoot, [action])]), mock);
scriptBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
beforeBad = mock.Count;
Check((await scriptBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked && mock.Count == beforeBad,
    "shebang script with no extension rejected by native magic check");

var duplexAction = new ApprovedToolAction("language", "studio.tools.language", [],
    TimeSpan.FromSeconds(1), duplex: true);
var duplexRegistry = new ApprovedToolRegistry([fixture.Provider(duplexAction)]);
var duplexRunner = new StubDuplexRunner();
var duplexBridge = new ApprovedToolBridge(duplexRegistry, duplexRunner: duplexRunner);
var duplexRequest = fixture.Request([]);
var callbacks = 0;
Task Session(Stream output, Stream input, CancellationToken token)
{
    callbacks++;
    Check(output.CanRead && input.CanWrite, "approved session receives duplex streams");
    return Task.CompletedTask;
}
Check((await duplexBridge.Executor.RunDuplexAsync(duplexRequest, Session)).Status == ToolRunStatus.Blocked &&
    duplexRunner.Count == 0, "duplex action without approval is blocked");
duplexBridge.ApprovalGate.ApproveOnce(duplexRequest, "language", "studio.tools.language");
Check((await duplexBridge.Executor.RunDetailedAsync(duplexRequest)).Status == ToolRunStatus.Blocked &&
    duplexRunner.Count == 0, "duplex grant cannot run through one-shot executor");
duplexBridge.ApprovalGate.ApproveOnce(duplexRequest, "language", "studio.tools.language");
var duplexResult = await duplexBridge.Executor.RunDuplexAsync(duplexRequest, Session);
Check(duplexResult.Status == ToolRunStatus.CompletedUnqualified && callbacks == 1 &&
    duplexRunner.Count == 1 && duplexResult.ArtifactSha256 is null &&
    duplexResult.ExecutableSha256 == fixture.FileSha,
    "approved duplex session returns only unqualified pinned receipt");
Check((await duplexBridge.Executor.RunDuplexAsync(duplexRequest, Session)).Status == ToolRunStatus.Blocked &&
    duplexRunner.Count == 1, "duplex approval is single-use");
var absentDuplex = new ApprovedToolBridge(duplexRegistry);
absentDuplex.ApprovalGate.ApproveOnce(duplexRequest, "language", "studio.tools.language");
Check((await absentDuplex.Executor.RunDuplexAsync(duplexRequest, Session)).Status == ToolRunStatus.Blocked,
    "duplex is blocked when the host has no confinement broker");
foreach (var failure in new Exception[] { new System.Runtime.InteropServices.COMException("injected"),
    new PlatformNotSupportedException("injected") })
{
    var failingRunner = new StubRunner((_, _) => Task.FromException<ToolProcessResult>(failure));
    var failingBridge = new ApprovedToolBridge(registry, failingRunner);
    failingBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
    Check((await failingBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked &&
        (await failingBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked && failingRunner.Count == 1,
        $"one-shot {failure.GetType().Name} blocks and consumes approval");
    var failingDuplex = new FailingDuplexRunner(failure);
    var failingDuplexBridge = new ApprovedToolBridge(duplexRegistry, duplexRunner: failingDuplex);
    failingDuplexBridge.ApprovalGate.ApproveOnce(duplexRequest, "language", "studio.tools.language");
    var failureReceipt = await failingDuplexBridge.Executor.RunDuplexAsync(duplexRequest, Session);
    Check(failureReceipt.Status == ToolRunStatus.Blocked && failureReceipt.Diagnostic.Contains(failure.GetType().Name) &&
        (await failingDuplexBridge.Executor.RunDuplexAsync(duplexRequest, Session)).Status == ToolRunStatus.Blocked &&
        failingDuplex.Count == 1, $"duplex {failure.GetType().Name} blocks and consumes approval");
}
var wrongPinProvider = new ApprovedToolProvider("fake", "1.2.3", new string('0', 64),
    fixture.InstallRoot, fixture.Executable, fixture.WorkRoot, [duplexAction]);
var wrongPinBridge = new ApprovedToolBridge(new ApprovedToolRegistry([wrongPinProvider]), duplexRunner: duplexRunner);
wrongPinBridge.ApprovalGate.ApproveOnce(duplexRequest, "language", "studio.tools.language");
Check((await wrongPinBridge.Executor.RunDuplexAsync(duplexRequest, Session)).Status == ToolRunStatus.Blocked &&
    duplexRunner.Count == 1, "duplex pin mismatch is blocked before broker invocation");
duplexRunner.WaitForCancellation = true;
var duplexTimeout = duplexRequest with { Timeout = TimeSpan.FromMilliseconds(30) };
duplexBridge.ApprovalGate.ApproveOnce(duplexTimeout, "language", "studio.tools.language");
Check((await duplexBridge.Executor.RunDuplexAsync(duplexTimeout, Session)).Status == ToolRunStatus.TimedOut &&
    duplexRunner.SawCancellation, "duplex deadline cancels the broker");
duplexBridge.ApprovalGate.ApproveOnce(duplexRequest, "language", "studio.tools.language");
using (var cancel = new CancellationTokenSource())
{
    cancel.CancelAfter(30);
    Check((await duplexBridge.Executor.RunDuplexAsync(duplexRequest, Session, cancel.Token)).Status ==
        ToolRunStatus.Cancelled && duplexRunner.SawCancellation, "duplex cancellation reaches the broker");
}

File.Delete(fixture.Executable);
var missingBridge = new ApprovedToolBridge(registry, mock);
missingBridge.ApprovalGate.ApproveOnce(req, "render", "studio.tools.execute");
Check((await missingBridge.Executor.RunDetailedAsync(req)).Status == ToolRunStatus.Blocked,
    "missing pinned executable safely blocked");

var inventoryPath = Path.Combine(fixture.WorkRoot, "installation-report.json");
var profilePath = Path.Combine(fixture.WorkRoot, "external-tools.local.json");
var hintRoot = Path.Combine(fixture.WorkRoot, "hint-layout");
var hintApp = Path.Combine(hintRoot, "Studio", "bin", "app");
var hintConfig = Path.Combine(hintRoot, "Studio", "config");
var hintExternal = Path.Combine(hintRoot, "CircuitWeave ExTool");
var hintUserProfile = Path.Combine(hintRoot, "user", "external-tools.local.json");
Directory.CreateDirectory(hintApp);
Directory.CreateDirectory(hintConfig);
Directory.CreateDirectory(hintExternal);
var expectedHintProfile = Path.Combine(hintConfig, "external-tools.local.json");
var expectedHintReport = Path.Combine(hintExternal, "installation-report.json");
var expectedDownloadReport = Path.Combine(hintExternal, "download-report.json");
await File.WriteAllTextAsync(expectedHintProfile, "{}");
await File.WriteAllTextAsync(expectedHintReport, "{}");
Check(InstallationReportPathHint.Find(hintApp) == expectedHintReport &&
      InstallationReportPathHint.FindProfile(hintApp, hintUserProfile) == expectedHintProfile,
    "installation and profile hints resolve from the application tree");
var invalidHintProfile = Path.Combine(fixture.WorkRoot, "invalid-hint", "external-tools.local.json");
var invalidHintStartup = await ExternalToolStartupSettingsLoader.LoadAsync("bad\0startup-path", invalidHintProfile);
Check(invalidHintStartup.NeedsSetup && invalidHintStartup.Problem is not null &&
      !Directory.Exists(Path.GetDirectoryName(invalidHintProfile)) &&
      !invalidHintStartup.Problem.Contains(fixture.WorkRoot, StringComparison.OrdinalIgnoreCase),
    "invalid startup hint path becomes safe setup state without scaffolding or path disclosure");
string publishedGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, hintUserProfile);
Check(publishedGuidance.Contains("not included in this published application", StringComparison.Ordinal) &&
      !publishedGuidance.Contains("Install-ExternalTools.ps1' -Profile", StringComparison.Ordinal),
    "first-run guidance does not offer an unusable repository-relative script from a published app");
string portableRoot = Path.Combine(hintRoot, "Portable");
string portableApp = Path.Combine(portableRoot, "Studio", "bin");
Directory.CreateDirectory(portableApp);
string portableGuidance = ExternalToolSetupGuidance.BuildMessage(portableApp, hintUserProfile);
Check(portableGuidance.Contains(hintExternal, StringComparison.Ordinal) &&
      portableGuidance.Contains("download-report.json", StringComparison.Ordinal) &&
      !portableGuidance.Contains("CircuitWeave_External_Tools_Downloader", StringComparison.Ordinal),
    "first-run guidance points to the external-tools installation root and report");
string hintCheckout = Path.Combine(hintRoot, "Studio");
string hintScripts = Path.Combine(hintCheckout, "eng", "external-tools");
Directory.CreateDirectory(hintScripts);
await File.WriteAllTextAsync(Path.Combine(hintScripts, "Install-ExternalTools.ps1"), "# fixture");
await File.WriteAllTextAsync(Path.Combine(hintScripts, "New-ExternalToolProfile.ps1"), "# fixture");
string checkoutGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, hintUserProfile);
Check(checkoutGuidance.Contains(Path.Combine(hintScripts, "Install-ExternalTools.ps1"), StringComparison.Ordinal) &&
      checkoutGuidance.Contains("To explicitly install the selected core profile", StringComparison.Ordinal) &&
      checkoutGuidance.Contains("-Profile core -Destination", StringComparison.Ordinal) &&
      checkoutGuidance.Contains($"& '{Path.Combine(hintScripts, "Install-ExternalTools.ps1")}' -Profile core -Destination '{hintExternal}' -Install", StringComparison.Ordinal) &&
      checkoutGuidance.Contains($"& '{Path.Combine(hintScripts, "New-ExternalToolProfile.ps1")}' -ExToolRoot", StringComparison.Ordinal) &&
      checkoutGuidance.Contains($"-OutputPath '{hintUserProfile}'", StringComparison.Ordinal) &&
      !checkoutGuidance.Contains("& ''", StringComparison.Ordinal),
    "first-run guidance provides verified absolute commands when scripts exist in a nearby checkout");
string nonDefaultReport = Path.Combine(hintRoot, "Alternate ExTool", "installation-report.json");
string existingInstallGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, hintUserProfile,
    nonDefaultReport, hasInstallationDeclarations: true);
Check(existingInstallGuidance.Contains("If its declared files are present", StringComparison.Ordinal) &&
      existingInstallGuidance.Contains("you do not need to reinstall it", StringComparison.Ordinal) &&
      existingInstallGuidance.Contains($"-ExToolRoot '{Path.GetDirectoryName(nonDefaultReport)}'", StringComparison.Ordinal) &&
      existingInstallGuidance.Contains($"-OutputPath '{hintUserProfile}'", StringComparison.Ordinal) &&
      !existingInstallGuidance.Contains("-Profile core -Destination", StringComparison.Ordinal),
    "first-run guidance pins an existing non-default install directly without suggesting a reinstall");
Check(checkoutGuidance.Contains(hintExternal, StringComparison.Ordinal) &&
      !checkoutGuidance.Contains("Download-EDA-Tools.ps1", StringComparison.Ordinal),
    "checkout startup guidance references the installation directory, not the downloader");
string quotedProfilePath = Path.Combine(hintRoot, "user's profile", "external-tools.local.json");
string quotedPathGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, quotedProfilePath);
Check(quotedPathGuidance.Contains("-OutputPath '" + quotedProfilePath.Replace("'", "''", StringComparison.Ordinal) + "'",
        StringComparison.Ordinal),
    "first-run PowerShell guidance escapes apostrophes in a user profile path");
Directory.CreateDirectory(Path.GetDirectoryName(hintUserProfile)!);
await File.WriteAllTextAsync(hintUserProfile, "{}");
Check(InstallationReportPathHint.FindProfile(hintApp, hintUserProfile) == hintUserProfile,
    "per-user profile takes precedence over a nearby checkout profile");
Check(PathHintProbe.ExistsOrInaccessible("profile.json", _ => FileAttributes.Normal) &&
      !PathHintProbe.ExistsOrInaccessible("missing.json", _ => throw new FileNotFoundException()) &&
      PathHintProbe.ExistsOrInaccessible("denied.json", _ => throw new UnauthorizedAccessException()) &&
      PathHintProbe.ExistsOrInaccessible("io-error.json", _ => throw new IOException()),
    "path hints distinguish missing files from inaccessible candidates without falling back");
string deniedUserProfile = InstallationReportPathHint.FindProfileCore(hintApp, hintUserProfile,
    path => PathHintProbe.ExistsOrInaccessible(path, candidate =>
        string.Equals(candidate, hintUserProfile, StringComparison.Ordinal)
            ? throw new UnauthorizedAccessException()
            : throw new FileNotFoundException()));
Check(deniedUserProfile == hintUserProfile,
    "an inaccessible higher-priority user profile is retained instead of selecting a checkout fallback");
File.Delete(hintUserProfile);
var defaultHint = InstallationReportPathHint.Find();
var defaultProfileHint = InstallationReportPathHint.FindProfile();
var originalDirectory = Environment.CurrentDirectory;
try
{
    Environment.CurrentDirectory = hintApp;
    Check(InstallationReportPathHint.Find() == defaultHint &&
          InstallationReportPathHint.FindProfile() == defaultProfileHint,
        "default setup hints do not depend on process working directory");
}
finally { Environment.CurrentDirectory = originalDirectory; }
await File.WriteAllTextAsync(expectedHintReport, "{\"entries\":{\"demo\":{\"kind\":\"source-only\",\"status\":\"declared\",\"version\":\"1\"}}}");
var downloadReportFixture = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalDownloadReportReader.Schema,
    generated_at_utc = "2026-11-14T00:00:00Z",
    tools = new object[]
    {
        new { id = "oss-cad-suite", priority = "P1", mode = "bundle", included_in = "oss-cad-suite",
            note = "Bundled runtime inventory only", reason = "Covered by pinned package", group = "baseline", platform = "windows", kind = "binary-archive",
            status = "downloaded", version = "2026-11-12", filename = "oss-cad-suite.tgz",
            local_path = Path.Combine(hintExternal, "downloads", "oss-cad-suite", "oss-cad-suite.tgz"), sha256 = new string('a', 64),
            bytes = 123L, upstream_verified = true, url = "https://example.invalid/?token=never-display" },
        new { id = "verible", group = "baseline", priority = "P2", mode = "github", included_in = "",
            note = "", reason = "", platform = "auto", kind = "binary-archive", status = "error",
            version = "", filename = "", local_path = "", sha256 = "", bytes = 0L, upstream_verified = false,
            error = "private-error-detail-never-display" }
    }
});
await File.WriteAllTextAsync(expectedDownloadReport, downloadReportFixture);
string isolatedOutput = Path.Combine(fixture.WorkRoot, "isolated-app-output", "win-x64");
Directory.CreateDirectory(isolatedOutput);
string isolatedProfilePath = Path.Combine(fixture.WorkRoot, "isolated-user-profile.json");
await File.WriteAllTextAsync(isolatedProfilePath, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = expectedHintReport,
    tools = Array.Empty<object>()
}));
Check(ExternalDownloadReportPathHint.Find(isolatedOutput).Length == 0,
    "temporary app-output layout has no adjacent downloader-report hint");
var isolatedProfileStartup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    isolatedOutput, isolatedProfilePath);
Check(isolatedProfileStartup.ReportPath == expectedHintReport &&
      isolatedProfileStartup.DownloadReportPath == expectedDownloadReport &&
      isolatedProfileStartup.DownloadedArtifacts.Count == 2 &&
      isolatedProfileStartup.DownloadReportState == ExternalDownloadReportState.Loaded,
    "startup follows the operator-selected installation report to adjacent optional download metadata from an isolated app output");
var firstRunProfile = Path.Combine(fixture.WorkRoot, "first-run", "external-tools.local.json");
Directory.CreateDirectory(Path.GetDirectoryName(firstRunProfile)!);
var passiveFirstRunProfile = Path.Combine(fixture.WorkRoot, "passive-first-run", "external-tools.local.json");
var passiveFirstRun = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(hintApp, passiveFirstRunProfile);
Check(passiveFirstRun.NeedsSetup && !passiveFirstRun.CreatedProfile && passiveFirstRun.Profile is null &&
      passiveFirstRun.Problem is not null && !File.Exists(passiveFirstRunProfile) &&
      !Directory.Exists(Path.GetDirectoryName(passiveFirstRunProfile)),
    "passive startup inspection reports a missing first-run profile without creating it or its parent directory");
var startupSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Console.WriteLine($"First-run fixture diagnostics: setup={startupSettings.NeedsSetup}; problem={startupSettings.Problem}; limits={startupSettings.Profile?.ExecutionLimits?.Count}; declarations={startupSettings.Declarations.Count}; downloads={startupSettings.DownloadedArtifacts.Count}; state={startupSettings.DownloadReportState}");
Check(startupSettings.CreatedProfile && startupSettings.Profile?.Tools.Count == 0 &&
      startupSettings.Declarations.Count == 1 && startupSettings.Problem is null && File.Exists(firstRunProfile) &&
      startupSettings.Profile.ExecutionLimits?.Count == 11 &&
      startupSettings.Profile.ExecutionLimits["slang-server"].MaximumInputBytes == 112 * 1024 * 1024 &&
      startupSettings.DownloadReportPath == expectedDownloadReport && startupSettings.DownloadedArtifacts.Count == 2 &&
      startupSettings.DownloadReportState == ExternalDownloadReportState.Loaded &&
      startupSettings.DownloadedArtifacts[0].UpstreamVerified && startupSettings.DownloadedArtifacts[1].Status == "error" &&
      startupSettings.DownloadedArtifacts[0].Mode == "bundle" &&
      startupSettings.DownloadedArtifacts[0].IncludedIn == "oss-cad-suite" &&
      startupSettings.DownloadedArtifacts[0].Priority == "P1",
    "first-run startup loads settings, install declarations, and adjacent download metadata without approval");
var missingOverrideParent = Path.Combine(fixture.WorkRoot, "override-parent-must-not-be-created", "external-tools.local.json");
var missingOverrideSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, missingOverrideParent);
Check(missingOverrideSettings.NeedsSetup && missingOverrideSettings.Profile is null &&
      !Directory.Exists(Path.GetDirectoryName(missingOverrideParent)!),
    "explicit profile override never creates a missing parent folder");
var nonCanonicalOverride = Path.Combine(fixture.WorkRoot, "unused", "..", "override-escape", "external-tools.local.json");
var nonCanonicalOverrideSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, nonCanonicalOverride);
Check(nonCanonicalOverrideSettings.NeedsSetup && nonCanonicalOverrideSettings.Profile is null &&
      !Directory.Exists(Path.Combine(fixture.WorkRoot, "override-escape")),
    "noncanonical explicit profile override is rejected before filesystem creation");
var directoryOverrideSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, fixture.WorkRoot);
Check(directoryOverrideSettings.NeedsSetup && directoryOverrideSettings.Profile is null &&
      !Directory.EnumerateFiles(fixture.WorkRoot, "*.tmp", SearchOption.TopDirectoryOnly).Any(),
    "existing directory cannot be used as a profile file or receive a scaffold temp file");
var linkedProfileParent = Path.Combine(fixture.WorkRoot, "profile-override-linked-parent");
var linkedProfileTarget = Path.Combine(fixture.WorkRoot, "profile-override-link-target");
Directory.CreateDirectory(linkedProfileTarget);
bool profileDirectoryLinkCreated = false;
try
{
    Directory.CreateSymbolicLink(linkedProfileParent, linkedProfileTarget);
    profileDirectoryLinkCreated = true;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
    System.Security.SecurityException or PlatformNotSupportedException)
{
    Console.WriteLine("SKIP profile override reparse negatives (host privilege unavailable)");
}
if (profileDirectoryLinkCreated)
{
    string throughLinkedParent = Path.Combine(linkedProfileParent, "external-tools.local.json");
    var linkedParentSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, throughLinkedParent);
    Check(linkedParentSettings.NeedsSetup && linkedParentSettings.Profile is null &&
          !File.Exists(Path.Combine(linkedProfileTarget, "external-tools.local.json")),
        "explicit profile override refuses reparse parent before writing a scaffold");

    string sentinelProfile = Path.Combine(linkedProfileTarget, "profile-sentinel.json");
    await File.WriteAllTextAsync(sentinelProfile, "profile sentinel");
    string linkedProfileFile = Path.Combine(fixture.WorkRoot, "profile-override-linked-file.json");
    File.CreateSymbolicLink(linkedProfileFile, sentinelProfile);
    var linkedFileSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, linkedProfileFile);
    Check(linkedFileSettings.NeedsSetup && linkedFileSettings.Profile is null &&
          await File.ReadAllTextAsync(sentinelProfile) == "profile sentinel",
        "explicit profile override refuses a linked profile file without changing its target");
}
Check(startupSettings.DownloadedArtifacts[0].Note == "Bundled runtime inventory only" &&
      startupSettings.DownloadedArtifacts[0].Reason == "Covered by pinned package" &&
      startupSettings.DownloadedArtifacts[1].Error == "private-error-detail-never-display",
    "bounded bundle and download-status details remain descriptive metadata");
string profileParentFile = Path.Combine(fixture.WorkRoot, "profile-parent-is-file");
await File.WriteAllTextAsync(profileParentFile, "blocking file");
ExternalToolStartupSettings blockedProfileCreation = await ExternalToolStartupSettingsLoader.LoadAsync(
    hintApp, Path.Combine(profileParentFile, "external-tools.local.json"));
Check(blockedProfileCreation.Problem is not null && blockedProfileCreation.Profile is null &&
      blockedProfileCreation.Problem.Contains("folder", StringComparison.OrdinalIgnoreCase) &&
      !blockedProfileCreation.Problem.Contains(profileParentFile, StringComparison.OrdinalIgnoreCase),
    "explicit profile override with a non-directory parent returns safe setup state without creating parents or leaking paths");
string accessDeniedSetup = ExternalToolSetupDiagnostics.DescribeProfileFailure(
    new UnauthorizedAccessException(@"C:\private-user-profile\external-tools.local.json"));
Check(accessDeniedSetup.Contains("Access denied", StringComparison.Ordinal) &&
      accessDeniedSetup.Contains("permissions", StringComparison.OrdinalIgnoreCase) &&
      !accessDeniedSetup.Contains(@"C:\private-user-profile", StringComparison.OrdinalIgnoreCase),
    "permission-denied setup guidance is actionable and does not echo the selected absolute path");
string filteredDownloadJson = System.Text.Json.JsonSerializer.Serialize(startupSettings.DownloadedArtifacts);
Check(!filteredDownloadJson.Contains("example.invalid", StringComparison.Ordinal) &&
      !filteredDownloadJson.Contains("token=", StringComparison.Ordinal),
    "download report reader discards signed URL fields");
await File.WriteAllTextAsync(expectedDownloadReport, "{\"schema\":\"wrong\",\"tools\":[]}");
var corruptDownloadStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(corruptDownloadStartup.Problem is null && corruptDownloadStartup.DownloadReportProblem is not null &&
      corruptDownloadStartup.Profile?.ExecutionLimits?.Count == 11 &&
      corruptDownloadStartup.DownloadReportState == ExternalDownloadReportState.Blocked,
    "malformed optional downloader metadata does not block primary startup settings");
await File.WriteAllTextAsync(expectedDownloadReport, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalDownloadReportReader.Schema,
    tools = Array.Empty<object>()
}));
var emptyDownloadStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(emptyDownloadStartup.DownloadReportState == ExternalDownloadReportState.Loaded &&
      emptyDownloadStartup.DownloadedArtifacts.Count == 0,
    "valid empty downloader inventory is distinguished from a missing report");
string noDownloaderApp = Path.Combine(fixture.WorkRoot, "no-downloader", "Studio", "bin");
Directory.CreateDirectory(noDownloaderApp);
var missingDownloadStartup = await ExternalToolStartupSettingsLoader.LoadAsync(noDownloaderApp, firstRunProfile);
Check(missingDownloadStartup.DownloadReportState == ExternalDownloadReportState.Loaded &&
      missingDownloadStartup.DownloadReportPath == expectedDownloadReport &&
      missingDownloadStartup.DownloadedArtifacts.Count == 0,
    "operator profile resolves a valid empty adjacent downloader inventory despite an isolated app output");
string noMetadataRoot = Path.Combine(fixture.WorkRoot, "no-metadata-install");
Directory.CreateDirectory(noMetadataRoot);
string installReportWithoutMetadata = Path.Combine(noMetadataRoot, "installation-report.json");
await File.WriteAllTextAsync(installReportWithoutMetadata, "{\"entries\":{}}");
string noMetadataProfile = Path.Combine(fixture.WorkRoot, "no-metadata-profile.json");
await File.WriteAllTextAsync(noMetadataProfile, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = installReportWithoutMetadata,
    tools = Array.Empty<object>()
}));
var genuinelyMissingDownloadStartup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    noDownloaderApp, noMetadataProfile);
Check(genuinelyMissingDownloadStartup.DownloadReportState == ExternalDownloadReportState.NotFound &&
      genuinelyMissingDownloadStartup.DownloadReportPath.Length == 0 &&
      genuinelyMissingDownloadStartup.DownloadedArtifacts.Count == 0,
    "absent downloader report beside the operator-selected installation remains distinct from a loaded empty inventory");
await File.WriteAllTextAsync(expectedDownloadReport, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalDownloadReportReader.Schema,
    tools = new[] { new { id = "tool", status = "downloaded", version = "safe\u202Eexe", sha256 = "" } }
}));
try
{
    await ExternalDownloadReportReader.ReadAsync(expectedDownloadReport);
    Check(false, "bidi controls in downloader display metadata rejected");
}
catch (InvalidDataException) { Check(true, "bidi controls in downloader display metadata rejected"); }
await File.WriteAllTextAsync(expectedDownloadReport, downloadReportFixture);
var nextStartupSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(!nextStartupSettings.CreatedProfile && nextStartupSettings.Profile?.Tools.Count == 0 && nextStartupSettings.Problem is null,
    "subsequent startup loads existing JSON without recreating it");
var veribleExecutable = Path.Combine(hintApp, "verible.exe");
var veribleFormatExecutable = Path.Combine(hintApp, "verible-verilog-format.exe");
var circtExecutable = Path.Combine(hintApp, "circt-opt.exe");
var circtRuntimeDll = Path.Combine(hintApp, "CIRCTArcRuntime.dll");
await File.WriteAllTextAsync(veribleExecutable, "availability fixture only; not a verified executable");
await File.WriteAllTextAsync(veribleFormatExecutable, "availability fixture only; not a verified executable");
await File.WriteAllTextAsync(circtExecutable, "availability fixture only; not a verified executable");
await File.WriteAllTextAsync(circtRuntimeDll, "fixture runtime DLL bytes");
var circtExeHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(circtExecutable)));
var circtDllHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(circtRuntimeDll)));
var veribleFormatHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(veribleFormatExecutable)));
var circtFixtureHashes = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["circt-opt.exe"] = circtExeHash, ["CIRCTArcRuntime.dll"] = circtDllHash
};
var circtFixtureIdentity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
    string.Join('\n', circtFixtureHashes.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + ":" + x.Value)) + "\n")));
var circtRuntimeFixture = new { libraryDirectory = hintApp, identitySha256 = circtFixtureIdentity, fileSha256 = circtFixtureHashes };
await File.WriteAllTextAsync(expectedHintReport, System.Text.Json.JsonSerializer.Serialize(new
{
    entries = new Dictionary<string, object>
    {
        ["verible"] = new { kind = "binary-archive", status = "extracted", version = "1", executable = veribleExecutable },
        ["circt"] = new { kind = "binary-archive", status = "extracted", version = "2", executable = circtExecutable },
        ["verilator"] = new { kind = "binary-archive", status = "extracted", version = "suite-release",
            executable = Path.Combine(hintApp, "verilator_bin.exe"), packageId = "oss-cad-suite" }
    }
}));
string partialProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema, installationReport = expectedHintReport,
    tools = new[] { new { id = "verible", version = "1", executable = veribleExecutable, sha256 = new string('A', 64) } }
});
await File.WriteAllTextAsync(firstRunProfile, partialProfile);
var partialStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(partialStartup.Profile?.Tools.All(t => !t.Id.Equals("circt", StringComparison.OrdinalIgnoreCase)) == true &&
      partialStartup.Problem?.Contains("circt", StringComparison.OrdinalIgnoreCase) != true &&
      partialStartup.Problem?.Contains("verilator", StringComparison.OrdinalIgnoreCase) != true,
    "unpinned inventory-only CIRCT and Verilator declarations do not invalidate an unrelated configured provider");
string completeProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema, installationReport = expectedHintReport,
    circtRuntime = circtRuntimeFixture,
    tools = new[]
    {
        new { id = "verible", version = "1", executable = veribleExecutable, sha256 = new string('A', 64) },
        new { id = "verible-format", version = "1", executable = veribleFormatExecutable, sha256 = veribleFormatHash },
        new { id = "circt", version = "2", executable = circtExecutable, sha256 = circtExeHash }
    }
});
await File.WriteAllTextAsync(firstRunProfile, completeProfile);
var completeStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Console.WriteLine($"CIRCT startup fixture diagnostics: setup={completeStartup.NeedsSetup}; problem={completeStartup.Problem}; runtimeFiles={completeStartup.Profile?.CirctRuntime?.FileSha256.Count}; limits={completeStartup.Profile?.ExecutionLimits?.Count}");
Check(!completeStartup.NeedsSetup && completeStartup.Problem is null &&
      completeStartup.Profile?.Tools.All(t => !t.Id.Equals("verilator", StringComparison.OrdinalIgnoreCase)) == true &&
      completeStartup.Profile?.Tools.Single(t => t.Id == "verible-format").ExecutableSha256 == veribleFormatHash &&
      completeStartup.Profile?.ExecutionLimits?.Count == 11 &&
      completeStartup.Profile.CirctRuntime?.FileSha256.Count == 2 &&
      completeStartup.Profile.ExecutionLimits["circt"].MaximumDurationMilliseconds == 10_000 &&
      completeStartup.Profile.ExecutionLimits["yosys"].MaximumDurationMilliseconds == 20_000,
    "startup accepts typed CIRCT runtime pins and ignores unpinned Verilator inventory when validating configured providers");
string emptyPinsProfilePath = Path.Combine(fixture.WorkRoot, "empty-pins-profile", "external-tools.local.json");
Directory.CreateDirectory(Path.GetDirectoryName(emptyPinsProfilePath)!);
await File.WriteAllTextAsync(emptyPinsProfilePath, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = expectedHintReport,
    tools = Array.Empty<object>()
}));
ExternalToolStartupSettings emptyPinsStartup = await ExternalToolStartupSettingsLoader.LoadAsync(
    hintApp, emptyPinsProfilePath);
string emptyPinsGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, emptyPinsStartup);
Check(emptyPinsStartup.NeedsSetup && emptyPinsStartup.Declarations.Any(item =>
          item.Kind == "binary-archive" && item.Status == "extracted") &&
      emptyPinsGuidance.Contains("If its declared files are present", StringComparison.Ordinal) &&
      emptyPinsGuidance.Contains("you do not need to reinstall it", StringComparison.Ordinal) &&
      emptyPinsGuidance.Contains(expectedHintReport, StringComparison.Ordinal) &&
      !emptyPinsGuidance.Contains("-Profile core -Destination", StringComparison.Ordinal),
    "first-run startup guidance uses loaded installation declarations and never recommends reinstalling an existing declared installation");
string noFormatterProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema, installationReport = expectedHintReport,
    circtRuntime = circtRuntimeFixture,
    tools = new[]
    {
        new { id = "verible", version = "1", executable = veribleExecutable, sha256 = new string('A', 64) },
        new { id = "circt", version = "2", executable = circtExecutable, sha256 = circtExeHash }
    }
});
await File.WriteAllTextAsync(firstRunProfile, noFormatterProfile);
var missingFormatterPin = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(missingFormatterPin.NeedsSetup && missingFormatterPin.Problem?.Contains("verible-format", StringComparison.Ordinal) == true,
    "startup requires a separate formatter pin when the installed sibling exists");
string wrongFormatterVersion = completeProfile.Replace(
    "\"id\":\"verible-format\",\"version\":\"1\"",
    "\"id\":\"verible-format\",\"version\":\"2\"", StringComparison.Ordinal);
await File.WriteAllTextAsync(firstRunProfile, wrongFormatterVersion);
var staleFormatterPin = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(staleFormatterPin.NeedsSetup && staleFormatterPin.Problem?.Contains("verible-format", StringComparison.Ordinal) == true,
    "startup rejects a formatter pin with a different package version");
string staleFormatterGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, staleFormatterPin);
Check(staleFormatterGuidance.Contains("local profile already contains tool pins", StringComparison.Ordinal) &&
      staleFormatterGuidance.Contains("missing, stale or mismatched", StringComparison.Ordinal) &&
      staleFormatterGuidance.Contains("do not reinstall or overwrite the profile", StringComparison.Ordinal) &&
      !staleFormatterGuidance.Contains("create local pins by hashing", StringComparison.Ordinal),
    "stale declared-version guidance directs operators to review existing pins without regenerating or reinstalling");
await File.WriteAllTextAsync(firstRunProfile, completeProfile);
string formatAliasProfilePath = Path.Combine(fixture.WorkRoot, "verible-format-alias-profile.json");
await File.WriteAllTextAsync(formatAliasProfilePath, completeProfile.Replace("verible-verilog-format.exe", "verible-verilog-lint.exe", StringComparison.Ordinal));
try
{
    await ExternalToolProfileReader.ReadAsync(formatAliasProfilePath);
    Check(false, "Verible formatter profile rejects lint executable alias");
}
catch (InvalidDataException) { Check(true, "Verible formatter profile rejects lint executable alias"); }
var circtAliasProfilePath = Path.Combine(fixture.WorkRoot, "circt-alias-profile.json");
await File.WriteAllTextAsync(circtAliasProfilePath, completeProfile.Replace("circt-opt.exe", "firtool.exe", StringComparison.Ordinal));
try
{
    await ExternalToolProfileReader.ReadAsync(circtAliasProfilePath);
    Check(false, "CIRCT profile rejects firtool alias as executable identity");
}
catch (InvalidDataException) { Check(true, "CIRCT profile rejects firtool alias as executable identity"); }
File.Delete(circtRuntimeDll);
var removedCirctRuntimeStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(removedCirctRuntimeStartup.NeedsSetup &&
      removedCirctRuntimeStartup.Problem?.Contains("CIRCT runtime file unavailable", StringComparison.Ordinal) == true,
    "startup reports a missing CIRCT runtime DLL even when its profile digest is unchanged");
await File.WriteAllTextAsync(circtRuntimeDll, "fixture runtime DLL bytes");
File.Delete(circtExecutable);
var removedExecutableStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(removedExecutableStartup.NeedsSetup &&
      removedExecutableStartup.Problem?.Contains("circt executable unavailable", StringComparison.Ordinal) == true,
    "startup reports a deleted executable even when report and profile metadata agree");
await File.WriteAllTextAsync(circtExecutable, "availability fixture only");
var cancelledProfile = Path.Combine(fixture.WorkRoot, "cancelled-first-run", "external-tools.local.json");
using (var startupCancellation = new CancellationTokenSource())
{
    startupCancellation.Cancel();
    try
    {
        await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, cancelledProfile, startupCancellation.Token);
        Check(false, "cancelled startup does not scaffold a profile");
    }
    catch (OperationCanceledException)
    {
        Check(!Directory.Exists(Path.GetDirectoryName(cancelledProfile)), "cancelled startup does not scaffold a profile");
    }
}
string stalePathProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema, installationReport = expectedHintReport,
    tools = new[]
    {
        new { id = "verible", version = "1", executable = veribleExecutable, sha256 = new string('A', 64) },
        new { id = "circt", version = "2", executable = Path.Combine(fixture.WorkRoot, "stale-circt-bin", "circt-opt.exe"), sha256 = new string('B', 64) }
    }
});
await File.WriteAllTextAsync(firstRunProfile, stalePathProfile);
var stalePathStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(stalePathStartup.NeedsSetup && stalePathStartup.Problem?.Contains("circt", StringComparison.Ordinal) == true,
    "startup marks a report/profile executable path mismatch as setup-required");
await File.WriteAllTextAsync(firstRunProfile, completeProfile.Replace("\"version\":\"2\"", "\"version\":\"stale\"", StringComparison.Ordinal));
var staleVersionStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(staleVersionStartup.NeedsSetup && staleVersionStartup.Problem?.Contains("circt", StringComparison.Ordinal) == true,
    "startup marks a report/profile version mismatch as setup-required");
var suiteRoot = Path.Combine(hintExternal, "oss-cad-suite");
var suiteBin = Path.Combine(suiteRoot, "bin");
var suiteLib = Path.GetFullPath(Path.Combine(suiteRoot, "lib"));
var suiteYosys = Path.GetFullPath(Path.Combine(suiteBin, "yosys.exe"));
var suiteGtkWave = Path.GetFullPath(Path.Combine(suiteBin, "gtkwave.exe"));
await File.WriteAllTextAsync(expectedHintReport, System.Text.Json.JsonSerializer.Serialize(new
{
    entries = new Dictionary<string, object>
    {
        ["oss-cad-suite"] = new { kind = "binary-archive", status = "extracted", version = "bundle-1", executable = suiteYosys }
    }
}));
var suiteYosysHashes = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["yosys.exe"] = new string('C', 64), ["libgcc_s_seh-1.dll"] = new string('1', 64),
    ["libwinpthread-1.dll"] = new string('2', 64), ["libstdc++-6.dll"] = new string('3', 64),
    ["libffi-8.dll"] = new string('4', 64), ["libreadline8.dll"] = new string('5', 64),
    ["libtermcap-0.dll"] = new string('6', 64), ["tcl86.dll"] = new string('7', 64),
    ["zlib1.dll"] = new string('8', 64)
};
var suiteYosysCanonical = string.Join('\n', suiteYosysHashes.OrderBy(x => x.Key, StringComparer.Ordinal)
    .Select(x => x.Key + ":" + x.Value)) + "\n";
var suiteYosysIdentity = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(suiteYosysCanonical)));
var suiteGtkHashes = new Dictionary<string, string>(StringComparer.Ordinal)
{
    ["bin/gtkwave.exe"] = new string('A', 64), ["lib/runtime.dll"] = new string('B', 64)
};
var suiteGtkCanonical = string.Join('\n', suiteGtkHashes.OrderBy(x => x.Key, StringComparer.Ordinal)
    .Select(x => x.Key + ":" + x.Value)) + "\n";
var suiteGtkIdentity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(suiteGtkCanonical)));
var missingYosysVersionProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = expectedHintReport,
    tools = new[]
    {
        new { id = "oss-cad-suite", version = "bundle-1", executable = suiteYosys, sha256 = suiteYosysHashes["yosys.exe"] },
        new { id = "gtkwave", version = "4.0.0-prealpha", executable = suiteGtkWave, sha256 = suiteGtkHashes["bin/gtkwave.exe"] }
    },
    gtkWaveRuntime = new { libraryDirectory = suiteLib, identitySha256 = suiteGtkIdentity, fileSha256 = suiteGtkHashes },
    yosysRuntime = new { libraryDirectory = suiteLib, identitySha256 = suiteYosysIdentity, fileSha256 = suiteYosysHashes }
});
await File.WriteAllTextAsync(firstRunProfile, missingYosysVersionProfile);
var missingYosysVersionStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(missingYosysVersionStartup.NeedsSetup &&
      missingYosysVersionStartup.Problem?.Contains("Yosys expected version", StringComparison.Ordinal) == true,
    "startup requests setup when Yosys runtime profile omits its expected version");
Directory.CreateDirectory(suiteBin);
Directory.CreateDirectory(suiteLib);
await File.WriteAllTextAsync(suiteYosys, "availability fixture only");
await File.WriteAllTextAsync(suiteGtkWave, "availability fixture only");
foreach (string name in suiteYosysHashes.Keys.Where(x => x != "yosys.exe"))
    await File.WriteAllTextAsync(Path.Combine(suiteLib, name), "availability fixture only");
await File.WriteAllTextAsync(Path.Combine(suiteLib, "runtime.dll"), "availability fixture only");
string availableSuiteProfile = missingYosysVersionProfile.Replace("\"yosysRuntime\":{",
    "\"yosysRuntime\":{\"expectedVersion\":\"0.70+368\",", StringComparison.Ordinal);
await File.WriteAllTextAsync(firstRunProfile, availableSuiteProfile);
var availableSuiteStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(!availableSuiteStartup.NeedsSetup && availableSuiteStartup.Problem is null,
    "startup availability accepts present runtime files without claiming executable or digest verification");
File.Delete(Path.Combine(suiteLib, "runtime.dll"));
File.Delete(Path.Combine(suiteLib, "zlib1.dll"));
var removedRuntimeStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(removedRuntimeStartup.NeedsSetup &&
      removedRuntimeStartup.Problem?.Contains("GTKWave runtime file unavailable", StringComparison.Ordinal) == true &&
      removedRuntimeStartup.Problem.Contains("Yosys runtime file unavailable", StringComparison.Ordinal),
    "startup reports deleted GTKWave and Yosys runtime files independently of matching metadata");
await File.WriteAllTextAsync(expectedHintReport,
    "{\"entries\":{\"verible\":{\"kind\":\"binary-archive\",\"status\":\"extracted\",\"version\":\"1\"}}}");
await File.WriteAllTextAsync(firstRunProfile, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema, installationReport = expectedHintReport,
    tools = new[] { new { id = "verible", version = "1", executable = veribleExecutable, sha256 = veribleFormatHash } }
}));
var missingExecutableStartup = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(missingExecutableStartup.NeedsSetup && missingExecutableStartup.Problem?.Contains("verible", StringComparison.Ordinal) == true,
    "startup requests setup when a binary declaration omits its executable path");
File.Delete(expectedHintReport);
File.Delete(expectedHintProfile);
var missingReportSettings = await ExternalToolStartupSettingsLoader.LoadAsync(hintApp, firstRunProfile);
Check(missingReportSettings.Problem is not null && missingReportSettings.NeedsSetup,
    "startup marks a stale profile with a missing installation report as setup-required");
string missingReportGuidance = ExternalToolSetupGuidance.BuildMessage(hintApp, missingReportSettings);
Check(missingReportSettings.Profile?.Tools.Count > 0 &&
      missingReportGuidance.Contains("profile contains tool pins", StringComparison.Ordinal) &&
      missingReportGuidance.Contains("does not establish that the pinned tools are absent", StringComparison.Ordinal) &&
      !missingReportGuidance.Contains("-Profile core -Destination", StringComparison.Ordinal),
    "first-run guidance with existing pins treats a missing installation report as stale inventory, not a reason to reinstall");
Check(InstallationReportPathHint.Find(hintApp) == "" &&
      InstallationReportPathHint.FindProfile(hintApp, hintUserProfile) == hintUserProfile,
    "missing setup hints do not imply an installed tool or approval");
var escapedReport = inventoryPath.Replace("\\", "\\\\");
var escapedProgram = Path.Combine(fixture.WorkRoot, "configured-tool.exe").Replace("\\", "\\\\");
await File.WriteAllTextAsync(profilePath, "{\"schema\":\"circuitweave.studio.external-tools-profile/v1\",\"installationReport\":\"" + escapedReport +
    "\",\"tools\":[{\"id\":\"slang-server\",\"version\":\"v0.3.1\",\"executable\":\"" + escapedProgram +
    "\",\"sha256\":\"" + new string('a', 64) + "\"}],\"executionLimits\":{\"slang-server\":{" +
    "\"maximumDurationMilliseconds\":1000,\"maximumOutputBytesPerStream\":4096,\"maximumInputBytes\":1048576,\"maximumArtifactBytes\":8388608}}}");
var profile = await ExternalToolProfileReader.ReadAsync(profilePath);
Check(profile.Tools.Count == 1 && profile.Tools[0].Id == "slang-server" &&
      profile.Tools[0].ExecutableSha256 == new string('A', 64) &&
      profile.ExecutionLimits?["slang-server"].MaximumInputBytes == 1024 * 1024,
    "local tool profile reads setup pins without executing a tool");
var validProfileJson = await File.ReadAllTextAsync(profilePath);
await File.WriteAllTextAsync(timingFixture, "candidate HX8K timing bytes");
nextpnrDataSnapshot = await NextpnrIce40TargetDataSnapshot.CaptureAsync(nextpnrExecutable);
nextpnrDataProfile = new(nextpnrDataSnapshot.IceboxDirectory,
    nextpnrDataSnapshot.FileSha256, nextpnrDataSnapshot.IdentitySha256);
string nextpnrProfileJson = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = inventoryPath,
    tools = new[] { new { id = "nextpnr-ice40", version = "bundle-2026-11-10", executable = nextpnrExecutable, sha256 = nextpnrRuntimeSnapshot.FileSha256["bin/nextpnr-ice40.exe"] } },
    nextpnrIce40TargetData = new
    {
        iceboxDirectory = nextpnrDataProfile.IceboxDirectory,
        identitySha256 = nextpnrDataProfile.IdentitySha256,
        fileSha256 = nextpnrDataProfile.FileSha256
    },
    nextpnrIce40Runtime = new
    {
        suiteRoot = nextpnrRuntimeProfile.SuiteRoot,
        identitySha256 = nextpnrRuntimeProfile.IdentitySha256,
        fileSha256 = nextpnrRuntimeProfile.FileSha256,
        pythonLibraryDirectory = nextpnrRuntimeProfile.PythonLibraryDirectory,
        pythonTreeIdentitySha256 = nextpnrRuntimeProfile.PythonTreeIdentitySha256,
        pythonFileCount = nextpnrRuntimeProfile.PythonFileCount,
        pythonTotalBytes = nextpnrRuntimeProfile.PythonTotalBytes
    }
});
await File.WriteAllTextAsync(profilePath, nextpnrProfileJson);
ExternalToolProfile nextpnrProfile = await ExternalToolProfileReader.ReadAsync(profilePath);
ExternalToolHostSession nextpnrProfileSession = ExternalToolHostSession.Create(nextpnrProfile, fixture.WorkRoot);
Check(nextpnrProfile.Tools.Single().Id == "nextpnr-ice40" &&
      nextpnrProfileSession.Registry.TryGet("nextpnr-ice40", out ApprovedToolProvider? nextpnrProvider) &&
      nextpnrProvider.Actions.Count == 1 &&
      nextpnrProvider.Actions["version"].ExactArguments.SequenceEqual(["--version"], StringComparer.Ordinal),
    "nextpnr-ice40 profile registers only the explicit fixed --version action; no design-run action exists");
Check(nextpnrProfile.NextpnrIce40TargetData is { } parsedNextpnrData &&
      nextpnrDataSnapshot.Matches(parsedNextpnrData),
    "nextpnr-ice40 profile binds the exact two candidate HX8K data-file pins");
System.Text.Json.Nodes.JsonNode missingNextpnrPluginPin = System.Text.Json.Nodes.JsonNode.Parse(nextpnrProfileJson)!;
missingNextpnrPluginPin["nextpnrIce40Runtime"]!["fileSha256"]!.AsObject()
    .Remove("lib/qt6/plugins/platforms/qwindows.dll");
await File.WriteAllTextAsync(profilePath, missingNextpnrPluginPin.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr profile rejects a runtime map missing a Qt plugin pin"); }
catch (InvalidDataException) { Check(true, "nextpnr profile rejects a runtime map missing a Qt plugin pin"); }
System.Text.Json.Nodes.JsonNode unknownNextpnrRuntimePin = System.Text.Json.Nodes.JsonNode.Parse(nextpnrProfileJson)!;
unknownNextpnrRuntimePin["nextpnrIce40Runtime"]!["fileSha256"]!.AsObject()
    .Remove("lib/qt6/plugins/platforms/qwindows.dll");
unknownNextpnrRuntimePin["nextpnrIce40Runtime"]!["fileSha256"]!["lib/qt6/plugins/platforms/unlocked.dll"] = new string('A', 64);
await File.WriteAllTextAsync(profilePath, unknownNextpnrRuntimePin.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr profile rejects an unlocked Qt plugin runtime pin"); }
catch (InvalidDataException) { Check(true, "nextpnr profile rejects an unlocked Qt plugin runtime pin"); }
string nextpnrStartupReport = Path.Combine(fixture.WorkRoot, "nextpnr-startup-installation-report.json");
string nextpnrStartupProfile = Path.Combine(fixture.WorkRoot, "nextpnr-startup-profile.json");
await File.WriteAllTextAsync(nextpnrStartupReport, System.Text.Json.JsonSerializer.Serialize(new
{
    entries = new Dictionary<string, object>
    {
        ["oss-cad-suite"] = new
        {
            kind = "binary-archive", status = "extracted", version = "2026-11-10",
            path = nextpnrPackage, executable = nextpnrExecutable
        }
    }
}));
System.Text.Json.Nodes.JsonNode startupProfileNode = System.Text.Json.Nodes.JsonNode.Parse(nextpnrProfileJson)!;
startupProfileNode["installationReport"] = nextpnrStartupReport;
await File.WriteAllTextAsync(nextpnrStartupProfile, startupProfileNode.ToJsonString());
ExternalToolStartupSettings currentNextpnrStartup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(currentNextpnrStartup.Problem is null,
    "startup accepts matching nextpnr HX8K and static runtime pins without launching the tool");
string staleNextpnrPythonFixture = Path.Combine(nextpnrPython, "site.py");
string staleNextpnrPythonOriginal = await File.ReadAllTextAsync(staleNextpnrPythonFixture);
await File.WriteAllTextAsync(staleNextpnrPythonFixture, "stale embedded Python fixture bytes");
ExternalToolStartupSettings deferredNextpnrStartup = await ExternalToolStartupSettingsLoader.LoadForToolCenterAsync(
    profilePathOverride: nextpnrStartupProfile);
ExternalToolStartupSettings staleNextpnrPythonStartup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(!deferredNextpnrStartup.NeedsSetup && deferredNextpnrStartup.Problem is null &&
      deferredNextpnrStartup.NextpnrRuntimeInventoryDeferred &&
      staleNextpnrPythonStartup.NeedsSetup && staleNextpnrPythonStartup.Problem?.Contains(
          "nextpnr-ice40 runtime inventory identity stale", StringComparison.Ordinal) == true,
    "Tool Center defers stale embedded Python recapture for display while full inspection still blocks it");
await File.WriteAllTextAsync(staleNextpnrPythonFixture, staleNextpnrPythonOriginal);
string nextpnrRuntimeFixtureDll = Path.Combine(nextpnrLib, "Qt6Core.dll");
await File.WriteAllTextAsync(nextpnrRuntimeFixtureDll, "stale runtime fixture bytes");
ExternalToolStartupSettings staleNextpnrRuntime = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(staleNextpnrRuntime.NeedsSetup && staleNextpnrRuntime.Problem?.Contains(
        "nextpnr-ice40 runtime inventory identity stale", StringComparison.Ordinal) == true,
    "startup identifies a changed nextpnr runtime DLL as stale without launching the tool");
await File.WriteAllTextAsync(nextpnrRuntimeFixtureDll, "passive runtime fixture; never executed");
File.Delete(nextpnrRuntimeFixtureDll);
ExternalToolStartupSettings missingNextpnrRuntime = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(missingNextpnrRuntime.NeedsSetup && missingNextpnrRuntime.Problem?.Contains(
        "nextpnr-ice40 runtime inventory unavailable or stale", StringComparison.Ordinal) == true,
    "startup identifies a missing nextpnr runtime DLL without launching the tool");
await File.WriteAllTextAsync(nextpnrRuntimeFixtureDll, "passive runtime fixture; never executed");
string nextpnrRuntimeFixturePlugin = Path.Combine(nextpnrPluginRootFixture, "platforms", "qwindows.dll");
await File.WriteAllTextAsync(nextpnrRuntimeFixturePlugin, "stale Qt plugin fixture bytes");
ExternalToolStartupSettings staleNextpnrPlugin = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(staleNextpnrPlugin.NeedsSetup && staleNextpnrPlugin.Problem?.Contains(
        "nextpnr-ice40 runtime inventory identity stale", StringComparison.Ordinal) == true,
    "startup identifies changed nextpnr Qt plugins as stale without launching the tool");
await File.WriteAllTextAsync(nextpnrRuntimeFixturePlugin, "passive runtime fixture; never executed");
File.Delete(nextpnrRuntimeFixturePlugin);
ExternalToolStartupSettings missingNextpnrPlugin = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(missingNextpnrPlugin.NeedsSetup && missingNextpnrPlugin.Problem?.Contains(
        "nextpnr-ice40 runtime inventory unavailable or stale", StringComparison.Ordinal) == true,
    "startup identifies a missing nextpnr Qt plugin without launching the tool");
await File.WriteAllTextAsync(nextpnrRuntimeFixturePlugin, "passive runtime fixture; never executed");
await File.WriteAllTextAsync(timingFixture, "stale nextpnr HX8K timing bytes");
ExternalToolStartupSettings staleNextpnrStartup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(staleNextpnrStartup.NeedsSetup && staleNextpnrStartup.Problem?.Contains(
        "nextpnr-ice40 HX8K candidate data identity stale", StringComparison.Ordinal) == true,
    "startup identifies changed nextpnr HX8K candidate data as stale");
await File.WriteAllTextAsync(timingFixture, "candidate HX8K timing bytes");
File.Delete(timingFixture);
ExternalToolStartupSettings missingNextpnrStartup = await ExternalToolStartupSettingsLoader.LoadForInspectionAsync(
    profilePathOverride: nextpnrStartupProfile);
Check(missingNextpnrStartup.NeedsSetup && missingNextpnrStartup.Problem?.Contains(
        "nextpnr-ice40 HX8K candidate data unavailable or stale", StringComparison.Ordinal) == true,
    "startup identifies missing nextpnr HX8K candidate data without launching the tool");
await File.WriteAllTextAsync(timingFixture, "candidate HX8K timing bytes");
System.Text.Json.Nodes.JsonNode unpairedNextpnrPin = System.Text.Json.Nodes.JsonNode.Parse(nextpnrProfileJson)!;
unpairedNextpnrPin.AsObject().Remove("nextpnrIce40TargetData");
await File.WriteAllTextAsync(profilePath, unpairedNextpnrPin.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr-ice40 profile rejects an executable pin without HX8K data pins"); }
catch (InvalidDataException) { Check(true, "nextpnr-ice40 profile rejects an executable pin without HX8K data pins"); }
System.Text.Json.Nodes.JsonNode wrongNextpnrDirectory = System.Text.Json.Nodes.JsonNode.Parse(nextpnrProfileJson)!;
wrongNextpnrDirectory["nextpnrIce40TargetData"]!["iceboxDirectory"] = Path.Combine(fixture.Root, "unrelated-icebox");
await File.WriteAllTextAsync(profilePath, wrongNextpnrDirectory.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr-ice40 profile rejects data outside the executable package"); }
catch (InvalidDataException) { Check(true, "nextpnr-ice40 profile rejects data outside the executable package"); }
System.Text.Json.Nodes.JsonNode unknownNextpnrField = System.Text.Json.Nodes.JsonNode.Parse(nextpnrProfileJson)!;
unknownNextpnrField["nextpnrIce40TargetData"]!["unexpected"] = "value";
await File.WriteAllTextAsync(profilePath, unknownNextpnrField.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr-ice40 profile rejects unknown target-data fields"); }
catch (InvalidDataException) { Check(true, "nextpnr-ice40 profile rejects unknown target-data fields"); }
string wrongNextpnrProfileJson = nextpnrProfileJson.Replace("nextpnr-ice40.exe", "yosys.exe", StringComparison.Ordinal);
await File.WriteAllTextAsync(profilePath, wrongNextpnrProfileJson);
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr-ice40 profile ID rejects a different executable name"); }
catch (InvalidDataException) { Check(true, "nextpnr-ice40 profile ID rejects a different executable name"); }
string staleNextpnrIdentityJson = nextpnrProfileJson.Replace(nextpnrDataProfile.IdentitySha256,
    new string('0', 64), StringComparison.Ordinal);
await File.WriteAllTextAsync(profilePath, staleNextpnrIdentityJson);
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "nextpnr-ice40 profile rejects an inconsistent HX8K target-data identity"); }
catch (InvalidDataException) { Check(true, "nextpnr-ice40 profile rejects an inconsistent HX8K target-data identity"); }
await File.WriteAllTextAsync(profilePath, validProfileJson);
await File.WriteAllTextAsync(profilePath, validProfileJson.Replace("\"schema\":", "\"schema\":\"wrong\",\"schema\":", StringComparison.Ordinal));
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "duplicate profile root field rejected"); }
catch (InvalidDataException) { Check(true, "duplicate profile root field rejected"); }
await File.WriteAllTextAsync(profilePath, validProfileJson.Replace("\"sha256\":", "\"sha256\":\"" + new string('0', 64) + "\",\"sha256\":", StringComparison.Ordinal));
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "duplicate profile pin rejected"); }
catch (InvalidDataException) { Check(true, "duplicate profile pin rejected"); }
await File.WriteAllTextAsync(profilePath, validProfileJson.Replace("\"schema\":\"circuitweave.studio.external-tools-profile/v1\"", "\"schema\":42", StringComparison.Ordinal));
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "non-string profile schema rejected"); }
catch (InvalidDataException) { Check(true, "non-string profile schema rejected"); }
await File.WriteAllTextAsync(profilePath, "{\"schema\":\"wrong\",\"installationReport\":\"" + escapedReport + "\",\"tools\":[]}");
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "invalid local tool profile rejected"); }
catch (InvalidDataException) { Check(true, "invalid local tool profile rejected"); }
var gtkExe = Path.Combine(fixture.WorkRoot, "gtkwave.exe");
var gtkLib = Path.Combine(fixture.WorkRoot, "gtk-lib");
Directory.CreateDirectory(gtkLib);
var gtkExeHash = new string('A', 64);
var gtkDllHash = new string('B', 64);
var gtkCanonical = "bin/gtkwave.exe:" + gtkExeHash + "\nlib/libgtk.dll:" + gtkDllHash + "\n";
var gtkIdentity = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(gtkCanonical)));
var gtkProfileJson = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = inventoryPath,
    tools = new[] { new { id = "gtkwave", version = "4.0.0-prealpha", executable = gtkExe, sha256 = gtkExeHash } },
    gtkWaveRuntime = new
    {
        libraryDirectory = gtkLib,
        identitySha256 = gtkIdentity,
        fileSha256 = new Dictionary<string, string> { ["bin/gtkwave.exe"] = gtkExeHash, ["lib/libgtk.dll"] = gtkDllHash }
    }
});
await File.WriteAllTextAsync(profilePath, gtkProfileJson);
var gtkProfile = await ExternalToolProfileReader.ReadAsync(profilePath);
Check(gtkProfile.GtkWaveRuntime?.FileSha256.Count == 2 && gtkProfile.Tools.Single().Version == "4.0.0-prealpha" &&
      gtkProfile.ExecutionLimits?.Count == 11 && gtkProfile.ExecutionLimits["gtkwave"].MaximumDurationMilliseconds == 60_000,
    "typed GTKWave runtime pins and default execution limits load from a legacy profile");
await File.WriteAllTextAsync(profilePath, gtkProfileJson.Replace("\"gtkWaveRuntime\":", "\"unrecognizedLaunchParameters\":{\"args\":[\"--unsafe\"]},\"gtkWaveRuntime\":", StringComparison.Ordinal));
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "unknown profile launch fields rejected"); }
catch (InvalidDataException) { Check(true, "unknown profile launch fields rejected"); }
await File.WriteAllTextAsync(profilePath, gtkProfileJson.Replace(gtkIdentity, new string('0', 64), StringComparison.Ordinal));
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "GTKWave runtime identity mismatch rejected"); }
catch (InvalidDataException) { Check(true, "GTKWave runtime identity mismatch rejected"); }
var yosysExe = Path.Combine(fixture.WorkRoot, "yosys.exe");
var yosysLibraries = new[] { "libgcc_s_seh-1.dll", "libwinpthread-1.dll", "libstdc++-6.dll", "libffi-8.dll",
    "libreadline8.dll", "libtermcap-0.dll", "tcl86.dll", "zlib1.dll" };
var yosysHashes = new Dictionary<string, string>(StringComparer.Ordinal) { ["yosys.exe"] = new string('C', 64) };
foreach (var name in yosysLibraries) yosysHashes[name] = new string((char)('0' + (yosysHashes.Count % 10)), 64);
var yosysCanonical = string.Join('\n', yosysHashes.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Key + ":" + x.Value)) + "\n";
var yosysIdentity = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(yosysCanonical)));
var yosysProfileJson = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = inventoryPath,
    tools = new[] { new { id = "oss-cad-suite", version = "2026-11-10", executable = yosysExe, sha256 = yosysHashes["yosys.exe"] } },
    yosysRuntime = new { libraryDirectory = gtkLib, expectedVersion = "0.70+368", identitySha256 = yosysIdentity, fileSha256 = yosysHashes }
});
await File.WriteAllTextAsync(profilePath, yosysProfileJson);
var yosysProfile = await ExternalToolProfileReader.ReadAsync(profilePath);
Check(yosysProfile.YosysRuntime?.FileSha256.Count == 9 && yosysProfile.YosysRuntime.ExpectedVersion == "0.70+368" &&
      yosysProfile.Tools.Single().Id == "oss-cad-suite",
    "typed Yosys version, executable and fixed runtime DLL pins load from the existing profile");
var invalidYosysJson = System.Text.Json.Nodes.JsonNode.Parse(yosysProfileJson)!.AsObject();
invalidYosysJson["yosysRuntime"]!["expectedVersion"] = "invalid version!";
await File.WriteAllTextAsync(profilePath, invalidYosysJson.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "invalid Yosys expected version rejected"); }
catch (InvalidDataException) { Check(true, "invalid Yosys expected version rejected"); }
await File.WriteAllTextAsync(profilePath, yosysProfileJson.Replace("\"zlib1.dll\":", "\"zlib1.dll\":\"" + new string('0', 64) + "\",\"zlib1.dll\":", StringComparison.Ordinal));
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "duplicate Yosys DLL profile field rejected"); }
catch (InvalidDataException) { Check(true, "duplicate Yosys DLL profile field rejected"); }
var circtTestBin = Path.Combine(fixture.WorkRoot, "circt-runtime-bin");
Directory.CreateDirectory(circtTestBin);
var circtTestExe = Path.Combine(circtTestBin, "circt-opt.exe");
var circtTestDll = Path.Combine(circtTestBin, "fixture-runtime.dll");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), circtTestExe);
if (OperatingSystem.IsWindows())
    File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll"), circtTestDll);
else
    await File.WriteAllBytesAsync(circtTestDll, [1, 2, 3, 4]);
var circtSnapshot = await CirctRuntimeSnapshot.CaptureAsync(circtTestExe, circtTestBin);
Check(circtSnapshot.FileSha256.Count == 2 && circtSnapshot.IdentitySha256.Length == 64,
    "CIRCT runtime snapshot captures executable and bounded direct DLL inventory");
var circtFixtureTool = new ExternalToolProfileEntry("circt", "firtool-1.163.0", circtTestExe,
    circtSnapshot.FileSha256["circt-opt.exe"]);
var circtFixtureRuntime = new CirctRuntimeProfile(circtTestBin, circtSnapshot.FileSha256, circtSnapshot.IdentitySha256);
var firtoolTestBin = Path.Combine(fixture.WorkRoot, "firtool-runtime-bin");
Directory.CreateDirectory(firtoolTestBin);
var firtoolTestExe = Path.Combine(firtoolTestBin, "firtool.exe");
var firtoolTestDll = Path.Combine(firtoolTestBin, "fixture-firtool.dll");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), firtoolTestExe);
if (OperatingSystem.IsWindows())
    File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll"), firtoolTestDll);
else
    await File.WriteAllBytesAsync(firtoolTestDll, [5, 6, 7, 8]);
var firtoolSnapshot = await CirctFirtoolRuntimeSnapshot.CaptureAsync(firtoolTestExe, firtoolTestBin);
var firtoolProfilePath = Path.Combine(fixture.WorkRoot, "circt-firtool-profile.json");
var firtoolProfileJson = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = inventoryPath,
    tools = new[] { new { id = "circt-firtool", version = CirctFirtoolVersionProbe.ExpectedRelease,
        executable = firtoolTestExe, sha256 = firtoolSnapshot.FileSha256["firtool.exe"] } },
    circtFirtoolRuntime = new { libraryDirectory = firtoolTestBin,
        identitySha256 = firtoolSnapshot.IdentitySha256, fileSha256 = firtoolSnapshot.FileSha256 },
    executionLimits = ExternalToolExecutionLimitDefaults.CreateJsonShape()
});
await File.WriteAllTextAsync(firtoolProfilePath, firtoolProfileJson);
var parsedFirtoolProfile = await ExternalToolProfileReader.ReadAsync(firtoolProfilePath);
Check(parsedFirtoolProfile.Tools.Single().Id == "circt-firtool" &&
      parsedFirtoolProfile.Tools.Single().Version == CirctFirtoolVersionProbe.ExpectedRelease &&
      parsedFirtoolProfile.CirctFirtoolRuntime?.FileSha256.Count == firtoolSnapshot.FileSha256.Count &&
      parsedFirtoolProfile.CirctFirtoolRuntime?.IdentitySha256 == firtoolSnapshot.IdentitySha256,
    "profile reader loads a distinct firtool executable and direct-DLL runtime identity");
var firtoolAliasJson = System.Text.Json.Nodes.JsonNode.Parse(firtoolProfileJson)!.AsObject();
firtoolAliasJson["tools"]![0]!["executable"] = circtTestExe;
firtoolAliasJson["tools"]![0]!["sha256"] = circtSnapshot.FileSha256["circt-opt.exe"];
await File.WriteAllTextAsync(firtoolProfilePath, firtoolAliasJson.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(firtoolProfilePath); Check(false, "firtool profile rejects circt-opt executable alias"); }
catch (InvalidDataException) { Check(true, "firtool profile rejects circt-opt executable alias"); }
var firtoolBadIdentityJson = System.Text.Json.Nodes.JsonNode.Parse(firtoolProfileJson)!.AsObject();
firtoolBadIdentityJson["circtFirtoolRuntime"]!["identitySha256"] = new string('0', 64);
await File.WriteAllTextAsync(firtoolProfilePath, firtoolBadIdentityJson.ToJsonString());
try { await ExternalToolProfileReader.ReadAsync(firtoolProfilePath); Check(false, "firtool profile rejects stale aggregate identity"); }
catch (InvalidDataException) { Check(true, "firtool profile rejects stale aggregate identity"); }
var firtoolStartupReport = Path.Combine(fixture.WorkRoot, "firtool-installation-report.json");
await File.WriteAllTextAsync(firtoolStartupReport, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = "circuitweave.install-report/v1",
    entries = new Dictionary<string, object>
    {
        ["circt-firtool"] = new { kind = "binary-archive", status = "extracted",
            version = CirctFirtoolVersionProbe.ExpectedRelease, executable = firtoolTestExe }
    }
}));
var firtoolStartupProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = firtoolStartupReport,
    tools = new[] { new { id = "circt-firtool", version = CirctFirtoolVersionProbe.ExpectedRelease,
        executable = firtoolTestExe, sha256 = firtoolSnapshot.FileSha256["firtool.exe"] } },
    circtFirtoolRuntime = new { libraryDirectory = firtoolTestBin,
        identitySha256 = firtoolSnapshot.IdentitySha256, fileSha256 = firtoolSnapshot.FileSha256 }
});
await File.WriteAllTextAsync(firtoolProfilePath, firtoolStartupProfile);
var availableFirtoolStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, firtoolProfilePath);
Check(!availableFirtoolStartup.NeedsSetup && availableFirtoolStartup.Problem is null &&
      availableFirtoolStartup.Profile?.CirctFirtoolRuntime?.IdentitySha256 == firtoolSnapshot.IdentitySha256,
    "startup accepts current firtool executable and direct-DLL pins without launching it");
var missingFirtoolRuntimeProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = firtoolStartupReport,
    tools = new[] { new { id = "circt-firtool", version = CirctFirtoolVersionProbe.ExpectedRelease,
        executable = firtoolTestExe, sha256 = firtoolSnapshot.FileSha256["firtool.exe"] } }
});
await File.WriteAllTextAsync(firtoolProfilePath, missingFirtoolRuntimeProfile);
var missingFirtoolRuntimeStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, firtoolProfilePath);
Check(missingFirtoolRuntimeStartup.NeedsSetup &&
      missingFirtoolRuntimeStartup.Problem?.Contains("CIRCT firtool runtime pins", StringComparison.Ordinal) == true,
    "startup requires a firtool runtime map when its executable is pinned");
await File.WriteAllTextAsync(firtoolProfilePath, firtoolStartupProfile);
await File.AppendAllTextAsync(firtoolTestDll, "stale runtime bytes");
var staleFirtoolRuntimeStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, firtoolProfilePath);
Check(staleFirtoolRuntimeStartup.NeedsSetup &&
      staleFirtoolRuntimeStartup.Problem?.Contains("firtool runtime identity stale", StringComparison.Ordinal) == true,
    "startup detects changed firtool DLL bytes against the pinned runtime map");
if (OperatingSystem.IsWindows())
    File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll"), firtoolTestDll, overwrite: true);
else
    await File.WriteAllBytesAsync(firtoolTestDll, [5, 6, 7, 8]);
var vvpBin = Path.Combine(fixture.WorkRoot, "vvp-suite", "bin");
var vvpLib = Path.Combine(fixture.WorkRoot, "vvp-suite", "lib");
Directory.CreateDirectory(vvpBin);
Directory.CreateDirectory(vvpLib);
var vvpExe = Path.Combine(vvpBin, "vvp.exe");
var vvpYosysExe = Path.Combine(vvpBin, "yosys.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), vvpExe);
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), vvpYosysExe);
await File.AppendAllTextAsync(vvpYosysExe, "distinct Yosys fixture bytes");
var vvpDllNames = new[] { "libvvp-1.dll", "libgcc_s_seh-1.dll", "libreadline8.dll", "libstdc++-6.dll", "libwinpthread-1.dll", "libtermcap-0.dll" };
foreach (string name in vvpDllNames)
    File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll"),
        Path.Combine(name == "libvvp-1.dll" ? vvpBin : vvpLib, name));
var vvpSnapshot = await VvpRuntimeSnapshot.CaptureAsync(vvpExe, vvpLib);
string vvpReportPath = Path.Combine(fixture.WorkRoot, "vvp-installation-report.json");
await File.WriteAllTextAsync(vvpReportPath, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = "circuitweave.install-report/v1",
    entries = new Dictionary<string, object>
    {
        ["vvp"] = new { kind = "binary-archive", status = "extracted", version = "fixture-release", executable = vvpExe }
    }
}));
var vvpProfileJson = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = vvpReportPath,
    tools = new[]
    {
        new { id = "oss-cad-suite", version = "fixture-release", executable = vvpYosysExe,
            sha256 = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(vvpYosysExe))) },
        new { id = "vvp", version = "fixture-release", executable = vvpExe,
            sha256 = vvpSnapshot.FileSha256["bin/vvp.exe"] }
    },
    vvpRuntime = new { binDirectory = vvpBin, libraryDirectory = vvpLib,
        expectedVersion = VvpVersionProbe.CandidateVersion, identitySha256 = vvpSnapshot.IdentitySha256,
        fileSha256 = vvpSnapshot.FileSha256 },
    executionLimits = ExternalToolExecutionLimitDefaults.CreateJsonShape()
});
var vvpProfilePath = Path.Combine(fixture.WorkRoot, "vvp-profile.json");
await File.WriteAllTextAsync(vvpProfilePath, vvpProfileJson);
var parsedVvpProfile = await ExternalToolProfileReader.ReadAsync(vvpProfilePath);
Check(parsedVvpProfile.VvpRuntime?.FileSha256.Count == VvpRuntimeSnapshot.FileCount &&
      parsedVvpProfile.VvpRuntime.ExpectedVersion == VvpVersionProbe.CandidateVersion &&
      parsedVvpProfile.Tools.Single(x => x.Id == "vvp").Version == "fixture-release",
    "vvp profile keeps the locked package version separate from its candidate runtime output and runtime map");
var availableVvpStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, vvpProfilePath);
Console.WriteLine($"vvp startup fixture diagnostics: setup={availableVvpStartup.NeedsSetup}; problem={availableVvpStartup.Problem}; declarations={availableVvpStartup.Declarations.Count}");
Check(!availableVvpStartup.NeedsSetup && availableVvpStartup.Problem is null,
    "startup accepts current vvp executable and recursive DLL pins without launching it");
var vvpHostRunner = new FixedOutputToolRunner("Icarus Verilog runtime version " + VvpVersionProbe.CandidateVersion + "\n");
var vvpHost = ExternalToolHostSession.Create(parsedVvpProfile, fixture.WorkRoot, vvpHostRunner);
var noConsentVvp = await new VvpVersionProbe(vvpHost).RunAsync(userApproved: false);
Check(noConsentVvp.Status == ToolRunStatus.Blocked && vvpHostRunner.Count == 0 &&
      vvpHost.Registry.TryGet("vvp", out var vvpProvider) && vvpProvider.Actions["version"].ExactArguments.SequenceEqual(["-V"]) &&
      vvpProvider.Actions["version"].AllowEmptyStdout,
    "vvp fixed version action requires explicit consent and exposes no simulation arguments");
var observedVvp = await new VvpVersionProbe(vvpHost).RunAsync(userApproved: true);
Check(observedVvp.Status == ToolRunStatus.CompletedUnqualified && observedVvp.MatchesExpected &&
      vvpHostRunner.Count == 1 && vvpHostRunner.LastArguments.SequenceEqual(["-V"]) &&
      vvpHostRunner.LastOutputLimit == 16 * 1024,
    "vvp version observation uses the shared one-use bridge, exact -V, bounded output and remains UNQUALIFIED");
var wrongVvpRunner = new FixedOutputToolRunner("Icarus Verilog runtime version 14.0-compatible\n");
var wrongVvpHost = ExternalToolHostSession.Create(parsedVvpProfile, fixture.WorkRoot, wrongVvpRunner);
var wrongVvp = await new VvpVersionProbe(wrongVvpHost).RunAsync(userApproved: true);
Check(wrongVvp.Status == ToolRunStatus.Blocked && !wrongVvp.MatchesExpected,
    "vvp version inspection refuses a compatible-looking but non-exact output line");
string vvpMutatedRuntimeDll = Path.Combine(vvpLib, "libtermcap-0.dll");
var vvpMutationHost = ExternalToolHostSession.Create(parsedVvpProfile, fixture.WorkRoot,
    new MutatingFixedOutputToolRunner("Icarus Verilog runtime version " + VvpVersionProbe.CandidateVersion + "\n", vvpMutatedRuntimeDll));
var vvpMutated = await new VvpVersionProbe(vvpMutationHost).RunAsync(userApproved: true);
Check(vvpMutated.Status == ToolRunStatus.Blocked &&
      vvpMutated.Diagnostic.Contains("changed during version inspection", StringComparison.Ordinal),
    "vvp probe refuses a runtime dependency changed during the approved action");
File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll"),
    vvpMutatedRuntimeDll, overwrite: true);
using (var vvpCancellation = new CancellationTokenSource())
{
    var vvpCancellationHost = ExternalToolHostSession.Create(parsedVvpProfile, fixture.WorkRoot,
        new CancellingToolRunner(vvpCancellation));
    var cancelledVvp = await new VvpVersionProbe(vvpCancellationHost)
        .RunAsync(userApproved: true, vvpCancellation.Token);
    Check(cancelledVvp.Status == ToolRunStatus.Cancelled,
        "vvp version action cancellation propagates through the shared approval bridge");
}
var vvpShortLimit = new Dictionary<string, ApprovedToolExecutionLimits>(ExternalToolExecutionLimitDefaults.Create(), StringComparer.Ordinal)
{
    ["vvp"] = new(1, 65_536, 1_024, 1_048_576)
};
var vvpTimeoutProfile = parsedVvpProfile with { ExecutionLimits = vvpShortLimit };
var vvpTimeoutHost = ExternalToolHostSession.Create(vvpTimeoutProfile, fixture.WorkRoot,
    new DelayedToolRunner(TimeSpan.FromMilliseconds(50)));
var timedOutVvp = await new VvpVersionProbe(vvpTimeoutHost).RunAsync(userApproved: true);
Check(timedOutVvp.Status == ToolRunStatus.TimedOut,
    "vvp version action enforces the tighter machine-local timeout limit");
var vvpCapability = new StudioExternalCapability("vvp", "vvp-version", "fixture-release", "windows", [], []);
using (var vvpPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(vvpHost,
    [new ExternalCapabilityBinding(vvpCapability, "version")]))
{
    long vvpRevision = vvpPanel.SwitchWorkspace(new ExternalWorkspaceBinding("vvp-fixture", fixture.WorkRoot,
        new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
    var vvpViews = await vvpPanel.InspectAsync();
    Check(vvpViews.Single().Availability == ExternalToolAvailability.Available && vvpHostRunner.Count == 1,
        "vvp catalog inspection verifies its runtime map without starting a process");
    Check((await vvpPanel.RunApprovedAsync("vvp-version", vvpRevision)).Status == ToolRunStatus.Blocked &&
          vvpHostRunner.Count == 1,
        "vvp catalog refuses launch before separate one-use approval");
    Check(vvpPanel.ApproveOnce("vvp-version", vvpRevision),
        "vvp catalog requires an explicit one-use Approve gesture");
    var vvpPanelReceipt = await vvpPanel.RunApprovedAsync("vvp-version", vvpRevision);
    Check(vvpPanelReceipt.Status == ToolRunStatus.CompletedUnqualified && vvpHostRunner.Count == 2,
        "vvp catalog routes approved inspection through the shared version probe and approval bridge");
}
var vvpDoc = System.Text.Json.JsonDocument.Parse(vvpProfileJson);
var missingVvpRuntimeProfile = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = vvpReportPath,
    tools = vvpDoc.RootElement.GetProperty("tools").EnumerateArray().Select(x => x.Clone()).ToArray()
});
var missingVvpRuntimePath = Path.Combine(fixture.WorkRoot, "vvp-missing-runtime-profile.json");
await File.WriteAllTextAsync(missingVvpRuntimePath, missingVvpRuntimeProfile);
var missingVvpRuntimeStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, missingVvpRuntimePath);
Check(missingVvpRuntimeStartup.NeedsSetup &&
      missingVvpRuntimeStartup.Problem?.Contains("vvp runtime pins", StringComparison.Ordinal) == true,
    "startup requires a distinct vvp runtime map when its executable is pinned");
await File.AppendAllTextAsync(Path.Combine(vvpLib, "libtermcap-0.dll"), "stale runtime bytes");
var staleVvpStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, vvpProfilePath);
Check(staleVvpStartup.NeedsSetup && staleVvpStartup.Problem?.Contains("vvp runtime identity stale", StringComparison.Ordinal) == true,
    "startup blocks changed vvp dependency bytes despite a matching profile declaration");
var graphvizTestBin = Path.Combine(fixture.WorkRoot, "graphviz-bin");
Directory.CreateDirectory(graphvizTestBin);
var graphvizTestExe = Path.Combine(graphvizTestBin, "dot.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), graphvizTestExe);
var graphvizFixtureTool = new ExternalToolProfileEntry("graphviz", "graphviz-fixture-1", graphvizTestExe,
    Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(graphvizTestExe))));
var graphvizPluginRoot = Path.Combine(fixture.WorkRoot, "graphviz-lib");
Directory.CreateDirectory(graphvizPluginRoot);
await File.WriteAllTextAsync(Path.Combine(graphvizPluginRoot, "config6"), "fixture plugin index\n");
var graphvizSnapshot = await GraphvizRuntimeSnapshot.CaptureAsync(graphvizTestExe, graphvizPluginRoot);
var graphvizFixtureRuntime = new GraphvizRuntimeProfile(graphvizPluginRoot,
    graphvizSnapshot.FileSha256, graphvizSnapshot.IdentitySha256);
var graphvizProfilePath = Path.Combine(fixture.WorkRoot, "graphviz-profile.json");
await File.WriteAllTextAsync(graphvizProfilePath, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = Path.Combine(fixture.WorkRoot, "installation-report.json"),
    tools = new[] { new { id = graphvizFixtureTool.Id, version = graphvizFixtureTool.Version,
        executable = graphvizFixtureTool.ExecutablePath, sha256 = graphvizFixtureTool.ExecutableSha256 } },
    graphvizRuntime = new { pluginDirectory = graphvizFixtureRuntime.PluginDirectory,
        identitySha256 = graphvizFixtureRuntime.IdentitySha256, fileSha256 = graphvizFixtureRuntime.FileSha256 }
}));
var parsedGraphvizProfile = await ExternalToolProfileReader.ReadAsync(graphvizProfilePath);
Check(parsedGraphvizProfile.GraphvizRuntime?.IdentitySha256 == graphvizFixtureRuntime.IdentitySha256 &&
      parsedGraphvizProfile.GraphvizRuntime.FileSha256.Count == graphvizFixtureRuntime.FileSha256.Count,
    "Graphviz profile parser validates and loads the bounded runtime map");
await File.WriteAllTextAsync(inventoryPath, System.Text.Json.JsonSerializer.Serialize(new
{
    schema = "circuitweave.install-report/v1",
    entries = new { graphviz = new { kind = "binary-archive", version = graphvizFixtureTool.Version,
        executable = graphvizFixtureTool.ExecutablePath } }
}));
var graphvizStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, graphvizProfilePath);
Check(graphvizStartup.Problem is null && graphvizStartup.Profile?.GraphvizRuntime?.IdentitySha256 == graphvizFixtureRuntime.IdentitySha256,
    "startup accepts current Graphviz executable and runtime pins without launching it");
string graphvizConfigPath = Path.Combine(graphvizPluginRoot, "config6");
await File.AppendAllTextAsync(graphvizConfigPath, "stale\n");
var staleGraphvizStartup = await ExternalToolStartupSettingsLoader.LoadAsync(fixture.WorkRoot, graphvizProfilePath);
Check(staleGraphvizStartup.NeedsSetup && staleGraphvizStartup.Problem?.Contains("Graphviz runtime", StringComparison.Ordinal) == true,
    "startup detects stale Graphviz plugin/config bytes");
await File.WriteAllTextAsync(graphvizConfigPath, "fixture plugin index\n");
ExternalToolProfile sharedHostProfile = new("test-installation-report",
    [graphvizFixtureTool, circtFixtureTool], CirctRuntime: circtFixtureRuntime,
    GraphvizRuntime: graphvizFixtureRuntime,
    ExecutionLimits: ExternalToolExecutionLimitDefaults.Create());
var sharedHostRunner = new FixedOutputToolRunner("CIRCT firtool-1.163.0\n");
ExternalToolHostSession sharedHost = ExternalToolHostSession.Create(sharedHostProfile,
    fixture.WorkRoot, sharedHostRunner);
Check(sharedHost.Registry.ProviderIds.OrderBy(x => x, StringComparer.Ordinal)
        .SequenceEqual(new[] { "circt", "graphviz" }) && sharedHost.Bridge is not null,
    "trusted host session composes Graphviz and CIRCT in one registry and one bridge");
Check(sharedHost.Registry.TryGet("graphviz", out var registeredGraphviz) &&
      registeredGraphviz.Actions["version"].ExactArguments.SequenceEqual(["-V"]) &&
      registeredGraphviz.Actions["render"].ExactArguments.SequenceEqual(["-Tsvg"]) &&
      registeredGraphviz.Environment.TryGetValue("GVBINDIR", out string? trustedGraphvizBindir) &&
      trustedGraphvizBindir == graphvizPluginRoot &&
      sharedHost.Registry.TryGet("circt", out var registeredCirct) &&
      registeredCirct.Actions["version"].ExactArguments.SequenceEqual(["--version"]),
    "shared host session exposes only fixed Graphviz and CIRCT argv");
var noGraphvizHost = ExternalToolHostSession.Create(sharedHostProfile with
    { Tools = [circtFixtureTool], GraphvizRuntime = null }, fixture.WorkRoot, new FixedOutputToolRunner(""));
Check(!noGraphvizHost.Registry.TryGet("graphviz", out _),
    "Graphviz provider is absent when no trusted profile pin is configured");
Check(noGraphvizHost.GraphvizConfigurationProblem?.Contains("not configured", StringComparison.OrdinalIgnoreCase) == true,
    "shared host session explains that Graphviz has no trusted profile pin");
var missingGraphvizRuntimeHost = ExternalToolHostSession.Create(sharedHostProfile with
    { GraphvizRuntime = null }, fixture.WorkRoot, new FixedOutputToolRunner(""));
Check(!missingGraphvizRuntimeHost.Registry.TryGet("graphviz", out _) &&
      missingGraphvizRuntimeHost.GraphvizConfigurationProblem?.Contains("runtime", StringComparison.OrdinalIgnoreCase) == true,
    "Graphviz executable pin without trusted runtime map is fail-closed");
var incompleteCirctHost = ExternalToolHostSession.Create(sharedHostProfile with
    { CirctRuntime = null }, fixture.WorkRoot, new FixedOutputToolRunner(""));
Check(!incompleteCirctHost.Registry.TryGet("circt", out _) &&
      incompleteCirctHost.CirctConfigurationProblem?.Contains("runtime", StringComparison.OrdinalIgnoreCase) == true,
    "CIRCT pin without runtime is omitted and reported as incomplete");
var deniedCirctRunner = new FixedOutputToolRunner("CIRCT firtool-1.163.0\n");
var deniedCirctHost = ExternalToolHostSession.Create(sharedHostProfile, fixture.WorkRoot, deniedCirctRunner);
var deniedCirctProbe = await new CirctVersionProbe(deniedCirctHost).RunAsync(userApproved: false);
Check(deniedCirctProbe.Status == ToolRunStatus.Blocked && deniedCirctRunner.Count == 0,
    "CIRCT version probe requires explicit consent before process runner");
var positiveCirctRunner = new FixedOutputToolRunner("CIRCT firtool-1.163.0\n");
var positiveCirctHost = ExternalToolHostSession.Create(sharedHostProfile, fixture.WorkRoot, positiveCirctRunner);
var positiveCirctProbe = await new CirctVersionProbe(positiveCirctHost).RunAsync(userApproved: true);
Check(positiveCirctProbe.MatchesExpected && positiveCirctProbe.Status == ToolRunStatus.CompletedUnqualified &&
      positiveCirctRunner.LastArguments.SequenceEqual(["--version"]) && positiveCirctRunner.LastInput is null &&
      positiveCirctRunner.LastOutputLimit == 16 * 1024 && positiveCirctRunner.LastInputLimit == 1024,
    "CIRCT version probe uses the shared bridge, fixed argv, bounded streams and returns unqualified output");
var wrongRuntimeRunner = new FixedOutputToolRunner("CIRCT firtool-1.163.0\n");
var wrongRuntimeHost = ExternalToolHostSession.Create(sharedHostProfile with
    { CirctRuntime = circtFixtureRuntime with { IdentitySha256 = new string('0', 64) } },
    fixture.WorkRoot, wrongRuntimeRunner);
var wrongRuntimeProbe = await new CirctVersionProbe(wrongRuntimeHost).RunAsync(userApproved: true);
Check(wrongRuntimeProbe.Status == ToolRunStatus.Blocked &&
      wrongRuntimeHost.Registry.TryGet("circt", out _) &&
      wrongRuntimeRunner.Count == 0,
    "CIRCT runtime identity mismatch blocks before process invocation");
var wrongCirctRunner = new FixedOutputToolRunner("CIRCT unrelated build\n");
var wrongCirctProbe = await new CirctVersionProbe(
    ExternalToolHostSession.Create(sharedHostProfile, fixture.WorkRoot, wrongCirctRunner))
    .RunAsync(userApproved: true);
Check(!wrongCirctProbe.MatchesExpected && wrongCirctProbe.Status == ToolRunStatus.Blocked,
    "CIRCT version probe rejects output that differs from the pinned label");
var embeddedCirctRunner = new FixedOutputToolRunner("Wrapper says CIRCT firtool-1.163.0-compatible\n");
var embeddedCirctProbe = await new CirctVersionProbe(
    ExternalToolHostSession.Create(sharedHostProfile, fixture.WorkRoot, embeddedCirctRunner))
    .RunAsync(userApproved: true);
Check(!embeddedCirctProbe.MatchesExpected && embeddedCirctProbe.Status == ToolRunStatus.Blocked,
    "CIRCT version probe requires an exact version line");
using (var circtCancellation = new CancellationTokenSource())
{
    var cancelRunner = new CancellingToolRunner(circtCancellation);
    var cancelSession = ExternalToolHostSession.Create(sharedHostProfile, fixture.WorkRoot, cancelRunner);
    CirctVersionProbeReceipt cancelledProbe = await new CirctVersionProbe(cancelSession)
        .RunAsync(userApproved: true, circtCancellation.Token);
    Check(cancelRunner.Count == 1 && cancelledProbe.Status == ToolRunStatus.Cancelled,
        "CIRCT cancellation reaches the shared bridge runner");
}
var circtPanelEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var circtPanelRunner = new StubRunner(async (_, token) =>
{
    circtPanelEntered.TrySetResult();
    await Task.Delay(Timeout.InfiniteTimeSpan, token);
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes("late CIRCT output"), [], false);
});
using (var circtPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(
    ExternalToolHostSession.Create(sharedHostProfile, fixture.WorkRoot, circtPanelRunner),
    [new ExternalCapabilityBinding(new StudioExternalCapability("circt", "circt-version",
        circtFixtureTool.Version, "windows", ["fir"], ["version"]), "version")]))
{
    long circtPanelRevision = circtPanel.SwitchWorkspace(new ExternalWorkspaceBinding(
        "circt-cancel|snapshot-1", fixture.WorkRoot,
        new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
    var inspectedCirct = (await circtPanel.InspectAsync()).Single();
    bool approvedCirct = circtPanel.ApproveOnce("circt-version", inspectedCirct.Revision);
    Task<ToolExecutionReceipt> pendingCirct = circtPanel.RunApprovedAsync("circt-version", circtPanelRevision);
    await circtPanelEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
    circtPanel.Cancel();
    ToolExecutionReceipt cancelledCirctPanel = await pendingCirct;
    Check(inspectedCirct.Availability == ExternalToolAvailability.Available && approvedCirct &&
          circtPanelRunner.SawCancellation && cancelledCirctPanel.Status == ToolRunStatus.Cancelled &&
          cancelledCirctPanel.ActionId == "version" &&
          cancelledCirctPanel.CapturedStdout.Length == 0 && cancelledCirctPanel.ArtifactSha256 is null,
        "CIRCT panel reports explicit cancellation and suppresses late output/evidence");
}
if (OperatingSystem.IsWindows() && Environment.Is64BitProcess)
{
    var yosysBin = Path.Combine(fixture.WorkRoot, "yosys-bin");
    var yosysLib = Path.Combine(fixture.WorkRoot, "yosys-lib");
    Directory.CreateDirectory(yosysBin);
    Directory.CreateDirectory(yosysLib);
    var yosysFixtureExe = Path.Combine(yosysBin, "yosys.exe");
    File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), yosysFixtureExe);
    var systemDll = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll");
    foreach (string dll in new[] { "libgcc_s_seh-1.dll", "libwinpthread-1.dll", "libstdc++-6.dll", "libffi-8.dll",
                 "libreadline8.dll", "libtermcap-0.dll", "tcl86.dll", "zlib1.dll" })
        File.Copy(systemDll, Path.Combine(yosysLib, dll));
    var yosysSnapshot = await YosysWindowsInstallation.CaptureAsync(yosysFixtureExe, yosysLib);
    var yosysRuntime = new YosysRuntimeProfile(yosysLib, yosysSnapshot.FileSha256,
        yosysSnapshot.IdentitySha256, "0.70+368");
    var yosysEntry = new ExternalToolProfileEntry("oss-cad-suite", "2026-11-10", yosysFixtureExe,
        yosysSnapshot.FileSha256["yosys.exe"]);
    var yosysFixtureProfile = sharedHostProfile with { Tools = [graphvizFixtureTool, circtFixtureTool, yosysEntry], YosysRuntime = yosysRuntime };
    var deniedYosysRunner = new FixedOutputToolRunner("Yosys 0.70+368 (fixture)\n");
    var deniedYosys = await new YosysVersionProbe(ExternalToolHostSession.Create(yosysFixtureProfile,
        fixture.WorkRoot, deniedYosysRunner)).RunAsync(userApproved: false);
    Check(deniedYosys.Status == ToolRunStatus.Blocked && deniedYosysRunner.Count == 0,
        "Yosys fixed version action refuses without explicit user approval");
    var positiveYosysRunner = new FixedOutputToolRunner("Yosys 0.70+368 (fixture)\n");
    var positiveYosysHost = ExternalToolHostSession.Create(yosysFixtureProfile, fixture.WorkRoot, positiveYosysRunner);
    var positiveYosys = await new YosysVersionProbe(positiveYosysHost).RunAsync(userApproved: true);
    Check(positiveYosys.MatchesExpected && positiveYosys.Status == ToolRunStatus.CompletedUnqualified &&
          positiveYosysRunner.LastArguments.SequenceEqual(["-V"]) && positiveYosysRunner.LastInput is null &&
          positiveYosysRunner.LastOutputLimit == 16 * 1024,
        "Yosys version probe uses exact -V, bounded bridge output and remains unqualified");
    var yosysCapability = new StudioExternalCapability("yosys", "yosys-version", "0.70+368",
        "windows", ["sv"], ["version"]);
    using (var yosysPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(positiveYosysHost,
               [new ExternalCapabilityBinding(yosysCapability, "version")]))
    {
        yosysPanel.SwitchWorkspace(new ExternalWorkspaceBinding("yosys-panel", fixture.WorkRoot,
            new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
        var inspectedYosys = (await yosysPanel.InspectAsync()).Single();
        Check(!yosysPanel.TryRevokePending(yosysCapability.CapabilityId),
            "Yosys revoke is unavailable when consent is None");
        bool approved = yosysPanel.ApproveOnce(yosysCapability.CapabilityId, inspectedYosys.Revision);
        Check(approved && yosysPanel.TryRevokePending(yosysCapability.CapabilityId) &&
              !yosysPanel.TryRevokePending(yosysCapability.CapabilityId),
            "Yosys pending approval revokes once and cannot be replayed");
        var reinspectedYosys = (await yosysPanel.InspectAsync()).Single();
        approved = yosysPanel.ApproveOnce(yosysCapability.CapabilityId, reinspectedYosys.Revision);
        ToolExecutionReceipt panelYosys = await yosysPanel.RunApprovedAsync(yosysCapability.CapabilityId,
            reinspectedYosys.Revision);
        Check(reinspectedYosys.Availability == ExternalToolAvailability.Available && approved &&
              panelYosys.Status == ToolRunStatus.CompletedUnqualified && positiveYosysRunner.Count == 2 &&
              positiveYosysRunner.LastArguments.SequenceEqual(["-V"]),
            "Yosys panel uses the shared inspect, one-use approval and fixed-version probe route");
    }
    var revokeClock = new ManualTimeProvider(DateTimeOffset.UtcNow);
    using (var expiringYosysPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(positiveYosysHost,
               [new ExternalCapabilityBinding(yosysCapability, "version")], revokeClock))
    {
        expiringYosysPanel.SwitchWorkspace(new ExternalWorkspaceBinding("yosys-revoke-expiry", fixture.WorkRoot,
            new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
        var expiringInspection = (await expiringYosysPanel.InspectAsync()).Single();
        expiringYosysPanel.ApproveOnce(yosysCapability.CapabilityId, expiringInspection.Revision);
        revokeClock.Advance(TimeSpan.FromSeconds(61));
        Check(!expiringYosysPanel.TryRevokePending(yosysCapability.CapabilityId),
            "expired Yosys approval is not exposed as pending revoke");
    }
    var wrongYosysRuntime = ExternalToolHostSession.Create(yosysFixtureProfile with
        { YosysRuntime = yosysRuntime with { IdentitySha256 = new string('0', 64) } }, fixture.WorkRoot,
        new FixedOutputToolRunner("Yosys 0.70+368\n"));
    var wrongYosysProbe = await new YosysVersionProbe(wrongYosysRuntime).RunAsync(userApproved: true);
    Check(wrongYosysProbe.Status == ToolRunStatus.Blocked && wrongYosysRuntime.Registry.TryGet("yosys", out _),
        "Yosys runtime aggregate mismatch fails closed");
    var wrongYosysOutput = await new YosysVersionProbe(ExternalToolHostSession.Create(yosysFixtureProfile,
        fixture.WorkRoot, new FixedOutputToolRunner("Wrapper: Yosys 0.70+368-compatible\n")))
        .RunAsync(userApproved: true);
    Check(wrongYosysOutput.Status == ToolRunStatus.Blocked && !wrongYosysOutput.MatchesExpected,
        "Yosys version probe rejects embedded or compatible-looking version text");
    var mutatedDll = Path.Combine(yosysLib, "zlib1.dll");
    var mutatingYosysRunner = new MutatingFixedOutputToolRunner(
        "Yosys 0.70+368 (fixture)\n", mutatedDll);
    var changedDuringYosys = await new YosysVersionProbe(ExternalToolHostSession.Create(
        yosysFixtureProfile, fixture.WorkRoot, mutatingYosysRunner)).RunAsync(userApproved: true);
    Check(changedDuringYosys.Status == ToolRunStatus.Blocked && !changedDuringYosys.MatchesExpected,
        "Yosys runtime mutation during fixed version action blocks the receipt");
    File.Copy(systemDll, mutatedDll, overwrite: true);
    using (var yosysCancellation = new CancellationTokenSource())
    {
        var cancellingYosysRunner = new CancellingToolRunner(yosysCancellation);
        var cancelledYosys = await new YosysVersionProbe(ExternalToolHostSession.Create(
            yosysFixtureProfile, fixture.WorkRoot, cancellingYosysRunner))
            .RunAsync(userApproved: true, yosysCancellation.Token);
        Check(cancelledYosys.Status == ToolRunStatus.Cancelled && cancellingYosysRunner.Count == 1,
            "Yosys version action cancellation reaches the shared bridge runner");
    }
    var incompleteYosys = ExternalToolHostSession.Create(yosysFixtureProfile with { YosysRuntime = null },
        fixture.WorkRoot, new FixedOutputToolRunner(""));
    Check(!incompleteYosys.Registry.TryGet("yosys", out _) &&
          incompleteYosys.YosysConfigurationProblem?.Contains("runtime", StringComparison.OrdinalIgnoreCase) == true,
        "Yosys profile pin without the fixed runtime map is omitted and explained");

    string slangFixtureRoot = Path.Combine(fixture.WorkRoot, "slang-host-fixture");
    Directory.CreateDirectory(slangFixtureRoot);
    string slangFixtureExe = Path.Combine(slangFixtureRoot, "slang-server.exe");
    File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), slangFixtureExe);
    var slangEntry = new ExternalToolProfileEntry("slang-server", "v0.3.1", slangFixtureExe,
        Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(slangFixtureExe))));
    var slangProfile = sharedHostProfile with { Tools = [graphvizFixtureTool, circtFixtureTool, slangEntry] };
    var deniedSlangRunner = new FixedOutputToolRunner("slang-server version 0.3.1+2ad996f\n");
    var deniedSlangHost = ExternalToolHostSession.Create(slangProfile, fixture.WorkRoot, deniedSlangRunner);
    var deniedSlang = await new SlangVersionProbe(deniedSlangHost).RunAsync(userApproved: false);
    Check(deniedSlang.Status == ToolRunStatus.Blocked && deniedSlangRunner.Count == 0 &&
          deniedSlangHost.Registry.TryGet("slang-server", out var registeredSlang) &&
          registeredSlang.Actions.Count == 1 && registeredSlang.Actions["version"].ExactArguments.SequenceEqual(["--version"]),
        "Slang host registration contains only the explicit fixed version action");
    var positiveSlangRunner = new FixedOutputToolRunner("slang-server version 0.3.1+2ad996f\n");
    var positiveSlangHost = ExternalToolHostSession.Create(slangProfile, fixture.WorkRoot, positiveSlangRunner);
    var positiveSlang = await new SlangVersionProbe(positiveSlangHost).RunAsync(userApproved: true);
    Check(positiveSlang.MatchesExpected && positiveSlang.Status == ToolRunStatus.CompletedUnqualified &&
          positiveSlang.ObservedVersion == "0.3.1+2ad996f" &&
          positiveSlangRunner.LastArguments.SequenceEqual(["--version"]) && positiveSlangRunner.LastInput is null &&
          positiveSlangRunner.LastOutputLimit == 16 * 1024,
        "Slang version probe accepts exact release core with bounded build metadata through shared bridge");
    var wrongSlangOutput = await new SlangVersionProbe(ExternalToolHostSession.Create(slangProfile,
        fixture.WorkRoot, new FixedOutputToolRunner("slang-server version 0.3.10+2ad996f\n")))
        .RunAsync(userApproved: true);
    Check(wrongSlangOutput.Status == ToolRunStatus.Blocked && !wrongSlangOutput.MatchesExpected,
        "Slang version probe rejects a different release core despite matching prefix");
    using (var slangCancellation = new CancellationTokenSource())
    {
        var cancellingSlangRunner = new CancellingToolRunner(slangCancellation);
        var cancelledSlang = await new SlangVersionProbe(ExternalToolHostSession.Create(slangProfile,
            fixture.WorkRoot, cancellingSlangRunner)).RunAsync(userApproved: true, slangCancellation.Token);
        Check(cancelledSlang.Status == ToolRunStatus.Cancelled && cancellingSlangRunner.Count == 1,
            "Slang version probe cancellation reaches the shared runner");
    }
    var shortSlangLimits = ExternalToolExecutionLimitDefaults.Create().ToDictionary(x => x.Key, x => x.Value,
        StringComparer.OrdinalIgnoreCase);
    shortSlangLimits["slang-server"] = new ApprovedToolExecutionLimits(1000, 16 * 1024, 1024, 1024);
    var timeoutSlangRunner = new StubRunner(async (_, token) =>
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new ToolProcessResult(0, [], [], false);
    });
    var timedOutSlang = await new SlangVersionProbe(ExternalToolHostSession.Create(
        slangProfile with { ExecutionLimits = shortSlangLimits }, fixture.WorkRoot, timeoutSlangRunner))
        .RunAsync(userApproved: true);
    Check(timedOutSlang.Status == ToolRunStatus.TimedOut,
        "Slang fixed version probe observes the machine-local timeout cap (" + timedOutSlang.Status + ")");
    using (var slangPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(positiveSlangHost,
               [new ExternalCapabilityBinding(new StudioExternalCapability("slang-server", "slang-version",
                   "v0.3.1", "windows", ["sv"], ["version"]), "version")]))
    {
        slangPanel.SwitchWorkspace(new ExternalWorkspaceBinding("slang-panel", fixture.WorkRoot,
            new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
        var inspectedSlang = (await slangPanel.InspectAsync()).Single();
        bool approved = slangPanel.ApproveOnce("slang-version", inspectedSlang.Revision);
        ToolExecutionReceipt panelSlang = await slangPanel.RunApprovedAsync("slang-version", inspectedSlang.Revision);
        Check(inspectedSlang.Availability == ExternalToolAvailability.Available && approved &&
              panelSlang.Status == ToolRunStatus.CompletedUnqualified && positiveSlangRunner.Count == 2 &&
              positiveSlangRunner.LastArguments.SequenceEqual(["--version"]),
            "Slang version catalog uses shared inspect, one-use approval and fixed probe route");
    }
    string veribleBin = Directory.CreateDirectory(Path.Combine(fixture.WorkRoot, "verible-version-fixture")).FullName;
    string veribleLintExe = Path.Combine(veribleBin, "verible-verilog-lint.exe");
    string veribleFormatExe = Path.Combine(veribleBin, "verible-verilog-format.exe");
    File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), veribleLintExe);
    File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), veribleFormatExe);
    string veribleVersion = "v0.0-4298-g085eef05";
    var veribleLintEntry = new ExternalToolProfileEntry("verible", veribleVersion, veribleLintExe,
        Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(veribleLintExe))));
    var veribleFormatEntry = new ExternalToolProfileEntry("verible-format", veribleVersion, veribleFormatExe,
        Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(veribleFormatExe))));
    var veriblePanelRunner = new FixedOutputToolRunner("Version\t" + veribleVersion + "\n");
    var veribleHost = ExternalToolHostSession.Create(sharedHostProfile with
    {
        Tools = [graphvizFixtureTool, circtFixtureTool, veribleLintEntry, veribleFormatEntry]
    }, fixture.WorkRoot, veriblePanelRunner);
    using (var veriblePanel = ApprovedCapabilityPanelSession.CreateFromHostSession(veribleHost,
               [new ExternalCapabilityBinding(new StudioExternalCapability("verible", "verible-version",
                    veribleVersion, "windows", [], ["version"]), "version"),
                new ExternalCapabilityBinding(new StudioExternalCapability("verible-format", "verible-format-version",
                    veribleVersion, "windows", [], ["version"]), "version")]))
    {
        veriblePanel.SwitchWorkspace(new ExternalWorkspaceBinding("verible-version-panel", fixture.WorkRoot,
            new HashSet<string>(StringComparer.Ordinal), new Dictionary<string, string>(StringComparer.Ordinal)));
        ExternalToolView inspectedLint = await veriblePanel.InspectCapabilityAsync("verible-version");
        bool lintApproved = veriblePanel.ApproveOnce("verible-version", inspectedLint.Revision);
        ToolExecutionReceipt lintVersion = await veriblePanel.RunApprovedAsync("verible-version", inspectedLint.Revision);
        ExternalToolView inspectedFormat = await veriblePanel.InspectCapabilityAsync("verible-format-version");
        bool formatApproved = veriblePanel.ApproveOnce("verible-format-version", inspectedFormat.Revision);
        ToolExecutionReceipt formatVersion = await veriblePanel.RunApprovedAsync(
            "verible-format-version", inspectedFormat.Revision);
        Check(inspectedLint.Availability == ExternalToolAvailability.Available && lintApproved &&
              lintVersion.Status == ToolRunStatus.CompletedUnqualified &&
              inspectedFormat.Availability == ExternalToolAvailability.Available && formatApproved &&
              formatVersion.Status == ToolRunStatus.CompletedUnqualified && veriblePanelRunner.Count == 2 &&
              veriblePanelRunner.LastArguments.SequenceEqual(["--version"]),
            "Verible lint/formatter catalog actions share selected-capability inspect, one-use approval and version routing");
    }
    var noSlangHost = ExternalToolHostSession.Create(sharedHostProfile with { Tools = [graphvizFixtureTool] },
        fixture.WorkRoot, new FixedOutputToolRunner(""));
    Check(!noSlangHost.Registry.TryGet("slang-server", out _) &&
          noSlangHost.SlangConfigurationProblem?.Contains("not configured", StringComparison.OrdinalIgnoreCase) == true,
        "Slang absent profile pin is reported without inferring an installation");

    var gtkRoot = Path.Combine(fixture.WorkRoot, "gtkwave-host-fixture");
    var gtkBin = Directory.CreateDirectory(Path.Combine(gtkRoot, "bin"));
    var gtkHostLib = Directory.CreateDirectory(Path.Combine(gtkRoot, "lib"));
    var gtkHostExe = Path.Combine(gtkBin.FullName, "gtkwave.exe");
    File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native smoke apphost required."), gtkHostExe);
    File.Copy(systemDll, Path.Combine(gtkBin.FullName, "gtk-runtime.dll"));
    File.Copy(systemDll, Path.Combine(gtkHostLib.FullName, "gtk-support.dll"));
    var gtkSnapshot = await GtkWaveRuntimeSnapshot.CaptureAsync(gtkHostExe, gtkHostLib.FullName);
    var gtkVersion = "4.0.0-prealpha";
    var gtkRuntime = new GtkWaveRuntimeProfile(gtkHostLib.FullName, gtkSnapshot.FileSha256, gtkSnapshot.IdentitySha256);
    var gtkTool = new ExternalToolProfileEntry("gtkwave", gtkVersion, gtkHostExe,
        gtkSnapshot.FileSha256["bin/gtkwave.exe"]);
    var tracePath = Path.Combine(fixture.WorkRoot, "host-session.vcd");
    const string traceBytes = "$date test $end\n$enddefinitions $end\n#0\n";
    await File.WriteAllTextAsync(tracePath, traceBytes, new UTF8Encoding(false));
    string traceHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(tracePath)));
    var gtkPreview = new ViewerLaunchPreview("gtk-fixture", ViewerKind.GtkWave, gtkHostExe,
        gtkTool.ExecutableSha256.ToLowerInvariant(), Path.GetFullPath(tracePath), new FileInfo(tracePath).Length,
        "VCD", "Read-only candidate waveform handoff; NOT RUN / UNQUALIFIED RTL verification.")
        { WaveformSha256 = traceHash };
    var tokenClock = new ManualTimeProvider(DateTimeOffset.UtcNow);
    var tokenStore = new GtkWavePreviewTokenStore(tokenClock);
    string consumableToken = tokenStore.Register(gtkPreview, gtkHostExe, gtkTool.ExecutableSha256);
    bool firstConsume = tokenStore.TryConsume(consumableToken, out ViewerLaunchPreview? consumedPreview);
    Check(firstConsume && consumedPreview == gtkPreview &&
          !tokenStore.TryConsume(consumableToken, out _),
        "GTKWave preview token resolves its captured preview once and rejects replay");
    string expiredToken = tokenStore.Register(gtkPreview, gtkHostExe, gtkTool.ExecutableSha256);
    tokenClock.Advance(TimeSpan.FromMinutes(2));
    Check(!tokenStore.TryConsume(expiredToken, out _),
        "GTKWave preview token expires and is rejected at resolution");
    var capacityStore = new GtkWavePreviewTokenStore();
    int acceptedTokens = 0;
    Parallel.For(0, 64, _ =>
    {
        try { capacityStore.Register(gtkPreview, gtkHostExe, gtkTool.ExecutableSha256); Interlocked.Increment(ref acceptedTokens); }
        catch (InvalidOperationException) { }
    });
    Check(acceptedTokens == 32, "GTKWave concurrent preview token registration stays within its 32-entry cap");
    var gtkHostProfile = new ExternalToolProfile("test-installation-report", [gtkTool],
        GtkWaveRuntime: gtkRuntime, ExecutionLimits: ExternalToolExecutionLimitDefaults.Create());
    var noLaunchGtkRunner = new GtkWaveHostFakeRunner("GTKWave Analyzer v" + gtkVersion + "\n");
    var noLaunchGtkHost = ExternalToolHostSession.Create(gtkHostProfile, fixture.WorkRoot, noLaunchGtkRunner);
    var gtkPrepared = await new GtkWaveApprovedHandoff().PreviewAsync(noLaunchGtkHost,
        tracePath, traceHash);
    Check(gtkPrepared.Status == ViewerStatus.Blocked && gtkPrepared.Preview is { } preparedPreview &&
          preparedPreview.WaveformSha256 == traceHash && noLaunchGtkRunner.Count == 0,
        "GTKWave preview binds exact VCD bytes and pinned runtime without invoking the host runner");
    var noConsentGtk = await new GtkWaveApprovedHandoff().OpenAsync(noLaunchGtkHost, gtkPreview, userApproved: false);
    Check(noConsentGtk.Status == ViewerStatus.Blocked && noLaunchGtkRunner.Count == 0 &&
          noLaunchGtkHost.Registry.TryGet("gtkwave", out var sharedGtkProvider) &&
          sharedGtkProvider.Actions["open"].ArgumentPolicy == ApprovedToolArgumentPolicy.GtkWavePreviewToken,
        "GTKWave host session registers a closed token action and handoff starts no process without consent");
    var noRuntimeGtkHost = ExternalToolHostSession.Create(gtkHostProfile with { GtkWaveRuntime = null },
        fixture.WorkRoot, new GtkWaveHostFakeRunner("unused"));
    Check(!noRuntimeGtkHost.Registry.TryGet("gtkwave", out _) &&
          noRuntimeGtkHost.GtkWaveConfigurationProblem?.Contains("runtime", StringComparison.OrdinalIgnoreCase) == true,
        "GTKWave executable pin without a runtime map is omitted and explained");
    var staleGtkHost = ExternalToolHostSession.Create(gtkHostProfile with
        { GtkWaveRuntime = gtkRuntime with { IdentitySha256 = new string('0', 64) } }, fixture.WorkRoot);
    var staleGtkOpen = await new GtkWaveApprovedHandoff().OpenAsync(staleGtkHost, gtkPreview, userApproved: true);
    Check(staleGtkOpen.Status == ViewerStatus.Blocked,
        "GTKWave shared default runner blocks stale aggregate runtime identity before invocation");
    var sharedGtkRunner = new GtkWaveHostFakeRunner("GTKWave Analyzer v" + gtkVersion + "\n");
    var sharedGtkHost = ExternalToolHostSession.Create(gtkHostProfile, fixture.WorkRoot, sharedGtkRunner);
    var sharedGtkOpen = await new GtkWaveApprovedHandoff().OpenAsync(sharedGtkHost, gtkPreview, userApproved: true);
    Console.WriteLine($"GTKWave shared-host fixture: {sharedGtkOpen.Status} · {sharedGtkOpen.Diagnostic} · calls={sharedGtkRunner.Count}");
    Check(sharedGtkOpen.Status == ViewerStatus.Launched && sharedGtkRunner.Count == 2 &&
          sharedGtkRunner.Arguments[0].SequenceEqual(["--version"]) &&
          sharedGtkRunner.Arguments[1].Count == 2 && sharedGtkRunner.Arguments[1][0] == "--open-token" &&
          System.Text.RegularExpressions.Regex.IsMatch(sharedGtkRunner.Arguments[1][1], "\\A[0-9A-F]{64}\\z") &&
          !sharedGtkRunner.Arguments[1][1].Contains(Path.GetFileName(tracePath), StringComparison.Ordinal),
        "GTKWave version and digest-bound preview actions use the passed shared host bridge with opaque token argv");
    var mismatchedGtkRunner = new GtkWaveHostFakeRunner("GTKWave Analyzer v0.0\n");
    var mismatchedGtkHost = ExternalToolHostSession.Create(gtkHostProfile, fixture.WorkRoot, mismatchedGtkRunner);
    Check((await new GtkWaveApprovedHandoff().OpenAsync(mismatchedGtkHost, gtkPreview, userApproved: true)).Status == ViewerStatus.Blocked &&
          mismatchedGtkRunner.Count == 1,
        "GTKWave shared-host handoff refuses a version mismatch before opening the trace");
}
await circtSnapshot.RequireCurrentAsync();
using (var cancelledCirctSnapshot = new CancellationTokenSource())
{
    cancelledCirctSnapshot.Cancel();
    try { await CirctRuntimeSnapshot.CaptureAsync(circtTestExe, circtTestBin, cancelledCirctSnapshot.Token); Check(false, "CIRCT runtime snapshot cancellation"); }
    catch (OperationCanceledException) { Check(true, "CIRCT runtime snapshot cancellation"); }
}
File.Copy(circtTestDll, Path.Combine(circtTestBin, "added.dll"));
try { await circtSnapshot.RequireCurrentAsync(); Check(false, "CIRCT runtime inventory addition marked stale"); }
catch (InvalidDataException) { Check(true, "CIRCT runtime inventory addition marked stale"); }
File.Delete(Path.Combine(circtTestBin, "added.dll"));
await File.AppendAllTextAsync(circtTestDll, "changed");
try { await circtSnapshot.RequireCurrentAsync(); Check(false, "CIRCT runtime changed bytes marked stale"); }
catch (InvalidDataException) { Check(true, "CIRCT runtime changed bytes marked stale"); }
var circtProfileJson = System.Text.Json.JsonSerializer.Serialize(new
{
    schema = ExternalToolProfileReader.Schema,
    installationReport = inventoryPath,
    tools = new[] { new { id = "circt", version = "fixture-1", executable = circtTestExe,
        sha256 = circtSnapshot.FileSha256["circt-opt.exe"] } },
    circtRuntime = new { libraryDirectory = circtTestBin, identitySha256 = circtSnapshot.IdentitySha256,
        fileSha256 = circtSnapshot.FileSha256 }
});
await File.WriteAllTextAsync(profilePath, circtProfileJson);
var circtProfile = await ExternalToolProfileReader.ReadAsync(profilePath);
Check(circtProfile.CirctRuntime?.FileSha256.Count == 2 &&
      circtProfile.ExecutionLimits?["circt"].MaximumInputBytes == 1024,
    "typed CIRCT runtime pins and default execution limits load from local profile");
var badCirctIdentity = circtProfileJson.Replace(circtSnapshot.IdentitySha256, new string('0', 64), StringComparison.Ordinal);
await File.WriteAllTextAsync(profilePath, badCirctIdentity);
try { await ExternalToolProfileReader.ReadAsync(profilePath); Check(false, "CIRCT runtime aggregate identity mismatch rejected"); }
catch (InvalidDataException) { Check(true, "CIRCT runtime aggregate identity mismatch rejected"); }
string inventoryHash = new string('a', 64);
await File.WriteAllTextAsync(inventoryPath, "{\"entries\":{\"source\":{\"kind\":\"git-source\",\"status\":\"source-only\",\"path\":\"//untrusted.invalid/source\"},\"server\":{\"executable\":\"not-a-real-program\",\"version\":\"1\",\"sha256\":\"" + inventoryHash + "\",\"executableSha256\":\"" + inventoryHash + "\"}}}");
var inventory = await InstallationReportReader.ReadAsync(inventoryPath);
Check(inventory.Count == 2 && inventory[0].Status == "source-only" && inventory[1].DeclaredExecutable == "not-a-real-program" &&
      inventory[1].ArchiveSha256 == inventoryHash && inventory[1].ExecutableSha256 == inventoryHash,
    "installation inventory labels archive and extracted executable digests as untrusted declarations");
await File.WriteAllTextAsync(inventoryPath, "{\"entries\":{\"инструмент\":{\"version\":\"версия 1\",\"directRequirements\":[\"обычная зависимость\"]}}}");
inventory = await InstallationReportReader.ReadAsync(inventoryPath);
Check(inventory.Single().Version == "версия 1", "installation inventory accepts ordinary Unicode");
foreach (var unsafeInventory in new[]
{
    "{\"entries\":{\"tool\\u202Eexe\":{}}}",
    "{\"entries\":{\"tool\":{\"version\":\"1\\u202Eexe\"}}}",
    "{\"entries\":{\"tool\":{\"path\":\"ok\\nforged\"}}}",
    "{\"entries\":{\"tool\":{\"directRequirements\":[\"ok\\u2028forged\"]}}}"
})
{
    await File.WriteAllTextAsync(inventoryPath, unsafeInventory);
    try { await InstallationReportReader.ReadAsync(inventoryPath); Check(false, "unsafe installation display metadata rejected"); }
    catch (InvalidDataException) { Check(true, "unsafe installation display metadata rejected"); }
}
await File.WriteAllTextAsync(inventoryPath, "{\"entries\":{\"server\":{\"sha256\":\"bad\"}}}");
try { await InstallationReportReader.ReadAsync(inventoryPath); Check(false, "malformed inventory digest rejected"); }
catch (InvalidDataException) { Check(true, "malformed inventory digest rejected"); }
await File.WriteAllTextAsync(inventoryPath, "{\"entries\":{\"x\":{},\"X\":{}}}");
try { await InstallationReportReader.ReadAsync(inventoryPath); Check(false, "duplicate inventory entries rejected"); }
catch (InvalidDataException) { Check(true, "duplicate inventory entries rejected"); }
await File.WriteAllTextAsync(inventoryPath, new string('x', InstallationReportReader.MaximumBytes + 1));
try { await InstallationReportReader.ReadAsync(inventoryPath); Check(false, "oversized inventory rejected"); }
catch (InvalidDataException) { Check(true, "oversized inventory rejected"); }
using (var cancelledInventory = new CancellationTokenSource())
{
    cancelledInventory.Cancel();
    await File.WriteAllTextAsync(inventoryPath, "{\"entries\":{}}");
    try { await InstallationReportReader.ReadAsync(inventoryPath, cancelledInventory.Token); Check(false, "cancelled inventory rejected"); }
    catch (OperationCanceledException) { Check(true, "cancelled inventory rejected"); }
}
var fakeInspectionPath = Path.Combine(fixture.WorkRoot, "fake-inspection.exe");
var suiteRootHint = Path.Combine(fixture.WorkRoot, "suite");
var yosysHint = Path.Combine(suiteRootHint, "bin", "yosys.exe");
Check(InstallationReportReader.SuiteLibraryCandidate(yosysHint) == Path.Combine(suiteRootHint, "lib") &&
      InstallationReportReader.SuiteLibraryCandidate(Path.Combine(suiteRootHint, "bin", "gtkwave.exe")) == Path.Combine(suiteRootHint, "lib") &&
      InstallationReportReader.SuiteLibraryCandidate("relative/yosys.exe") is null &&
      InstallationReportReader.SuiteLibraryCandidate(Path.Combine(suiteRootHint, "other", "yosys.exe")) is null &&
      InstallationReportReader.SuiteLibraryCandidate(Path.Combine(suiteRootHint, "bin", "other.exe")) is null,
    "suite library suggestion is a path-only convention for the selected binaries");
await File.WriteAllBytesAsync(fakeInspectionPath, [0x4d, 0x5a, 0, 0]);
var observedFake = await DeclaredExecutableInspector.InspectAsync(fakeInspectionPath);
Check(!observedFake.WindowsX64Pe && observedFake.Sha256 == Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(fakeInspectionPath))), "malformed PE inspected but not identified as x64 PE");
var observedProfile = new ExternalToolProfileEntry("slang-server", "1", observedFake.Path, observedFake.Sha256);
Check(ExternalToolProfileReader.MatchesObservation(observedProfile, "slang-server", observedFake) &&
      !ExternalToolProfileReader.MatchesObservation(observedProfile, "verible", observedFake) &&
      !ExternalToolProfileReader.MatchesObservation(observedProfile with { ExecutableSha256 = new string('0', 64) }, "slang-server", observedFake) &&
      !ExternalToolProfileReader.MatchesObservation(observedProfile with { ExecutablePath = observedFake.Path + ".other" }, "slang-server", observedFake) &&
      !ExternalToolProfileReader.MatchesObservation(observedProfile with { ExecutableSha256 = "bad" }, "slang-server", observedFake),
    "profile setup requires matching ID, observed path and executable pin");
Check((await DeclaredExecutableInspector.InspectPinnedAsync(fakeInspectionPath, observedFake.Sha256.ToLowerInvariant())).Sha256 == observedFake.Sha256,
    "configured pin matches captured bytes without launching");
try { await DeclaredExecutableInspector.InspectPinnedAsync(fakeInspectionPath, new string('0', 64)); Check(false, "wrong configured pin rejected"); }
catch (InvalidDataException) { Check(true, "wrong configured pin rejected"); }
try { await DeclaredExecutableInspector.InspectPinnedAsync(fakeInspectionPath, "bad"); Check(false, "malformed configured pin rejected"); }
catch (ArgumentException) { Check(true, "malformed configured pin rejected"); }
try { await DeclaredExecutableInspector.InspectAsync(Path.Combine(fixture.WorkRoot, "missing.exe")); Check(false, "missing executable rejected"); }
catch (IOException) { Check(true, "missing executable rejected"); }
using (var cancelledInspection = new CancellationTokenSource())
{
    cancelledInspection.Cancel();
    try { await DeclaredExecutableInspector.InspectAsync(fakeInspectionPath, cancelledInspection.Token); Check(false, "cancelled executable inspection rejected"); }
    catch (OperationCanceledException) { Check(true, "cancelled executable inspection rejected"); }
}
if (args.Length == 3 && args[0] == "--python-eda-report")
{
    var declarations = await InstallationReportReader.ReadAsync(Path.GetFullPath(args[1]));
    var pythonEdaDeclaration = declarations.SingleOrDefault(x => x.Id == "python-eda");
    var snapshot = await PythonRuntimeSnapshot.CaptureVenvAsync(Path.GetFullPath(args[2]));
    var inspection = await PythonEdaPackageInspector.InspectAsync(pythonEdaDeclaration, snapshot);
    Check(inspection.State == PythonEdaPackageSetState.DeclaredPackagesMatchObserved && inspection.Requirements.Count > 0 &&
          inspection.Requirements.All(x => x.Matches) && !inspection.GrantsLaunchCapability,
        "declared Python EDA development package pins match the explicitly selected venv snapshot");
    foreach (var requirement in inspection.Requirements)
        Console.WriteLine($"Development package: {requirement.Name} {requirement.ObservedVersion} · declaration matched");
    Console.WriteLine($"Python EDA package status: {inspection.State}; runtime SHA-256 {inspection.RuntimeSnapshotSha256}; no execution authorization.");
}
else if (args.Length == 3 && args[0] == "--python-inventory")
{
    var observed = await PythonRuntimeSnapshot.CaptureAsync(Path.GetFullPath(args[1]), Path.GetFullPath(args[2]));
    Check(observed.FileSha256.Count > 2, "explicit local Python trees inventoried without execution");
    var realPackages = await PythonPackageInventory.ReadAsync(observed);
    Check(realPackages.Any(p => p.Name.Equals("fusesoc", StringComparison.OrdinalIgnoreCase)) &&
          realPackages.Any(p => p.Name.Equals("edalize", StringComparison.OrdinalIgnoreCase)) &&
          realPackages.Any(p => p.Name.Equals("peakrdl", StringComparison.OrdinalIgnoreCase)), "installed EDA package metadata observed");
    foreach (var package in realPackages.Where(p => p.Name.Equals("fusesoc", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("edalize", StringComparison.OrdinalIgnoreCase) || p.Name.Equals("peakrdl", StringComparison.OrdinalIgnoreCase)))
        Console.WriteLine($"Declared package: {package.Name} {package.Version}");
    Console.WriteLine($"Python inventory: {observed.FileSha256.Count} files; SHA-256 {observed.IdentitySha256}; no execution authorization.");
}
else if (args.Length == 2 && args[0] == "--installation-report")
{
    var actual = await InstallationReportReader.ReadAsync(Path.GetFullPath(args[1]));
    Check(actual.Any(x => x.Id == "slang-server" && x.DeclaredExecutable.EndsWith("slang-server.exe", StringComparison.OrdinalIgnoreCase)) &&
          actual.Any(x => x.Id == "bender" && x.Status == "source-only"), "real installation report contains server and source-only Bender declarations");
    if (OperatingSystem.IsWindows())
    {
        var iverilog = actual.SingleOrDefault(x => x.Id == "iverilog");
        if (iverilog is not null)
        {
            var observedIverilog = await DeclaredExecutableInspector.InspectAsync(iverilog.DeclaredExecutable);
            Check(iverilog.Kind == "binary-archive" && iverilog.Status == "extracted" &&
                  iverilog.PackageId == "oss-cad-suite" && iverilog.Version == "2026-11-10" &&
                  observedIverilog.WindowsX64Pe &&
                  observedIverilog.Sha256.Equals(iverilog.ExecutableSha256, StringComparison.OrdinalIgnoreCase),
                "real Icarus inventory resolves to matching native PE bytes through passive inspection only");
            Console.WriteLine("Icarus compiler inventory SHA-256: " + observedIverilog.Sha256 + " · NO EXECUTABLE ACTION.");
        }
        else Console.WriteLine("SKIP: installation report has no Icarus compiler declaration; no file was selected or launched.");

        foreach (string toolId in new[] { "sby", "eqy", "mcy" })
        {
            InstalledToolDeclaration? formalTool = actual.SingleOrDefault(x => x.Id == toolId);
            if (formalTool is null) continue; // The separate final installation copy may be older.
            string actualHash;
            await using (var input = File.OpenRead(formalTool.DeclaredExecutable))
                actualHash = Convert.ToHexString(await SHA256.HashDataAsync(input));
            Check(formalTool.Kind == "binary-archive" && formalTool.Status == "extracted" &&
                  formalTool.PackageId == "oss-cad-suite" && formalTool.Version == "2026-11-10" &&
                  actualHash.Equals(formalTool.ExecutableSha256, StringComparison.OrdinalIgnoreCase),
                $"real {toolId} inventory declaration matches the OSS CAD Suite package and current file bytes without launch");
        }
        var suite = actual.Single(x => x.Id == "oss-cad-suite");
        var gtkPath = InstallationReportReader.SuiteGtkWaveCandidate(suite) ?? throw new Exception("GTKWave candidate missing.");
        var gtk = await DeclaredExecutableInspector.InspectAsync(gtkPath);
        Check(gtk.WindowsX64Pe && Path.GetFileName(gtk.Path) == "gtkwave.exe", "real suite GTKWave candidate is inspected explicitly");
        Check(InstallationReportReader.SuiteGtkWaveCandidate(suite with { DeclaredExecutable = "relative/yosys.exe" }) is null &&
              InstallationReportReader.SuiteGtkWaveCandidate(suite with { Id = "other" }) is null,
            "GTKWave candidate rejected for relative or unrelated declaration");
        var server = actual.Single(x => x.Id == "slang-server");
        var binary = await DeclaredExecutableInspector.InspectAsync(server.DeclaredExecutable);
        Check(binary.WindowsX64Pe && binary.Sha256 == Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(server.DeclaredExecutable))),
            "real declared slang-server is an x64 PE and observed file SHA-256 matches");
        var verilator = actual.SingleOrDefault(x => x.Id == "verilator");
        if (verilator is not null)
        {
            Check(verilator.PackageId == "oss-cad-suite" && verilator.Version == "2026-11-10" &&
                  verilator.ExecutableSha256.Length == 64,
                "Verilator inventory preserves parent package identity, package release and separate executable digest");
            var observedVerilator = await DeclaredExecutableInspector.InspectAsync(verilator.DeclaredExecutable);
            Check(observedVerilator.WindowsX64Pe &&
                  observedVerilator.Path.Equals(verilator.DeclaredExecutable, StringComparison.OrdinalIgnoreCase) &&
                  observedVerilator.Sha256.Equals(verilator.ExecutableSha256, StringComparison.OrdinalIgnoreCase),
                "real Verilator declaration resolves to the expected native executable bytes without launching it");
            Console.WriteLine("Verilator report-selected bytes SHA-256: " + observedVerilator.Sha256 + " · NOT RUN.");
        }
        else Console.WriteLine("SKIP: installation report has no Verilator declaration; no file was selected or launched.");
    }
}
else if (args.Length == 1 && args[0] == "--wsl-root-generator-route-probe")
{
    await RootGeneratorRouteSmoke.RunAsync();
    return;
}
else if (args.Length == 1 && args[0] == "--wsl-private-output-stage-smoke")
{
    _ = await WslPrivateOutputStageSmoke.RunAsync();
    return;
}
else if (args.Length != 0) throw new ArgumentException("Use --installation-report <path>, --python-inventory <base> <venv>, --python-eda-report <report> <venv>, --probe-circt <profile>, --probe-circt-firtool <profile>, --probe-yosys <profile>, --probe-vvp <profile>, --probe-slang-version <profile>, or --wsl-root-generator-route-probe.");
assertions += await WslPrivateOutputStageSmoke.RunAsync();
await VerilatorRuntimeSmoke.RunAsync();
Console.WriteLine($"S17 positive/negative smoke complete: {assertions} assertions. No EDA binaries required.");

static string HexSha(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

sealed class ManualTimeProvider(DateTimeOffset initial) : TimeProvider
{
    private DateTimeOffset _now = initial;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan delta) => _now += delta;
}

sealed class StubRunner(Func<ToolLaunchSpec, CancellationToken, Task<ToolProcessResult>> run) : IToolProcessRunner
{
    public int Count { get; private set; }
    public bool SawCancellation { get; private set; }
    public ToolLaunchSpec? Last { get; private set; }
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec spec, CancellationToken ct)
    {
        Count++;
        Last = spec;
        try { return await run(spec, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            SawCancellation = true;
            throw;
        }
    }
}

sealed class StubDuplexRunner : IConfinedDuplexToolRunner
{
    public int Count { get; private set; }
    public bool WaitForCancellation { get; set; }
    public bool SawCancellation { get; private set; }

    public async Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
        CancellationToken cancellationToken)
    {
        Count++;
        if (WaitForCancellation)
        {
            try { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            catch (OperationCanceledException) { SawCancellation = true; throw; }
        }
        using var output = new MemoryStream();
        using var input = new MemoryStream();
        await session(output, input, cancellationToken);
    }
}

sealed class FailingDuplexRunner(Exception failure) : IConfinedDuplexToolRunner
{
    public int Count { get; private set; }
    public Task RunAsync(ToolLaunchSpec launch, Func<Stream, Stream, CancellationToken, Task> session,
        CancellationToken cancellationToken)
    {
        Count++;
        return Task.FromException(failure);
    }
}

sealed class FixedOutputToolRunner(string output) : IToolProcessRunner
{
    public int Count { get; private set; }
    public IReadOnlyList<string> LastArguments { get; private set; } = Array.Empty<string>();
    public byte[]? LastInput { get; private set; }
    public int LastOutputLimit { get; private set; }
    public int LastInputLimit { get; private set; }
    public string? LastWorkingDirectory { get; private set; }

    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Count++;
        LastArguments = launch.Arguments;
        LastWorkingDirectory = launch.WorkingDirectory;
        LastInput = launch.StandardInput;
        LastOutputLimit = launch.MaximumOutputBytesPerStream;
        LastInputLimit = launch.MaximumInputBytes;
        return Task.FromResult(new ToolProcessResult(0, Encoding.UTF8.GetBytes(output), [], false));
    }
}

sealed class MutatingFixedOutputToolRunner(string output, string fileToMutate) : IToolProcessRunner
{
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        File.AppendAllText(fileToMutate, "mutation");
        return Task.FromResult(new ToolProcessResult(0, Encoding.UTF8.GetBytes(output), [], false));
    }
}

sealed class DelayedToolRunner(TimeSpan delay, string output = "Icarus Verilog runtime version " + VvpVersionProbe.CandidateVersion + "\n") : IToolProcessRunner
{
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        await Task.Delay(delay, cancellationToken);
        return new ToolProcessResult(0, Encoding.UTF8.GetBytes(output), [], false);
    }
}

sealed class GtkWaveHostFakeRunner(string versionOutput) : IToolProcessRunner
{
    public int Count { get; private set; }
    public List<IReadOnlyList<string>> Arguments { get; } = [];

    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Count++;
        Arguments.Add(launch.Arguments.ToArray());
        if (launch.Arguments.SequenceEqual(["--version"]))
            return Task.FromResult(new ToolProcessResult(0, Encoding.UTF8.GetBytes(versionOutput), [], false));
        if (launch.Arguments.Count == 2 && launch.Arguments[0] == "--open-token" &&
            System.Text.RegularExpressions.Regex.IsMatch(launch.Arguments[1], "\\A[0-9A-F]{64}\\z"))
            return Task.FromResult(new ToolProcessResult(0, Encoding.UTF8.GetBytes("viewer started"), [], false,
                StartedAndRunning: true));
        throw new InvalidDataException("GTKWave fake runner received unexpected argv.");
    }
}

sealed class CancellingToolRunner(CancellationTokenSource cancellation) : IToolProcessRunner
{
    public int Count { get; private set; }

    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Count++;
        cancellation.Cancel();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("Cancelled test runner unexpectedly returned.");
    }
}

sealed class ToolFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "cw-s17-" + Guid.NewGuid().ToString("N"));
    public string InstallRoot { get; }
    public string WorkRoot { get; }
    public string Executable { get; }
    public string FileSha { get; }

    public ToolFixture()
    {
        InstallRoot = Path.Combine(Root, "trusted-binaries");
        WorkRoot = Path.Combine(Root, "work");
        Directory.CreateDirectory(InstallRoot);
        Directory.CreateDirectory(WorkRoot);
        Executable = Path.Combine(InstallRoot, OperatingSystem.IsWindows() ? "fake-tool.exe" : "fake-tool");
        byte[] binary = OperatingSystem.IsWindows()
            ? [(byte)'M', (byte)'Z', 0, 0, 1, 2, 3, 4]
            : [0x7f, (byte)'E', (byte)'L', (byte)'F', 1, 2, 3, 4];
        File.WriteAllBytes(Executable, binary);
        FileSha = Convert.ToHexString(SHA256.HashData(binary));
    }

    public ApprovedToolProvider Provider(ApprovedToolAction action,
        IReadOnlyDictionary<string, string>? environment = null) =>
        new("fake", "1.2.3", FileSha, InstallRoot, Executable, WorkRoot, [action],
            environment ?? new Dictionary<string, string> { ["LANG"] = "C" });

    public StudioToolRequest Request(IReadOnlyList<string> arguments) =>
        new("fake", arguments, WorkRoot, TimeSpan.FromMilliseconds(250));

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

sealed class IcarusNoProcessRunner : IToolProcessRunner
{
    public int Calls { get; private set; }
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        throw new Exception("Unexpected process launch in Icarus no-launch probe: " + launch.ExecutablePath);
    }
}

static class BackendEmissionPositivePathSmoke
{
public static async Task AssertSyntheticBackendEmissionPositivePath(JsonElement responseRoot,
    StudioWorkspaceSession session, string expectedRequestSha, string expectedProducerImageSha,
    string expectedProducerSourceSha)
{
    string tempDirectory = Path.Combine(Path.GetTempPath(), "cw-backend-emission-positive-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(tempDirectory);
    try
    {
        string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
        string sourceDirectory = Path.GetDirectoryName(session.ProjectPath)
            ?? throw new InvalidDataException("Synthetic fixture source workspace has no directory.");
        var secureReader = new CircuitWeave.Studio.Model.SecureArtifacts.StudioSecureArtifactReader();
        StudioArtifactInspection Existing(string id, StudioArtifactKind kind) =>
            session.Artifacts.Single(item => item.Artifact.Id == id && item.Artifact.Kind == kind);
        async Task<byte[]> ReadPinned(StudioArtifactInspection inspection)
        {
            // Copy only the bytes admitted by the original publication; do not
            // reopen through a substituted inspection path or repin source bytes.
            StudioArtifactReference reference = inspection.Artifact;
            if (session.Project.Artifacts.Single(item => item.Id == reference.Id) != reference ||
                !inspection.HasDeclaredDigest || reference.ByteLength != inspection.ActualSize ||
                !string.Equals(reference.Sha256, inspection.ActualSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Synthetic fixture source identity differs from its manifest: " + reference.Id);
            var verified = await secureReader.ReadVerifiedAsync(sourceDirectory, reference);
            return verified.Content.ToArray();
        }
        Task<byte[]> ReadArtifact(string id, StudioArtifactKind kind) => ReadPinned(Existing(id, kind));
        string WriteStaged(StudioArtifactReference reference, byte[] bytes)
        {
            // Reuse the production lexical path policy, including snapshot and
            // device-name restrictions, for writes to this private test stage.
            CircuitWeave.Studio.Model.WorkspaceArtifactLocator.EnsureNoPathCollisions([reference]);
            string path = Path.Combine(tempDirectory,
                reference.RelativePath.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using FileStream stream = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(bytes);
            return path;
        }
        StudioArtifactInspection WriteSynthetic(string id, StudioArtifactKind kind, string fileName, byte[] bytes,
            StudioArtifactInspection? prior = null)
        {
            StudioArtifactReference reference = prior is null
                ? new StudioArtifactReference(id, kind,
                    "snapshots/" + responseRoot.GetProperty("receipt").GetProperty("studioSnapshotSha256").GetString() + "/synthetic/" + fileName,
                    Sha(bytes), bytes.Length, kind == StudioArtifactKind.SystemVerilog ? "text/x-systemverilog" : "application/json")
                : prior.Artifact with { Sha256 = Sha(bytes), ByteLength = bytes.Length };
            string path = WriteStaged(reference, bytes);
            return new(reference, path, Sha(bytes), true, bytes.Length);
        }
        StudioArtifactReference[] ReplaceProjectArtifact(StudioArtifactReference[] references, StudioArtifactReference replacement) =>
            references.Select(item => item.Id == replacement.Id && item.Kind == replacement.Kind ? replacement : item)
                .Concat(references.Any(item => item.Id == replacement.Id && item.Kind == replacement.Kind)
                    ? [] : [replacement]).ToArray();
        StudioArtifactInspection[] ReplaceInspection(StudioArtifactInspection[] inspections, StudioArtifactInspection replacement) =>
            inspections.Select(item => item.Artifact.Id == replacement.Artifact.Id && item.Artifact.Kind == replacement.Artifact.Kind
                    ? replacement : item)
                .Concat(inspections.Any(item => item.Artifact.Id == replacement.Artifact.Id && item.Artifact.Kind == replacement.Artifact.Kind)
                    ? [] : [replacement]).ToArray();

        JsonObject response = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(responseRoot))!.AsObject();
        JsonObject receipt = response["receipt"]!.AsObject();
        JsonObject root = receipt["root"]!.AsObject();
        JsonObject receiptRtl = receipt["rtl"]!.AsObject();
        JsonObject toolchain = receipt["toolchain"]!.AsObject();
        JsonObject atomic = JsonNode.Parse(await ReadArtifact("csharp-hls-atomic-receipt", StudioArtifactKind.CandidateRunProvenance))!.AsObject();
        JsonObject publicationEvidence = JsonNode.Parse(await ReadArtifact("csharp-hls-publication-evidence", StudioArtifactKind.CandidateRunProvenance))!.AsObject();
        JsonObject designIndex = JsonNode.Parse(await ReadArtifact(CSharpHlsDesignIndexReader.ArtifactId,
            StudioArtifactKind.CandidateRunProvenance))!.AsObject();

        const string rtlId = "synthetic-candidate-rtl";
        const string emissionId = "csharp-hls-backend-emission-evidence";
        byte[] rtlBytes = Encoding.UTF8.GetBytes("module synthetic_candidate; endmodule\n");
        string rtlSha = Sha(rtlBytes);
        string scalarAdmissionSha = new('1', 64);
        string mlirSha = new('2', 64);
        string firtoolSha = new('3', 64);
        string fileListSha = new('4', 64);
        string versionAuditSha = new('5', 64);
        string exportAuditSha = new('6', 64);
        string loweringDigest = new('7', 64);
        string moduleName = root["module"]!.GetValue<string>();
        string hwirId = atomic["hwir"]!["artifactId"]!.GetValue<string>();
        string canonicalHwirSha = atomic["canonicalHwirSha256"]!.GetValue<string>();

        JsonObject selectedIndexRoot = designIndex["roots"]!.AsArray().Select(item => item!.AsObject())
            .Single(item => item["rootId"]!.GetValue<string>() == atomic["rootId"]!.GetValue<string>());
        selectedIndexRoot["rtlStatus"] = "CandidateOnly";
        selectedIndexRoot["rtlArtifactId"] = rtlId;
        selectedIndexRoot["rtlArtifactSha256"] = rtlSha;
        byte[] designIndexBytes = Encoding.UTF8.GetBytes(designIndex.ToJsonString());
        string designIndexSha = Sha(designIndexBytes);

        JsonObject rtlPin = new() { ["artifactId"] = rtlId, ["sha256"] = rtlSha };
        JsonObject emission = new()
        {
            ["schema"] = "circuitweave.csharp-hls-backend-emission-evidence/v1",
            ["status"] = "CandidateOnly",
            ["rootId"] = atomic["rootId"]!.GetValue<string>(),
            ["contractVersion"] = "cw-int08-scalar-files/v2",
            ["moduleName"] = moduleName,
            ["hwir"] = new JsonObject { ["artifactId"] = hwirId, ["sha256"] = canonicalHwirSha },
            ["scalarAdmissionSha256"] = scalarAdmissionSha,
            ["mlirSha256"] = mlirSha,
            ["firtoolVersion"] = "1.160.0",
            ["firtoolSha256"] = firtoolSha,
            ["fileListPath"] = moduleName + ".f",
            ["fileListSha256"] = fileListSha,
            ["versionAuditSha256"] = versionAuditSha,
            ["exportAuditSha256"] = exportAuditSha,
            ["loweringDigest"] = loweringDigest,
            ["rtl"] = rtlPin.DeepClone()
        };
        byte[] emissionBytes = Encoding.UTF8.GetBytes(emission.ToJsonString());
        string emissionSha = Sha(emissionBytes);

        receipt["designIndex"]!["sha256"] = designIndexSha;
        receiptRtl["status"] = "CandidateOnly";
        receiptRtl["code"] = "CWHLS0000";
        receiptRtl["message"] = "Synthetic candidate fixture exercises the bounded backend-emission consumer path.";
        receiptRtl["mapping"] = "Unmapped";
        receiptRtl["artifactId"] = rtlId;
        receiptRtl["sha256"] = rtlSha;
        receiptRtl["firtoolSha256"] = firtoolSha;
        receiptRtl["mlirSha256"] = mlirSha;
        receiptRtl["fileListSha256"] = fileListSha;
        receiptRtl["versionAuditSha256"] = versionAuditSha;
        receiptRtl["exportAuditSha256"] = exportAuditSha;
        receiptRtl["scalarAdmissionSha256"] = scalarAdmissionSha;
        receiptRtl["loweringDigest"] = loweringDigest;
        toolchain["firtoolVersion"] = "1.160.0";
        toolchain["firtoolSha256"] = firtoolSha;
        atomic["designIndex"]!["sha256"] = designIndexSha;
        atomic["rtlStatus"] = "CandidateOnly";
        atomic["rtlMapping"] = "Unmapped";
        atomic["rtl"] = rtlPin.DeepClone();
        atomic["backendEmission"] = new JsonObject { ["artifactId"] = emissionId, ["sha256"] = emissionSha };
        publicationEvidence["designIndex"]!["sha256"] = designIndexSha;
        publicationEvidence["rtlStatus"] = "CandidateOnly";
        publicationEvidence["rtlMapping"] = "Unmapped";
        publicationEvidence["rtl"] = rtlPin.DeepClone();
        foreach (JsonObject receiptRoot in receipt["designIndex"]!["roots"]!.AsArray().Select(item => item!.AsObject()))
        {
            if (receiptRoot["rootId"]!.GetValue<string>() != atomic["rootId"]!.GetValue<string>()) continue;
            receiptRoot["rtlStatus"] = "CandidateOnly";
            receiptRoot["rtlArtifactId"] = rtlId;
            receiptRoot["rtlArtifactSha256"] = rtlSha;
        }

        StudioArtifactInspection indexInspection = WriteSynthetic(CSharpHlsDesignIndexReader.ArtifactId,
            StudioArtifactKind.CandidateRunProvenance, "candidate-design-index.json", designIndexBytes,
            Existing(CSharpHlsDesignIndexReader.ArtifactId, StudioArtifactKind.CandidateRunProvenance));
        StudioArtifactInspection atomicInspection = WriteSynthetic("csharp-hls-atomic-receipt",
            StudioArtifactKind.CandidateRunProvenance, "candidate-atomic-receipt.json",
            Encoding.UTF8.GetBytes(atomic.ToJsonString()), Existing("csharp-hls-atomic-receipt", StudioArtifactKind.CandidateRunProvenance));
        StudioArtifactInspection evidenceInspection = WriteSynthetic("csharp-hls-publication-evidence",
            StudioArtifactKind.CandidateRunProvenance, "candidate-publication-evidence.json",
            Encoding.UTF8.GetBytes(publicationEvidence.ToJsonString()), Existing("csharp-hls-publication-evidence", StudioArtifactKind.CandidateRunProvenance));
        StudioArtifactInspection rtlInspection = WriteSynthetic(rtlId, StudioArtifactKind.SystemVerilog,
            "candidate.sv", rtlBytes);
        StudioArtifactInspection emissionInspection = WriteSynthetic(emissionId, StudioArtifactKind.CandidateRunProvenance,
            "backend-emission-evidence.json", emissionBytes);
        StudioArtifactInspection[] artifacts = ReplaceInspection(session.Artifacts.ToArray(), indexInspection);
        artifacts = ReplaceInspection(artifacts, atomicInspection);
        artifacts = ReplaceInspection(artifacts, evidenceInspection);
        artifacts = ReplaceInspection(artifacts, rtlInspection);
        artifacts = ReplaceInspection(artifacts, emissionInspection);
        StudioArtifactReference[] projectArtifacts = session.Project.Artifacts.ToArray();
        projectArtifacts = ReplaceProjectArtifact(projectArtifacts, indexInspection.Artifact);
        projectArtifacts = ReplaceProjectArtifact(projectArtifacts, atomicInspection.Artifact);
        projectArtifacts = ReplaceProjectArtifact(projectArtifacts, evidenceInspection.Artifact);
        projectArtifacts = ReplaceProjectArtifact(projectArtifacts, rtlInspection.Artifact);
        projectArtifacts = ReplaceProjectArtifact(projectArtifacts, emissionInspection.Artifact);
        CircuitWeave.Studio.Model.WorkspaceArtifactLocator.EnsureNoPathCollisions(projectArtifacts);
        // Rebase every unchanged inspection into the same private workspace.
        // The modified inspections already point at files written above.
        for (int i = 0; i < artifacts.Length; i++)
        {
            StudioArtifactInspection inspection = artifacts[i];
            if (!session.Artifacts.Contains(inspection)) continue;
            byte[] originalBytes = await ReadPinned(inspection);
            artifacts[i] = inspection with { AbsolutePath = WriteStaged(inspection.Artifact, originalBytes) };
        }

        byte[] locationMapBytes = await ReadArtifact(CSharpHlsDesignIndexReader.LocationMapArtifactId,
            StudioArtifactKind.CandidateRunProvenance);
        StudioCSharpHlsDesignIndex parsedIndex = CSharpHlsDesignIndexReader.Read(designIndexBytes, artifacts,
            locationMapBytes, session.CapturedSourceTexts, session.RtlPreviews, session.SourceInventory);
        StudioProjectManifest candidateProject = session.Project with { Artifacts = projectArtifacts };
        // This is a new, test-local synthetic manifest, not an actual publisher
        // receipt. Bind its own bytes instead of borrowing the source manifest pin.
        byte[] candidateManifestBytes = JsonSerializer.SerializeToUtf8Bytes(candidateProject,
            CircuitWeave.Studio.Model.StudioJson.Options);
        string candidateProjectPath = Path.Combine(tempDirectory, "studio.project.json");
        using (FileStream manifestStream = new(candidateProjectPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            manifestStream.Write(candidateManifestBytes);
        string candidateManifestSha = Sha(candidateManifestBytes);
        receipt["manifestSha256"] = candidateManifestSha;
        StudioWorkspaceSession candidateSession = session with
        {
            ProjectPath = candidateProjectPath,
            Project = candidateProject,
            ProjectManifestSha256 = candidateManifestSha,
            Artifacts = artifacts,
            CSharpHlsDesignIndex = parsedIndex
        };
        JsonObject pointer = response["atomicReceipt"]!.AsObject();
        pointer["sha256"] = atomicInspection.ActualSha256;
        byte[] candidateReceiptBytes = Encoding.UTF8.GetBytes(receipt.ToJsonString());
        StudioCSharpHlsProducerReceipt admitted = CSharpHlsProducerReceiptReader.Read(candidateReceiptBytes,
            expectedRequestSha, candidateSession, expectedProducerImageSha, expectedProducerSourceSha,
            atomicInspection.ActualSha256);
        if (admitted.PublicationEvidence is not { RtlStatus: "CandidateOnly", RtlMapping: "Unmapped" } ||
            parsedIndex.Roots.Single(item => item.RootId == parsedIndex.DefaultRootId).RtlStatus != "CandidateOnly")
            throw new InvalidDataException("Synthetic candidate backend-emission fixture did not preserve candidate-only/unmapped status.");
        foreach (string field in new[] { "scalarAdmissionSha256", "loweringDigest" })
        {
            JsonObject mutatedReceipt = JsonNode.Parse(candidateReceiptBytes)!.AsObject();
            mutatedReceipt["rtl"]![field] = new string('0', 64);
            bool refused = false;
            try
            {
                _ = CSharpHlsProducerReceiptReader.Read(Encoding.UTF8.GetBytes(mutatedReceipt.ToJsonString()),
                    expectedRequestSha, candidateSession, expectedProducerImageSha, expectedProducerSourceSha,
                    atomicInspection.ActualSha256);
            }
            catch (InvalidDataException) { refused = true; }
            if (!refused)
                throw new InvalidDataException("Studio accepted synthetic candidate RTL with mismatched " + field + ".");
        }
        Console.WriteLine("PASS synthetic atomic receipt v5 CandidateOnly fixture traversed Studio backend-emission validation with matching HWIR/RTL/toolchain pins; mapping remained Unmapped and verification NotRun; scalar-admission and lowering-digest mismatches refused.");
    }
    finally
    {
        if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, recursive: true);
    }
}
}

internal static class GeneratorObservationBundleSmoke
{
    public static void Run()
    {
        string captureSha = new('1', 64), attachedSha = new('2', 64);
        string requestDigest = new('4', 64), inputSnapshotSha = new('5', 64);
        string budgetSha = new('8', 64), isolationSha = new('9', 64);
        string keyId = "smoke-key";
        byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.roslyn-generator-sandbox-request-document/v2",
            requestDigest
        });
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-generated-source-manifest/v1",
            inputSnapshotSha256 = inputSnapshotSha,
            sandboxRequestSha256 = requestDigest,
            evidence = "StructuralOnly",
            execution = "NotEstablished",
            sources = Array.Empty<object>()
        });
        string requestSha = Hash(requestBytes), manifestSha = Hash(manifestBytes);
        byte[] attestationBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.roslyn-generator-execution-attestation/v1",
            requestDocumentSha256 = requestSha,
            requestDigest,
            inputSnapshotSha256 = inputSnapshotSha,
            manifestSha256 = manifestSha,
            hostBudgetAttestationSha256 = budgetSha,
            isolationReceiptSha256 = isolationSha,
            keyId,
            generatedSourceCount = 0
        });
        string attestationSha = Hash(attestationBytes);
        var step = new CSharpHlsGeneratorRouteStepReceipt(null, captureSha, requestSha, requestDigest,
            inputSnapshotSha, manifestSha, attestationSha, budgetSha, isolationSha, 0, true,
            "StructuralOnly", "NotEstablished", attachedSha);
        string hostPinsSha = new('a', 64), trustedKeySha = new('b', 64);
        string finalRequestSha = new('c', 64), imageSha = new('d', 64), sourceSha = new('e', 64);
        var receipt = new CSharpHlsGeneratorRouteReceipt(CSharpHlsGeneratorRouteHost.ReceiptSchema,
            "Ready", captureSha, hostPinsSha, keyId, trustedKeySha, [step], attachedSha,
            finalRequestSha, imageSha, sourceSha);
        byte[] routeReceiptBytes = Encoding.UTF8.GetBytes("pinned route receipt bytes");
        var rows = new List<(string Path, byte[] Bytes)>
        {
            ("nodes/00/generator-request.json", requestBytes),
            ("nodes/00/manifest.json", manifestBytes),
            ("nodes/00/attestation.json", attestationBytes)
        };
        byte[] metadataBytes = MakeMetadata(routeReceiptBytes, step, rows);
        var all = new List<(string Path, byte[] Bytes)> { ("bundle.json", metadataBytes) };
        all.AddRange(rows);
        byte[] positive = MakeZip(all);
        CSharpHlsGeneratorRouteHost.ValidateObservationBundle(positive, routeReceiptBytes, Hash(positive), receipt);

        Refuse("missing per-node attestation", MakeZip(all.Where(row => row.Path != "nodes/00/attestation.json").ToList()), routeReceiptBytes, receipt);
        byte[] mutatedRequest = [.. requestBytes];
        mutatedRequest[^2] ^= 0x01;
        Refuse("request digest mismatch", MakeZip(new List<(string Path, byte[] Bytes)>
        {
            ("bundle.json", metadataBytes), ("nodes/00/generator-request.json", mutatedRequest),
            ("nodes/00/manifest.json", manifestBytes), ("nodes/00/attestation.json", attestationBytes)
        }), routeReceiptBytes, receipt);
        List<(string Path, byte[] Bytes)> traversal = all.Where(row => row.Path != "nodes/00/attestation.json").ToList();
        traversal.Add(("../escape", Encoding.UTF8.GetBytes("x")));
        Refuse("path traversal entry", MakeZip(traversal), routeReceiptBytes, receipt);
        List<(string Path, byte[] Bytes)> duplicate = all.Where(row => row.Path != "nodes/00/attestation.json").ToList();
        duplicate.Add(("nodes/00/manifest.json", manifestBytes));
        Refuse("duplicate entry path", MakeZip(duplicate), routeReceiptBytes, receipt);
        Console.WriteLine("PASS generator observation bundle exact receipt pins, per-node claim validation, and missing/digest/path/duplicate refusal controls.");

        static byte[] MakeMetadata(byte[] routeReceipt, CSharpHlsGeneratorRouteStepReceipt step,
            IReadOnlyList<(string Path, byte[] Bytes)> files) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-generator-observation-bundle/v1",
            routeReceiptSha256 = Hash(routeReceipt),
            steps = new[]
            {
                new
                {
                    index = 0, projectId = step.ProjectId,
                    inputCaptureSha256 = step.InputCaptureSha256,
                    generatorRequestSha256 = step.GeneratorRequestSha256,
                    requestDigest = step.RequestDigest,
                    inputSnapshotSha256 = step.InputSnapshotSha256,
                    manifestSha256 = step.ManifestSha256,
                    attestationSha256 = step.AttestationSha256,
                    generatedSourceCount = step.GeneratedSourceCount,
                    zeroOutputObserved = step.ZeroOutputObserved,
                    attachedCaptureSha256 = step.AttachedCaptureSha256,
                    files = new
                    {
                        generatorRequest = Descriptor(files[0]), manifest = Descriptor(files[1]),
                        attestation = Descriptor(files[2])
                    }
                }
            }
        });

        static object Descriptor((string Path, byte[] Bytes) file) => new
        {
            path = file.Path, byteLength = file.Bytes.LongLength, sha256 = Hash(file.Bytes)
        };

        static byte[] MakeZip(IReadOnlyList<(string Path, byte[] Bytes)> entries)
        {
            using MemoryStream stream = new();
            using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
                foreach ((string path, byte[] bytes) in entries)
                {
                    ZipArchiveEntry entry = archive.CreateEntry(path, CompressionLevel.NoCompression);
                    entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    entry.ExternalAttributes = 0x81A4 << 16;
                    using Stream output = entry.Open();
                    output.Write(bytes);
                }
            return stream.ToArray();
        }

        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        static void Refuse(string label, byte[] bytes, byte[] routeReceipt, CSharpHlsGeneratorRouteReceipt route)
        {
            bool refused = false;
            try { CSharpHlsGeneratorRouteHost.ValidateObservationBundle(bytes, routeReceipt, Hash(bytes), route); }
            catch (InvalidDataException) { refused = true; }
            if (!refused) throw new InvalidDataException("Studio accepted generator observation bundle negative control: " + label);
        }
    }
}

sealed class IcarusCancellationRunner(CancellationTokenSource cancellation) : IToolProcessRunner
{
    public int Calls { get; private set; }
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        if (Calls == 1)
        {
            cancellation.Cancel();
            throw new OperationCanceledException(cancellation.Token);
        }
        // The WSL process tree is not launched in this fake. Returning a successful
        // cleanup command result tests only cancellation/result-admission control flow.
        return Task.FromResult(new ToolProcessResult(0, [], [], false));
    }
}

sealed class IcarusOutputLimitRunner : IToolProcessRunner
{
    public int Calls { get; private set; }
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Calls++;
        return Task.FromResult(new ToolProcessResult(0,
            Calls == 1 ? new byte[256 * 1024] : [], [], Calls == 1));
    }
}
