using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}
static StudioGraphSnapshot Graph(string snapshot, IReadOnlyList<StudioGraphNode> nodes,
    IReadOnlyList<StudioGraphEdge>? edges = null, string? digest = "digest") =>
    new(StudioContractVersions.Graph, snapshot, "root", "Test only", nodes,
        edges ?? Array.Empty<StudioGraphEdge>(),
        new StudioProvenance(digest, null, null, null, null, null),
        StudioDocumentTrust.StructuralOnly);
static StudioWorkspaceSession Session(StudioGraphSnapshot graph, StudioImportedSourceMap? map) =>
    new("in-memory-fixture", new StudioProjectManifest(StudioContractVersions.Project,
        graph.SnapshotId, "Fixture", Array.Empty<StudioArtifactReference>()),
        graph, Array.Empty<StudioArtifactInspection>(), map, null, null, null,
        Array.Empty<string>());

var location = new StudioSourceLocation("repo", "commit", "src/Type.cs", 11, 3, "Type.Method");
StudioGraphNode[] nodes =
[
    new("root", "CPU", StudioGraphNodeKind.Module),
    new("a", "SameName", StudioGraphNodeKind.Instance, ModuleId: "root"),
    new("b", "SameName", StudioGraphNodeKind.InputPort, ModuleId: "root"),
    new("dup", "Duplicate1", StudioGraphNodeKind.Operation),
    new("dup", "Duplicate2", StudioGraphNodeKind.Operation)
];
StudioGraphEdge[] edges =
[
    new("real", "a", "b", StudioGraphEdgeKind.Data),
    new("dangling", "a", "unknown", StudioGraphEdgeKind.Data)
];
var graph = Graph("project-1", nodes, edges);
var index = Ux03Projection.Build(graph);
Check(index.AddressableCount == 3 && index.AmbiguousNodeIds == 1 && !index.Contains("dup"),
    "duplicate identity is not addressable");
Check(index.Top == "root" && index.Parent("a") == "root" &&
    index.ChildCount("root") == 2 && index.Ancestors("a").SequenceEqual(["root"]),
    "hierarchy uses exact ModuleId, not equal display names");
Check(index.Visible(new HashSet<string>(), "", "All").Count == 1,
    "collapsed tree does not mount descendants");
Check(index.Visible(new HashSet<string>(["root"]), "", "All").Count == 3,
    "expanded tree admits exactly declared descendants");
Check(index.Visible(new HashSet<string>(), "SameName", "All").Count == 2,
    "search reports distinct matching IDs");
Check(index.Visible(new HashSet<string>(), "", "Port").Count == 1,
    "type filter selects explicit enum kind only");
Check(index.StructuralEdges("a").Count == 1,
    "dangling structural edges cannot navigate");
Check(index.Get("dup") is null && index.ExactSource(Session(graph, null), "dup") is null,
    "ambiguous IDs cannot reveal source");
var goodMap = new StudioImportedSourceMap(StudioContractVersions.SourceMap, "project-1", "partial",
    [new StudioImportedSourceMapping("a", location, "asm", "digest", "observed")]);
var session = Session(graph, goodMap) with
{
    SchedulerCallProvenance = new StudioSchedulerCallProvenance(
        "base-commit", "canonical-hwir-digest", Array.Empty<StudioSchedulerCallSource>(),
        CanonicalHwirDigestMatched: true)
};
var accepted = Ux03Projection.Build(session);
Check(accepted.BelongsTo(session) && !accepted.BelongsTo(session with { }),
    "accepted projection is bound to the exact immutable session instance");
Check(accepted.ExactSource(session, "a")?.Source == location,
    "loader-accepted, canonical-matched exact origin is addressable");
Check(index.ExactSource(session, "a") is null,
    "graph-only index has no source mapping authority");
Check(accepted.ExactSource(session, "b") is null &&
    accepted.MappingStatus(session, "b").StartsWith("UNMAPPED", StringComparison.Ordinal),
    "same display name is NOT a source mapping");
var foreignMap = goodMap with
{
    Mappings = [new StudioImportedSourceMapping("a", location, "asm", "foreignDigest", "observed")]
};
Check(accepted.ExactSource(session with { SourceMap = foreignMap }, "a") is null,
    "foreign digest / changed source map session does not cross-probe");
var duplicateMap = goodMap with
{
    Mappings =
    [
        new StudioImportedSourceMapping("a", location, "asm", "digest", "observed"),
        new StudioImportedSourceMapping("a", location, "asm", "digest", "observed")
    ]
};
var ambiguousSession = session with { SourceMap = duplicateMap };
var ambiguousIndex = Ux03Projection.Build(ambiguousSession);
Check(ambiguousIndex.ExactSource(ambiguousSession, "a") is null &&
    ambiguousIndex.MappingStatus(ambiguousSession, "a").StartsWith("AMBIGUOUS"),
    "ambiguous mapping fails closed");
var staleSession = session with { SourceMap = goodMap with { SnapshotId = "old-project" } };
var staleIndex = Ux03Projection.Build(staleSession);
Check(staleIndex.ExactSource(staleSession, "a") is null &&
    staleIndex.MappingStatus(staleSession, "a").StartsWith("STALE"),
    "mismatched source-map snapshot fails closed");
var noCanonical = session with { SchedulerCallProvenance = null };
Check(Ux03Projection.Build(noCanonical).ExactSource(noCanonical, "a") is null,
    "producer-only source map never qualifies as canonical origin");
Check(Ux03Projection.Build(Graph("different-project", nodes)).ExactSource(session, "a") is null,
    "stale graph revision fails closed");
var importedGraph = Graph("hwir:core", [
    new("module:core", "top", StudioGraphNodeKind.Module),
    new("port:core:clk", "clk", StudioGraphNodeKind.InputPort, ModuleId: "core"),
    new("instance:core:child", "child", StudioGraphNodeKind.Instance, ModuleId: "core")
], digest: null);
var importedIndex = Ux03Projection.Build(importedGraph);
Check(importedIndex.Top == "module:core" &&
    importedIndex.ChildCount("module:core") == 2 &&
    importedIndex.Ancestors("instance:core:child").SequenceEqual(["module:core"]),
    "real HWIR importer module: prefix and raw ModuleId form exact tree");
var mismatchedGraphIdentity = Session(importedGraph, new StudioImportedSourceMap(
    StudioContractVersions.SourceMap, "project-1", "partial",
    [new StudioImportedSourceMapping("module:core", location, "asm", "digest", "observed")]))
    with {
        Project = new StudioProjectManifest(StudioContractVersions.Project,
            "project-1", "Accepted project", Array.Empty<StudioArtifactReference>()),
        SchedulerCallProvenance = session.SchedulerCallProvenance
    };
var mismatchedIndex = Ux03Projection.Build(mismatchedGraphIdentity);
Check(mismatchedIndex.ExactSource(mismatchedGraphIdentity, "module:core") is not null,
    "different graph SnapshotId and absent aggregate SourceDigest do not block loader-validated canonical origin");
var nav = WorkbenchNavigation.Initial.ReconcileSnapshot("project-1", ["root", "a", "b"], "root");
long oldRevision = nav.SnapshotRevision;
nav = nav.ReconcileSnapshot("project-2", ["root", "b"], "root");
Check(nav.SelectNode("a", ["a"], oldRevision) == nav,
    "late click cannot reselect old snapshot");
Check(!accepted.BelongsTo(session with { Graph = graph }) &&
    accepted.MappingStatus(session with { }, "a").StartsWith("STALE"),
    "watcher replacement cannot reuse source authority from previous session");
var large = new List<StudioGraphNode> { new("root", "Big", StudioGraphNodeKind.Module) };
for (var i = 0; i < 10000; i++)
    large.Add(new StudioGraphNode("n" + i, "n" + i,
        StudioGraphNodeKind.Register, ModuleId: "root"));
var bigIndex = Ux03Projection.Build(Graph("large", large));
var expanded = bigIndex.Visible(new HashSet<string>(["root"]), "", "All");
Check(expanded.Count == 4096 && bigIndex.ChildCount("root") == 10000,
    "10k children stay bounded to 4096 row descriptors and a virtualized viewport");
Check(Ux03Projection.JsonProperties(new StudioGraphNode("x", "x",
    StudioGraphNodeKind.Unknown, Properties: new Dictionary<string,string> { ["raw"] = new('x', 10000) })).Length < 8300,
    "read-only JSON property preview is bounded");
var truncatedJson = Ux03Projection.JsonProperties(new StudioGraphNode("json", "json",
    StudioGraphNodeKind.Unknown, Properties: new Dictionary<string, string>
    {
        [new string('K', 130) + "A"] = "value A",
        [new string('K', 130) + "B"] = "value B",
        ["large"] = new string('\\', 8000)
    }));
using (var parsed = JsonDocument.Parse(truncatedJson))
{
    Check(parsed.RootElement.GetProperty("Fields").GetArrayLength() == 3 &&
        parsed.RootElement.GetProperty("Truncated").GetBoolean(),
        "bounded JSON stays valid, flags truncation and preserves distinct long-key fields");
}
Console.WriteLine("UX03 pure projection smoke completed; no Windows UI exercised.");
