// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.GraphNavigation;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Integration.External;
using CircuitWeave.Studio.Integration.External.CrossProbe;
using CircuitWeave.Studio.SnapshotIndex;
using CircuitWeave.Studio.SourceNavigation;
using CircuitWeave.Studio.SourceNavigation.External;

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("EXT08 FAIL: " + description);
    Console.WriteLine("PASS: " + description);
}
static string Sha(string value) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

const string repository = "https://example.invalid/approved/source";
const string commit = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string symbol = "M:Demo.Block.Add(System.Int32,System.Int32)";
const string sourceIdentity = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
const string project = "ext08-project";
var jsonPath = Path.Combine(AppContext.BaseDirectory, "fixtures", "source-map-v1.json");
var jsonBytes = await File.ReadAllBytesAsync(jsonPath);
var map = JsonSerializer.Deserialize<StudioImportedSourceMap>(jsonBytes,
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
    ?? throw new InvalidDataException("Source-map v1 fixture did not decode.");
Check(map.SchemaVersion == StudioContractVersions.SourceMap &&
      map.Mappings.Count == 1 && map.Mappings[0].SourceIdentityDigest == sourceIdentity,
      "real versioned source-map JSON fixture decoded (not proof)");
var graph = new StudioGraphSnapshot(
    StudioContractVersions.Graph, project, "top", "EXT08 fixture",
    [
        new("top", "module", StudioGraphNodeKind.Module),
        new("op", "same-visible-name", StudioGraphNodeKind.Operation, "top",
            Source: new StudioSourceLocation(repository, commit, "src/Block.cs", 3, 1, symbol))
    ], Array.Empty<StudioGraphEdge>());
var navigation = GraphNavigationIndex.Create(graph);
Check(navigation.GetPath("op").SequenceEqual(["top", "op"]),
    "existing graph navigation identifies exact graph node");
var sourceIndex = SourceExplorerIndex.Project(graph, map, project);
Check(sourceIndex.ByGraphNodeId("op") is
      { Status: SourceExplorerStatus.Unqualified, Unique: { } selected } &&
      selected.Origin?.CandidateRtlSignal is null,
      "existing SourceExplorer retains source identity and unqualified RTL hint");

var root = Path.Combine(Path.GetTempPath(), "cw-ext08-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    Directory.CreateDirectory(Path.Combine(root, ".git"));
    await File.WriteAllTextAsync(Path.Combine(root, ".git", "HEAD"), commit + "\n");
    Directory.CreateDirectory(Path.Combine(root, "src"));
    var sourceBytes = "namespace Demo;\nclass Block {}\n// third line with UTF-8 Ω\n";
    var sourcePath = Path.Combine(root, "src", "Block.cs");
    await File.WriteAllTextAsync(sourcePath, sourceBytes, new UTF8Encoding(false));
    var fileDigest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sourcePath)))
        .ToLowerInvariant();
    var checkout = TrustedSourceCheckout.SelectLocalRoot(root, repository);
    var directlyChecked = await checkout.ResolveAsync(sourceIndex, "op", fileDigest);
    Check(directlyChecked is { Status: SourceExplorerStatus.Unqualified, Target: not null } &&
          directlyChecked.Target.Utf8Text == sourceBytes,
          "positive actual local source bytes and independent SHA-256");

    // An accepted-shaped immutable snapshot is independently built; a test fixture
    // is not a security reader or verification authority.
    var artifactDigest = Sha("hwir");
    var artifact = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr,
        "hwir.json", artifactDigest, 4);
    var manifest = new StudioProjectManifest(StudioContractVersions.Project,
        project, "EXT08", [artifact], "hwir");
    var accepted = new StudioWorkspaceSession("manifest.json", manifest, graph,
        [new StudioArtifactInspection(artifact, "hwir.json", artifactDigest, true, 4)],
        map, null, null, null, []);
    var build = new SnapshotBuildIdentity(SnapshotIndexContract.Version, "build-1",
        "generic", "portable", "backend", Sha("source-set"), Sha("bindings"), Sha("toolchain"),
        [sourceIdentity]);
    var builder = new SnapshotIndexBuilder();
    var immutable = builder.Create(accepted, build, Sha("manifest"));
    Check(immutable.EvidenceStatus == StudioEvidenceStatus.NotRun &&
          immutable.Build.DeclaredSourceIdentities.Single() == sourceIdentity,
          "existing immutable snapshot retains declared identity without Verified");

    var file = new AdmittedExternalSourceFile("file-id-1", repository, commit,
        "src/Block.cs", fileDigest);
    ExactExternalSourceReferenceMapper SourceMapper(params AdmittedExternalSourceFile[] bindings) =>
        new(sourceIndex, checkout, immutable.CacheDigest, build.SourceDigest!, bindings);
    var resolver = SourceMapper(file);
    var reference = new ExternalSourceReference(immutable.CacheDigest, build.SourceDigest!,
        "file-id-1", 3, 1, symbol);
    Check(await resolver.ResolveTrustedSourceIdAsync(reference, default) == sourceIdentity,
        "positive external file ID -> exact source identity via trusted checkout");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference with
        { ExternalSymbolId = "M:Demo.Block.Add(System.Int64,System.Int64)" }, default) is null,
        "same visible name but different overload never resolves");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference with { Column = 2 }, default) is null,
        "location column mismatch rejected");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference with
        { SnapshotDigest = Sha("other-snapshot") }, default) is null,
        "stale immutable snapshot rejected");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference with
        { SourceSetDigest = Sha("other-source-set") }, default) is null,
        "stale source-set digest rejected");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference with
        { ExternalFileId = "src/Block.cs" }, default) is null,
        "unadmitted external path cannot become a file ID");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference with
        { ExternalFileId = "foreign" }, default) is null,
        "foreign file ID never links by path or symbol");
    var foreign = SourceMapper(new AdmittedExternalSourceFile("file-id-1", repository, commit, "src/foreign.cs", fileDigest));
    Check(await foreign.ResolveTrustedSourceIdAsync(reference, default) is null,
        "foreign file binding cannot redirect source index");
    var duplicate = SourceMapper(file, file with { FileId = "file-id-2" });
    Check(await duplicate.ResolveTrustedSourceIdAsync(reference, default) is null,
        "duplicate external file alias is ambiguous");
    var caseAlias = SourceMapper(file,
        file with { FileId = "file-id-2", RelativePath = "src/block.cs" });
    Check(await caseAlias.ResolveTrustedSourceIdAsync(reference, default) is null,
        "case-only source file aliases refused portably (Windows file collision)");
    var missingRepositoryDuplicate = SourceMapper(file,
        file with { Repository = null! });
    Check(await missingRepositoryDuplicate.ResolveTrustedSourceIdAsync(reference, default) is null,
        "malformed duplicate file ID cannot leave valid source binding accepted");
    var missingIdDuplicate = SourceMapper(file,
        file with { FileId = "" });
    Check(await missingIdDuplicate.ResolveTrustedSourceIdAsync(reference, default) is null,
        "malformed duplicate file ID cannot hide an aliased source path");
    var duplicateSourceIndex = SourceExplorerIndex.Project(graph with
    {
        Nodes = [.. graph.Nodes, new StudioGraphNode("op2", "same-visible-name",
            StudioGraphNodeKind.Operation, "top")]
    }, map with
    {
        Mappings = [.. map.Mappings, map.Mappings[0] with { GraphNodeId = "op2" }]
    }, project);
    var caseGraph = graph with
    {
        Nodes = [.. graph.Nodes, new StudioGraphNode("op-case", "same-visible-name",
            StudioGraphNodeKind.Operation, "top",
            Source: new StudioSourceLocation(repository, commit, "src/block.cs", 3, 1, symbol))]
    };
    var caseMap = map with
    {
        Mappings = [.. map.Mappings, map.Mappings[0] with
        {
            GraphNodeId = "op-case",
            Source = map.Mappings[0].Source with { RelativePath = "src/block.cs" }
        }]
    };
    var caseIndex = SourceExplorerIndex.Project(caseGraph, caseMap, project);
    Check(caseIndex.ByPathLine("src/Block.cs", 3).Status == SourceExplorerStatus.Unqualified,
        "regression fixture: base index's exact lookup does not fold case aliases");
    var caseIndexResolver = new ExactExternalSourceReferenceMapper(caseIndex, checkout,
        immutable.CacheDigest, build.SourceDigest!, [file]);
    Check(await caseIndexResolver.ResolveTrustedSourceIdAsync(reference, default) is null,
        "mixed-case source-map graph entries may alias on Windows; no cross-probe");
    var collisionResolver = new ExactExternalSourceReferenceMapper(duplicateSourceIndex,
        checkout, immutable.CacheDigest, build.SourceDigest!, [file]);
    Check(await collisionResolver.ResolveTrustedSourceIdAsync(reference, default) is null,
        "duplicate source location cannot pick a graph node");

    var staleFile = new ExactExternalSourceReferenceMapper(sourceIndex, checkout,
        immutable.CacheDigest, build.SourceDigest!,
        [file with { ExpectedFileSha256 = Sha("modified-file") }]);
    Check(await staleFile.ResolveTrustedSourceIdAsync(reference, default) is null,
        "stale source file pin rejected");
    await File.WriteAllTextAsync(Path.Combine(root, ".git", "HEAD"),
        new string('c', 40) + "\n");
    Check(await resolver.ResolveTrustedSourceIdAsync(reference, default) is null,
        "checkout HEAD change rejects mapping");
    await File.WriteAllTextAsync(Path.Combine(root, ".git", "HEAD"), commit + "\n");

    // These typed relations are SYNTHETIC contract fixtures. There is no registered
    // real producer source->Yosys->VCD witness schema on main at this checkpoint.
    var scope = Sha("clock-and-timebase-A");
    var snapshot = immutable.CacheDigest;
    var source = new ExternalSelectionAnchor(snapshot, Convert.ToHexString(
        SHA256.HashData(jsonBytes)).ToLowerInvariant(), CrossProbeKinds.Source,
        sourceIdentity, scope);
    var net = new ExternalSelectionAnchor(snapshot, Sha("test-yosys-bytes"),
        CrossProbeKinds.Net, "top/net:7", scope);
    var signal = new ExternalSelectionAnchor(snapshot, Sha("test-vcd-bytes"),
        CrossProbeKinds.Signal, "top.scope.signal@vcd", scope);
    var witness = new ExternalSelectionAnchor(snapshot, Sha("test-formal-bytes"),
        CrossProbeKinds.Witness, "step:17@property:3", scope);
    var secondSource = source with { SelectionId = "other-source-identity" };
    var secondNet = net with { SelectionId = "top/net:8" };
    var mappingDigest = Sha("explicit-fixture-relations");
    ExternalSelectionRelation Relation(ExternalSelectionAnchor a, ExternalSelectionAnchor b,
        string kind) => new(a, b, mappingDigest, kind);
    var aToB = Relation(source, net, CrossProbeKinds.SourceToNet);
    var bToC = Relation(net, signal, CrossProbeKinds.NetToSignal);
    var witnessToC = Relation(witness, signal, CrossProbeKinds.WitnessToSignal);
    var pins = new[] { source, net, signal, witness, secondSource, secondNet };
    var exact = new ExactExternalSelectionMapper(snapshot, mappingDigest, pins,
        [aToB, bToC, witnessToC]);
    Check((await exact.MapAsync(source, default)).Single() == aToB &&
          (await exact.MapAsync(net, default)).Single() == bToC &&
          (await exact.MapAsync(witness, default)).Single() == witnessToC,
        "explicit source->net, net->signal, formal witness->signal directions only");
    Check((await exact.MapAsync(secondSource, default)).Count == 0 &&
          (await exact.MapAsync(source with { SnapshotDigest = Sha("stale") }, default)).Count == 0 &&
          (await exact.MapAsync(source with { ArtifactDigest = Sha("foreign") }, default)).Count == 0,
        "no inferred name, stale snapshot, or foreign artifact edges");
    var collision = new ExactExternalSelectionMapper(snapshot, mappingDigest, pins,
        [aToB, Relation(secondSource, net, CrossProbeKinds.SourceToNet)]);
    Check((await collision.MapAsync(source, default)).Count == 0 &&
          (await collision.MapAsync(secondSource, default)).Count == 0,
        "duplicate Yosys net target invalidates both origin selections");
    var spoofedKindCollision = new ExactExternalSelectionMapper(snapshot, mappingDigest,
        pins, [aToB, Relation(secondSource, net, "unknown-source-to-net")]);
    Check((await spoofedKindCollision.MapAsync(source, default)).Count == 0,
        "unknown relation kind cannot hide a conflicting source->same-net claim");
    var missingTargetCollision = new ExactExternalSelectionMapper(snapshot, mappingDigest,
        pins, [aToB, new ExternalSelectionRelation(source, null!,
            mappingDigest, CrossProbeKinds.SourceToNet)]);
    Check((await missingTargetCollision.MapAsync(source, default)).Count == 0,
        "null target on same origin cannot be discarded to fabricate uniqueness");
    var missingOriginCollision = new ExactExternalSelectionMapper(snapshot, mappingDigest,
        pins, [aToB, new ExternalSelectionRelation(null!, net,
            mappingDigest, CrossProbeKinds.SourceToNet)]);
    Check((await missingOriginCollision.MapAsync(source, default)).Count == 0,
        "null origin targeting the same net poisons inbound selection");
    var fork = new ExactExternalSelectionMapper(snapshot, mappingDigest, pins,
        [aToB, Relation(source, secondNet, CrossProbeKinds.SourceToNet)]);
    Check((await fork.MapAsync(source, default)).Count == 0,
        "ambiguous source->multiple-net never selects first");
    var differentClock = signal with { SemanticScopeDigest = Sha("clock-B") };
    var wrongClock = new ExactExternalSelectionMapper(snapshot, mappingDigest,
        [net, differentClock], [Relation(net, differentClock, CrossProbeKinds.NetToSignal)]);
    Check((await wrongClock.MapAsync(net, default)).Count == 0,
        "clock/timebase context mismatch refuses signal");
    var badKind = new ExactExternalSelectionMapper(snapshot, mappingDigest, pins,
        [Relation(source, signal, CrossProbeKinds.SourceToNet)]);
    Check((await badKind.MapAsync(source, default)).Count == 0,
        "cross-representation shortcut not permitted");
    var unknownProvenance = new ExactExternalSelectionMapper(snapshot, mappingDigest, pins,
        [aToB with { MappingProvenanceDigest = Sha("wrong-map") }]);
    Check((await unknownProvenance.MapAsync(source, default)).Count == 0,
        "unrecognized producer mapping digest refuses relation");
    var noProducer = new ExactExternalSelectionMapper(snapshot, mappingDigest, pins, []);
    Check((await noProducer.MapAsync(source, default)).Count == 0,
        "no documented producer mapping means no source->waveform cross-probe");
    static bool ThrowsArgument(Action action)
    {
        try { action(); }
        catch (ArgumentException) { return true; }
        return false;
    }
    Check(ThrowsArgument(() => new ExactExternalSelectionMapper(
        snapshot, mappingDigest, [source with { SelectionId = new string('x', 1025) }], [])),
        "oversized selection metadata refused before indexing");
    Check(ThrowsArgument(() => SourceMapper(
        file with { FileId = new string('x', 513) })),
        "oversized external source-file metadata refused before indexing");
    Check(ThrowsArgument(() => new ExactExternalSourceReferenceMapper(sourceIndex,
        checkout, snapshot, build.SourceDigest!,
        new UnderReportedCollection<AdmittedExternalSourceFile>(
            Enumerable.Repeat(file, 100_001)))),
        "lying source collection Count cannot bypass 100k enumeration bound");
    Check(ThrowsArgument(() => new ExactExternalSelectionMapper(snapshot, mappingDigest,
        new UnderReportedCollection<ExternalSelectionAnchor>(
            Enumerable.Repeat(source, 100_001)), [])),
        "lying anchor collection Count cannot bypass 100k enumeration bound");
    Check(ThrowsArgument(() => new ExactExternalSelectionMapper(snapshot, mappingDigest,
        pins, new UnderReportedCollection<ExternalSelectionRelation>(
            Enumerable.Repeat(aToB, 100_001)))),
        "lying relation collection Count cannot bypass 100k enumeration bound");
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    var cancelled = false;
    try { await exact.MapAsync(source, canceled.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "selection cancellation observed");
    cancelled = false;
    try { await resolver.ResolveTrustedSourceIdAsync(reference, canceled.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "source-checkout cancellation observed");
    Console.WriteLine("EXT08 complete: v1 source location qualified only as UNQUALIFIED; " +
        "real source->waveform = NOT RUN / NO PRODUCER MAPPING; no EDA binaries invoked.");
}
finally
{
    Directory.Delete(root, recursive: true);
}

/// <summary>Adversarial IReadOnlyCollection reports a tiny Count but yields >100k items.</summary>
sealed class UnderReportedCollection<T>(IEnumerable<T> values) : IReadOnlyCollection<T>
{
    public int Count => 1;
    public IEnumerator<T> GetEnumerator() => values.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() =>
        GetEnumerator();
}
