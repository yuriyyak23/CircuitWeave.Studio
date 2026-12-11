using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Panels;

int checks = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException(description);
    checks++;
}

StudioGraphNode Node(string id, string name = "shared label", string module = "top") =>
    new(id, name, StudioGraphNodeKind.Operation, module);

var empty = ProjectExplorerProjection.Read([], "", 0);
Check(empty.TotalMatches == 0 && empty.PageCount == 0 && empty.Nodes.Count == 0,
    "empty inventory");

List<StudioGraphNode> nodes = Enumerable.Range(0, 10_000)
    .Select(i => Node($"node:{i:D5}")).ToList();
nodes.Add(Node("duplicate", "duplicate marker"));
nodes.Add(Node("unique-tail", new string('L', 900), "other module"));
nodes.Add(Node("duplicate", "hidden duplicate"));
nodes.Add(Node(" ", "invalid marker"));

var first = ProjectExplorerProjection.Read(nodes, "", 0);
Check(first.Nodes.Count == ProjectExplorerProjection.PageSize &&
    first.TotalMatches == 10_001 && first.ExcludedIdentities == 3,
    "bounded first page, full inventory and ambiguity counts");
var second = ProjectExplorerProjection.Read(nodes, "", 1);
Check(first.Nodes.All(n => second.Nodes.All(m => m.Id != n.Id)) &&
    second.Nodes[0].Id == $"node:{ProjectExplorerProjection.PageSize:D5}",
    "stable nonoverlapping pages");
var last = ProjectExplorerProjection.Read(nodes, "", first.PageCount - 1);
Check(last.Nodes.Count == 1 && last.Nodes[0].Id == "unique-tail",
    "last page reaches beyond original forty-node prefix");
var exact = ProjectExplorerProjection.Read(nodes, "node:09999", 0);
Check(exact.TotalMatches == 1 && exact.Nodes[0].Id == "node:09999",
    "search exact ID beyond first page");
var labels = ProjectExplorerProjection.Read(nodes, " SHARED LABEL ", 0);
Check(labels.TotalMatches == 10_000 && labels.Nodes.Count == ProjectExplorerProjection.PageSize,
    "case-insensitive labels preserve separate exact IDs");
Check(ProjectExplorerProjection.Read(nodes, "other MODULE", 0).Nodes.Single().Id == "unique-tail" &&
    ProjectExplorerProjection.Read(nodes, "Operation", 0).TotalMatches == 10_001,
    "published module and kind search");
Check(ProjectExplorerProjection.Read(nodes, "duplicate", 0).TotalMatches == 0 &&
    ProjectExplorerProjection.Read(nodes, "invalid marker", 0).TotalMatches == 0,
    "duplicates and blank IDs never become selectable, even across pages");
Check(ProjectExplorerProjection.Read(nodes, "not present", 0).PageCount == 0 &&
    ProjectExplorerProjection.Read(nodes, "", int.MaxValue).Nodes.Count == 0,
    "no match and oversized page do not substitute a row");
Check(ProjectExplorerProjection.Read(nodes, "", -1).Nodes[0].Id == first.Nodes[0].Id,
    "negative page normalizes to first");
Check(ProjectExplorerProjection.BoundQuery(new string('x', 500)).Length ==
    ProjectExplorerProjection.MaxQueryLength, "bounded input");
Check(ProjectExplorerProjection.Read(nodes, "unique-tail", 0).Nodes.Single().DisplayName.Length == 900,
    "long name never alters exact identity");
var other = ProjectExplorerProjection.Read([Node("project-B:only")], "shared label", 0);
Check(other.Nodes.Single().Id == "project-B:only" &&
    ProjectExplorerProjection.Read([Node("project-B:only")], "node:09999", 0).TotalMatches == 0,
    "same label in replacement inventory cannot resolve prior ID");
var oversized = Enumerable.Repeat(Node("same"),
    ProjectExplorerProjection.MaxIndexedNodes + 1).ToArray();
var refused = ProjectExplorerProjection.Read(oversized, "", 0);
Check(refused.OverBudget && refused.Nodes.Count == 0 && refused.TotalMatches == 0,
    "over-budget inventory refuses whole projection, not a misleading prefix");
using var cancel = new CancellationTokenSource();
cancel.Cancel();
try
{
    ProjectExplorerProjection.Read(nodes, "", 0, cancel.Token);
    throw new InvalidOperationException("cancelled scan produced a page");
}
catch (OperationCanceledException) { checks++; }
string digest = new('a', 64);
var declarations = Enumerable.Range(0, 95).Select(i =>
    new StudioArtifactReference($"artifact:{i:D3}", StudioArtifactKind.SystemVerilog, $"rtl/{i}.sv", digest, 10)).ToList();
var inspections = declarations.Select(a => new StudioArtifactInspection(a, "TEST-ONLY/" + a.RelativePath,
    digest, true, 10)).ToList();
var duplicate = new StudioArtifactReference("duplicate", StudioArtifactKind.Mlir, "a.mlir", digest, 10);
declarations.Add(duplicate);
declarations.Add(duplicate with { RelativePath = "b.mlir" });
var missing = new StudioArtifactReference("missing", StudioArtifactKind.SourceMap, "source.json", digest, 10);
declarations.Add(missing);
inspections.Add(inspections[0]); // duplicate inspection of otherwise unique declaration
var artifactSession = new StudioWorkspaceSession("TEST-ONLY/project.json",
    new StudioProjectManifest(StudioContractVersions.Project, "explorer", "TEST-ONLY", declarations),
    new StudioGraphSnapshot(StudioContractVersions.Graph, "explorer", "top", "TEST-ONLY", [], []),
    inspections, null, null, null, null, []);
var artifactPage = ArtifactExplorerProjection.Read(artifactSession, 1, "", 0);
Check(artifactPage.Rows.Count == ProjectExplorerProjection.PageSize &&
    artifactPage.Matches == 96 && artifactPage.Excluded == 2, "bounded artifact inventory");
Check(artifactPage.Rows[0].Identity is null && artifactPage.Rows[1].Identity is not null,
    "duplicate inspection refused; other exact artifact admitted");
var tail = ArtifactExplorerProjection.Read(artifactSession, 1, "RTL/94.SV", 0);
Check(tail.Rows.Single().Identity?.ArtifactId == "artifact:094", "path search finds exact tail artifact");
Check(ArtifactExplorerProjection.Read(artifactSession, 1, "SourceMap", 0).Rows.Single().Identity is null,
    "declared but uninspected artifact cannot open");
Check(ArtifactExplorerProjection.Read(artifactSession, 1, "duplicate", 0).Matches == 0,
    "duplicate declarations excluded");
Check(ArtifactExplorerProjection.Read(artifactSession, 0, "artifact:094", 0).Rows.Single().Identity is null,
    "unaccepted revision does not admit artifact");
Check(ArtifactExplorerProjection.Read(artifactSession, 1, "", int.MaxValue).Rows.Count == 0,
    "oversized artifact page does not substitute");
try
{
    ArtifactExplorerProjection.Read(artifactSession, 1, "", 0, cancel.Token);
    throw new InvalidOperationException("cancelled inventory delivered");
}
catch (OperationCanceledException) { checks++; }
Console.WriteLine($"Project Explorer synthetic projection: {checks} checks passed; native UI and performance NotRun.");
