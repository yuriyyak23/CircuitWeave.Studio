using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Panels;

int count = 0;
void Check(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException(description);
    count++;
}
StudioGraphNode Node(string id) => new(id, "same visible label", StudioGraphNodeKind.Operation);
StudioGraphSnapshot Graph(IReadOnlyList<StudioGraphNode> nodes, IReadOnlyList<StudioGraphEdge> edges) =>
    new(StudioContractVersions.Graph, "TEST-ONLY/inspector", "top", "Synthetic", nodes, edges);
var a = Node("a");
var b = Node("b");
var edges = Enumerable.Range(0, 100).Select(i =>
    new StudioGraphEdge("repeated-edge-id", i % 2 == 0 ? "a" : "b",
        i % 2 == 0 ? "b" : "a", StudioGraphEdgeKind.Data)).ToArray();
var graph = Graph([a, b], edges);
var facts = ObjectInspectorProjection.Read(graph, "a", false);
Check(ReferenceEquals(facts.Node, a) && !facts.Ambiguous &&
    facts.Edges.Length == ObjectInspectorProjection.VisibleEdgeLimit + 1,
    "exact ID and bounded raw edge observations");
Check(facts.Edges.All(e => e.FromId == "a" || e.ToId == "a") &&
    facts.Edges.Select(e => e.Id).Distinct().Count() == 1,
    "repeated edge IDs remain raw observations, not unique connectivity");
Check(ObjectInspectorProjection.Read(graph, "A", false).Node is null &&
    ObjectInspectorProjection.Read(graph, "same visible label", false).Node is null,
    "case and display labels cannot substitute exact identity");
var duplicate = ObjectInspectorProjection.Read(Graph([a, b, Node("a")], edges), "a", false);
Check(duplicate.Ambiguous && duplicate.Node is null && duplicate.Edges.Length == 0,
    "duplicate ID fails closed");
Check(ObjectInspectorProjection.Read(graph, "a", true).Node is null &&
    ObjectInspectorProjection.Read(graph, "a", true).Edges.Length == 0,
    "stale facts hidden");
Check(ObjectInspectorProjection.Read(graph, " ", false).Node is null &&
    ObjectInspectorProjection.Read(null, "a", false).Node is null,
    "missing identity/publication");
Check(ObjectInspectorProjection.Read(Graph([b], []), "a", false).Node is null,
    "replacement publication with same display label cannot retain old object");
Check(ObjectInspectorProjection.Read(Graph([new StudioGraphNode("bad", "bad",
    (StudioGraphNodeKind)999)], []), "bad", false).Node is null, "unknown kind refused");
using var cancellation = new CancellationTokenSource();
cancellation.Cancel();
try
{
    ObjectInspectorProjection.Read(graph, "a", false, cancellation.Token);
    throw new InvalidOperationException("cancelled projection returned");
}
catch (OperationCanceledException) { count++; }
Console.WriteLine($"Object Inspector synthetic projection: {count} checks passed; native UI NotRun.");
