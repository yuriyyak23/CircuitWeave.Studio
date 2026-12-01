using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

internal static class GeneratorRouteLockV2Smoke
{
    private const string SourceHead = "1234567890abcdef1234567890abcdef12345678";
    private const string SourceSnapshot = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    public static async Task RunAsync()
    {
        string stage = Path.Combine(Path.GetTempPath(), "cw-route-lock-v2-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try
        {
            string runtime = Path.Combine(stage, "runtime");
            SortedDictionary<string, byte[]> runtimeFiles = BuildRuntimeFiles();
            foreach ((string relative, byte[] bytes) in runtimeFiles)
            {
                string path = Path.Combine(runtime, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, bytes);
            }

            RuntimeFixture v2 = await WriteLockAsync(stage, runtime, runtimeFiles, version: 2);
            CSharpHlsGeneratorRouteRuntimeSnapshot verifiedV2 = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v2.Profile);
            if (!verifiedV2.Files.ContainsKey("core/CircuitWeave.Cli.dll"))
                throw new InvalidDataException("Valid generator route v2 lock did not retain the full Core closure.");
            await VerifyProfileSchemaAsync(stage, v2.Profile, version: 2);

            RuntimeFixture v3 = await WriteLockAsync(stage, runtime, runtimeFiles, version: 3);
            CSharpHlsGeneratorRouteRuntimeSnapshot verifiedV3 = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v3.Profile);
            if (!verifiedV3.Files.ContainsKey("core/CircuitWeave.Cli.dll"))
                throw new InvalidDataException("Valid generator route v3 lock did not retain the full Core closure.");
            await VerifyProfileSchemaAsync(stage, v3.Profile, version: 3);
            RuntimeFixture v4LegacyReceipt = await WriteLockAsync(stage, runtime, runtimeFiles, version: 4);
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v4LegacyReceipt.Profile);
            SortedDictionary<string, byte[]> runtimeFilesV8 = BuildRuntimeFiles(receiptVersion: 8);
            string runtimeV8 = Path.Combine(stage, "runtime-v8");
            await WriteRuntimeFilesAsync(runtimeV8, runtimeFilesV8);
            RuntimeFixture v4 = await WriteLockAsync(stage, runtimeV8, runtimeFilesV8, version: 4);
            CSharpHlsGeneratorRouteRuntimeSnapshot verifiedV4 = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v4.Profile);
            if (!verifiedV4.Files.ContainsKey("provenance/system-runtime/acquisition-receipt.json"))
                throw new InvalidDataException("Valid generator route v4 lock did not retain its system acquisition receipt.");
            await VerifyProfileSchemaAsync(stage, v4.Profile, version: 4);
            await RefuseAsync(v4.Profile with { Distribution = "Ubuntu-24.04" },
                "v4 profile distribution that differs from the pinned 26.04 system runtime");
            await RefuseAsync(v4.Profile with { Distribution = "Ubuntu-26-04" },
                "malformed v4 profile distribution");
            RuntimeFixture mismatchedSystemReceipt = await WriteLockAsync(stage, runtime, runtimeFiles, version: 4,
                systemReceiptShaOverride: new string('0', 64));
            await RefuseAsync(mismatchedSystemReceipt.Profile, "system receipt SHA that differs from its locked provenance row");
            RuntimeFixture missingSystemReceipt = await WriteLockAsync(stage, runtime, runtimeFiles, version: 4,
                omitSystemReceiptRow: true);
            await RefuseAsync(missingSystemReceipt.Profile, "system receipt path absent from the runtime file inventory");

            SortedDictionary<string, byte[]> runtimeFilesV9 = BuildRuntimeFiles(receiptVersion: 9);
            string runtimeV9 = Path.Combine(stage, "runtime-v9");
            await WriteRuntimeFilesAsync(runtimeV9, runtimeFilesV9);
            RuntimeFixture v5 = await WriteLockAsync(stage, runtimeV9, runtimeFilesV9, version: 5);
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v5.Profile);
            await VerifyProfileSchemaAsync(stage, v5.Profile, version: 5);
            RuntimeFixture missingSourceEvidence = await WriteLockAsync(stage, runtimeV9, runtimeFilesV9, version: 5,
                omitSystemSourceEvidenceRow: true);
            await RefuseAsync(missingSourceEvidence.Profile, "source evidence absent from the v5 runtime inventory");
            RuntimeFixture wrongSourceEvidenceSha = await WriteLockAsync(stage, runtimeV9, runtimeFilesV9, version: 5,
                systemSourceEvidenceShaOverride: new string('0', 64));
            await RefuseAsync(wrongSourceEvidenceSha.Profile, "source evidence component SHA differing from its locked row");
            RuntimeFixture wrongSourceSigner = await WriteLockAsync(stage, runtimeV9, runtimeFilesV9, version: 5,
                systemSignerOverride: new string('0', 40));
            await RefuseAsync(wrongSourceSigner.Profile, "wrong source-evidence signer fingerprint");
            RuntimeFixture v4ReceiptV9 = await WriteLockAsync(stage, runtimeV9, runtimeFilesV9, version: 4);
            await RefuseAsync(v4ReceiptV9.Profile, "v9 receipt attached to legacy route v4");

            SortedDictionary<string, byte[]> runtimeFilesV6 = BuildRuntimeFiles(receiptVersion: 9);
            runtimeFilesV6 = WithPackageInventory(runtimeFilesV6);
            string runtimeV6 = Path.Combine(stage, "runtime-v6");
            await WriteRuntimeFilesAsync(runtimeV6, runtimeFilesV6);
            RuntimeFixture v6 = await WriteLockAsync(stage, runtimeV6, runtimeFilesV6, version: 6);
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v6.Profile);
            await VerifyProfileSchemaAsync(stage, v6.Profile, version: 6);
            CSharpHlsGeneratorRouteProfile v7Profile = await RebindLockSchemaAsync(stage, v6.Profile,
                CSharpHlsGeneratorRouteHost.LockSchemaV7, includePathEncoding: true);
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v7Profile);
            CSharpHlsGeneratorRouteProfile incompleteV8 = await RebindLockSchemaAsync(stage, v6.Profile,
                CSharpHlsGeneratorRouteHost.LockSchemaV8, includePathEncoding: true);
            await RefuseAsync(incompleteV8, "v8 route without the capture-linked buildToolchain/v2 fields");
            SortedDictionary<string, byte[]> v8Files = new(runtimeFilesV6, StringComparer.Ordinal)
            {
                ["capture/dotnet/sdk/11.0.100/Fixture.dll"] = Encoding.UTF8.GetBytes("sdk-fixture")
            };
            string runtimeV8Capture = Path.Combine(stage, "runtime-v8-capture");
            await WriteRuntimeFilesAsync(runtimeV8Capture, v8Files);
            RuntimeFixture v8Base = await WriteLockAsync(stage, runtimeV8Capture, v8Files, version: 6);
            CSharpHlsGeneratorRouteProfile v8Profile = await RebindCaptureLinkedV8Async(stage, v8Base.Profile);
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v8Profile);
            CSharpHlsGeneratorRouteProfile wrongV8Pin = await MutateV8CapturePinAsync(stage, v8Profile);
            await RefuseAsync(wrongV8Pin, "v8 Core capture-acquisition pin mismatch");
            CSharpHlsGeneratorRouteProfile wrongV8SdkTree = await MutateV8SdkTreeAsync(stage, v8Profile);
            await RefuseAsync(wrongV8SdkTree, "v8 SDK subtree mismatch");
            SortedDictionary<string, byte[]> v9Files = BuildV9HelperRuntimeFiles();
            v9Files["capture/dotnet/sdk/11.0.100/Fixture.dll"] = Encoding.UTF8.GetBytes("sdk-fixture");
            string runtimeV9Helper = Path.Combine(stage, "runtime-v9-helper");
            await WriteRuntimeFilesAsync(runtimeV9Helper, v9Files);
            RuntimeFixture v9Base = await WriteLockAsync(stage, runtimeV9Helper, v9Files, version: 6);
            CSharpHlsGeneratorRouteProfile v9Profile = await RebindCaptureLinkedV9Async(stage, v9Base.Profile);
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v9Profile);
            CSharpHlsGeneratorRouteProfile wrongHelperSha = await MutateV9HelperShaAsync(stage, v9Profile);
            await RefuseAsync(wrongHelperSha, "v9 helper binary SHA differing from its helper lock and route row");
            CSharpHlsGeneratorRouteProfile profileV3 = v9Profile with
            {
                Schema = CSharpHlsGeneratorRouteHost.ProfileSchemaV3,
                WslDistributionName = "Ubuntu"
            };
            CSharpHlsGeneratorRouteRuntimeSnapshot profileV3Runtime =
                await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(profileV3);
            if (profileV3Runtime.SystemRelease != "26.04")
                throw new InvalidDataException("Route profile v3 did not expose the locked Ubuntu release.");
            CSharpHlsGeneratorRouteProfile legacyAlias = v9Profile with { Distribution = "Ubuntu" };
            CSharpHlsGeneratorRouteRuntimeSnapshot legacyAliasRuntime =
                await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(legacyAlias);
            if (legacyAliasRuntime.SystemRelease != "26.04")
                throw new InvalidDataException("Legacy v2 profile did not preserve its Ubuntu registration alias with the locked release.");
            await VerifyProfileSchemaAsync(stage, profileV3, version: 3);
            if (!CSharpHlsProducerLocalProfile.GeneratorRouteDistributionMatches("Ubuntu", profileV3) ||
                CSharpHlsProducerLocalProfile.GeneratorRouteDistributionMatches("Ubuntu-24.04", profileV3))
                throw new InvalidDataException("Route profile v3 WSL alias was not bound to the outer host profile distribution.");
            await VerifyWslTargetDistributionAsync();
            RuntimeFixture missingInventory = await WriteLockAsync(stage, runtimeV6, runtimeFilesV6, version: 6,
                omitPackageInventoryRow: true);
            await RefuseAsync(missingInventory.Profile, "package-file inventory absent from the v6 runtime inventory");
            RuntimeFixture mismatchedInventorySha = await WriteLockAsync(stage, runtimeV6, runtimeFilesV6, version: 6,
                packageInventoryShaOverride: new string('0', 64));
            await RefuseAsync(mismatchedInventorySha.Profile, "package-file inventory component SHA mismatch");
            SortedDictionary<string, byte[]> uncoveredFiles = WithPackageInventoryMutation(runtimeFilesV6,
                rows => rows.RemoveAt(0));
            string uncoveredRuntime = Path.Combine(stage, "runtime-v6-uncovered");
            await WriteRuntimeFilesAsync(uncoveredRuntime, uncoveredFiles);
            RuntimeFixture uncoveredSystemRow = await WriteLockAsync(stage, uncoveredRuntime, uncoveredFiles, version: 6);
            await RefuseAsync(uncoveredSystemRow.Profile, "system-lock row not covered by package-file inventory");
            SortedDictionary<string, byte[]> unsafePackagePath = WithPackageInventoryMutation(runtimeFilesV6,
                rows => rows[0] = new { path = "../escape", bytes = 0L, sha256 = new string('0', 64), executable = false });
            RuntimeFixture unsafePackagePathFixture = await WriteLockAsync(stage, runtimeV6, unsafePackagePath, version: 6);
            await RefuseAsync(unsafePackagePathFixture.Profile, "traversal in system package-file inventory path");
            RuntimeFixture wrongInventoryTree = await WriteLockAsync(stage, runtimeV6, runtimeFilesV6, version: 6,
                packageInventoryTreeShaOverride: new string('0', 64));
            await RefuseAsync(wrongInventoryTree.Profile, "package-file inventory tree digest mismatch");
            foreach ((string name, Action<JsonObject> mutate, string subject) in new[]
            {
                ("v9-wrong-schema", (Action<JsonObject>)(receipt => receipt["schema"] = "circuitweave.csharp-hls-route-system-acquisition/v9"), "wrong v9 receipt schema prefix"),
                ("v9-wrong-signer", (Action<JsonObject>)(receipt => receipt["repositorySignerFingerprint"] = new string('0', 40)), "v9 receipt signer mismatch"),
                ("v9-extra", (Action<JsonObject>)(receipt => receipt["unexpected"] = true), "unknown v9 receipt field")
            })
            {
                SortedDictionary<string, byte[]> malformedFiles = WithReceiptMutation(runtimeFilesV9, mutate);
                string malformedRuntime = Path.Combine(stage, "runtime-" + name);
                await WriteRuntimeFilesAsync(malformedRuntime, malformedFiles);
                RuntimeFixture malformedV9 = await WriteLockAsync(stage, malformedRuntime, malformedFiles, version: 5);
                await RefuseAsync(malformedV9.Profile, subject);
            }
            foreach ((string name, Action<JsonObject> mutate, string subject) in new[]
            {
                ("wrong-schema", (Action<JsonObject>)(receipt => receipt["schema"] = "circuitweave.csharp-hls-route-system-acquisition/v8"), "wrong acquisition receipt schema prefix"),
                ("unknown-field", (Action<JsonObject>)(receipt => receipt["unexpected"] = true), "unknown acquisition receipt field"),
                ("omission-count", (Action<JsonObject>)(receipt => receipt["omittedSymlinkCount"] = 2), "omission row counter mismatch")
            })
            {
                SortedDictionary<string, byte[]> malformedFiles = WithReceiptMutation(runtimeFilesV8, mutate);
                string malformedRuntime = Path.Combine(stage, "runtime-v8-" + name);
                await WriteRuntimeFilesAsync(malformedRuntime, malformedFiles);
                RuntimeFixture malformedV8 = await WriteLockAsync(stage, malformedRuntime, malformedFiles, version: 4);
                await RefuseAsync(malformedV8.Profile, subject);
            }
            RuntimeFixture badToolchainCount = await WriteLockAsync(stage, runtime, runtimeFiles, version: 3,
                sdkFileCountOverride: 30_001);
            await RefuseAsync(badToolchainCount.Profile, "out-of-range SDK file count");
            RuntimeFixture malformedToolchainSha = await WriteLockAsync(stage, runtime, runtimeFiles, version: 3,
                sdkTreeShaOverride: "not-a-sha");
            await RefuseAsync(malformedToolchainSha.Profile, "malformed SDK tree SHA");

            await RefuseAsync(v2.Profile with { ProducerImageSha256 = new string('0', 64) },
                "profile producer image pin mismatch");
            await RefuseAsync(v2.Profile with { SourceHead = new string('f', 40) },
                "profile source revision pin mismatch");
            RuntimeFixture wrongImage = await WriteLockAsync(stage, runtime, runtimeFiles, version: 2,
                imageOverride: new string('0', 64));
            await RefuseAsync(wrongImage.Profile, "producer image not recomputed from core rows");
            RuntimeFixture wrongPython = await WriteLockAsync(stage, runtime, runtimeFiles, version: 2,
                pythonClosureOverride: new string('0', 64));
            await RefuseAsync(wrongPython.Profile, "Python closure pin mismatch");
            RuntimeFixture unsortedPython = await WriteLockAsync(stage, runtime, runtimeFiles, version: 2,
                pythonPathsOverride: ["usr/bin/python3", "usr/bin/dash"]);
            await RefuseAsync(unsortedPython.Profile, "unsorted Python closure paths");
            RuntimeFixture v1 = await WriteLockAsync(stage, runtime, runtimeFiles, version: 1);
            CSharpHlsGeneratorRouteRuntimeSnapshot verifiedV1 = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(v1.Profile);
            if (verifiedV1.Files.Count != runtimeFiles.Count)
                throw new InvalidDataException("Legacy v1 generator route lock stopped being compatible.");
            await VerifyProfileSchemaAsync(stage, v1.Profile, version: 1);

            Console.WriteLine("PASS generator route lock v1-v7 compatibility and provenance; v8/v9 capture binding and separately pinned cgroup-helper validation.");
        }
        finally
        {
            string fullStage = Path.GetFullPath(stage);
            if (!fullStage.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Generator route lock smoke cleanup escaped the temp directory.");
            if (Directory.Exists(fullStage)) Directory.Delete(fullStage, recursive: true);
        }
    }

    private static SortedDictionary<string, byte[]> BuildRuntimeFiles(int receiptVersion = 1)
    {
        byte[] elf = new byte[20];
        elf[0] = 0x7f; elf[1] = (byte)'E'; elf[2] = (byte)'L'; elf[3] = (byte)'F';
        elf[18] = 62; elf[19] = 0;
        SortedDictionary<string, byte[]> files = new(StringComparer.Ordinal)
        {
            ["capture/dotnet/dotnet"] = elf,
            ["core/CircuitWeave.Cli.dll"] = Encoding.UTF8.GetBytes("cli-fixture"),
            ["core/extra.bin"] = Encoding.UTF8.GetBytes("extra-core-fixture"),
            ["core/tools/linux/run-csharp-hls-generator-observe.py"] = Encoding.UTF8.GetBytes("observer-fixture"),
            ["core/tools/linux/run-csharp-hls-generator-route.py"] = Encoding.UTF8.GetBytes("route-fixture"),
            ["usr/bin/bwrap"] = elf,
            ["usr/bin/cw-cgroup-dir"] = Encoding.UTF8.GetBytes("cgroup-helper"),
            ["usr/bin/dash"] = elf,
            ["usr/bin/python3"] = elf,
            ["usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"] = elf
        };
        var systemRows = files.Where(pair => pair.Key.StartsWith("usr/", StringComparison.Ordinal) &&
                !(receiptVersion == 9 && pair.Key == "usr/bin/cw-cgroup-dir"))
            .Select(pair => new { path = pair.Key, length = pair.Value.LongLength, sha256 = Sha(pair.Value) }).ToArray();
        byte[] systemLock = JsonSerializer.SerializeToUtf8Bytes(systemRows);
        string acquiredTreeSha = receiptVersion == 9 ? ComputeSystemTreeSha(files) : new string('d', 64);
        byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-route-system-runtime-inputs/v1",
            distribution = "ubuntu", release = "26.04", architecture = "amd64",
            packages = new[]
            {
                new { name = "libdemo1", version = "1.2-3", architecture = "amd64",
                    fileName = "libdemo1_1.2-3_amd64.deb", url = "https://packages.example.invalid/libdemo1.deb",
                    sha256 = new string('b', 64) }
            }
        });
        object packagePin = new { name = "libdemo1", version = "1.2-3", architecture = "amd64",
            fileName = "libdemo1_1.2-3_amd64.deb", archiveSha256 = new string('b', 64) };
        object packageReceipt = new { name = "libdemo1", version = "1.2-3", architecture = "amd64",
            fileName = "libdemo1_1.2-3_amd64.deb", archiveSha256 = new string('b', 64), fileCount = 1, expandedBytes = 1 };
        byte[] sourceEvidence = Encoding.UTF8.GetBytes("source-evidence-fixture");
        string sourceEvidenceSha = Sha(sourceEvidence);
        string sourceSnapshotSha = new string('e', 64);
        const string signerFingerprint = "F6ECB3762474EDA9D21B7022871920D1991BC93C";
        object receiptDocument = receiptVersion switch
        {
            1 => new
            {
                schema = "circuitweave.csharp-hls-route-system-runtime-acquisition/v1",
                manifestSha256 = Sha(manifest), distribution = "ubuntu", release = "26.04", architecture = "amd64",
                dpkgDebVersion = "Debian 'dpkg-deb' package archive backend version 1.22.6",
                treeSha256 = acquiredTreeSha, fileCount = 1, totalBytes = 1,
                packages = new[] { packageReceipt }
            },
            8 => new
            {
                schema = "circuitweave.csharp-hls-route-system-runtime-acquisition/v8",
                manifestSha256 = Sha(manifest), distribution = "ubuntu", release = "26.04", architecture = "amd64",
                dpkgDebVersion = "Debian 'dpkg-deb' package archive backend version 1.22.6",
                treeSha256 = new string('d', 64), fileCount = 1, totalBytes = 1,
                packages = new[] { packageReceipt }, omittedSymlinkCount = 1,
                omittedSymlinks = new[] { new
                {
                    path = "usr/share/locale/en/LC_TIME/coreutils.mo", target = "coreutils.mo",
                    reason = "locale-catalog-alias", package = packagePin
                } }
            },
            9 => new
            {
                schema = "circuitweave.csharp-hls-route-system-runtime-acquisition/v9",
                manifestSha256 = Sha(manifest), distribution = "ubuntu", release = "26.04", architecture = "amd64",
                dpkgDebVersion = "Debian 'dpkg-deb' package archive backend version 1.22.6",
                treeSha256 = acquiredTreeSha, fileCount = 1, totalBytes = 1,
                packages = new[] { packageReceipt }, omittedSymlinkCount = 0, omittedSymlinks = Array.Empty<object>(),
                sourceEvidenceSha256 = sourceEvidenceSha, sourceSnapshotSha256 = sourceSnapshotSha,
                repositorySignerFingerprint = signerFingerprint
            },
            _ => throw new ArgumentOutOfRangeException(nameof(receiptVersion))
        };
        byte[] receipt = JsonSerializer.SerializeToUtf8Bytes(receiptDocument);
        files.Add("provenance/system-runtime/system-lock.json", systemLock);
        files.Add("provenance/system-runtime/inputs.v1.json", manifest);
        files.Add("provenance/system-runtime/acquisition-receipt.json", receipt);
        if (receiptVersion == 9)
            files.Add("provenance/system-runtime/source-evidence.tar.gz", sourceEvidence);
        return files;
    }

    private static SortedDictionary<string, byte[]> BuildV9HelperRuntimeFiles()
    {
        SortedDictionary<string, byte[]> files = BuildRuntimeFiles(receiptVersion: 9);
        const string helperPrefix = "provenance/cw-cgroup-dir/";
        const string binaryPath = "usr/bin/cw-cgroup-dir";
        byte[] source = Encoding.UTF8.GetBytes("int main(void) { return 0; }\n");
        byte[] license = Encoding.UTF8.GetBytes("GPL fixture license\n");
        byte[] binary = Encoding.UTF8.GetBytes("self-consistent-helper-binary-fixture");
        string sourceCommit = "d4e4684ad6bf6e153600c4cf00f9ed7a316b5388";
        string sourceSnapshot = new('f', 64);
        byte[] toolchain = JsonSerializer.SerializeToUtf8Bytes(new { compiler = "gcc-13 fixture" });
        string toolchainSha = Sha(toolchain.Concat(new byte[] { (byte)'\n' }).ToArray());
        string sourceSha = Sha(source);
        string licenseSha = Sha(license);
        string binarySha = Sha(binary);
        object buildReceiptValue = new
        {
            schema = "circuitweave.csharp-hls-route-cgroup-helper-build-receipt/v1",
            sourceRepository = "CircuitWeave-Studio", sourceCommit,
            sourcePath = "samples/HybridCPU/wsl-cgroup-dir.c", sourceSha256 = sourceSha,
            sourceSnapshotSha256 = sourceSnapshot, licensePath = "LICENSE", licenseSha256 = licenseSha,
            target = new { distribution = "Ubuntu", release = "24.04", architecture = "x86_64" },
            toolchain = new { compiler = "gcc-13 fixture" }, toolchainIdentitySha256 = toolchainSha,
            buildArguments = new[] { "-static-pie", "-O2" },
            buildCommand = new[] { "/usr/bin/gcc-13", "-static-pie", "-O2", "-o",
                "<output>/usr/bin/cw-cgroup-dir", "<source>/wsl-cgroup-dir.c" },
            environment = new { PATH = "/usr/bin:/bin", LC_ALL = "C", LANG = "C" },
            reproducibility = "two-clean-builds-byte-identical", binaryPath,
            binaryBytes = binary.LongLength, binarySha256 = binarySha,
            binaryBuildIdSha1 = "699966887768f64d8fd16c7832a58e0eea885287"
        };
        byte[] buildReceipt = JsonSerializer.SerializeToUtf8Bytes(buildReceiptValue);
        string receiptSha = Sha(buildReceipt);
        files[helperPrefix + "source.c"] = source;
        files[helperPrefix + "LICENSE"] = license;
        files[helperPrefix + "build-receipt.v1.json"] = buildReceipt;
        files[binaryPath] = binary;
        var helperRows = new[]
        {
            new { path = helperPrefix + "LICENSE", bytes = (long)license.Length, sha256 = licenseSha },
            new { path = helperPrefix + "build-receipt.v1.json", bytes = (long)buildReceipt.Length, sha256 = receiptSha },
            new { path = helperPrefix + "source.c", bytes = (long)source.Length, sha256 = sourceSha },
            new { path = binaryPath, bytes = (long)binary.Length, sha256 = binarySha }
        };
        long totalBytes = helperRows.Sum(row => row.bytes);
        object lockValue = new
        {
            schema = "circuitweave.csharp-hls-route-cgroup-helper-runtime-lock/v1",
            component = "cw-cgroup-dir", sourceRepository = "CircuitWeave-Studio", sourceCommit,
            sourcePath = "samples/HybridCPU/wsl-cgroup-dir.c", sourceSha256 = sourceSha,
            sourceSnapshotSha256 = sourceSnapshot, licensePath = "LICENSE", licenseSha256 = licenseSha,
            buildReceiptPath = helperPrefix + "build-receipt.v1.json", buildReceiptSha256 = receiptSha,
            toolchainIdentitySha256 = toolchainSha, binaryPath, binaryBytes = binary.LongLength,
            binarySha256 = binarySha, fileCount = helperRows.Length, totalBytes, files = helperRows
        };
        files[helperPrefix + "csharp-hls-cgroup-helper-runtime-lock.v1.json"] =
            JsonSerializer.SerializeToUtf8Bytes(lockValue);
        return WithPackageInventory(files);
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> RebindCaptureLinkedV9Async(string stage,
        CSharpHlsGeneratorRouteProfile profile)
    {
        CSharpHlsGeneratorRouteProfile v8 = await RebindCaptureLinkedV8Async(stage, profile);
        JsonObject document = JsonNode.Parse(await File.ReadAllBytesAsync(v8.RuntimeLockFilePath))!.AsObject();
        document["schema"] = CSharpHlsGeneratorRouteHost.LockSchemaV9;
        JsonObject components = document["components"]!.AsObject();
        SortedDictionary<string, byte[]> files = BuildV9HelperRuntimeFiles();
        byte[] lockBytes = files["provenance/cw-cgroup-dir/csharp-hls-cgroup-helper-runtime-lock.v1.json"];
        using JsonDocument helperLock = JsonDocument.Parse(lockBytes);
        JsonElement helper = helperLock.RootElement;
        components["cgroupHelper"] = new JsonObject
        {
            ["lockSha256"] = Sha(lockBytes),
            ["lockPath"] = "provenance/cw-cgroup-dir/csharp-hls-cgroup-helper-runtime-lock.v1.json",
            ["sourceCommit"] = helper.GetProperty("sourceCommit").GetString(),
            ["sourceSnapshotSha256"] = helper.GetProperty("sourceSnapshotSha256").GetString(),
            ["sourceSha256"] = helper.GetProperty("sourceSha256").GetString(),
            ["licenseSha256"] = helper.GetProperty("licenseSha256").GetString(),
            ["buildReceiptSha256"] = helper.GetProperty("buildReceiptSha256").GetString(),
            ["toolchainIdentitySha256"] = helper.GetProperty("toolchainIdentitySha256").GetString(),
            ["binaryPath"] = helper.GetProperty("binaryPath").GetString(),
            ["binarySha256"] = helper.GetProperty("binarySha256").GetString(),
            ["binaryBytes"] = helper.GetProperty("binaryBytes").GetInt64(),
            ["fileCount"] = helper.GetProperty("fileCount").GetInt32(),
            ["totalBytes"] = helper.GetProperty("totalBytes").GetInt64()
        };
        document["pathEncoding"] = "percent-utf8-upper-hex-v1";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document);
        string path = Path.Combine(stage, "route-v9-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(path, bytes);
        return v8 with { RuntimeLockFilePath = path, RuntimeLockSha256 = Sha(bytes) };
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> MutateV9HelperShaAsync(string stage,
        CSharpHlsGeneratorRouteProfile profile)
    {
        JsonObject document = JsonNode.Parse(await File.ReadAllBytesAsync(profile.RuntimeLockFilePath))!.AsObject();
        document["components"]!["cgroupHelper"]!["binarySha256"] = new string('0', 64);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document);
        string path = Path.Combine(stage, "route-v9-mutated-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(path, bytes);
        return profile with { RuntimeLockFilePath = path, RuntimeLockSha256 = Sha(bytes) };
    }

    private static SortedDictionary<string, byte[]> WithPackageInventory(SortedDictionary<string, byte[]> files)
    {
        SortedDictionary<string, byte[]> clone = new(files, StringComparer.Ordinal);
        clone.Add("provenance/system-runtime/package-file-inventory.v1.json", SerializePackageInventory(files));
        return clone;
    }

    private static byte[] SerializePackageInventory(SortedDictionary<string, byte[]> files, List<object>? selectedRows = null)
    {
        object[] rows = selectedRows?.ToArray() ?? files.Where(pair => pair.Key.StartsWith("usr/", StringComparison.Ordinal) &&
                pair.Key != "usr/bin/cw-cgroup-dir")
            .Select(pair => (object)new
            {
                path = pair.Key, bytes = pair.Value.LongLength, sha256 = Sha(pair.Value),
                executable = pair.Key is "usr/bin/bwrap" or "usr/bin/dash" or "usr/bin/python3" or
                    "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"
            }).ToArray();
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.csharp-hls-route-system-runtime-file-inventory/v1",
            distribution = "ubuntu", release = "26.04", architecture = "amd64", files = rows
        });
    }

    private static string ComputeSystemTreeSha(SortedDictionary<string, byte[]> files)
    {
        object[] rows = files.Where(pair => pair.Key.StartsWith("usr/", StringComparison.Ordinal) &&
                pair.Key != "usr/bin/cw-cgroup-dir")
            .Select(pair => (object)new
            {
                path = pair.Key, bytes = pair.Value.LongLength, sha256 = Sha(pair.Value),
                executable = pair.Key is "usr/bin/bwrap" or "usr/bin/dash" or "usr/bin/python3" or
                    "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"
            }).ToArray();
        return Sha(JsonSerializer.SerializeToUtf8Bytes(rows));
    }

    private static string ComputePackageInventoryTreeSha(SortedDictionary<string, byte[]> files)
    {
        using JsonDocument document = JsonDocument.Parse(files["provenance/system-runtime/package-file-inventory.v1.json"]);
        object[] rows = document.RootElement.GetProperty("files").EnumerateArray().Select(row => (object)new
        {
            path = row.GetProperty("path").GetString()!, bytes = row.GetProperty("bytes").GetInt64(),
            sha256 = row.GetProperty("sha256").GetString()!, executable = row.GetProperty("executable").GetBoolean()
        }).ToArray();
        return Sha(JsonSerializer.SerializeToUtf8Bytes(rows));
    }

    private static SortedDictionary<string, byte[]> WithPackageInventoryMutation(
        SortedDictionary<string, byte[]> files, Action<List<object>> mutate)
    {
        using JsonDocument document = JsonDocument.Parse(files["provenance/system-runtime/package-file-inventory.v1.json"]);
        List<object> rows = document.RootElement.GetProperty("files").EnumerateArray()
            .Select(row => (object)new
            {
                path = row.GetProperty("path").GetString()!, bytes = row.GetProperty("bytes").GetInt64(),
                sha256 = row.GetProperty("sha256").GetString()!, executable = row.GetProperty("executable").GetBoolean()
            }).ToList();
        mutate(rows);
        SortedDictionary<string, byte[]> clone = new(files, StringComparer.Ordinal);
        clone["provenance/system-runtime/package-file-inventory.v1.json"] = SerializePackageInventory(files, rows);
        return clone;
    }

    private static async Task WriteRuntimeFilesAsync(string runtime, SortedDictionary<string, byte[]> files)
    {
        foreach ((string relative, byte[] bytes) in files)
        {
            string path = Path.Combine(runtime, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path, bytes);
        }
    }

    private static SortedDictionary<string, byte[]> WithReceiptMutation(
        SortedDictionary<string, byte[]> files, Action<JsonObject> mutate)
    {
        SortedDictionary<string, byte[]> clone = new(files, StringComparer.Ordinal);
        const string receiptPath = "provenance/system-runtime/acquisition-receipt.json";
        JsonObject document = JsonNode.Parse(clone[receiptPath])!.AsObject();
        mutate(document);
        clone[receiptPath] = JsonSerializer.SerializeToUtf8Bytes(document);
        return clone;
    }

    private static async Task<RuntimeFixture> WriteLockAsync(string stage, string runtime,
        SortedDictionary<string, byte[]> runtimeFiles, int version,
        string? imageOverride = null, string? pythonClosureOverride = null,
        string[]? pythonPathsOverride = null, int? sdkFileCountOverride = null,
        string? sdkTreeShaOverride = null, string? systemReceiptShaOverride = null,
        bool omitSystemReceiptRow = false, string? systemSourceEvidenceShaOverride = null,
        string? systemSignerOverride = null, bool omitSystemSourceEvidenceRow = false,
        bool omitPackageInventoryRow = false, string? packageInventoryShaOverride = null,
        string? packageInventoryTreeShaOverride = null)
    {
        const string systemLockPath = "provenance/system-runtime/system-lock.json";
        const string systemManifestPath = "provenance/system-runtime/inputs.v1.json";
        const string systemReceiptPath = "provenance/system-runtime/acquisition-receipt.json";
        const string sourceEvidencePath = "provenance/system-runtime/source-evidence.tar.gz";
        const string packageInventoryPath = "provenance/system-runtime/package-file-inventory.v1.json";
        var rows = runtimeFiles.Where(pair => !(omitSystemReceiptRow && pair.Key == systemReceiptPath) &&
            !(omitSystemSourceEvidenceRow && pair.Key == sourceEvidencePath) &&
            !(omitPackageInventoryRow && pair.Key == packageInventoryPath)).Select(pair => new
        {
            path = pair.Key,
            bytes = pair.Value.LongLength,
            sha256 = Sha(pair.Value),
            executable = pair.Key is "capture/dotnet/dotnet" or "usr/bin/bwrap" or "usr/bin/cw-cgroup-dir" or
                "usr/bin/dash" or "usr/bin/python3" or
                "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2"
        }).ToArray();
        long totalBytes = rows.Sum(row => (long)row.bytes);
        string producerImage = imageOverride ?? ComputeProducerImage(runtimeFiles);
        string[] pythonPaths = pythonPathsOverride ?? ["usr/bin/python3"];
        object[] pythonInventory = pythonPaths.Select(path =>
        {
            var row = rows.Single(item => item.path == path);
            return (object)new { path, bytes = row.bytes, sha256 = row.sha256 };
        }).ToArray();
        string pythonClosure = pythonClosureOverride ?? Sha(JsonSerializer.SerializeToUtf8Bytes(pythonInventory));
        object buildToolchain = new
        {
            schema = "circuitweave.csharp-hls-build-toolchain/v1",
            sdkVersion = "11.0.100",
            sdkTreeSha256 = sdkTreeShaOverride ?? new string('9', 64),
            sdkFileCount = sdkFileCountOverride ?? 4735,
            sdkTotalBytes = 502_085_762L,
            sdkArchiveSha512Expected = "1bec9cca2ec689b1e80245b84f2b53c9441d1aa6daccf2ceb27490768bffa95954fa585bd275def31069d874d543d9ba9e6591fe9ade2dbd9f34ec5c0fd0050c",
            acquisitionManifestSha256Expected = "1180acf4ed473ee1356761872b0b0394ef6dc42084a457846bab79dffbc9c6ee",
            globalJsonSha256 = new string('a', 64),
            publishProfile = "release-linux-x64-self-contained-v1"
        };
        object coreComponent = version >= 3
            ? new { lockSha256 = new string('1', 64), sourceHead = SourceHead,
                sourceSnapshotSha256 = SourceSnapshot, buildToolchain }
            : new { lockSha256 = new string('1', 64), sourceHead = SourceHead,
                sourceSnapshotSha256 = SourceSnapshot };
        object systemComponent = version == 4
            ? new
            {
                lockSha256 = Sha(runtimeFiles[systemLockPath]), lockPath = systemLockPath,
                manifestSha256 = Sha(runtimeFiles[systemManifestPath]), manifestPath = systemManifestPath,
                receiptSha256 = systemReceiptShaOverride ?? Sha(runtimeFiles[systemReceiptPath]),
                receiptPath = systemReceiptPath, treeSha256 = new string('d', 64),
                distribution = "ubuntu", release = "26.04", architecture = "amd64"
            }
        : version == 5
            ? new
            {
                lockSha256 = Sha(runtimeFiles[systemLockPath]), lockPath = systemLockPath,
                manifestSha256 = Sha(runtimeFiles[systemManifestPath]), manifestPath = systemManifestPath,
                receiptSha256 = systemReceiptShaOverride ?? Sha(runtimeFiles[systemReceiptPath]),
                receiptPath = systemReceiptPath, treeSha256 = ComputeSystemTreeSha(runtimeFiles),
                distribution = "ubuntu", release = "26.04", architecture = "amd64",
                sourceEvidenceSha256 = systemSourceEvidenceShaOverride ?? Sha(runtimeFiles[sourceEvidencePath]),
                sourceEvidencePath, sourceSnapshotSha256 = new string('e', 64),
                repositorySignerFingerprint = systemSignerOverride ?? "F6ECB3762474EDA9D21B7022871920D1991BC93C"
            }
            : version == 6
            ? new
            {
                lockSha256 = Sha(runtimeFiles[systemLockPath]), lockPath = systemLockPath,
                manifestSha256 = Sha(runtimeFiles[systemManifestPath]), manifestPath = systemManifestPath,
                receiptSha256 = systemReceiptShaOverride ?? Sha(runtimeFiles[systemReceiptPath]),
                receiptPath = systemReceiptPath,
                treeSha256 = packageInventoryTreeShaOverride ?? ComputePackageInventoryTreeSha(runtimeFiles),
                distribution = "ubuntu", release = "26.04", architecture = "amd64",
                sourceEvidenceSha256 = systemSourceEvidenceShaOverride ?? Sha(runtimeFiles[sourceEvidencePath]),
                sourceEvidencePath, sourceSnapshotSha256 = new string('e', 64),
                repositorySignerFingerprint = systemSignerOverride ?? "F6ECB3762474EDA9D21B7022871920D1991BC93C",
                packageFileInventoryPath = packageInventoryPath,
                packageFileInventorySha256 = packageInventoryShaOverride ?? Sha(runtimeFiles[packageInventoryPath])
            }
            : new { lockSha256 = new string('6', 64) };
        object lockValue = version == 1
            ? new
            {
                schema = CSharpHlsGeneratorRouteHost.LockSchema,
                runtime = "csharp-hls-generator-route-runtime", rid = "linux-x64",
                sourceSnapshotSha256 = SourceSnapshot, fileCount = rows.Length, totalBytes, files = rows
            }
            : version == 2 ? new
            {
                schema = CSharpHlsGeneratorRouteHost.LockSchemaV2,
                runtime = "csharp-hls-generator-route-runtime", rid = "linux-x64",
                sourceHead = SourceHead, sourceSnapshotSha256 = SourceSnapshot,
                producerImageSha256 = producerImage,
                components = new
                {
                    core = coreComponent,
                    capture = new
                    {
                        lockSha256 = new string('2', 64), sdkVersion = "11.0.100",
                        acquisitionReceiptSha256 = new string('3', 64), manifestSha256 = new string('4', 64),
                        treeSha256 = new string('5', 64)
                    },
                    system = systemComponent,
                    python = new { closureSha256 = pythonClosure, filePaths = pythonPaths }
                },
                fileCount = rows.Length, totalBytes, files = rows
            }
            : new
            {
                schema = version == 6 ? CSharpHlsGeneratorRouteHost.LockSchemaV6 :
                    version == 5 ? CSharpHlsGeneratorRouteHost.LockSchemaV5 :
                    version == 4 ? CSharpHlsGeneratorRouteHost.LockSchemaV4 : CSharpHlsGeneratorRouteHost.LockSchemaV3,
                runtime = "csharp-hls-generator-route-runtime", rid = "linux-x64",
                sourceHead = SourceHead, sourceSnapshotSha256 = SourceSnapshot,
                producerImageSha256 = producerImage,
                components = new
                {
                    core = coreComponent,
                    capture = new
                    {
                        lockSha256 = new string('2', 64), sdkVersion = "11.0.100",
                        acquisitionReceiptSha256 = new string('3', 64), manifestSha256 = new string('4', 64),
                        treeSha256 = new string('5', 64)
                    },
                    system = systemComponent,
                    python = new { closureSha256 = pythonClosure, filePaths = pythonPaths }
                },
                fileCount = rows.Length, totalBytes, files = rows
            };
        byte[] lockBytes = JsonSerializer.SerializeToUtf8Bytes(lockValue);
        string lockPath = Path.Combine(stage, "route-lock-v" + version + "-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(lockPath, lockBytes);
        string profileSchema = version == 1 ? CSharpHlsGeneratorRouteHost.ProfileSchema : CSharpHlsGeneratorRouteHost.ProfileSchemaV2;
        CSharpHlsGeneratorRouteProfile profile = new(profileSchema, version >= 4 ? "Ubuntu-26.04" : "Ubuntu", runtime, lockPath, Sha(lockBytes),
            SourceSnapshot, Path.Combine(stage, "pins.json"), new string('7', 64),
            Path.Combine(stage, "trusted.pem"), new string('8', 64), "smoke-key", "/sys/fs/cgroup/cw.slice/cw-roslyn.slice/service",
            "/root/cw-work", "/etc/cw-budget", "/etc/cw-signing-key")
        {
            SourceHead = version >= 2 ? SourceHead : null,
            ProducerImageSha256 = version >= 2 ? producerImage : null
        };
        return new(profile, lockPath);
    }

    private static string ComputeProducerImage(SortedDictionary<string, byte[]> runtimeFiles)
    {
        string inventory = string.Join('\n', runtimeFiles.Where(pair => pair.Key.StartsWith("core/", StringComparison.Ordinal))
            .Select(pair => pair.Key["core/".Length..] + "\t" + pair.Value.LongLength.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "\t" + Sha(pair.Value)));
        return Sha(Encoding.UTF8.GetBytes("circuitweave-csharp-hls-producer-image/v1\n" + SourceSnapshot.ToUpperInvariant() +
            "\n" + inventory + "\n"));
    }

    private static async Task RefuseAsync(CSharpHlsGeneratorRouteProfile profile, string subject)
    {
        bool refused = false;
        try
        {
            _ = await CSharpHlsGeneratorRouteRuntimeSnapshot.CaptureAsync(profile);
        }
        catch (InvalidDataException)
        {
            refused = true;
        }
        if (!refused) throw new InvalidDataException("Generator route v2 accepted " + subject + ".");
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> RebindLockSchemaAsync(string stage,
        CSharpHlsGeneratorRouteProfile profile, string schema, bool includePathEncoding)
    {
        JsonObject lockDocument = JsonNode.Parse(await File.ReadAllBytesAsync(profile.RuntimeLockFilePath))!.AsObject();
        lockDocument["schema"] = schema;
        if (includePathEncoding) lockDocument["pathEncoding"] = "percent-utf8-upper-hex-v1";
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(lockDocument);
        string path = Path.Combine(stage, "route-rebound-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(path, bytes);
        return profile with { RuntimeLockFilePath = path, RuntimeLockSha256 = Sha(bytes) };
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> RebindCaptureLinkedV8Async(string stage,
        CSharpHlsGeneratorRouteProfile profile)
    {
        JsonObject document = JsonNode.Parse(await File.ReadAllBytesAsync(profile.RuntimeLockFilePath))!.AsObject();
        document["schema"] = CSharpHlsGeneratorRouteHost.LockSchemaV8;
        document["pathEncoding"] = "percent-utf8-upper-hex-v1";
        JsonObject components = document["components"]!.AsObject();
        JsonObject capture = components["capture"]!.AsObject();
        capture["fileCount"] = 1;
        capture["totalBytes"] = Encoding.UTF8.GetByteCount("sdk-fixture");
        JsonObject core = components["core"]!.AsObject();
        JsonObject toolchain = core["buildToolchain"]!.AsObject();
        toolchain["schema"] = "circuitweave.csharp-hls-build-toolchain/v2";
        toolchain["sdkFileCount"] = 1;
        toolchain["sdkTotalBytes"] = Encoding.UTF8.GetByteCount("sdk-fixture");
        toolchain["sdkTreeSha256"] = ComputeFixtureSdkTreeSha();
        toolchain["captureAcquisition"] = new JsonObject
        {
            ["lockSha256"] = capture["lockSha256"]!.GetValue<string>(),
            ["receiptSha256"] = capture["acquisitionReceiptSha256"]!.GetValue<string>(),
            ["manifestSha256"] = capture["manifestSha256"]!.GetValue<string>(),
            ["treeSha256"] = capture["treeSha256"]!.GetValue<string>(),
            ["fileCount"] = 1,
            ["totalBytes"] = Encoding.UTF8.GetByteCount("sdk-fixture")
        };
        return await WriteReboundAsync(stage, profile, document);
    }

    private static string ComputeFixtureSdkTreeSha()
    {
        // SHA-256 of the canonical singleton SDK inventory row used by the v8 fixture.
        return "a637e92d5a370b1f66c26ad7c72e527274117e62f82f08077790d87e2df95c58";
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> MutateV8CapturePinAsync(string stage,
        CSharpHlsGeneratorRouteProfile profile)
    {
        JsonObject document = JsonNode.Parse(await File.ReadAllBytesAsync(profile.RuntimeLockFilePath))!.AsObject();
        document["components"]!["core"]!["buildToolchain"]!["captureAcquisition"]!["treeSha256"] = new string('0', 64);
        return await WriteReboundAsync(stage, profile, document);
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> MutateV8SdkTreeAsync(string stage,
        CSharpHlsGeneratorRouteProfile profile)
    {
        JsonObject document = JsonNode.Parse(await File.ReadAllBytesAsync(profile.RuntimeLockFilePath))!.AsObject();
        document["components"]!["core"]!["buildToolchain"]!["sdkTreeSha256"] = new string('0', 64);
        return await WriteReboundAsync(stage, profile, document);
    }

    private static async Task<CSharpHlsGeneratorRouteProfile> WriteReboundAsync(string stage,
        CSharpHlsGeneratorRouteProfile profile, JsonObject document)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document);
        string path = Path.Combine(stage, "route-rebound-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(path, bytes);
        return profile with { RuntimeLockFilePath = path, RuntimeLockSha256 = Sha(bytes) };
    }

    private static async Task VerifyProfileSchemaAsync(string stage, CSharpHlsGeneratorRouteProfile profile, int version)
    {
        string profilePath = Path.Combine(stage, "profile-v" + version + "-" + Guid.NewGuid().ToString("N") + ".json");
        JsonSerializerOptions options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        };
        JsonObject baseShape = JsonNode.Parse(JsonSerializer.SerializeToUtf8Bytes(profile, options))!.AsObject();
        foreach (string optionalPathField in new[]
                 {
                     "pythonRelativePath", "coreCliRelativePath", "driverRootRelativePath", "coordinatorRelativePath",
                     "observerRelativePath", "dotnetRelativePath", "bwrapRelativePath", "loaderRelativePath",
                     "libraryRelativePath", "dashRelativePath"
                 })
            baseShape.Remove(optionalPathField);
        byte[] profileBytes = JsonSerializer.SerializeToUtf8Bytes(baseShape);
        await File.WriteAllBytesAsync(profilePath, profileBytes);
        CSharpHlsGeneratorRouteProfile parsed = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(profilePath, Sha(profileBytes));
        if (parsed.Schema != profile.Schema) throw new InvalidDataException("Generator route profile version did not survive strict read.");
        JsonObject invalidCgroup = JsonNode.Parse(profileBytes)!.AsObject();
        invalidCgroup["cgroupRootWsl"] = "/cw.slice/cw-roslyn.slice/service";
        byte[] invalidCgroupBytes = JsonSerializer.SerializeToUtf8Bytes(invalidCgroup);
        string invalidCgroupPath = Path.Combine(stage, "profile-v" + version + "-cgroup-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(invalidCgroupPath, invalidCgroupBytes);
        bool cgroupRefused = false;
        try { _ = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(invalidCgroupPath, Sha(invalidCgroupBytes)); }
        catch (InvalidDataException) { cgroupRefused = true; }
        if (!cgroupRefused) throw new InvalidDataException("Generator route profile accepted a cgroup root outside /sys/fs/cgroup.");
        JsonObject oneOverride = JsonNode.Parse(profileBytes)!.AsObject();
        oneOverride["pythonRelativePath"] = "usr/local/bin/python3";
        byte[] overrideBytes = JsonSerializer.SerializeToUtf8Bytes(oneOverride);
        string overridePath = Path.Combine(stage, "profile-v" + version + "-override-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(overridePath, overrideBytes);
        CSharpHlsGeneratorRouteProfile overrideProfile = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(overridePath, Sha(overrideBytes));
        if (overrideProfile.PythonRelativePath != "usr/local/bin/python3")
            throw new InvalidDataException("Known optional generator route profile path override was not preserved.");
        if (version == 2)
        {
            JsonObject unknownField = JsonNode.Parse(profileBytes)!.AsObject();
            unknownField["unexpected"] = true;
            byte[] invalid = JsonSerializer.SerializeToUtf8Bytes(unknownField);
            string invalidPath = Path.Combine(stage, "profile-v2-unknown-" + Guid.NewGuid().ToString("N") + ".json");
            await File.WriteAllBytesAsync(invalidPath, invalid);
            bool refused = false;
            try { _ = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(invalidPath, Sha(invalid)); }
            catch (InvalidDataException) { refused = true; }
            if (!refused) throw new InvalidDataException("Generator route v2 profile accepted an unknown field.");
        }
        if (profile.Schema == CSharpHlsGeneratorRouteHost.ProfileSchemaV3)
        {
            JsonObject missingAlias = JsonNode.Parse(profileBytes)!.AsObject();
            if (!missingAlias.Remove("wslDistributionName"))
                throw new InvalidDataException("v3 profile smoke fixture did not serialize its WSL distribution alias: " +
                    Encoding.UTF8.GetString(profileBytes));
            await RefuseProfileDocumentAsync(stage, version, missingAlias,
                "v3 profile with a missing WSL distribution alias");
            JsonObject reboundAlias = JsonNode.Parse(profileBytes)!.AsObject();
            reboundAlias["wslDistributionName"] = "Debian";
            await RefuseProfileDocumentAsync(stage, version, reboundAlias,
                "v3 profile with an unsupported or rebound WSL distribution alias");
        }
    }

    private static async Task RefuseProfileDocumentAsync(string stage, int version, JsonObject document, string subject)
    {
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document);
        string path = Path.Combine(stage, "profile-v" + version + "-invalid-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllBytesAsync(path, bytes);
        bool refused = false;
        try { _ = await CSharpHlsGeneratorRouteHost.ReadProfileAsync(path, Sha(bytes)); }
        catch (InvalidDataException) { refused = true; }
        if (!refused) throw new InvalidDataException("Generator route profile accepted " + subject + ".");
    }

    private static async Task VerifyWslTargetDistributionAsync()
    {
        string systemRoot = Environment.GetEnvironmentVariable("SystemRoot") ??
            throw new InvalidDataException("SystemRoot is required for WSL identity smoke.");
        string wslExe = Path.Combine(systemRoot, "System32", "wsl.exe");
        Dictionary<string, string> environment = new(StringComparer.OrdinalIgnoreCase)
        { ["SystemRoot"] = systemRoot, ["WINDIR"] = systemRoot, ["PATH"] = Path.Combine(systemRoot, "System32") };
        byte[] ubuntu26 = Encoding.UTF8.GetBytes("ID=ubuntu\nVERSION_ID=\"26.04\"\n");
        StubRunner positive = new((launch, _) =>
        {
            if (!launch.Arguments.SequenceEqual(["--distribution", "Ubuntu", "--user", "root", "--exec", "/usr/bin/cat", "--", "/etc/os-release"]))
                throw new InvalidDataException("WSL release probe did not use the exact registered distro alias and fixed os-release path.");
            return Task.FromResult(new ToolProcessResult(0, ubuntu26, [], false));
        });
        await CSharpHlsGeneratorRouteHost.VerifyWslTargetDistributionAsync(positive, wslExe, "Ubuntu", "26.04",
            environment, CancellationToken.None);
        if (positive.Count != 1) throw new InvalidDataException("WSL target-release smoke did not issue exactly one probe.");

        StubRunner wrongRelease = new((_, _) => Task.FromResult(new ToolProcessResult(0,
            Encoding.UTF8.GetBytes("ID=ubuntu\nVERSION_ID=\"24.04\"\n"), [], false)));
        bool releaseRefused = false;
        try
        {
            await CSharpHlsGeneratorRouteHost.VerifyWslTargetDistributionAsync(wrongRelease, wslExe, "Ubuntu",
                "26.04", environment, CancellationToken.None);
        }
        catch (InvalidDataException) { releaseRefused = true; }
        if (!releaseRefused) throw new InvalidDataException("WSL target-release smoke accepted a distro release that differs from the route lock.");

        StubRunner wrongId = new((_, _) => Task.FromResult(new ToolProcessResult(0,
            Encoding.UTF8.GetBytes("ID=debian\nVERSION_ID=\"26.04\"\n"), [], false)));
        bool idRefused = false;
        try
        {
            await CSharpHlsGeneratorRouteHost.VerifyWslTargetDistributionAsync(wrongId, wslExe, "Ubuntu",
                "26.04", environment, CancellationToken.None);
        }
        catch (InvalidDataException) { idRefused = true; }
        if (!idRefused) throw new InvalidDataException("WSL target-release smoke accepted a non-Ubuntu distribution.");

        StubRunner noLaunch = new((_, _) => throw new InvalidDataException("Invalid alias should be rejected before process launch."));
        bool aliasRefused = false;
        try
        {
            await CSharpHlsGeneratorRouteHost.VerifyWslTargetDistributionAsync(noLaunch, wslExe, "Ubuntu;26.04",
                "26.04", environment, CancellationToken.None);
        }
        catch (InvalidDataException) { aliasRefused = true; }
        if (!aliasRefused || noLaunch.Count != 0)
            throw new InvalidDataException("WSL target-release smoke accepted a malformed alias or launched before rejecting it.");
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private sealed record RuntimeFixture(CSharpHlsGeneratorRouteProfile Profile, string LockPath);
}
