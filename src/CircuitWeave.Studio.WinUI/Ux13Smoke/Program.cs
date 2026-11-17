using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;

// Pure, OS-independent UI-projection smoke. Synthetic metadata, no EDA/Windows UI.
static void Check(bool pass, string name)
{
    if (!pass) throw new InvalidOperationException("UX13 FAIL: " + name);
    Console.WriteLine("PASS " + name);
}

const string shaA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string shaB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
const string shaC = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
var origin = new StudioSourceLocation("repo", "commit", "src/Block.cs", 7, 3, "M:Block.Add");
var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "graph-id", "n0", "Fixture",
    [
        new StudioGraphNode("n0", "Block", StudioGraphNodeKind.Module, Source: origin),
        new StudioGraphNode("n1", "Other", StudioGraphNodeKind.Module)
    ], []);
var mapping = new StudioImportedSourceMapping("n0", origin, "Asm", shaA, "Primary");
var map = new StudioImportedSourceMap(StudioContractVersions.SourceMap,
    "project-1", "partial", [mapping]);
var sourceArtifact = new StudioArtifactReference(
    "sm", StudioArtifactKind.SourceMap, "source-map.json", shaC);
var project = new StudioProjectManifest(StudioContractVersions.Project,
    "project-1", "Fixture only", [sourceArtifact]);
StudioWorkspaceSession Session(StudioGraphSnapshot? g = null,
    StudioImportedSourceMap? m = null, bool pinned = true, string actualDigest = shaC) =>
    new("synthetic-project.json", project, g ?? graph,
        [new StudioArtifactInspection(sourceArtifact, "source-map.json",
            actualDigest, pinned, 128)], m ?? map,
        null, null, null, []);

Ux13Projection Build(StudioWorkspaceSession session, string tab = "Source Map",
    int partition = 0, long revision = 7) =>
    Ux13Projection.Build(revision, tab, partition, session.Graph, session, CancellationToken.None);

var good = Build(Session());
Check(good.RelationDigest == shaC, "source-map relation identity requires inspected artifact SHA");
Check(good.Rows.Count(r => r.ExactGraphNodeId == "n0") == 1,
    "one pinned unique typed relation permits selecting an existing graph ID");
Check(good.Rows.Single(r => r.ExactGraphNodeId == "n0").Detail.Contains("NOT VERIFIED"),
    "valid structural relation is never promoted to verification");
Check(Build(Session(pinned: false)).Rows.All(r => r.ExactGraphNodeId is null),
    "missing declared digest fails closed");
Check(Build(Session(actualDigest: shaB)).Rows.All(r => r.ExactGraphNodeId is null),
    "foreign source-map digest fails closed");
Check(Build(Session(m: map with { SnapshotId = "foreign-project" }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "stale project identity fails closed");
Check(Build(Session(m: map with { Mappings = [mapping, mapping] }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "duplicate mapping is ambiguous and cannot select");
Check(Build(Session(g: graph with { Nodes = [
    graph.Nodes[0], graph.Nodes[0], graph.Nodes[1] ] }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "duplicate graph identity is ambiguous and cannot cross-probe");
Check(Build(Session(g: graph with { Nodes = [
    graph.Nodes[0] with { Source = origin with { RelativePath = "src/other.cs" } },
    graph.Nodes[1] ] }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "mismatched graph source cannot become exact relation");
Check(Build(Session(m: map with { Mappings = [
    mapping with { Source = origin with { RelativePath = "../secret.cs" } }] }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "unsafe relative path blocks exact navigation");
Check(Build(Session(m: map with { Mappings = [
    mapping with { Source = null! }] }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "missing source origin remains explicit ambiguous/unmapped, no crash or cross-probe");
Check(Build(Session(m: map with { Mappings = [
    mapping with { SourceIdentityDigest = shaB },
    mapping with { GraphNodeId = "n1" }] }))
    .Rows.All(r => r.ExactGraphNodeId is null),
    "contradictory source identity digest cannot become exact");
Check(Build(Session() with { SourceMap = null }).Rows.All(r => r.ExactGraphNodeId is null),
    "no map cannot imply mapping or verification");

var duplicateNodes = graph with
{
    Nodes = [
        new StudioGraphNode("dup", "Ambiguous A", StudioGraphNodeKind.Module),
        new StudioGraphNode("dup", "Ambiguous B", StudioGraphNodeKind.Module),
        new StudioGraphNode("unique", "Unique", StudioGraphNodeKind.Module)
    ]
};
var nodeProjection = Build(Session(g: duplicateNodes), "Architecture");
Check(nodeProjection.Rows.Count == 3 && nodeProjection.Rows.Select(r => r.Key).Distinct().Count() == 3,
    "duplicate graph IDs still render with distinct stable presentation keys");
Check(nodeProjection.Rows.Count(r => r.ExactGraphNodeId is null) == 2 &&
    nodeProjection.Rows.Single(r => r.ExactGraphNodeId == "unique").Title == "Unique",
    "duplicate graph IDs cannot be selected");

foreach (int count in new[] { 10, 100, 884, 10_000, 10_050 })
{
    var nodes = Enumerable.Range(0, count)
        .Select(i => new StudioGraphNode("node-" + i, "Node " + i, StudioGraphNodeKind.Operation))
        .ToArray();
    var session = Session(g: graph with { Nodes = nodes });
    var result = Build(session, "Architecture", partition: 1);
    Check(result.Total == count && result.Rows.Count == Math.Min(count, Ux13Projection.MaxRows) &&
        result.Truncated == (count > Ux13Projection.MaxRows), "bounded projection " + count);
    var match = Ux13Projection.Filter(result, "Node 884", false, CancellationToken.None);
    if (count > 884) Check(match.Count > 0, "search synthetic admitted index " + count);
}
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    var cancelled = false;
    try { Ux13Projection.Filter(good, "", false, cancel.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "cancelled local filtering exits without publishing");
}
using (var gate = new Ux13RevisionGate())
{
    var old = gate.Begin(1);
    var current = gate.Begin(2);
    Check(old.Token.IsCancellationRequested && !gate.IsCurrent(old) && gate.IsCurrent(current),
        "stale asynchronous result cannot overtake new snapshot");
}
var prefs = new Ux13ViewStateStore();
prefs.Read(1, "Source Map");
prefs.Save(new(1, "Source Map", "match", true, 0, 884, "relation:884"));
Check(prefs.Read(1, "Source Map").FirstVisibleIndex == 884, "stored scroll per tab");
Check(prefs.Read(2, "Source Map").Filter == "" &&
    prefs.Read(2, "Source Map").FocusedKey is null,
    "new snapshot clears old filter/focus");
prefs.Save(new(2, "Source Map", "source", false, 0, 5, "relation:5", 125.5));
prefs.Read(2, "Architecture");
prefs.Save(new(2, "Architecture", "architecture", true, 1, 22, "node:22", 402.25));
Check(prefs.Read(2, "Source Map").Filter == "source" &&
    prefs.Read(2, "Source Map").ScrollOffset == 125.5 &&
    prefs.Read(2, "Architecture").Filter == "architecture" &&
    prefs.Read(2, "Architecture").FirstVisibleIndex == 22,
    "same-revision tabs preserve independent filters and pixel scroll offsets");
prefs.Save(new(2, "Architecture", "architecture", true, 1, 22, "node:22", double.NaN));
Check(prefs.Read(2, "Architecture").ScrollOffset == 0,
    "invalid UI scroll preference is safely rejected");
Console.WriteLine("UX13 pure smoke complete (not native WinUI/recycling/input-latency benchmark).");
