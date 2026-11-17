using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.WinUI.Components;

static void Check(bool condition, string explanation)
{
    if (!condition) throw new Exception("FAIL: " + explanation);
    Console.WriteLine("PASS: " + explanation);
}

static string Sha(char c) => new(c, 64);
static StudioArtifactInspection Artifact(string id, StudioArtifactKind kind, string hash, bool declared = true)
    => new(new StudioArtifactReference(id, kind, id + ".json", declared ? hash : null, 100),
        "/" + id + ".json", hash, declared, 100);

static StudioWorkspaceSession Make(
    StudioGraphNode[]? nodes = null,
    StudioArtifactInspection[]? artifacts = null,
    StudioSourceInventory? sourceInventory = null,
    StudioVcdTimeline? timeline = null,
    string[]? diagnostics = null)
{
    nodes ??= [new("n1", "n1", StudioGraphNodeKind.Register, Width: "32"),
        new("n2", "n2", StudioGraphNodeKind.Register, Width: "invalid")];
    artifacts ??= [Artifact("graph", StudioArtifactKind.HardwareIr, Sha('a'))];
    return new StudioWorkspaceSession(
        "/artifacts/studio.project.json",
        new(StudioContractVersions.Project, "publication-1", "fixture",
            artifacts.Select(a => a.Artifact).ToArray(), "graph"),
        new(StudioContractVersions.Graph, "graph-revision-1", "n1", "fixture",
            nodes, Array.Empty<StudioGraphEdge>(),
            Trust: StudioDocumentTrust.StructuralOnly),
        artifacts, null, null, null, null, diagnostics ?? ["error-looking raw text"], 
        Timeline: timeline, SourceInventory: sourceInventory);
}

var observed = Make();
var data = EngineeringAnalyticsProjection.Build(observed);
Check(data.IsFor(observed), "accepted same-instance snapshot");
Check(!data.IsFor(observed with { }), "reject stale, independently reloaded snapshot");
Check(data.NodeKinds.Sum(r => r.Value) == 2, "node distribution retains raw counts");
Check(data.WidthHistogram.Count == 1 && data.WidthHistogram[0].Label == "17–32" &&
      data.WidthHistogram[0].Value == 1 && data.WidthsWithoutPublishedNumericValue == 1,
      "only positive published numeric widths enter histogram");
Check(data.Availability.Single(a => a.Name == "Physical").State.Contains("NoData"),
      "no imported physical means NoData, not a zero");
Check(data.Availability.Single(a => a.Name == "Evidence").State == "NoData",
      "diagnostics that look like errors are not verification evidence");
Check(data.SourceRows.Count == 0, "missing source inventory gives no synthetic declarations");

var invalid = Make(artifacts: [Artifact("graph", StudioArtifactKind.HardwareIr, "bad-sha")]);
Check(EngineeringAnalyticsProjection.Build(invalid).NodeKinds.Count == 0,
    "bad graph digest cannot be provenance for a plot");
Check(EngineeringAnalyticsProjection.Build(invalid).WidthHistogram.Count == 0 &&
      EngineeringAnalyticsProjection.Build(invalid).WidthsWithoutPublishedNumericValue == 0,
    "no widths or width coverage derived from a bad-identity graph");
var duplicatedRtl = Make(artifacts: [
    Artifact("graph", StudioArtifactKind.HardwareIr, Sha('a')),
    Artifact("rtl-one", StudioArtifactKind.SystemVerilog, Sha('b')),
    Artifact("rtl-two", StudioArtifactKind.SystemVerilog, Sha('c'))
]);
Check(EngineeringAnalyticsProjection.Build(duplicatedRtl).Availability
        .Single(x => x.Name == "RTL").State == "Ambiguous / NoData",
    "multiple RTL artifacts cannot silently select a first provenance source");

var widths = Make(nodes: [
    new("zero", "zero", StudioGraphNodeKind.Register, Width: "0"),
    new("negative", "negative", StudioGraphNodeKind.Register, Width: "-4"),
    new("nan", "nan", StudioGraphNodeKind.Register, Width: "NaN"),
    new("infinite", "infinite", StudioGraphNodeKind.Register, Width: "Infinity"),
    new("absent", "absent", StudioGraphNodeKind.Register),
    new("valid", "valid", StudioGraphNodeKind.Register, Width: "8")
]);
var widthStats = EngineeringAnalyticsProjection.Build(widths);
Check(widthStats.WidthHistogram.Sum(x => x.Value) == 1 &&
    widthStats.WidthsWithoutPublishedNumericValue == 5,
    "nonpositive/NaN/Infinity/absent Width rejected");

var manySymbols = Enumerable.Range(0, 84)
    .Select(i => new StudioSourceInventorySymbol("S" + i, "A" + i, "Class", 0,
        Array.Empty<StudioSourceInventoryDeclaration>())).ToArray();
var inventory = new StudioSourceInventory("fixture", "Debug", Sha('b'), manySymbols);
var bounded = EngineeringAnalyticsProjection.Build(Make(
    artifacts: [Artifact("graph", StudioArtifactKind.HardwareIr, Sha('a')),
        Artifact("inventory", StudioArtifactKind.SourceInventory, Sha('b'))],
    sourceInventory: inventory));
Check(bounded.SourceRows.Count == 80 && bounded.SourceRowGroupsHidden == 4,
    "bounded source inventory counts hidden groups");

var vcd = new StudioVcdTimeline("v1",
    new StudioSignalCatalog("v1", "fixture", []),
    [new StudioVcdTransition(10, "top.clock", "!", "0"),
     new StudioVcdTransition(20, "top.clock", "!", "1")], 20, Truncated: true);
var withWave = EngineeringAnalyticsProjection.Build(Make(
    artifacts: [Artifact("graph", StudioArtifactKind.HardwareIr, Sha('a')),
        Artifact("wave", StudioArtifactKind.VcdWaveform, Sha('c'))],
    timeline: vcd));
Check(withWave.WaveTicks.Sum(x => x.Value) == 2 && withWave.WavePreviewTruncated,
      "only published VCD tick transitions are binned, upstream truncation disclosed");

var p = new AnalyticsPhysicalObservation("wns", -0.5, "ns", "target",
    Sha('a'), "slow", Sha('b'), Sha('c'), Sha('d'), "clk", Sha('e'),
    "opensta", "2.6", Sha('f'), "run-1");
var q = p with { ReportSha256 = Sha('e'), RunId = "run-2" };
Check(EngineeringAnalyticsProjection.CanComparePhysical([p, q], out _),
      "strict same-target/same-context measurements comparable, not verified");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Corner = "fast" }], out _),
      "different corners rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Unit = "ps" }], out _),
      "different units rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { PdkSha256 = Sha('f') }], out _),
      "different PDK rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { ConstraintsSha256 = Sha('f') }], out _),
      "different constraint pins rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { ClockDomain = "clk2" }], out _),
      "different clock domain rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { LibertySha256 = Sha('f') }], out _),
      "different Liberty library rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Tool = "openroad" }], out _),
      "different physical tool rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { ToolVersion = "3.0" }], out _),
      "different tool version rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { ToolExecutableSha256 = Sha('a') }], out _),
      "different pinned executable rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { RunId = "run-1" }], out _),
      "same run identity cannot be counted as two independent runs");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Target = "other" }], out _),
      "different target rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Value = double.NaN }], out _),
      "NaN rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Value = double.PositiveInfinity }], out _),
      "Infinity rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Unit = "" }], out _),
      "missing units rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical(
    [p, q with { Unit = "tool-configured time unit" }], out _),
    "unresolved OpenSTA timing units rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Unit = "bananas" }], out _),
    "invalid physical unit rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Metric = "unknown" }], out _),
    "unknown physical metric cannot be minted by UI");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Metric = "design-area", Unit = "um^2", Value = -1 }], out _),
    "negative physical area rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { Metric = "utilization", Unit = "%", Value = 101 }], out _),
    "out-of-range utilization rejected");

Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, q with { ReportSha256 = "bad" }], out _),
      "bad provenance digest rejected");
Check(!EngineeringAnalyticsProjection.CanComparePhysical([p, p], out _),
      "same report cannot be counted as two independent runs");
var pairedPrimary = Make();
var pairedSecond = Make(nodes: [
    new("n1", "n1", StudioGraphNodeKind.Register, Width: "32"),
    new("n2", "n2", StudioGraphNodeKind.Register, Width: "8"),
    new("n3", "n3", StudioGraphNodeKind.InputPort, Width: "1")
]);
var delta = EngineeringAnalyticsProjection.CompareStructural(pairedPrimary, pairedSecond);
Check(delta.Count == 3 &&
      delta.Single(d => d.Metric == "Nodes").Delta == 1 &&
      delta.Single(d => d.Metric == "Edges").Delta == 0 &&
      delta.Single(d => d.Metric == "Artifacts").Delta == 0,
      "UX15 admitted structural totals support a labeled UI-derived 3-metric table");
Check(delta.Single(d => d.Metric == "Nodes").PrimaryOrigin is not null &&
      delta.Single(d => d.Metric == "Nodes").ComparisonOrigin is not null &&
      delta.Single(d => d.Metric == "Artifacts").PrimaryOrigin is null,
      "node delta carries both graph digests; no invented manifest SHA on artifact count");
Check(EngineeringAnalyticsProjection.CompareStructural(pairedPrimary, pairedPrimary).Count == 0,
      "same-instance pair never counts as two snapshots");
Check(EngineeringAnalyticsProjection.CompareStructural(pairedPrimary, invalid).Count == 0,
      "bad-origin graph refuses delta instead of showing numeric zero");

Console.WriteLine("All UX17 pure-projection smoke checks passed.");
