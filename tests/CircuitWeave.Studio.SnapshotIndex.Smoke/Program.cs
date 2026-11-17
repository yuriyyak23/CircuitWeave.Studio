using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.SnapshotIndex;

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("S18 smoke: " + name);
}

static async Task RefusesAsync(Func<Task> action, string name)
{
    try { await action(); }
    catch (InvalidDataException) { return; }
    throw new InvalidOperationException("S18 smoke: expected rejection: " + name);
}

static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string ShaText(string text) => Sha(Encoding.UTF8.GetBytes(text));
static SnapshotBuildIdentity Build(string id, params string[] sources) => new(
    SnapshotIndexContract.Version, id, "generic", "portable", "backend-a",
    ShaText("source-v1"), ShaText("lock-v1"), ShaText("toolchain-v1"), sources);

static StudioGraphSnapshot Graph(int count, bool mutate = false, bool reorder = false)
{
    var nodes = new StudioGraphNode[count];
    for (int i = 0; i < count; i++)
    {
        var id = $"node:{i:D6}";
        if (mutate && i == 75_000) id = "node:075000-new";
        var title = mutate && i == 90_000 ? "changed display" : "duplicate-display";
        nodes[i] = new(id, title, i == 0 ? StudioGraphNodeKind.Module : StudioGraphNodeKind.Operation);
    }
    if (reorder) Array.Reverse(nodes);
    return new(StudioContractVersions.Graph, "hwir:top", "node:000000",
        "test structural-only", nodes, Array.Empty<StudioGraphEdge>(),
        null, StudioDocumentTrust.StructuralOnly);
}

static StudioWorkspaceSession Accepted(
    StudioGraphSnapshot graph, string projectId = "project-s18",
    string? artifactSha = null, StudioImportedSourceMap? map = null)
{
    var artifact = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr,
        "snapshot.json", artifactSha ?? ShaText("old"), 3);
    var manifest = new StudioProjectManifest(StudioContractVersions.Project,
        projectId, "test", [artifact], "hwir");
    StudioArtifactInspection inspection = new(artifact, "/unused/snapshot.json",
        artifact.Sha256!, true, artifact.ByteLength!.Value);
    return new("/unused/studio.project.json", manifest, graph,
        [inspection], map, null, null, null, []);
}

var indexBuilder = new SnapshotIndexBuilder();
var indexBefore = indexBuilder.Create(Accepted(Graph(100_000)), Build("build-001"), ShaText("manifest-1"));
var indexAfter = indexBuilder.Create(Accepted(Graph(100_000, mutate: true), artifactSha: ShaText("new")),
    Build("build-002"), ShaText("manifest-2"));
Check(indexBefore.ProjectId == indexAfter.ProjectId &&
      indexBefore.GraphSnapshotId == indexAfter.GraphSnapshotId &&
      indexBefore.Build.BuildId != indexAfter.Build.BuildId,
    "same project/graph identity across two distinct builds");
Check(indexBefore.CacheDigest != indexAfter.CacheDigest, "build identity invalidates key");
var diffEngine = new SnapshotDiffEngine();
var watch = Stopwatch.StartNew();
var page = diffEngine.DiffPage(indexBefore, indexAfter, pageSize: 1);
watch.Stop();
Check(page.TotalNodeChanges == 3 && page.TotalArtifactChanges == 1 && page.GraphChanged,
    "added+removed+changed nodes and changed artifact by stable identity");
Check(page.Nodes.Length == 1 && page.NextNodeOffset == 1,
    "bounded first page and next cursor");
var second = diffEngine.DiffPage(indexBefore, indexAfter, nodeOffset: 1, pageSize: 1);
var third = diffEngine.DiffPage(indexBefore, indexAfter, nodeOffset: 2, pageSize: 1);
Check(second.NextNodeOffset == 2 && third.NextNodeOffset is null &&
      new[] { page.Nodes[0].Change, second.Nodes[0].Change, third.Nodes[0].Change }
          .ToHashSet().SetEquals([SnapshotChange.Added, SnapshotChange.Removed, SnapshotChange.Changed]),
    "stable ID pagination includes all three kinds");
Check(third.Nodes[0].Id == "node:090000" &&
      page.Artifacts[0].Change == SnapshotChange.Changed,
    "displayName cannot substitute for graph/artifact IDs");
var repeat = diffEngine.DiffPage(indexBefore, indexAfter, pageSize: 1);
Check(repeat.Nodes.SequenceEqual(page.Nodes) &&
      repeat.Artifacts.SequenceEqual(page.Artifacts), "deterministic diff output");
Check(watch.Elapsed < TimeSpan.FromSeconds(8),
    "100k-node diff within CI 8s measured smoke budget");
Check(indexBefore.Trust == StudioDocumentTrust.StructuralOnly &&
      page.EvidenceStatus == StudioEvidenceStatus.NotRun,
    "digest and local diff do not qualify verification");
Console.WriteLine($"S18 100k-node diff: {watch.Elapsed.TotalMilliseconds:F1} ms; " +
    $"nodes={page.TotalNodeChanges}; artifacts={page.TotalArtifactChanges}; " +
    $"read-only; evidence=NOT RUN");

// Input order, source digest, target and declared identities affect deterministic keys.
var reordered = indexBuilder.Create(Accepted(Graph(100_000, reorder: true)),
    Build("build-001"), ShaText("manifest-1"));
Check(reordered.CacheDigest == indexBefore.CacheDigest,
    "input order doesn't affect canonical index/cache identity");
var differentTarget = indexBuilder.Create(Accepted(Graph(1)),
    Build("build-a") with { TargetName = "fpga" }, ShaText("manifest-a"));
var differentSource = indexBuilder.Create(Accepted(Graph(1)),
    Build("build-a") with { SourceDigest = ShaText("source-v2") }, ShaText("manifest-a"));
Check(differentSource.CacheDigest != differentTarget.CacheDigest,
    "cache keys include target/source pins");
var sourceOne = indexBuilder.Create(Accepted(Graph(1)), Build("build-a", "identity-1"),
    ShaText("manifest-a"));
var sourceTwo = indexBuilder.Create(Accepted(Graph(1)), Build("build-a", "identity-2"),
    ShaText("manifest-a"));
Check(sourceOne.CacheDigest != sourceTwo.CacheDigest,
    "declared source identity invalidates cache");

// Changes in graph edges, title, or unqualified provenance must invalidate the
// structural cache and remain visible even without node/artifact-level changes.
var tiny = Graph(1);
var stable = indexBuilder.Create(Accepted(tiny), Build("build-a"), ShaText("same-manifest"));
var edgeGraph = tiny with
{
    Edges = [new("self", "node:000000", "node:000000", StudioGraphEdgeKind.Data)]
};
var edgeIndex = indexBuilder.Create(Accepted(edgeGraph), Build("build-a"), ShaText("same-manifest"));
var edgesOnly = diffEngine.DiffPage(stable, edgeIndex);
Check(edgesOnly.GraphChanged && edgesOnly.TotalNodeChanges == 0 &&
      edgesOnly.TotalArtifactChanges == 0 && stable.CacheDigest != edgeIndex.CacheDigest,
    "edge-only change invalidates graph digest without inventing a node change");
var titleIndex = indexBuilder.Create(Accepted(tiny with { Title = "new graph title" }),
    Build("build-a"), ShaText("same-manifest"));
Check(diffEngine.DiffPage(stable, titleIndex).GraphChanged &&
      stable.GraphDigest != titleIndex.GraphDigest, "graph metadata invalidates digest");
var propertiesIndex = indexBuilder.Create(Accepted(tiny with
{
    Nodes = [tiny.Nodes[0] with
    {
        Properties = new Dictionary<string, string>(StringComparer.Ordinal)
    }]
}), Build("build-a"), ShaText("same-manifest"));
Check(diffEngine.DiffPage(stable, propertiesIndex).TotalNodeChanges == 1,
    "node property absent vs explicitly empty remains a changed node");
var claimed = indexBuilder.Create(Accepted(tiny with
{
    Provenance = new(null, null, null, null, null, ShaText("unqualified-report"))
}), Build("build-a"), ShaText("same-manifest"));
Check(diffEngine.DiffPage(stable, claimed).GraphChanged &&
      claimed.Trust == StudioDocumentTrust.StructuralOnly &&
      diffEngine.DiffPage(stable, claimed).EvidenceStatus == StudioEvidenceStatus.NotRun,
    "unqualified provenance is indexed as metadata, never as verification");

// v1 source-map 'partial' means missing mappings are allowed. A declared build
// may legitimately contain additional source identities not in a partial map.
var partialMap = new StudioImportedSourceMap(StudioContractVersions.SourceMap,
    "project-s18", "partial",
    [new("node:000000", new("repo", "commit", "src.cs"),
        "asm", "mapped-source", "Primary")]);
var partialIndex = indexBuilder.Create(Accepted(Graph(1), map: partialMap),
    Build("partial", "mapped-source", "unmapped-source"), ShaText("partial-manifest"));
Check(partialIndex.Build.DeclaredSourceIdentities.Count == 2,
    "valid partial map is a subset of declared sources, not forced equal");

// Simulate an identical SHA-256 cache digest on distinct metadata. The test-only
// constructor creates the adversarial value; disk artifact SHA checks remain real.
var forcedDigestCollision = new SnapshotMetadataIndex(sourceTwo.ProjectId,
    sourceTwo.ManifestId, sourceTwo.GraphSnapshotId, sourceTwo.Build,
    sourceTwo.GraphDigest, sourceTwo.Nodes, sourceTwo.Artifacts,
    sourceOne.CacheDigest, sourceTwo.Telemetry);
var colliding = new SnapshotLruCache(10_000);
Check(ReferenceEquals(colliding.Remember(sourceOne), sourceOne), "first digest candidate retained");
Check(ReferenceEquals(colliding.Remember(forcedDigestCollision), forcedDigestCollision),
    "equal digest cannot reuse different source identity");
Check(ReferenceEquals(colliding.Remember(sourceOne), sourceOne), "collision guarded correct hit");
Check(colliding.Telemetry.Hits == 1 && colliding.Telemetry.Misses == 2,
    "simulated digest collision preserves separate entries");
var smallCache = new SnapshotLruCache(sourceOne.EstimatedBytes + 1);
smallCache.Remember(sourceOne);
smallCache.Remember(sourceTwo);
Check(smallCache.Telemetry.Evictions == 1 && smallCache.Telemetry.EntryCount == 1 &&
      smallCache.Telemetry.ResidentBytes <= sourceOne.EstimatedBytes + 1,
    "bounded LRU eviction under a small budget");
smallCache.Invalidate();
Check(smallCache.Telemetry.EntryCount == 0 && smallCache.Telemetry.ResidentBytes == 0,
    "invalidation cannot restore any stale content/proof");
var longNodeId = "node:" + new string('N', 250);
var oversizedMemoryGraph = Graph(1) with
{
    TopModuleId = longNodeId,
    Nodes = [new(longNodeId, "long stable identity", StudioGraphNodeKind.Module)]
};
var longIndex = indexBuilder.Create(Accepted(oversizedMemoryGraph),
    Build("long-node"), ShaText("long-manifest"));
Check(longIndex.EstimatedBytes > stable.EstimatedBytes,
    "cache memory estimate includes long UTF-16 IDs, not a fixed node count only");
var tinyBudgetCache = new SnapshotLruCache(longIndex.EstimatedBytes - 1);
tinyBudgetCache.Remember(longIndex);
Check(tinyBudgetCache.Telemetry.EntryCount == 0 &&
      tinyBudgetCache.Telemetry.ResidentBytes == 0,
    "oversized index must be bypassed rather than violating LRU resident budget");

// Adversarial metadata and limits: fail closed rather than claiming PASS.
var duplicateSession = Accepted(Graph(1));
var duplicateArtifact = duplicateSession.Project.Artifacts[0];
var unrelated = duplicateArtifact with { Id = "orphan" };
var forgedDup = duplicateSession with
{
    Project = duplicateSession.Project with
    {
        Artifacts = [duplicateArtifact, duplicateArtifact]
    },
    Artifacts = [duplicateSession.Artifacts[0], new StudioArtifactInspection(
        unrelated, "/unused/orphan", unrelated.Sha256!, true, unrelated.ByteLength!.Value)]
};
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(forgedDup,
    Build("duplicates"), ShaText("forged-manifest"))),
    "in-memory builder rejects duplicate manifest IDs even if inspection count matches");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(
    Accepted(Graph(1), map: partialMap with { Completeness = "unknown" }),
    Build("bad-map", "mapped-source"), ShaText("manifest"))),
    "unsupported source-map completeness");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(
    Accepted(Graph(1), map: new(StudioContractVersions.SourceMap,
        "project-s18", "partial",
        [new("node:000000", new("", "commit", "src.cs"),
            "asm", "mapped-source", "Primary")])),
    Build("empty-repository", "mapped-source"), ShaText("manifest"))),
    "invalid source-map origin cannot be indexed");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(Accepted(Graph(1)),
    Build("bad") with { SchemaVersion = "cwstudio.snapshot-index/v2" }, ShaText("manifest"))),
    "unknown versioned index schema");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(
    Accepted(Graph(1) with { SchemaVersion = "cwstudio.graph/v2" }),
    Build("bad"), ShaText("manifest"))), "unknown graph schema");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(
    Accepted(Graph(1), map: new(StudioContractVersions.SourceMap, "wrong-project", "partial", [])),
    Build("bad"), ShaText("manifest"))), "stale source-map snapshot ID");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(
    Accepted(Graph(1), map: new(StudioContractVersions.SourceMap, "project-s18", "partial",
        [new("nonexistent-node", new("repo", "commit", "src.cs"),
            "asm", "source-id", "Primary")])),
    Build("bad", "source-id"), ShaText("manifest"))), "stale source-map graph ID");
await RefusesAsync(() => Task.Run(() => indexBuilder.Create(
    Accepted(Graph(1), map: new(StudioContractVersions.SourceMap, "project-s18", "partial",
        [new("node:000000", new("repo", "commit", "src.cs"),
            "asm", "old-source-id", "Primary")])),
    Build("bad", "new-source-id"), ShaText("manifest"))), "stale source identity in sourceMap");
try
{
    diffEngine.DiffPage(indexBefore, indexAfter, pageSize: 4097);
    throw new Exception("oversized page accepted");
}
catch (ArgumentOutOfRangeException) { }
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    try
    {
        diffEngine.DiffPage(indexBefore, indexAfter, cancellationToken: cancel.Token);
        throw new Exception("cancelled diff accepted");
    }
    catch (OperationCanceledException) { }
}

// Real producer-shaped, SHA-pinned filesystem fixture via the existing acceptance loader.
var temp = Path.Combine(Path.GetTempPath(), "cwstudio-s18-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    static async Task<(StudioWorkspaceSession Accepted, string ManifestPath, string ArtifactPath)>
        PublishAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        var hwir = """
            {"schemaVersion":"hwir/v0.1","topModule":"top","modules":[
              {"id":"top","name":"top","ports":[],"nodes":[
                 {"id":"add","opcode":"add_wrap","operands":["a","b"]}
              ],"instances":[]}
            ]}
            """;
        var data = Encoding.UTF8.GetBytes(hwir);
        var folder = Path.Combine(dir, "snapshots", Sha(data));
        Directory.CreateDirectory(folder);
        var artifactPath = Path.Combine(folder, "hwir-preview.json");
        await File.WriteAllBytesAsync(artifactPath, data);
        var a = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr,
            "snapshots/" + Sha(data) + "/hwir-preview.json", Sha(data), data.Length);
        var manifest = new StudioProjectManifest(StudioContractVersions.Project,
            "project-s18", "immutable candidate", [a], "hwir");
        var manifestPath = Path.Combine(dir, "studio.project.json");
        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, StudioJson.Options));
        var accepted = await new StudioWorkspaceLoader().OpenAsync(manifestPath);
        Check(accepted.Success && accepted.Value is not null, "real accepted producer-shape project");
        return (accepted.Value!, manifestPath, artifactPath);
    }

    var published = await PublishAsync(Path.Combine(temp, "valid"));
    // The immediate workspace directory may not be a link while an ancestor is.
    // A linked ancestor must be rejected before reading any artifact bytes.
    var nestedRoot = Path.Combine(temp, "nested-parent");
    var nested = await PublishAsync(Path.Combine(nestedRoot, "leaf"));
    var linkedParent = Path.Combine(temp, "linked-parent");
    if (!OperatingSystem.IsWindows())
    {
        Directory.CreateSymbolicLink(linkedParent, nestedRoot);
        var aliased = nested.Accepted with
        {
            ProjectPath = Path.Combine(linkedParent, "leaf", "studio.project.json")
        };
        try
        {
            await new SnapshotIndexReader().ReadAsync(aliased, Build("ancestor-link"));
            throw new InvalidOperationException("S18 smoke: linked ancestor was accepted");
        }
        catch (InvalidDataException ex)
        {
            Check(ex.Message.Contains("Linked workspace ancestor", StringComparison.Ordinal),
                "ancestor link must be the rejection reason");
        }
    }
    var reader = new SnapshotIndexReader();
    var read = await reader.ReadAsync(published.Accepted, Build("build-verified-bytes-not-proof"));
    Check(read.Nodes.Length == 2 && read.Artifacts.Length == 1 &&
          read.Telemetry.FilesHashed == 1 && read.Telemetry.BytesHashed > 0 &&
          read.EvidenceStatus == StudioEvidenceStatus.NotRun,
        "bounded SHA-checked index read without evidence promotion");
    var originallyPinned = await File.ReadAllBytesAsync(published.ArtifactPath);
    await File.AppendAllTextAsync(published.ArtifactPath, "// changed in place");
    await RefusesAsync(() => reader.ReadAsync(published.Accepted, Build("tampered")),
        "tampered file after acceptance");
    await File.WriteAllBytesAsync(published.ArtifactPath, originallyPinned);
    File.Delete(published.ArtifactPath);
    await RefusesAsync(() => reader.ReadAsync(published.Accepted, Build("missing")),
        "missing artifact after acceptance");
    await File.WriteAllBytesAsync(published.ArtifactPath, originallyPinned);

    var changedRoot = new SnapshotIndexReader(null, async _ =>
    {
        // Metadata pointer changes after the first pinned artifact is hashed.
        await File.AppendAllTextAsync(published.ManifestPath, " ");
    });
    await RefusesAsync(() => changedRoot.ReadAsync(published.Accepted, Build("racing")),
        "root pointer changed mid-read despite identical JSON semantics");

    var malformed = await PublishAsync(Path.Combine(temp, "duplicate-keys"));
    var json = await File.ReadAllTextAsync(malformed.ManifestPath);
    await File.WriteAllTextAsync(malformed.ManifestPath,
        json.Replace("\"projectId\":", "\"projectId\":\"forged\",\"projectId\":",
            StringComparison.Ordinal));
    await RefusesAsync(() => reader.ReadAsync(malformed.Accepted, Build("dup")),
        "duplicate JSON metadata property");
    var unknown = await PublishAsync(Path.Combine(temp, "unknown-schema"));
    var unknownManifest = await File.ReadAllTextAsync(unknown.ManifestPath);
    await File.WriteAllTextAsync(unknown.ManifestPath,
        unknownManifest.Replace("cwstudio.project/v1", "cwstudio.project/v999",
            StringComparison.Ordinal));
    await RefusesAsync(() => reader.ReadAsync(unknown.Accepted, Build("unknown")),
        "unknown manifest schema");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try
    {
        await reader.ReadAsync(unknown.Accepted, Build("cancel"), cancelled.Token);
        throw new Exception("cancelled read accepted");
    }
    catch (OperationCanceledException) { }
}
finally
{
    Directory.Delete(temp, recursive: true);
}
Console.WriteLine("S18 PASS: immutable index/diff, bounded LRU, paging, 100k budget, " +
    "hash collision safety, partial/stale source-map, edge/provenance changes, long IDs, " +
    "duplicate artifact IDs, ancestor links, tamper, missing file, root race, schema, cancellation.");
