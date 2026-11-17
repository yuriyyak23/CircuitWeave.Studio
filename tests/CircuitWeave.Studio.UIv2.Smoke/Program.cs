using System.Diagnostics;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Graph;
using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using CircuitWeave.Studio.UIv2.Integrations;

int checks = 0;
void Check(bool ok, string name)
{
    checks++;
    if (!ok) throw new InvalidOperationException("UIv2 smoke failed: " + name);
}
Check(StageCatalog.All.Count == 8, "stage count");
Check(StageCatalog.All.Select(s => s.View).Distinct().Count() == 8, "unique routes");
Check(StageCatalog.All.Select(s => s.Id).SequenceEqual(Enum.GetValues<StageId>()), "stage order");
Check(StageCatalog.All.All(s => s.Tools.Length > 0), "tool labels");
Check(ToolRouteCatalog.All.Any(t => t.Id == "gtkwave"), "viewer route inventory");
var docs = DocumentWorkspace.Initial;
Check(docs.Active == WorkbenchView.Overview, "overview initial");
docs = docs.Open(WorkbenchView.Hwir).Open(WorkbenchView.Rtl);
Check(docs.Tabs.Count == 3 && docs.Active == WorkbenchView.Rtl, "opened documents");
docs = docs.Close(WorkbenchView.Hwir);
Check(docs.Tabs.Count == 2 && docs.Active == WorkbenchView.Rtl, "close another tab");
docs = docs.Close(WorkbenchView.Overview);
Check(docs.Tabs.Contains(WorkbenchView.Overview), "overview permanent");
var next = docs.NewSnapshot();
Check(next.Tabs.Count == 1 && next.Revision == docs.Revision + 1, "revision reset");
foreach (var status in Enum.GetValues<DisplayTrust>())
    Check(!TrustPresentation.GrantsHardwareVerification(status), "no proof: " + status);
Check(!UiSafetyPolicy.CanExecuteExternalTools && !UiSafetyPolicy.CanCompileSources, "no executor");
Check(!UiSafetyPolicy.CanVerifyHardware, "no proof grant");
Check(UiSafetyPolicy.Preview(new string('x', 100), 20).Length > 20, "bounded preview");
Check(new UiLayoutState(ExplorerWidth: 999).Normalize().ExplorerWidth == 480, "layout bounds");
Check(new SelectionIdentity("p", 2, "n").IsCurrent("p", 2, ["n"]), "exact node");
Check(!new SelectionIdentity("p", 2, "n").IsCurrent("p", 3, ["n"]), "old selection");
Check(!new ArtifactDocumentIdentity("p", 2, "a", new string('1',64))
    .IsCurrent("p", 2, "a", new string('2',64)), "wrong artifact digest");
using var gate = new ProjectLoadGate();
var t1 = gate.Begin();
Check(gate.IsCurrent(t1.Epoch, t1.Token), "active load");
var t2 = gate.Begin();
Check(!gate.IsCurrent(t1.Epoch, t1.Token) && gate.IsCurrent(t2.Epoch, t2.Token),
    "superseded load");
gate.Cancel();
Check(!gate.IsCurrent(t2.Epoch, t2.Token), "cancelled load");

//
// S03 test-only structural fixtures: these are NOT compiled hardware,
// producer evidence, or verification success.
//
string shaA = new('a', 64);
string shaB = new('b', 64);
StudioGraphNode top = new("module:top", "top", StudioGraphNodeKind.Module);
StudioGraphNode op = new("op", "Add", StudioGraphNodeKind.Operation, "top", "32");
StudioGraphNode port = new("port", "out", StudioGraphNodeKind.OutputPort, "top", "32");
StudioGraphSnapshot Graph(IEnumerable<StudioGraphNode> nodes,
    IEnumerable<StudioGraphEdge>? edges = null, string topId = "module:top",
    string schema = StudioContractVersions.Graph) =>
    new(schema, "test-only:s03", topId, "TEST-ONLY graph",
        nodes.ToArray(), edges?.ToArray() ?? [],
        Trust: StudioDocumentTrust.StructuralOnly);

StudioWorkspaceSession Session(StudioGraphSnapshot graph,
    string actualSha, long actualSize = 128L,
    string? declaredSha = null, long? declaredSize = null)
{
    var artifact = new StudioArtifactReference("hw-1", StudioArtifactKind.HardwareIr,
        "test-only.hwir.json", declaredSha ?? shaA, declaredSize ?? 128L);
    var manifest = new StudioProjectManifest(StudioContractVersions.Project,
        "test-only-project", "TEST ONLY / no hardware proof", [artifact], "hw-1");
    return new StudioWorkspaceSession("TEST-ONLY/studio.project.json", manifest, graph,
        [new StudioArtifactInspection(artifact, "TEST-ONLY/test-only.hwir.json",
            actualSha, true, actualSize)], null, null, null, null, []);
}

var basic = Graph([top, op, port],
    [new("edge:real", "op", "port", StudioGraphEdgeKind.Drives)]);
var accepted = Session(basic, shaA);
var (captured, description) = HwirGraphCapture.Inspect(accepted, 7);
Check(captured is not null && description.Contains("StructuralOnly"), "S03 exact accepted graph identity");
Check(captured!.IsCurrent(accepted, 7), "S03 current artifact/revision");
Check(!captured.IsCurrent(accepted, 8), "S03 old revision rejected");
Check(!captured.IsCurrent(Session(basic with { SnapshotId = "other" }, shaA), 7),
    "S03 changed graph reference rejected");
Check(HwirGraphCapture.Inspect(null, 7).Capture is null, "S03 NoProject");
Check(HwirGraphCapture.Inspect(Session(basic, shaB), 7).Capture is null,
    "S03 wrong declared SHA");
Check(HwirGraphCapture.Inspect(Session(basic, shaA, actualSize: 129), 7).Capture is null,
    "S03 wrong declared size");
Check(HwirGraphCapture.Inspect(basicSessionWithoutArtifacts(), 7).Capture is null,
    "S03 NoArtifact");
Check(HwirGraphCapture.Inspect(Session(basic with { TopModuleId = "missing" }, shaA), 7)
    .Capture is null, "S03 missing TopModule");
Check(HwirGraphCapture.Inspect(Session(basic with { SchemaVersion = "unknown/v9" }, shaA), 7)
    .Capture is null, "S03 unsupported graph schema");

StudioWorkspaceSession basicSessionWithoutArtifacts() =>
    accepted with { Artifacts = Array.Empty<StudioArtifactInspection>() };

StudioGraphNode duplicate = new("op", "same ID", StudioGraphNodeKind.Register, "top");
var ambiguous = Graph([top, op, duplicate, port],
    [new("good", "module:top", "port", StudioGraphEdgeKind.Data),
     new("ambiguous", "op", "port", StudioGraphEdgeKind.Data),
     new("dangling", "unknown", "port", StudioGraphEdgeKind.Data),
     new("duplicate", "port", "module:top", StudioGraphEdgeKind.Clock),
     new("duplicate", "port", "module:top", StudioGraphEdgeKind.Clock)]);
var idx = HwirGraphProjection.Index.Create(ambiguous);
Check(idx.Find("op") is null && idx.IssueCount == 4,
    "S03 duplicate node / edge and dangling edge quarantined");
var visible = idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
    new HashSet<string>(), 1, false, false);
Check(visible.Edges.Count == 1 && visible.Edges[0].Edge.Id == "good",
    "S03 no phantom wires");
Check(idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
    new HashSet<string>(), 1, false, false,
    edgeKindFilter: StudioGraphEdgeKind.Reset).Edges.Count == 0,
    "S03 filter is published edge-kind only");
Check(idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
    new HashSet<string>(), 1, false, false,
    nodeFilter: n => n.Kind is StudioGraphNodeKind.InputPort or StudioGraphNodeKind.OutputPort)
    .Nodes.All(n => n.Node.Kind == StudioGraphNodeKind.OutputPort),
    "S03 ports filter is explicit enum kind");

var instance = new StudioGraphNode("inst", "unresolved child",
    StudioGraphNodeKind.Instance, "top", Properties: new Dictionary<string, string>
    { ["targetModule"] = "unknown", ["targetStatus"] = "unresolved" });
var unresolved = Graph([top, instance]);
Check(HwirGraphProjection.Index.Create(unresolved).Project(null, null,
    HwirGraphProjection.GroupBy.Module, new HashSet<string>(), 1, false, false)
    .Edges.Count == 0, "S03 unresolved instance does not invent an edge");
try
{
    HwirGraphProjection.Index.Create(Graph([top,
        new("bad", "bad", (StudioGraphNodeKind)999, "top")]));
    Check(false, "S03 reject unknown numeric kind");
}
catch (ArgumentException) { Check(true, "S03 reject unknown numeric kind"); }

using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    try { HwirGraphProjection.Index.Create(basic, cancelled.Token);
        Check(false, "S03 cancelled index"); }
    catch (OperationCanceledException) { Check(true, "S03 cancelled index"); }
    try { idx.Project(null, null, HwirGraphProjection.GroupBy.Module,
        new HashSet<string>(), 1, false, false, cancellationToken: cancelled.Token);
        Check(false, "S03 cancelled projection"); }
    catch (OperationCanceledException) { Check(true, "S03 cancelled projection"); }
}

// 10k-node benchmark runs ONLY when the smoke executable is actually executed.
// No p95 host measurement is asserted by adding this source to a PR.
var scaleNodes = new List<StudioGraphNode> { top };
for (int i = 0; i < 10_000; i++)
    scaleNodes.Add(new StudioGraphNode("n" + i.ToString("D5"), "op" + i,
        StudioGraphNodeKind.Operation, "top", "32"));
var scaleEdges = new List<StudioGraphEdge>();
for (int i = 0; i < 9_999; i++)
    scaleEdges.Add(new StudioGraphEdge("e" + i, "n" + i.ToString("D5"),
        "n" + (i + 1).ToString("D5"), StudioGraphEdgeKind.Data));
var scaleGraph = Graph(scaleNodes, scaleEdges);
long beforeBytes = GC.GetTotalMemory(forceFullCollection: true);
var times = new List<double>();
HwirGraphProjection.Index? largeIndex = null;
for (int iteration = 0; iteration < 8; iteration++)
{
    var watch = Stopwatch.StartNew();
    largeIndex = HwirGraphProjection.Index.Create(scaleGraph);
    var sample = largeIndex.Project("n00001", null,
        HwirGraphProjection.GroupBy.Module, new HashSet<string>(), 2, true, false);
    watch.Stop();
    times.Add(watch.Elapsed.TotalMilliseconds);
    Check(sample.Nodes.Count <= HwirGraphProjection.MaxVisibleNodes &&
          sample.Edges.Count <= HwirGraphProjection.MaxVisibleEdges,
        "S03 10k bounded native rendering slice");
}
long afterBytes = GC.GetTotalMemory(forceFullCollection: true);
Check(largeIndex!.UniqueNodeCount == 10_001 &&
      largeIndex.ValidEdgeCount == 9_999, "S03 10k exact indexed identities");
var ordered = times.OrderBy(x => x).ToArray();
double p95 = ordered[(int)Math.Ceiling(ordered.Length * 0.95) - 1];
Console.WriteLine($"S03 TEST-ONLY 10k index + 2-hop projection p95={p95:F2} ms " +
    $"({ordered.Length} runs); retained memory delta={afterBytes - beforeBytes} bytes. " +
    "Record actual host and GUI results separately.");

Console.WriteLine("UIv2 pure contract smoke: " + checks + " checks passed (no Windows GUI tested).");
