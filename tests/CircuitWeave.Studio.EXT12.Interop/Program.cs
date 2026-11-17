// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.EvidenceExplorer;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Traces;

if (args.Length == 2 && args[0] == "--inspect-published-bundle")
{
    string manifestPath = Path.GetFullPath(args[1]);
    StudioLoadResult<StudioWorkspaceSession> loaded = await new StudioWorkspaceLoader()
        .OpenAsync(manifestPath);
    if (!loaded.Success || loaded.Value is not { } published)
        throw new InvalidDataException("Published producer bundle was refused: " + loaded.Error);
    if (published.Project.SchemaVersion != StudioContractVersions.Project ||
        published.Graph.SchemaVersion != StudioContractVersions.Graph ||
        published.Graph.Trust != StudioDocumentTrust.StructuralOnly ||
        published.Artifacts.Count == 0 || published.Graph.Nodes.Count == 0)
        throw new InvalidDataException("Published bundle did not produce a bounded structural-only Studio snapshot.");
    if (published.Artifacts.Any(x => x.ActualSize < 0 || x.ActualSha256.Length != 64 ||
        !x.ActualSha256.All(Uri.IsHexDigit)))
        throw new InvalidDataException("Studio returned an invalid captured artifact identity.");
    StudioArtifactInspection[] rtlArtifacts = published.Artifacts
        .Where(x => x.Artifact.Kind == StudioArtifactKind.SystemVerilog).ToArray();
    IReadOnlyList<StudioRtlPreview> rtlPreviews = published.RtlPreviews ??
        throw new InvalidDataException("Studio omitted the typed multi-SystemVerilog preview collection.");
    if (rtlPreviews.Count != Math.Min(rtlArtifacts.Length, 8) ||
        rtlPreviews.Where((preview, index) => preview.ArtifactId != rtlArtifacts[index].Artifact.Id ||
            preview.AbsolutePath != rtlArtifacts[index].AbsolutePath || preview.Sha256 != rtlArtifacts[index].ActualSha256 ||
            preview.Size != rtlArtifacts[index].ActualSize ||
            preview.Size <= 1_000_000 && preview.Text is null && preview.UnavailableReason is null ||
            preview.Size > 1_000_000 && preview.Text is not null).Any())
        throw new InvalidDataException("Studio's bounded SystemVerilog previews do not match the inspected artifact set.");
    if (published.Project.ProjectId == "hybridcpu-smt-rank-tail" &&
        (rtlPreviews.Count != 2 ||
         !rtlPreviews.Select(x => x.ArtifactId).SequenceEqual(
             new[] { "smt-rank-tail-rtl", "smt-rank-tail-testbench" }, StringComparer.Ordinal) ||
         rtlPreviews.Any(x => x.Text is null) || published.RtlArtifactPath != rtlPreviews[0].AbsolutePath ||
         published.RtlText != rtlPreviews[0].Text))
        throw new InvalidDataException("Current rank-tail producer RTL/testbench previews or legacy-first compatibility changed.");
    string? defaultGraphId = published.Project.DefaultGraphArtifactId;
    StudioArtifactInspection graphArtifact = published.Artifacts.Single(x =>
        x.Artifact.Id == defaultGraphId && x.Artifact.Kind == StudioArtifactKind.HardwareIr);
    string negativeRoot = Path.Combine(Path.GetTempPath(), "ext12-published-negative-" + Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(negativeRoot);
        File.Copy(manifestPath, Path.Combine(negativeRoot, "studio.project.json"));
        string normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(negativeRoot)) + Path.DirectorySeparatorChar;
        string? corruptedHwir = null;
        foreach (StudioArtifactInspection artifact in published.Artifacts)
        {
            string relative = artifact.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar);
            string destination = Path.GetFullPath(Path.Combine(negativeRoot, relative));
            if (!destination.StartsWith(normalizedRoot, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Validated artifact path escaped the negative-test directory.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(artifact.AbsolutePath, destination);
            if (artifact.Artifact.Id == graphArtifact.Artifact.Id) corruptedHwir = destination;
        }
        if (corruptedHwir is null) throw new InvalidDataException("Default HWIR artifact copy is missing.");
        await using (FileStream stream = new(corruptedHwir, FileMode.Append, FileAccess.Write, FileShare.None))
            await stream.WriteAsync(new byte[] { 0x00 });
        StudioLoadResult<StudioWorkspaceSession> negative = await new StudioWorkspaceLoader()
            .OpenAsync(Path.Combine(negativeRoot, "studio.project.json"));
        if (negative.Success || !(negative.Error ?? "").Contains("Artifact SHA-256 mismatch: " + graphArtifact.Artifact.Id,
                StringComparison.Ordinal))
            throw new InvalidDataException("Corrupted producer HWIR was not refused by its declared digest.");
    }
    finally
    {
        try { Directory.Delete(negativeRoot, recursive: true); }
        catch (DirectoryNotFoundException) { }
    }
    string previewBoundRoot = Path.Combine(Path.GetTempPath(), "ext12-rtl-bound-" + Guid.NewGuid().ToString("N"));
    try
    {
        Directory.CreateDirectory(previewBoundRoot);
        string previewManifestPath = Path.Combine(previewBoundRoot, "studio.project.json");
        File.Copy(manifestPath, previewManifestPath);
        string previewNormalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(previewBoundRoot)) + Path.DirectorySeparatorChar;
        StudioArtifactInspection rtlSource = rtlArtifacts.FirstOrDefault() ??
            throw new InvalidDataException("Current producer bundle has no SystemVerilog artifact for preview-bound fixture.");
        foreach (StudioArtifactInspection artifact in published.Artifacts)
        {
            string relative = artifact.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar);
            string destination = Path.GetFullPath(Path.Combine(previewBoundRoot, relative));
            if (!destination.StartsWith(previewNormalizedRoot, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Validated artifact path escaped the RTL-preview fixture directory.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(artifact.AbsolutePath, destination);
        }
        JsonObject previewManifest = JsonNode.Parse(await File.ReadAllTextAsync(previewManifestPath))!.AsObject();
        JsonArray manifestArtifacts = previewManifest["artifacts"]!.AsArray();
        JsonObject rtlTemplate = manifestArtifacts.Select(x => x!.AsObject())
            .First(x => x["id"]!.GetValue<string>() == rtlSource.Artifact.Id);
        string rtlRelativeSource = rtlSource.Artifact.RelativePath.Replace('/', Path.DirectorySeparatorChar);
        for (int i = 0; i < 9; i++)
        {
            string id = "ext12-rtl-bound-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string relative = Path.Combine("rtl-preview-fixture", id + ".sv");
            string destination = Path.GetFullPath(Path.Combine(previewBoundRoot, relative));
            if (!destination.StartsWith(previewNormalizedRoot, OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Synthetic RTL path escaped its fixture directory.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(Path.Combine(previewBoundRoot, rtlRelativeSource), destination);
            JsonObject extra = rtlTemplate.DeepClone().AsObject();
            extra["id"] = id;
            extra["relativePath"] = relative.Replace(Path.DirectorySeparatorChar, '/');
            manifestArtifacts.Add(extra);
        }
        await File.WriteAllTextAsync(previewManifestPath, previewManifest.ToJsonString());
        StudioLoadResult<StudioWorkspaceSession> overBound = await new StudioWorkspaceLoader().OpenAsync(previewManifestPath);
        if (!overBound.Success || overBound.Value is not { } boundedSession ||
            boundedSession.RtlPreviews?.Count != 8 ||
            !boundedSession.Diagnostics.Contains("SystemVerilog preview limited to the first 8 published artifacts.", StringComparer.Ordinal) ||
            boundedSession.RtlText != boundedSession.RtlPreviews[0].Text ||
            boundedSession.RtlArtifactPath != boundedSession.RtlPreviews[0].AbsolutePath)
            throw new InvalidDataException("SystemVerilog preview cap or legacy-first projection failed for 9 additional artifacts.");
    }
    finally
    {
        try { Directory.Delete(previewBoundRoot, recursive: true); }
        catch (DirectoryNotFoundException) { }
    }
    Console.WriteLine($"PASS current Studio consumer opened producer publication · project={published.Project.ProjectId} · artifacts={published.Artifacts.Count} · nodes={published.Graph.Nodes.Count} · StructuralOnly / verification NotRun");
    if (published.Project.ProjectId == "hybridcpu-smt-rank-tail")
        Console.WriteLine("PASS bounded multi-SystemVerilog preview · rtl=" + string.Join(",", rtlPreviews.Select(x => x.ArtifactId)) + " · preview cap=8 · legacy fields remain first-item");
    Console.WriteLine($"PASS corrupted-copy negative · changed default HWIR was refused as stale ({graphArtifact.Artifact.Id}); producer bytes untouched");
    Console.WriteLine("Artifact SHA values identify captured bytes only; this is not producer authentication, RTL validation or formal evidence.");
    return;
}

if (args.Length is < 1 or > 2)
    throw new ArgumentException("Usage: EXT12 <bundle-directory> [expected-producer-commit] | --inspect-published-bundle <studio.project.json>");
var fixture = Path.GetFullPath(args[0]);
var isLive = args.Length == 2;
var expectedRevision = isLive ? args[1] : "4457b4f7222b3325154365e43ca30092d0bd51d3";
var temporary = new List<string>();
var passed = 0;
static void Check(bool ok, string reason)
{
    if (!ok) throw new InvalidDataException("EXT12: " + reason);
}
static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string Manifest(string dir) => Path.Combine(dir, "studio.project.json");

static string SnapshotDigest(string snapshotDirectory)
{
    // The producer's current v2 payload is flat. Refuse extra directories rather
    // than falsely claiming their bytes were covered by this reconstruction.
    if (Directory.EnumerateDirectories(snapshotDirectory).Any())
        throw new InvalidDataException("EXT12: snapshot contains unaccounted subdirectories");
    // Include all top-level sidecars and the self-contained manifest, not only indexed files.
    var builder = new StringBuilder("CircuitWeave/StudioSnapshot/v2\n");
    foreach (var file in Directory.EnumerateFiles(snapshotDirectory, "*", SearchOption.TopDirectoryOnly)
        .OrderBy(name => Path.GetFileName(name), StringComparer.Ordinal))
    {
        var bytes = File.ReadAllBytes(file);
        builder.Append(Path.GetFileName(file)).Append(':').Append(bytes.LongLength)
            .Append(':').Append(Sha(bytes)).Append('\n');
    }
    return Sha(Encoding.UTF8.GetBytes(builder.ToString()));
}
static string Hash(char c) => new(c, 64);

static JsonObject Json(string path) => JsonNode.Parse(File.ReadAllText(path))!.AsObject();
static string ArtifactPath(string dir, string id)
{
    var manifest = Json(Manifest(dir));
    var item = manifest["artifacts"]!.AsArray().First(a => a!["id"]!.GetValue<string>() == id)!;
    var relative = item["relativePath"]!.GetValue<string>();
    Check(!Path.IsPathRooted(relative) && !relative.Split('/').Any(p => p is "." or ".."), "artifact relative path");
    return Path.Combine(dir, relative.Replace('/', Path.DirectorySeparatorChar));
}
static async Task RepinArtifact(string dir, string id, Func<string, string> edit)
{
    var json = Json(Manifest(dir));
    var artifact = json["artifacts"]!.AsArray().First(a => a!["id"]!.GetValue<string>() == id)!;
    var path = ArtifactPath(dir, id);
    await File.WriteAllTextAsync(path, edit(await File.ReadAllTextAsync(path)), new UTF8Encoding(false));
    var bytes = await File.ReadAllBytesAsync(path);
    artifact["sha256"] = Sha(bytes);
    artifact["byteLength"] = bytes.LongLength;
    await File.WriteAllTextAsync(Manifest(dir), json.ToJsonString(), new UTF8Encoding(false));
}
static async Task AssertRefused(string dir, string name)
{
    var result = await new StudioWorkspaceLoader().OpenAsync(Manifest(dir));
    Check(!result.Success && result.Value is null, name + " must reject without partial session");
}
static async Task<StudioWorkspaceSession> Open(string dir)
{
    var result = await new StudioWorkspaceLoader().OpenAsync(Manifest(dir));
    Check(result.Success && result.Value is not null, "Studio import: " + result.Error);
    return result.Value!;
}
string Scratch()
{
    var dir = Path.Combine(Path.GetTempPath(), "ext12-interop-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(dir);
    temporary.Add(dir);
    foreach (var path in Directory.EnumerateFiles(fixture, "*", SearchOption.AllDirectories))
    {
        var relative = Path.GetRelativePath(fixture, path);
        var target = Path.Combine(dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(path, target);
    }
    return dir;
}
async Task Run(string name, Func<Task> action)
{
    await action();
    passed++;
    Console.WriteLine("PASS " + name);
}
try
{
    await Run("pinned input identity / exact fixture bytes", async () =>
    {
        Check(Directory.Exists(fixture), "fixture directory missing");
        Check(expectedRevision.Length == 40 && expectedRevision.All(Uri.IsHexDigit), "invalid producer revision");
        if (isLive)
        {
            Check((await File.ReadAllTextAsync(Path.Combine(fixture, "producer-revision.txt"))).Trim()
                == expectedRevision, "live producer checkout is not the tested revision");
        }
        else
        {
            var locked = Json(Path.Combine(fixture, "EXT12.lock.json"));
            Check(locked["fixtureKind"]!.GetValue<string>() == "synthetic-contract-v1", "fixture origin");
            Check(locked["producerRevision"]!.GetValue<string>() == expectedRevision, "pinned reference revision");
            foreach (var entry in locked["sha256"]!.AsObject())
                Check(Sha(await File.ReadAllBytesAsync(Path.Combine(fixture, entry.Key))) ==
                    entry.Value!.GetValue<string>(), "changed checked-in fixture: " + entry.Key);
            var lockNames = locked["sha256"]!.AsObject().Select(x => x.Key)
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var fixtureNames = Directory.EnumerateFiles(fixture, "*", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName).Where(x => x != "EXT12.lock.json")
                .OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Check(lockNames.SequenceEqual(fixtureNames!), "fixture contains unpinned or missing files");
        }
    });

    await Run("consumer v1 plus byte digests and source-map ownership", async () =>
    {
        var session = await Open(fixture);
        Check(session.Project.SchemaVersion == StudioContractVersions.Project &&
            session.Graph.SchemaVersion == StudioContractVersions.Graph, "Studio v1");
        Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly, "candidate must remain structural");
        Check(session.Project.DefaultGraphArtifactId == "hwir" &&
            session.Graph.TopModuleId == "module:scalar_demo" &&
            session.Graph.Nodes.Any(n => n.Id == "hwir:scalar_demo:sum"), "real Studio HWIR adapter");
        Check(session.Artifacts.Count >= 3 && session.Artifacts.All(a => a.HasDeclaredDigest &&
            a.Artifact.ByteLength == a.ActualSize && a.Artifact.Sha256 == a.ActualSha256),
            "all indexed bytes have exact digest and size");
        Check(session.SourceMap?.SchemaVersion == StudioContractVersions.SourceMap &&
            session.SourceMap.SnapshotId == session.Project.ProjectId &&
            session.SourceMap.Mappings.Count == 0, "no forged source/RTL owner");
        Check(session.BuildState is null || session.BuildState.Status == "candidateOnly",
            "unreferenced state never promotes trust");
    });

    await Run("unindexed producer graph/provenance are structural only", async () =>
    {
        var hwir = ArtifactPath(fixture, "hwir");
        var sidecar = Path.Combine(Path.GetDirectoryName(hwir)!, "studio-provenance.json");
        var graphPath = Path.Combine(Path.GetDirectoryName(hwir)!, "graph.json");
        var graph = await new JsonStudioGraphReader().ReadAsync(graphPath);
        Check(graph.Success && graph.Value?.Trust == StudioDocumentTrust.StructuralOnly,
            "producer graph cannot self-attest");
        var provenance = Json(sidecar);
        Check(provenance["schemaVersion"]!.GetValue<string>() == "cwstudio.producer-provenance/v1" &&
            provenance["evidenceScope"]!.GetValue<string>() == "candidateUnqualified" &&
            provenance["status"]!.GetValue<string>() == "candidateOnly", "candidate provenance schema/status");
        Check(provenance["hwirPreviewFileSha256"]!.GetValue<string>() ==
                Sha(await File.ReadAllBytesAsync(hwir)) &&
            provenance["graphFileSha256"]!.GetValue<string>() ==
                Sha(await File.ReadAllBytesAsync(graphPath)), "sidecar must bind emitted bytes");
        using var schema1 = JsonDocument.Parse(await File.ReadAllBytesAsync("schemas/project.v1.schema.json"));
        using var schema2 = JsonDocument.Parse(await File.ReadAllBytesAsync("schemas/graph.v1.schema.json"));
        Check(schema1.RootElement.GetProperty("properties").GetProperty("schemaVersion")
            .GetProperty("const").GetString() == StudioContractVersions.Project, "project schema drift");
        Check(schema2.RootElement.GetProperty("properties").GetProperty("schemaVersion")
            .GetProperty("const").GetString() == StudioContractVersions.Graph, "graph schema drift");
    });


    if (isLive)
    {
        await Run("producer snapshot address, real mapping/RTL and traces", async () =>
        {
            var session = await Open(fixture);
            var hwirPath = ArtifactPath(fixture, "hwir");
            var snapshotDir = Path.GetDirectoryName(hwirPath)!;
            var snapshotId = Path.GetFileName(snapshotDir);
            Check(Path.GetFileName(Path.GetDirectoryName(snapshotDir)) == "snapshots" &&
                snapshotId.Length == 64 &&
                snapshotId.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
                "producer snapshot must be content-addressed");
            Check(SnapshotDigest(snapshotDir) == snapshotId,
                "producer digest covers all files, including unindexed candidate sidecars");
            var nested = Scratch();
            var nestedDir = Path.GetDirectoryName(ArtifactPath(nested, "hwir"))!;
            Directory.CreateDirectory(Path.Combine(nestedDir, "unexpected"));
            await File.WriteAllTextAsync(Path.Combine(nestedDir, "unexpected", "sidecar.json"), "{}");
            try
            {
                _ = SnapshotDigest(nestedDir);
                throw new InvalidOperationException("Nested sidecar was silently excluded from snapshot validation");
            }
            catch (InvalidDataException ex) when (ex.Message.Contains("unaccounted subdirectories", StringComparison.Ordinal)) { }
            var localManifest = Json(Path.Combine(snapshotDir, "studio.project.json"));
            Check(localManifest["artifacts"]!.AsArray().All(a =>
                !a!["relativePath"]!.GetValue<string>().StartsWith("snapshots/", StringComparison.Ordinal)),
                "self-contained snapshot manifest must not have stable pointer paths");
            var provenance = Json(Path.Combine(snapshotDir, "studio-provenance.json"));
            var candidates = Json(Path.Combine(snapshotDir, "rtl-mapping-candidate.json"));
            Check(candidates["schemaVersion"]!.GetValue<string>() ==
                    "cwstudio.rtl-mapping-candidate/v1" &&
                candidates["disposition"]!.GetValue<string>() == "unqualified" &&
                candidates["evidenceScope"]!.GetValue<string>() == "candidateUnqualified",
                "actual producer candidate mapping version and non-authority");
            var mappings = candidates["mappings"]!.AsArray();
            Check(mappings.Count == 1 && mappings[0]!["rtlSignal"]!.GetValue<string>() == "result" &&
                mappings[0]!["graphNodeId"]!.GetValue<string>() == "hwir:scalar_demo:sum" &&
                session.Graph.Nodes.Any(n => n.Id == mappings[0]!["graphNodeId"]!.GetValue<string>()),
                "actual producer mapping targets a visible HWIR node");
            var actualRtl = session.Artifacts.Single(a => a.Artifact.Kind == StudioArtifactKind.SystemVerilog);
            Check(mappings[0]!["rtlDigest"]!.GetValue<string>() == actualRtl.ActualSha256 &&
                mappings[0]!["hwirDigest"]!.GetValue<string>() ==
                    provenance["hwirClaimDigest"]!.GetValue<string>() &&
                candidates["sourceDigest"]!.GetValue<string>() == provenance["sourceDigest"]!.GetValue<string>() &&
                candidates["bindingsLockDigest"]!.GetValue<string>() ==
                    provenance["bindingsLockDigest"]!.GetValue<string>() &&
                provenance["transformationMap"]!.GetValue<string>() == "proposedUnqualified",
                "actual emitted RTL/source/lock identity is consistent, never attested");
            Check(session.BuildState?.Status == "candidateOnly" &&
                session.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
                session.RetireTraces is { Count: 1 } &&
                session.RetireTraces[0].Events.Count == 2,
                "candidate-only build state and generated monotonic retire trace");
            Check(File.Exists(Path.Combine(snapshotDir, "candidate-cycle.jsonl")) &&
                session.Project.Artifacts.All(a => a.Kind != StudioArtifactKind.VerificationReport) &&
                !session.Project.Artifacts.Any(a => a.RelativePath.EndsWith(
                    "rtl-mapping-candidate.json", StringComparison.Ordinal)),
                "unindexed cycle/candidate proof cannot be treated as a verification artifact");

            var tampered = Scratch();
            var tamperedDir = Path.GetDirectoryName(ArtifactPath(tampered, "hwir"))!;
            var mappingFile = Path.Combine(tamperedDir, "rtl-mapping-candidate.json");
            var forged = Json(mappingFile);
            forged["disposition"] = "verified";
            await File.WriteAllTextAsync(mappingFile, forged.ToJsonString());
            Check(SnapshotDigest(tamperedDir) != snapshotId,
                "forged unindexed mapping changes immutable snapshot digest");
            var read = await Open(tampered);
            Check(read.Graph.Trust == StudioDocumentTrust.StructuralOnly,
                "even a forged sidecar cannot upgrade current Studio trust");
            foreach (var version in new[] {
                "cwstudio.rtl-mapping-candidate/v0", "cwstudio.rtl-mapping-candidate/v2", "unknown"
            })
            {
                var changed = Scratch();
                var changedDir = Path.GetDirectoryName(ArtifactPath(changed, "hwir"))!;
                var file = Path.Combine(changedDir, "rtl-mapping-candidate.json");
                var candidate = Json(file);
                candidate["schemaVersion"] = version;
                await File.WriteAllTextAsync(file, candidate.ToJsonString());
                Check(SnapshotDigest(changedDir) != snapshotId, "changed candidate is no longer pinned");
                var imported = await Open(changed);
                Check(imported.Graph.Trust == StudioDocumentTrust.StructuralOnly,
                    "Studio v1 has no sidecar parser or authority for " + version);
            }

        });
    }

    await Run("wrong artifact digest and length", async () =>
    {
        var changed = Scratch();
        await File.AppendAllTextAsync(ArtifactPath(changed, "hwir"), " ");
        await AssertRefused(changed, "changed HWIR bytes");
        var length = Scratch();
        var manifest = Json(Manifest(length));
        var item = manifest["artifacts"]!.AsArray().First(a => a!["id"]!.GetValue<string>() == "hwir")!;
        item["byteLength"] = 1;
        await File.WriteAllTextAsync(Manifest(length), manifest.ToJsonString());
        await AssertRefused(length, "wrong byteLength");
    });

    await Run("missing file and colliding artifact ownership", async () =>
    {
        var missing = Scratch();
        File.Delete(ArtifactPath(missing, "hwir"));
        await AssertRefused(missing, "missing indexed file");
        var owner = Scratch();
        var json = Json(Manifest(owner));
        var first = json["artifacts"]!.AsArray()[0]!.DeepClone();
        first["id"] = "other-id-same-path";
        json["artifacts"]!.AsArray().Add(first);
        await File.WriteAllTextAsync(Manifest(owner), json.ToJsonString());
        await AssertRefused(owner, "same physical path aliased by two IDs");
    });

    await Run("old/new/unknown project and HWIR schema versions", async () =>
    {
        foreach (var version in new[] { "cwstudio.project/v0", "cwstudio.project/v2", "unknown" })
        {
            var changed = Scratch();
            var manifest = Json(Manifest(changed));
            manifest["schemaVersion"] = version;
            await File.WriteAllTextAsync(Manifest(changed), manifest.ToJsonString());
            await AssertRefused(changed, "project " + version);
        }
        foreach (var version in new[] { "hwir/v0.0", "hwir/v0.2", "unknown" })
        {
            var changed = Scratch();
            await RepinArtifact(changed, "hwir", text => text.Replace("hwir/v0.1", version,
                StringComparison.Ordinal));
            await AssertRefused(changed, "HWIR " + version);
        }
    });

    await Run("unknown source-map / graph versions", async () =>
    {
        foreach (var version in new[] { "cwstudio.sourcemap/v0", "cwstudio.sourcemap/v2", "unknown" })
        {
            var changed = Scratch();
            await RepinArtifact(changed, "source-map", text => text.Replace(
                "cwstudio.sourcemap/v1", version, StringComparison.Ordinal));
            await AssertRefused(changed, "unsupported source map " + version);
        }
        var graphPath = Path.Combine(Path.GetDirectoryName(ArtifactPath(fixture, "hwir"))!, "graph.json");
        var graphText = await File.ReadAllTextAsync(graphPath);
        foreach (var version in new[] { "cwstudio.graph/v0", "cwstudio.graph/v2", "unknown" })
        {
            var tempGraph = Path.Combine(Scratch(), "graph-version.json");
            await File.WriteAllTextAsync(tempGraph, graphText.Replace("cwstudio.graph/v1",
                version, StringComparison.Ordinal));
            var graph = await new JsonStudioGraphReader().ReadAsync(tempGraph);
            Check(!graph.Success && graph.Value is null, "unsupported graph " + version);
        }
    });

    await Run("duplicate source-map fields refused despite matching artifact hash", async () =>
    {
        var changed = Scratch();
        await RepinArtifact(changed, "source-map", text => text.Replace(
            "\"schemaVersion\"", "\"schemaVersion\":\"cwstudio.sourcemap/v1\",\"schemaVersion\"", StringComparison.Ordinal));
        var rootResult = await new StudioWorkspaceLoader().OpenAsync(Manifest(changed));
        Check(!rootResult.Success && rootResult.Value is null &&
            rootResult.Error?.Contains("Duplicate source-map JSON property", StringComparison.Ordinal) == true,
            "duplicate root rejected specifically by source-map duplicate guard");
        var nested = Scratch();
        await RepinArtifact(nested, "source-map", text =>
        {
            var start = text.IndexOf('{');
            if (start < 0) throw new InvalidDataException("Source map JSON object missing.");
            return text.Insert(start + 1, "\"unknown\":{\"x\":1,\"\\u0078\":2},");
        });
        var nestedResult = await new StudioWorkspaceLoader().OpenAsync(Manifest(nested));
        Check(!nestedResult.Success && nestedResult.Value is null &&
            nestedResult.Error?.Contains("Duplicate source-map JSON property", StringComparison.Ordinal) == true,
            "escaped duplicate nested property rejected specifically by duplicate guard");
    });

    await Run("null source-map entries fail closed", async () =>
    {
        foreach (var replacement in new[] { "[null]", "[{\"graphNodeId\":\"node\",\"source\":null,\"assembly\":\"a\",\"sourceIdentityDigest\":\"a\",\"role\":\"r\"}]" })
        {
            var changed = Scratch();
            await RepinArtifact(changed, "source-map", text =>
            {
                var map = JsonNode.Parse(text)!.AsObject();
                map["mappings"] = JsonNode.Parse(replacement);
                return map.ToJsonString();
            });
            var result = await new StudioWorkspaceLoader().OpenAsync(Manifest(changed));
            Check(!result.Success && result.Value is null && result.Error?.Contains("Incomplete source-map identity", StringComparison.Ordinal) == true,
                "null mapping/source rejected without an unhandled exception");
        }
    });

    await Run("oversized source-map identities fail closed", async () =>
    {
        var changed = Scratch();
        await RepinArtifact(changed, "source-map", text =>
        {
            var map = JsonNode.Parse(text)!.AsObject();
            map["mappings"] = new JsonArray(new JsonObject
            {
                ["graphNodeId"] = new string('x', 1025),
                ["source"] = new JsonObject { ["repository"] = "repo", ["commit"] = "commit", ["relativePath"] = "file.cs" },
                ["assembly"] = "a", ["sourceIdentityDigest"] = "d", ["role"] = "r"
            });
            return map.ToJsonString();
        });
        var result = await new StudioWorkspaceLoader().OpenAsync(Manifest(changed));
        Check(!result.Success && result.Value is null && result.Error?.Contains("Source-map identity exceeds field limits", StringComparison.Ordinal) == true,
            "oversized identity refused before UI projection");
    });

    await Run("source-map display controls fail closed after repinning", async () =>
    {
        foreach (var (name, value) in new[] { ("graphNodeId", "node\u202Etxt"),
                     ("relativePath", "src/\u2066spoof.cs"), ("rtlSignal", "signal\nother") })
        {
            var changed = Scratch();
            await RepinArtifact(changed, "source-map", text =>
            {
                var map = JsonNode.Parse(text)!.AsObject();
                var mapping = new JsonObject
                {
                    ["graphNodeId"] = "node", ["source"] = new JsonObject
                    { ["repository"] = "repo", ["commit"] = "commit", ["relativePath"] = "src/file.cs" },
                    ["assembly"] = "a", ["sourceIdentityDigest"] = "d", ["role"] = "r"
                };
                if (name == "relativePath") mapping["source"]!.AsObject()[name] = value;
                else mapping[name] = value;
                map["mappings"] = new JsonArray(mapping);
                return map.ToJsonString();
            });
            var result = await new StudioWorkspaceLoader().OpenAsync(Manifest(changed));
            Check(!result.Success && result.Value is null &&
                  result.Error?.Contains("unsafe display controls", StringComparison.Ordinal) == true,
                  "repinned control in " + name + " refused before UI projection");
        }
        var valid = Scratch();
        await RepinArtifact(valid, "source-map", text =>
        {
            var map = JsonNode.Parse(text)!.AsObject();
            map["mappings"] = new JsonArray(new JsonObject
            {
                ["graphNodeId"] = "узел", ["source"] = new JsonObject
                { ["repository"] = "repo", ["commit"] = "commit", ["relativePath"] = "src/схема.cs" },
                ["assembly"] = "a", ["sourceIdentityDigest"] = "d", ["role"] = "r"
            });
            return map.ToJsonString();
        });
        var accepted = await new StudioWorkspaceLoader().OpenAsync(Manifest(valid));
        Check(accepted.Success && accepted.Value is not null, "ordinary Unicode source identities remain usable");
    });

    await Run("changed manifest and snapshot identity", async () =>
    {
        var changed = Scratch();
        var manifest = Json(Manifest(changed));
        manifest["projectId"] = "different-build";
        await File.WriteAllTextAsync(Manifest(changed), manifest.ToJsonString());
        await AssertRefused(changed, "manifest source-map mismatch");
        if (!isLive)
        {
            var original = Json(Path.Combine(fixture, "EXT12.lock.json"));
            Check(Sha(await File.ReadAllBytesAsync(Manifest(changed))) !=
                original["sha256"]!["studio.project.json"]!.GetValue<string>(),
                "external manifest pin catches changed pointer bytes");
        }
    });


    await Run("manifest edit with no independent signature remains untrusted", async () =>
    {
        var changed = Scratch();
        var manifest = Json(Manifest(changed));
        manifest["title"] = "Forged title without manifest signature";
        await File.WriteAllTextAsync(Manifest(changed), manifest.ToJsonString());
        var read = await Open(changed);
        Check(read.Graph.Trust == StudioDocumentTrust.StructuralOnly,
            "metadata edit is not proof, even when the loader admits a valid manifest");
        if (!isLive)
        {
            var locked = Json(Path.Combine(fixture, "EXT12.lock.json"));
            var newBytes = await File.ReadAllBytesAsync(Manifest(changed));
            Check(Sha(newBytes) != locked["sha256"]!["studio.project.json"]!.GetValue<string>(),
                "external checked-in manifest digest must catch unsigned pointer edits");
        }
    });

    await Run("forged PASS, unknown graph trust, candidate monotonicity", async () =>
    {
        var path = Path.Combine(Scratch(), "forged-graph.json");
        var source = await File.ReadAllTextAsync(Path.Combine(
            Path.GetDirectoryName(ArtifactPath(fixture, "hwir"))!, "graph.json"));
        await File.WriteAllTextAsync(path, source.Replace("\"structuralOnly\"",
            "\"verifiedEvidence\"", StringComparison.Ordinal));
        var graph = await new JsonStudioGraphReader().ReadAsync(path);
        Check(!graph.Success && graph.Value is null, "forged verifiedEvidence graph refused");
        var mutated = Scratch();
        var hwir = ArtifactPath(mutated, "hwir");
        var sidecar = Path.Combine(Path.GetDirectoryName(hwir)!, "studio-provenance.json");
        var txt = await File.ReadAllTextAsync(sidecar);
        await File.WriteAllTextAsync(sidecar, txt.Replace("candidateOnly", "PASS",
            StringComparison.Ordinal));
        var session = await Open(mutated);
        Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            session.BuildState is null or { Status: "candidateOnly" },
            "unindexed forged PASS has zero authority");
    });

    await Run("wrong RTL/source link stays unqualified", async () =>
    {
        var changed = Scratch();
        await RepinArtifact(changed, "source-map", text =>
        {
            var map = JsonNode.Parse(text)!.AsObject();
            map["mappings"] = JsonNode.Parse("""
                [{"graphNodeId":"module:scalar_demo","source":{"repository":"https://github.com/yuriyyak23/CircuitWeave","commit":"0000000000000000000000000000000000000000","relativePath":"src/fake.cs"},"assembly":"forged","sourceIdentityDigest":"bad","role":"primary","rtlSignal":"nonexistent"}]
                """);
            if (expectedRevision == new string('0', 40))
                map["mappings"]![0]!["source"]!["commit"] = new string('f', 40);
            return map.ToJsonString();
        });
        var session = await Open(changed);
        Check(session.SourceMap?.Mappings.Count == 1 &&
            session.SourceMap.Mappings[0].Source.Commit != expectedRevision &&
            session.SourceMap.Mappings[0].RtlSignal == "nonexistent", "negative link was ingested as *data*");
        Check(session.Graph.Trust == StudioDocumentTrust.StructuralOnly &&
            session.Diagnostics.Any(x => x.Contains("NOT independently attested", StringComparison.Ordinal)),
            "forged cross-probe mapping never grants accepted or verified status");
    });

    await Run("stale evidence and forged status remain blocked", () =>
    {
        const string forged = """
            {"schemaVersion":"cwstudio.evidence-metadata/v1","reportId":"fake","declaredStatus":"PASS","createdUtc":"2020-01-01T00:00:00Z","toolchain":{"name":"synthetic","expiresUtc":"2020-01-02T00:00:00Z"},"claimedSignature":{"signer":"untrusted","signature":"PASS"}}
            """;
        var context = new EvidenceInspectionContext(new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero));
        var report = EvidenceMetadataExplorer.Inspect(Encoding.UTF8.GetBytes(forged), context);
        Check(report.Trust != StudioDocumentTrust.VerifiedEvidence &&
            report.Disposition == EvidenceDisposition.Blocked &&
            report.Diagnostics.Any(d => d.Code == "ExpiredToolchain"), "expired PASS is blocked");
        return Task.CompletedTask;
    });


    await Run("matching self-claimed Passed evidence stays unqualified", () =>
    {
        var context = new EvidenceInspectionContext(
            new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero),
            "synthetic-target", "synthetic-smt",
            Hash('a'), Hash('b'), Hash('c'), Hash('d'), Hash('e'), Hash('f'))
        {
            EvidenceDigest = Hash('1'),
            ExpectedDesign = "synthetic-design",
            ExpectedOracle = "synthetic-oracle",
            ExpectedProperties = ["p1"],
            ExpectedCycleStart = 0,
            ExpectedCycleEnd = 1
        };
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = "cwstudio.evidence-metadata/v1",
            reportId = "untrusted-passed",
            declaredStatus = "Passed",
            createdUtc = "2026-11-10T00:00:00Z",
            scope = new
            {
                design = "synthetic-design", target = "synthetic-target",
                smtContext = "synthetic-smt", oracle = "synthetic-oracle",
                properties = new[] { "p1" }, cycleStart = 0, cycleEnd = 1
            },
            provenance = new
            {
                sourceDigest = Hash('a'), bindingsLockDigest = Hash('b'),
                hwirDigest = Hash('c'), rtlDigest = Hash('d'), targetDigest = Hash('e'),
                toolchainDigest = Hash('f'), evidenceDigest = Hash('1')
            },
            toolchain = new { name = "synthetic-only", expiresUtc = "2030-01-01T00:00:00Z" }
        });
        var report = EvidenceMetadataExplorer.Inspect(Encoding.UTF8.GetBytes(json), context);
        Check(report.Disposition == EvidenceDisposition.Unqualified &&
            report.Trust == StudioDocumentTrust.Untrusted &&
            report.Diagnostics.Any(x => x.Code == "NoIndependentVerifier"),
            "matching declared bytes and Passed text must never grant independent authority");
        foreach (var (claim, disposition) in new[] {
            ("NotRun", EvidenceDisposition.Blocked),
            ("Blocked", EvidenceDisposition.Blocked),
            ("Failed", EvidenceDisposition.Blocked),
            ("Verified", EvidenceDisposition.Unqualified)
        })
        {
            var altered = JsonNode.Parse(json)!.AsObject();
            altered["declaredStatus"] = claim;
            var inspected = EvidenceMetadataExplorer.Inspect(
                Encoding.UTF8.GetBytes(altered.ToJsonString()), context);
            Check(inspected.Disposition == disposition &&
                inspected.Trust == StudioDocumentTrust.Untrusted,
                claim + " cannot promote candidate evidence");
        }

        return Task.CompletedTask;
    });

    await Run("old/new/unknown evidence schema refused, not promoted", () =>
    {
        var context = new EvidenceInspectionContext(
            new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero));
        foreach (var version in new[] {
            "cwstudio.evidence-metadata/v0", "cwstudio.evidence-metadata/v2", "unknown"
        })
        {
            var payload = JsonSerializer.Serialize(new { schemaVersion = version });
            var result = EvidenceMetadataExplorer.Inspect(Encoding.UTF8.GetBytes(payload), context);
            Check(result.Disposition == EvidenceDisposition.Blocked &&
                result.Trust == StudioDocumentTrust.Untrusted &&
                result.Diagnostics.Any(d => d.Code == "UnknownSchema"),
                "unknown evidence schema must be blocked: " + version);
        }
        return Task.CompletedTask;
    });

    await Run("trace schema, ordering and forged disposition", async () =>
    {
        var session = await Open(fixture);
        var item = session.Project.Artifacts.FirstOrDefault(a => a.Kind == StudioArtifactKind.RetireTrace);
        Check(item is not null, "fixed and real producer lanes must carry a candidate retire trace");
        var path = ArtifactPath(fixture, item!.Id);
        var reader = new StudioCandidateRetireTraceReader();
        var good = await reader.ReadDocumentAsync(path);
        Check(good.Success && good.Value?.Disposition == "candidateUnqualified" &&
            good.Value.Events.Count == 2 &&
            good.Value.Events[0].Sequence == 0 &&
            good.Value.Events[1].Sequence == 1, "two correctly ordered candidate trace events");
        foreach (var (name, oldValue, newValue) in new[] {
            ("forged", "candidateUnqualified", "verified"),
            ("old", "cwstudio.retire-trace/v1", "cwstudio.retire-trace/v0"),
            ("new", "cwstudio.retire-trace/v1", "cwstudio.retire-trace/v2"),
            ("unknown", "cwstudio.retire-trace/v1", "unknown"),
            ("nonmonotonic-duplicate", "\"sequence\":1", "\"sequence\":0"),
            ("negative", "\"sequence\":1", "\"sequence\":-1") })
        {
            var dir = Scratch();
            var changed = ArtifactPath(dir, item.Id);
            var text = await File.ReadAllTextAsync(changed);
            Check(text.Contains(oldValue, StringComparison.Ordinal), name + " mutation precondition");
            await File.WriteAllTextAsync(changed, text.Replace(oldValue, newValue, StringComparison.Ordinal));
            var result = await reader.ReadDocumentAsync(changed);
            Check(!result.Success && result.Value is null, name + " trace rejected");
        }
    });

    Console.WriteLine($"EXT12 PASS: {passed} checks; { (isLive ? "producer-exported" : "synthetic fixed-fixture") } lane; no hardware proof, no tool execution. Revision identity requires independent verification.");
}
finally
{
    foreach (var dir in temporary)
    {
        try { Directory.Delete(dir, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
