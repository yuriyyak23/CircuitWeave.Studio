using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.SourceNavigation;

static void Check(bool yes, string name)
{
    if (!yes) throw new InvalidOperationException("S04 smoke failure: " + name);
}

const string repo = "https://example.invalid/trusted/Golden";
const string project = "demo-project";
var commit = new string('a', 40);
const string path = "Код/АЛУ.cs";
const string word32 = "M:Golden.ScalarAluOps.AddWord(System.UInt32,System.UInt32)";
const string word64 = "M:Golden.ScalarAluOps.AddWord(System.UInt64,System.UInt64)";
var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "hwir:top", "top", "Demo",
    [
        new("op32", "AddWord", StudioGraphNodeKind.Operation),
        new("op64", "AddWord", StudioGraphNodeKind.Operation),
        new("unmapped", "Unmapped", StudioGraphNodeKind.Register)
    ], []);
StudioImportedSourceMapping Origin(string id, int line, string symbol, string relativePath = path) =>
    new(id, new(repo, commit, relativePath, line, 4, symbol),
        "Golden", "candidate-digest-not-a-source-file-hash", "Primary", id, "candidate_signal");
var map = new StudioImportedSourceMap(StudioContractVersions.SourceMap, project, "partial",
    [Origin("op32", 12, word32), Origin("op64", 28, word64)]);
var index = SourceExplorerIndex.Project(graph, map, project);
Check(index.Nodes.Count == 3 && index.SourceMapPartial, "read-only projection retains absent graph node");
Check(index.BySymbolId(word32) is { Status: SourceExplorerStatus.Unqualified, Unique: not null } &&
      index.BySymbolId(word64) is { Status: SourceExplorerStatus.Unqualified, Unique: not null },
    "overloaded AddWord identity is exact, but UNQUALIFIED");
Check(index.BySymbolId("Golden.ScalarAluOps.AddWord").Status == SourceExplorerStatus.Absent,
    "visible method name cannot select overloaded symbol");
Check(index.ByGraphNodeId("unmapped").Status == SourceExplorerStatus.Absent,
    "graph node without map remains absent");
Check(index.ByPathLine(path, 12).Unique?.Origin?.Commit == commit &&
      index.ByPathLine(path, 28).Unique?.Origin?.SymbolId == word64,
    "unicode path/line and source commit index");
Check(index.ByPathLine("Код\\АЛУ.cs", 12).Status == SourceExplorerStatus.Unqualified,
    "slash/backslash path aliases share the same index key");
var aliasedLocations = SourceExplorerIndex.Project(graph,
    map with { Mappings = [
        Origin("op32", 12, word32),
        Origin("op64", 12, word32, "Код\\АЛУ.cs")
    ] }, project);
Check(aliasedLocations.ByPathLine(path, 12).Status == SourceExplorerStatus.Ambiguous &&
      aliasedLocations.ByGraphNodeId("op32").Status == SourceExplorerStatus.Ambiguous,
    "path separator aliases cannot bypass duplicate source identity checks");
Check(index.ByGraphNodeId("op32").Unique?.Origin?.CandidateRtlSignal == "candidate_signal",
    "candidate signal stays data-only");
var page = index.Search(new(RelativePath: path, PageSize: 1));
Check(page.Total == 2 && page.Items.Count == 1 &&
      page.Items[0].Origin?.Line == 12, "stable ordered paging page 1");
var nextPage = index.Search(new(RelativePath: path, Offset: 1, PageSize: 1));
Check(nextPage.Total == 2 && nextPage.Items.Single().Origin?.Line == 28,
    "stable ordered paging page 2");
Check(index.Search(new(SearchText: "addword")).Total == 2 &&
      index.Search(new(SymbolId: word32)).Total == 1 &&
      index.Search(new(GraphNodeId: "op64")).Total == 1,
    "search by text, exact symbol and graph node");
Check(index.Search(new(Sort: SourceExplorerSort.SymbolId, Descending: true)).Total == 3,
    "selectable sort and descending order");
Check(SourceExplorerIndex.Project(graph, null, project).Nodes.All(n =>
    n.Status == SourceExplorerStatus.Absent), "empty map does not invent origins");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [] }, project).Nodes.All(n =>
    n.Status == SourceExplorerStatus.Absent), "explicit empty map");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("not-a-hwir-node", 12, word32)] }, project)
    .ByGraphNodeId("not-a-hwir-node").Status == SourceExplorerStatus.Absent,
    "unmatched producer HWIR node never auto-links by display name");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, word32), Origin("op32", 12, word32)] }, project)
    .ByGraphNodeId("op32").Status == SourceExplorerStatus.Ambiguous,
    "duplicate node and source mapping refused");
Check(SourceExplorerIndex.Project(graph with
    { Nodes = [graph.Nodes[0], graph.Nodes[0]] },
    map with { Mappings = [Origin("op32", 12, word32)] }, project)
    .ByGraphNodeId("op32").Status == SourceExplorerStatus.Ambiguous,
    "duplicate graph IDs refused");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, word32), Origin("op64", 12, word32)] }, project)
    .ByPathLine(path, 12).Status == SourceExplorerStatus.Ambiguous,
    "multiple candidates at same path/line never arbitrarily selected");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, "Alu.AddWord"), Origin("op64", 28, "Alu.AddWord")] },
    project).ByGraphNodeId("op32").Status == SourceExplorerStatus.Ambiguous,
    "overloaded display-only AddWord remains ambiguous");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, word32, "../secret.cs")] }, project)
    .ByGraphNodeId("op32").Status == SourceExplorerStatus.Blocked,
    "path traversal blocked before any file open");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, word32, "https://bad.invalid/a.cs")] }, project)
    .ByGraphNodeId("op32").Status == SourceExplorerStatus.Blocked,
    "source URI forbidden as local path");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, "Alu.AddWord")] }, project)
    .ByGraphNodeId("op32").Status == SourceExplorerStatus.Partial,
    "missing overload ID is partial, not authority");
Check(SourceExplorerIndex.Project(graph,
    map with { Mappings = [
        Origin("op32", 12, word32) with
        { Source = new(repo, commit, path, 12, null, word32) }
    ] }, project).ByGraphNodeId("op32").Status == SourceExplorerStatus.Partial,
    "missing column cannot be silently replaced by an invented column 1");
foreach (var invalidPath in new[] { "CON.cs", "NUL.txt", "LPT1.c", "AUX.txt",
                                   "bad?.cs", "trail./x.cs", "bad /x.cs" })
{
    Check(SourceExplorerIndex.Project(graph,
        map with { Mappings = [Origin("op32", 12, word32, invalidPath)] }, project)
        .ByGraphNodeId("op32").Status == SourceExplorerStatus.Blocked,
        "portable Windows device/ambiguous path refused: " + invalidPath);
}
foreach (var graphSource in new[]
{
    new StudioSourceLocation(repo, commit, path, 12, 4, word64),
    new StudioSourceLocation(repo, commit, path, 13, 4, word32),
    new StudioSourceLocation(repo, commit, path, 12, 5, word32)
})
{
    var conflictingGraph = graph with { Nodes = [
        graph.Nodes[0] with { Source = graphSource }, graph.Nodes[1], graph.Nodes[2] ] };
    Check(SourceExplorerIndex.Project(conflictingGraph, map, project)
        .ByGraphNodeId("op32").Status == SourceExplorerStatus.Ambiguous,
        "conflicting graph/source-map symbol/line/column refused");
}
static bool Throws(Action action)
{
    try { action(); return false; }
    catch (ArgumentException) { return true; }
}
Check(Throws(() => SourceExplorerIndex.Project(graph, map with { SnapshotId = "wrong" }, project)),
    "cross-project map rejected");
Check(Throws(() => SourceExplorerIndex.Project(graph, map with { SchemaVersion = "future/v2" }, project)),
    "unknown source map version refused");
Check(Throws(() => index.Search(new(PageSize: 500))), "bounded page size");
var amplificationGraph = graph with
{
    Nodes = Enumerable.Repeat(graph.Nodes[0], 401).ToArray()
};
var amplificationMap = map with
{
    Mappings = Enumerable.Repeat(Origin("op32", 12, word32), 401).ToArray()
};
Check(Throws(() => SourceExplorerIndex.Project(amplificationGraph, amplificationMap, project)),
    "bounded projection stops duplicate graph/source Cartesian explosion");
Check(Throws(() => SourceExplorerIndex.Project(graph,
    map with { Mappings = [Origin("op32", 12, word32, new string('z', 4097))] }, project)),
    "oversized path rejected before indexing");
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    var cancelled = false;
    try { index.Search(new(), cancel.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "search cancellation");
}

var root = Path.Combine(Path.GetTempPath(), "cw-s04-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var gitDir = Path.Combine(root, ".git");
    Directory.CreateDirectory(gitDir);
    await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), commit + "\n");
    var sourceFile = Path.Combine(root, "Код", "АЛУ.cs");
    Directory.CreateDirectory(Path.GetDirectoryName(sourceFile)!);
    var text = "namespace Golden;\nclass ScalarAluOps {\n" +
        string.Concat(Enumerable.Range(1, 40).Select(i => $"  // line {i} Unicode Ω\n")) +
        "}\n";
    await File.WriteAllTextAsync(sourceFile, text, new UTF8Encoding(false));
    var sha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sourceFile))).ToLowerInvariant();
    var checkout = TrustedSourceCheckout.SelectLocalRoot(root, repo);
    var good = await checkout.ResolveSymbolAsync(index, word32, sha);
    Check(good.Status == SourceExplorerStatus.Unqualified &&
          good.Target?.Utf8Text == text && good.Target.Line == 12 &&
          good.Target.AbsolutePath == sourceFile, "explicit local checkout and pinned source bytes");
    Check((await checkout.ResolveAsync(index, "op64", sha)).Status ==
          SourceExplorerStatus.Unqualified, "graph-node navigation requires index ownership");
    Check((await checkout.ResolveAsync(index, "unmapped", sha)).Status ==
          SourceExplorerStatus.Absent, "unmapped graph nodes cannot navigate");
    var duplicateMap = SourceExplorerIndex.Project(graph,
        map with { Mappings = [
            Origin("op32", 12, word32), Origin("op32", 12, word32)] }, project);
    Check((await checkout.ResolveAsync(duplicateMap, "op32", sha)).Status ==
          SourceExplorerStatus.Ambiguous,
          "ambiguous graph mapping cannot open even with valid local hash");
    Check((await checkout.ResolveSymbolAsync(aliasedLocations, word32, sha)).Status ==
          SourceExplorerStatus.Ambiguous,
          "multiple symbol candidates cannot open even with valid file hash");
    var conflictingGraph = graph with { Nodes = [
        graph.Nodes[0] with { Source = new(repo, commit, path, 13, 4, word32) },
        graph.Nodes[1], graph.Nodes[2] ] };
    var conflictingIndex = SourceExplorerIndex.Project(conflictingGraph, map, project);
    Check((await checkout.ResolveAsync(conflictingIndex, "op32", sha)).Status ==
          SourceExplorerStatus.Ambiguous, "contradictory graph/source location blocks navigation");
    Check((await checkout.ResolveSymbolAsync(index, "AddWord", sha)).Status ==
          SourceExplorerStatus.Absent, "display-name-only navigation cannot guess an overload");
    Check(Throws(() => TrustedSourceCheckout.SelectLocalRoot(
        "https://example.invalid/project", repo)), "remote root rejected");
    Check(Throws(() => TrustedSourceCheckout.SelectLocalRoot("../repo", repo)),
        "relative root rejected");
    var stale = await checkout.ResolveSymbolAsync(index, word32, new string('0', 64));
    Check(stale.Status == SourceExplorerStatus.Stale && stale.Target is null,
        "stale source-file hash refused");
    var noPin = await checkout.ResolveSymbolAsync(index, word32, null);
    Check(noPin.Status == SourceExplorerStatus.Blocked,
        "v1 sourceIdentityDigest must not be treated as independent file digest");
    var outside = SourceExplorerIndex.Project(graph,
        map with { Mappings = [Origin("op32", 500, word32)] }, project);
    Check((await checkout.ResolveAsync(outside, "op32", sha)).Status == SourceExplorerStatus.Stale,
        "out-of-range source line rejected against checked file bytes");
    await File.WriteAllBytesAsync(sourceFile, new byte[4 * 1024 * 1024 + 1]);
    Check((await checkout.ResolveSymbolAsync(index, word32, sha)).Status ==
          SourceExplorerStatus.Blocked, "oversize local source refused");
    await File.WriteAllTextAsync(sourceFile, text, new UTF8Encoding(false));
    var badRepo = TrustedSourceCheckout.SelectLocalRoot(root, "another/repository");
    Check((await badRepo.ResolveSymbolAsync(index, word32, sha)).Status ==
          SourceExplorerStatus.Blocked, "unapproved repository identity rejected");
    var badCommit = map with { Mappings = [Origin("op32", 12, word32) with
        { Source = new(repo, new string('f', 40), path, 12, 4, word32) }] };
    var nonexistent = SourceExplorerIndex.Project(graph, badCommit, project);
    Check((await checkout.ResolveAsync(nonexistent, "op32", sha)).Status == SourceExplorerStatus.Stale,
        "nonexistent or different checked-out commit refused");
    await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), new string('b', 40));
    Check((await checkout.ResolveSymbolAsync(index, word32, sha)).Status ==
          SourceExplorerStatus.Stale, "checkout switched after user selection");
    await File.WriteAllTextAsync(Path.Combine(gitDir, "HEAD"), commit);
    if (!OperatingSystem.IsWindows())
    {
        var link = Path.Combine(root, "Код", "linked.cs");
        File.CreateSymbolicLink(link, sourceFile);
        var linkedMap = map with { Mappings = [Origin("op32", 12, word32, "Код/linked.cs")] };
        var linked = SourceExplorerIndex.Project(graph, linkedMap, project);
        Check((await checkout.ResolveAsync(linked, "op32", sha)).Status == SourceExplorerStatus.Blocked,
            "symlink source target rejected");
    }
    var cancelled = false;
    using var cancellation = new CancellationTokenSource();
    cancellation.Cancel();
    try { await checkout.ResolveSymbolAsync(index, word32, sha, cancellation.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    Check(cancelled, "source read cancellation");
}
finally
{
    Directory.Delete(root, true);
}
Console.WriteLine("S04 SourceNavigation smoke PASS (source and hardware provenance UNQUALIFIED).");
