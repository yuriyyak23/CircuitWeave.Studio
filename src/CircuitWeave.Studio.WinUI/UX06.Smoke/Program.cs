// SPDX-License-Identifier: GPL-3.0-only
// WinUI-local, platform-neutral negative smoke: run via dotnet run --project .../UX06.Smoke.csproj.
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException("UX06 FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}
const string shaA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string shaB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
const string shaC = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
var source = new StudioSourceLocation("repo", "commit", "src/Block.cs", 7, 3, "M:Demo.Block.Add");
StudioImportedSourceMapping mapping(string node, string digest = shaA) =>
    new(node, source, "Assembly1", digest, "Primary", "hwir:module:" + node);
var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "hwir:top", "node1",
    "UX06 fixture", [
        new StudioGraphNode("node1", "same-name", StudioGraphNodeKind.Operation, Source: source),
        new StudioGraphNode("node2", "same-name", StudioGraphNodeKind.Operation)
    ], []);
var map = new StudioImportedSourceMap(StudioContractVersions.SourceMap, "accepted-project",
    "partial", [mapping("node1")]);
var artifact = new StudioArtifactReference("sm", StudioArtifactKind.SourceMap, "source-map.json", shaC);
// Two HWIR artifacts prove the projection must pin the selected default graph,
 // not merely assume that the only HardwareIr entry is the chosen graph.
var hwir = new StudioArtifactReference("hwir", StudioArtifactKind.HardwareIr, "hwir.json", shaB);
var alternateHwir = new StudioArtifactReference("other-hwir", StudioArtifactKind.HardwareIr,
    "other-hwir.json", shaA);
var manifest = new StudioProjectManifest(StudioContractVersions.Project,
    "accepted-project", "Fixture", [artifact, hwir, alternateHwir], "hwir");
StudioWorkspaceSession Session(StudioImportedSourceMap? m = null, bool pinned = true,
    StudioGraphSnapshot? g = null, string? sourceSha = null) =>
    new("project.json", manifest, g ?? graph,
        [new StudioArtifactInspection(artifact, "source-map.json", sourceSha ?? shaC,
            pinned, 64),
         new StudioArtifactInspection(hwir, "hwir.json", shaB, true, 64),
         new StudioArtifactInspection(alternateHwir, "other-hwir.json", shaA, true, 64)],
        m ?? map, null, null, null, []);

var baseline = TraceabilityProjection.Build(Session());
Check(baseline.ExactCount == 1 && baseline.HwirArtifactSha256 == shaB,
    "selected default HWIR (not alternative artifact) and source-map SHA are pinned");
var unpinnedHwir = Session() with
{
    Artifacts = Session().Artifacts.Where(a => a.Artifact.Id != "hwir").ToArray()
};
Check(TraceabilityProjection.Build(unpinnedHwir).ExactCount == 0,
    "unavailable default HWIR digest cannot produce exact source to HWIR links");
var uppercaseMapReference = Session() with
{
    Artifacts = Session().Artifacts.Select(a => a.Artifact.Id == "sm"
        ? a with { Artifact = a.Artifact with { Sha256 = shaC.ToUpperInvariant() } }
        : a).ToArray()
};
Check(TraceabilityProjection.Build(uppercaseMapReference).ExactCount == 1,
    "hex digest casing permitted only after exact byte-wise hash match");

Check(baseline.Rows.Single(r => r.GraphNodeId == "node2").Status ==
    TraceabilityRelationStatus.Unmapped, "same display name never joins foreign graph ID");
Check(baseline.PartitionCount == 1 && baseline.Completeness == "partial",
    "observed partition count does not imply 100 percent coverage");
var many = TraceabilityProjection.Build(Session(map with { Mappings =
    [mapping("node1"), mapping("node2")] }));
Check(many.ExactCount == 2, "one source identity can correspond to two published graph IDs");
var conflict = TraceabilityProjection.Build(Session(map with { Mappings =
    [mapping("node1", shaA), mapping("node2", shaB)] }));
Check(conflict.ExactCount == 0 &&
    conflict.Rows.All(r => r.Status == TraceabilityRelationStatus.Ambiguous),
    "same source location with incompatible digests is ambiguous; never cross-probe");
var stale = TraceabilityProjection.Build(Session(map with { SnapshotId = "foreign" }));
Check(stale.ExactCount == 0, "foreign project/snapshot identity fail closed");
var mismatch = TraceabilityProjection.Build(Session(sourceSha: shaB));
Check(mismatch.ExactCount == 0, "mismatched source-map artifact SHA fails closed");
var noPin = TraceabilityProjection.Build(Session(pinned: false));
Check(noPin.ExactCount == 0, "missing declared source-map SHA cannot become exact");
var noMap = TraceabilityProjection.Build(Session() with { SourceMap = null });
Check(!noMap.PublishedMapAvailable && noMap.ExactCount == 0 &&
    noMap.Rows.All(r => r.Status == TraceabilityRelationStatus.NotAvailable),
    "missing source-map contract means NotAvailable rather than asserted Unmapped");
var noGraphNode = TraceabilityProjection.Build(Session(g: graph with { Nodes =
    [graph.Nodes[1]] }));
Check(noGraphNode.ExactCount == 0, "missing graph node does not create correspondence");
var graphConflict = TraceabilityProjection.Build(Session(g: graph with { Nodes = [
    graph.Nodes[0] with { Source = source with { RelativePath = "src/other.cs" } },
    graph.Nodes[1] ] }));
Check(graphConflict.Rows.Single(r => r.GraphNodeId == "node1").Status ==
    TraceabilityRelationStatus.Ambiguous, "conflicting graph origin blocks selection");
var badPath = TraceabilityProjection.Build(Session(map with { Mappings =
    [mapping("node1") with { Source = source with { RelativePath = "../secret.cs" } }] }));
Check(badPath.ExactCount == 0, "traversal path is never an exact published origin");
// UI source handoff refuses all unknown captured files by default.
Check(TraceabilitySourceDocument.Resolve(Session(), source, out _) is null,
    "without admitted captured source text no source file can be opened");

// A unique in-memory capture can be opened at its exact published position.
// No disk path is read. The captured digest is producer-reported (unqualified).
var acceptedSource = source with { Symbol = "Demo.Block.Add" };
var acceptedMapping = mapping("node1") with { Source = acceptedSource };
var acceptedGraph = graph with { Nodes =
    [graph.Nodes[0] with { Source = acceptedSource }, graph.Nodes[1]] };
string capturedPath = "capture/src/Block.cs";
string decoded = string.Join("\n", Enumerable.Range(1, 12).Select(n =>
    n == 7 ? "  int Add(int a, int b) => a+b;" : "// captured line " + n));
var capturedSymbol = new StudioSourceInventorySymbol(
    "Demo.Block", "Assembly1", "class", 1,
    Array.Empty<StudioSourceInventoryDeclaration>(),
    Members: [new StudioSourceInventoryMember(
        "M:Demo.Block.Add(System.Int32,System.Int32)", "method", 0,
        [new StudioSourceInventoryMemberLocation(capturedPath, 7, 3)])]);
var inventory = new StudioSourceInventory("project", "Release", shaA,
    [capturedSymbol], SourceCaptureSha256: shaC,
    CapturedSourceFiles: [new StudioCapturedSourceFile(capturedPath, shaB, decoded.Length)]);
var capturedSession = Session(map with { Mappings = [acceptedMapping] }, g: acceptedGraph) with
{
    SourceInventory = inventory,
    CapturedSourceTexts = new Dictionary<string, string> { [capturedPath] = decoded }
};
CodeArtifact? admittedDocument = TraceabilitySourceDocument.Resolve(
    capturedSession, acceptedSource, out string admission);
Check(admittedDocument is { Language: "C#", DecodedText: not null } &&
    CodeDocumentModel.Create(admittedDocument.DecodedText).TryGoToLine("7", out int line) &&
    line == 7 && admission.Contains("UNQUALIFIED", StringComparison.Ordinal),
    "exact captured source line opens as bounded read-only decoded C# view, not evidence");
var foreignSource = acceptedSource with { RelativePath = "src/Foreign.cs" };
Check(TraceabilitySourceDocument.Resolve(capturedSession, foreignSource, out _) is null,
    "foreign relative file cannot open a source document by matching symbol");
var conflictingCapture = capturedSession with
{
    SourceInventory = inventory with { CapturedSourceFiles = [
        new StudioCapturedSourceFile(capturedPath, shaB, decoded.Length),
        new StudioCapturedSourceFile("other/src/Block.cs", shaB, decoded.Length)] }
};
Check(TraceabilitySourceDocument.Resolve(conflictingCapture, acceptedSource, out _) is null,
    "ambiguous case/path-alias captures cannot open source-code viewer");

var diff = TraceabilityProjection.Compare(baseline, many);
Check(diff.Added > 0 && diff.Removed == 0,
    "UI mapping identity diff reports additions without semantic equivalence");
var remanifested = Session() with
{
    Artifacts = Session().Artifacts.Select(a => a.Artifact.Id == "sm"
        ? a with
        {
            ActualSha256 = shaA,
            Artifact = a.Artifact with { Sha256 = shaA }
        } : a).ToArray()
};
var onlyContainerChanged = TraceabilityProjection.Compare(baseline,
    TraceabilityProjection.Build(remanifested));
Check(onlyContainerChanged.Added == 0 && onlyContainerChanged.Removed == 0 &&
    onlyContainerChanged.SourceMapShaChanged,
    "artifact SHA changes stay separate from relation-row identity diff; no implied equivalence");

var nav = WorkbenchNavigation.Initial.ReconcileSnapshot(
    "project|accepted-project", ["node1", "node2"], "node1");
long oldRevision = nav.SnapshotRevision;
var refreshed = nav.ReconcileSnapshot("different-project", ["node2"], "node2");
Check(refreshed.SelectNode("node1", ["node1", "node2"], oldRevision) == refreshed,
    "delayed old-revision cross-probe is rejected");
Check(refreshed.SelectedNodeId == "node2", "new snapshot owns selection");
using (var gate = new WorkbenchLoadGate())
{
    var deliberate = gate.Begin();
    Check(gate.TryBeginAutomatic() is null && gate.IsCurrent(deliberate),
        "watcher may not preempt an in-flight manual snapshot acceptance");
    gate.Complete(deliberate);
    var watcher = gate.TryBeginAutomatic();
    Check(watcher is not null && gate.IsCurrent(watcher),
        "automatic refresh can start when manual load completed");
    var replacingManual = gate.Begin();
    Check(!gate.IsCurrent(watcher!) && gate.IsCurrent(replacingManual),
        "new manual load cancels old watcher ownership");
    gate.Complete(watcher!);
    gate.Complete(replacingManual);
}
Console.WriteLine("UX06 smoke complete. These synthetic assertions do not qualify RTL, physical or formal evidence.");
