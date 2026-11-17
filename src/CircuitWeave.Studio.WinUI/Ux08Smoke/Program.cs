using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.WinUI.Components;

// No files, tools, Reactors or synthetic CPU state are created by this semantic test.
static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("UX08 regression: " + name);
}

StudioGraphSnapshot Graph(string id) => new(
    StudioContractVersions.Graph, id, "top", "accepted structure",
    [
        new("top", "Core", StudioGraphNodeKind.Module),
        new("inst", "Actual instance", StudioGraphNodeKind.Instance),
        new("ram", "Observed memory node", StudioGraphNodeKind.Memory)
    ],
    [new("edge-1", "top", "inst", StudioGraphEdgeKind.Instantiates)],
    Trust: StudioDocumentTrust.StructuralOnly);

StudioRetireTraceDocument Trace(params StudioRetireEvent[] events) =>
    new(StudioCandidateRetireTraceReader.Schema, "golden",
        "candidateUnqualified", null, events);

StudioRetireEvent Event(long sequence, long? cycle = null,
    int context = 0, string pc = "0x10", string slot = "") =>
    new(sequence, cycle, context, pc, "0x13", slot, "", "", "");

StudioWorkspaceSession Session(string projectId, string snapshotId,
    params StudioRetireTraceDocument[] documents) =>
    new("/no-files-are-opened/studio.project.json",
        new(StudioContractVersions.Project, projectId, "candidate", []),
        Graph(snapshotId), [], null, null, null, null, [],
        RetireTraces: documents);

var a = Ux08Projection.Build(Session("project-a", "snapshot-a",
    Trace(Event(1), Event(2, 7, 1, "0x20", "issue"))), 3);
Check(a.Rows.Count == 2, "loaded two observed retire rows");
Check(a.IncompleteCount == 1, "unknown cycle is not filled in");
Check(a.Rows[0].Cycle is null, "missing cycle preserved");
Check(a.Rows[0].ContextId == 0 && a.Rows[1].ContextId == 1,
    "observed contexts not synthesized");
Check(a.ObservedContexts.Count == 2, "only encountered SMT contexts counted");
Check(a.Blocks.Single(b => b.NodeId == "inst").ParentId == "top",
    "only explicit Instantiates relation becomes parent");
Check(a.Blocks.Single(b => b.NodeId == "ram").ParentId is null,
    "no name-based hierarchy or CPU function inferred");
Check(a.Rows[0].Key != a.Rows[1].Key, "event identity includes original row");

var b = Ux08Projection.Build(Session("project-b", "snapshot-b", Trace(Event(1))), 3);
Check(a.Rows[0].Key != b.Rows[0].Key, "same PC/sequence across projects never merged");
var refreshed = Ux08Projection.Build(Session("project-a", "snapshot-a",
    Trace(Event(1))), 4);
Check(a.Rows[0].Key != refreshed.Rows[0].Key, "new accepted revision invalidates keys");

var exactPc = Ux08Projection.Query(a, "0x20", null, null, false, 0);
Check(exactPc.Matches == 1 && exactPc.Rows.Single().Sequence == 2,
    "PC filters only accepted events");
var incomplete = Ux08Projection.Query(a, null, null, null, true, 0);
Check(incomplete.Matches == 1 && incomplete.Rows.Single().Cycle is null,
    "incomplete rows are accessible, not dropped");
var byContext = Ux08Projection.Query(a, null, null, 1, false, 0);
Check(byContext.Matches == 1 && byContext.Rows.Single().ContextId == 1,
    "context filter uses published field");
var reorderedView = Ux08Projection.Query(a, null, null, null, false, 2);
Check(reorderedView.Rows[0].Sequence == 2 && a.Rows[0].Sequence == 1,
    "view sorting never rewrites source observation order");

var invalid = Ux08Projection.Build(Session("project-a", "snapshot-a",
    Trace(Event(1, pc: "0x0010"))), 5);
Check(invalid.Rows.Count == 0 && invalid.RejectedTraceCount == 1,
    "noncanonical PC fails closed");
var reordered = Ux08Projection.Build(Session("project-a", "snapshot-a",
    Trace(Event(2), Event(1))), 5);
Check(reordered.Rows.Count == 0 && reordered.RejectedTraceCount == 1,
    "reordered JSONL sequence fails closed");
var invalidContext = Ux08Projection.Build(Session("project-a", "snapshot-a",
    Trace(Event(1, context: 1024))), 5);
Check(invalidContext.Rows.Count == 0 && invalidContext.RejectedTraceCount == 1,
    "out of domain context fails closed");
var falseClaim = Ux08Projection.Build(Session("project-a", "snapshot-a",
    new(StudioCandidateRetireTraceReader.Schema, "golden", "verified", null,
        [Event(1)])), 5);
Check(falseClaim.Rows.Count == 0 && falseClaim.RejectedTraceCount == 1,
    "claimed verified candidate disposition rejected");

var empty = Ux08Projection.Build(Session("project-a", "empty"), 5);
Check(empty.Rows.Count == 0 && empty.ObservedContexts.Count == 0,
    "empty trace does not fabricate clocks, contexts or register state");

// Regression: missing cycle after the first 500 events must remain discoverable
// in the separate incomplete view, without zero-filled time or invented slots.
var lateIncomplete = Enumerable.Range(0, 611).Select(i =>
    Event(i + 1, i == 610 ? null : i, 0, "0x10", "issued")).ToArray();
var late = Ux08Projection.Build(Session("project-a", "late", Trace(lateIncomplete)), 6);
Check(late.IncompleteCount == 1 && late.IncompletePreview.Count == 1 &&
    late.IncompletePreview[0].OriginalIndex == 610 &&
    late.IncompletePreview[0].Cycle is null,
    "late incomplete event remains visible after initial 500-row preview");

var golden = Trace(Event(1, 10, slot: "retired"));
var rtl = new StudioRetireTraceDocument(StudioCandidateRetireTraceReader.Schema,
    "rtl", "candidateUnqualified", null, [Event(1, 20, slot: "retired")]);
var twoDocuments = Ux08Projection.Build(Session("project-a", "two", golden, rtl), 7);
var allSources = Ux08Projection.Query(twoDocuments, null, null, null, false, 0);
Check(Ux08Projection.Timeline(allSources, null).Count == 0 &&
    Ux08Projection.Timeline(allSources, "golden · document 1").Count == 0,
    "multi-source result never becomes a combined timeline");
var onlyGolden = Ux08Projection.Query(twoDocuments, null, "golden · document 1", null, false, 0);
Check(Ux08Projection.Timeline(onlyGolden, "golden · document 1").Single().Cycle == 10 &&
    Ux08Projection.Timeline(onlyGolden, "rtl · document 2").Count == 0,
    "timeline only uses explicit selected document local cycles");

var duplicateGraph = Graph("duplicate") with
{
    Nodes = [.. Graph("duplicate").Nodes, new StudioGraphNode("top", "forged duplicate", StudioGraphNodeKind.Module)]
};
var ambiguous = Ux08Projection.Build(
    Session("project-a", "duplicate", Trace(Event(1))) with { Graph = duplicateGraph }, 8);
Check(!ambiguous.Blocks.Any(block => block.NodeId == "top") &&
    ambiguous.Blocks.Single(block => block.NodeId == "inst").ParentId is null,
    "ambiguous duplicate graph IDs cannot create exact parent mapping");
var oversizedText = Ux08Projection.Build(Session("project-a", "oversize",
    Trace(Event(1) with { RegisterWrite = new string('x', 4097) })), 9);
Check(oversizedText.Rows.Count == 0 && oversizedText.RejectedTraceCount == 1,
    "out-of-contract payload is not accepted into UI view");

Console.WriteLine("UX08 projection smoke PASS: identity, hierarchy, negative schema, " +
    "missing time, filtering, ordering, per-document timelines, late unknowns and no fabricated SMT state.");
