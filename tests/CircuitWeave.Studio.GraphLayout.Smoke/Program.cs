using System.Security.Cryptography;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Export;
using CircuitWeave.Studio.Export.GraphLayouts;
using CircuitWeave.Studio.ToolProviders.External;

// The test binary itself is an explicitly approved, SHA-pinned NATIVE apphost
// fixture. It emulates Graphviz's fixed -V/-Tsvg CLI only in this smoke test.
const string FixtureVersion = "dot - graphviz version S07-TEST-FIXTURE-1 (0)";
const string SafeFixture = "<svg xmlns=\"http://www.w3.org/2000/svg\"><g id=\"graph0\"><title>candidate only</title><rect x=\"0\" y=\"0\" width=\"8\" height=\"8\" fill=\"white\" stroke=\"black\"/></g></svg>";
if (args.Length == 1 && args[0] == "-V")
{
    Console.Error.WriteLine(FixtureVersion);
    return;
}
if (args.Length == 1 && args[0] == "-Tsvg")
{
    var incoming = await Console.In.ReadToEndAsync();
    if (incoming.Contains("STANDARD_GRAPHVIZ_SVG", StringComparison.Ordinal))
    {
        Console.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\n" +
            "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\"\n" +
            " \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">\n" +
            SafeFixture);
        return;
    }
    if (incoming.Contains("FAKE_GRAPHVIZ_DOCTYPE", StringComparison.Ordinal))
    {
        Console.Write("<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\"\n" +
            " \"https://malicious.example/dtd\">\n" + SafeFixture);
        return;
    }
    if (incoming.Contains("REPEATED_GRAPHVIZ_DOCTYPE", StringComparison.Ordinal))
    {
        const string standard = "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\"\n" +
            " \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">";
        Console.Write(standard + standard + SafeFixture);
        return;
    }
    if (incoming.Contains("OVERSIZED_OUTPUT", StringComparison.Ordinal))
    {
        Console.Write(new string('X', SvgDisplaySanitizer.MaximumSvgBytes + 8_192));
        return;
    }
    if (incoming.Contains("OVERSIZED_STDERR", StringComparison.Ordinal))
    {
        Console.Error.Write(new string('X', 32_768));
        return;
    }
    if (incoming.Contains("HANG_OUTPUT", StringComparison.Ordinal))
    {
        await Task.Delay(10_000);
        return;
    }
    if (incoming.Contains("FAIL_EXIT", StringComparison.Ordinal))
    {
        Console.Error.WriteLine("fixture nonzero");
        Environment.Exit(7);
    }
    if (incoming.Contains("MALICIOUS_SVG", StringComparison.Ordinal))
    {
        Console.Write("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>");
        return;
    }
    if (incoming.Contains("DTD_SVG", StringComparison.Ordinal))
    {
        Console.Write("<!DOCTYPE svg [<!ENTITY xxe SYSTEM 'file:///etc/passwd'>]><svg xmlns=\"http://www.w3.org/2000/svg\"/>");
        return;
    }
    Console.Write(SafeFixture);
    return;
}

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception("S07 smoke: " + message);
}
static void Throws<T>(Action body, string message) where T : Exception
{
    try { body(); }
    catch (T) { return; }
    throw new Exception("S07 smoke expected " + typeof(T).Name + ": " + message);
}
static StudioGraphSnapshot Graph(int members, string label = "SAFE_SVG")
{
    var nodes = new List<StudioGraphNode>
    {
        new("module:top", "Top module", StudioGraphNodeKind.Module)
    };
    var edges = new List<StudioGraphEdge>();
    for (var i = 0; i < members; i++)
    {
        var id = "op:" + i.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
        nodes.Add(new(id, i == 0 ? label : "Add " + i, StudioGraphNodeKind.Operation, "top"));
        edges.Add(new("owns:" + id, "module:top", id, StudioGraphEdgeKind.Data));
    }
    return new(StudioContractVersions.Graph, "fixture-graph", "module:top",
        "Candidate structural graph", nodes, edges, null,
        StudioDocumentTrust.StructuralOnly, "No Golden ↔ RTL proof.");
}

var layout = new DeterministicGraphLayout();
foreach (var members in new[] { 1, 99, 9_999 })
{
    var graph = Graph(members);
    var first = layout.Create(graph);
    var again = layout.Create(graph with
    {
        Nodes = graph.Nodes.Reverse().ToArray(),
        Edges = graph.Edges.Reverse().ToArray()
    });
    Check(first.Dot == again.Dot && first.DotSha256 == again.DotSha256 &&
          first.CacheIdentity == again.CacheIdentity,
        "deterministic DOT/cache identity for " + (members + 1) + " nodes");
    Check(first.NodeCount == members + 1 && first.EdgeCount == members,
        "graph count budget");
    Check(first.Dot.Contains("subgraph cluster_", StringComparison.Ordinal),
        "hierarchical module cluster emitted");
    Check(first.Dot.Contains("SAFE_SVG", StringComparison.Ordinal),
        "graph labels survive bounded DOT export");
}
var nested = Graph(1) with
{
    Nodes = new StudioGraphNode[]
    {
        new("module:top", "Top", StudioGraphNodeKind.Module),
        new("module:child", "Child", StudioGraphNodeKind.Module, "top"),
        new("instance:top:cpu", "CPU instance", StudioGraphNodeKind.Instance, "top")
    },
    Edges = new StudioGraphEdge[]
    {
        new("i", "module:top", "instance:top:cpu", StudioGraphEdgeKind.Instantiates)
    }
};
Check(layout.Create(nested).Dot.Split("subgraph cluster_").Length == 4,
    "module and instance clusters are explicit");

var injection = Graph(1, "\" ];\nINJECTED -> outsider; //");
var injectionDot = layout.Create(injection).Dot;
Check(!injectionDot.Contains("\nINJECTED", StringComparison.Ordinal) &&
      injectionDot.Contains("\\\"", StringComparison.Ordinal) &&
      injectionDot.Contains("INJECTED -> outsider", StringComparison.Ordinal),
    "untrusted DOT labels stay quoted and single-line");
var longText = new string('x', 500);
Check(layout.Create(Graph(1, longText)).Dot.Contains('…'), "label truncated");
Throws<InvalidDataException>(() => layout.Create(Graph(1, new string('X', 5_000))),
    "unbounded label rejected");
Throws<InvalidDataException>(() => layout.Create(Graph(10_000)),
    "node count over 10k rejected");
Throws<InvalidDataException>(() => layout.Create(Graph(1) with
{
    Trust = StudioDocumentTrust.VerifiedEvidence,
    Provenance = new(null, null, null, null, null, new string('a', 64))
}), "forged trust with digest rejected");
Throws<InvalidDataException>(() => layout.Create(nested with
{
    Nodes = nested.Nodes.Select(n => n.Id == "module:top"
        ? n with { ModuleId = "child" }
        : n).ToArray()
}), "cyclic module containment rejected");
Throws<InvalidDataException>(() => layout.Create(Graph(1) with
{
    Nodes = Graph(1).Nodes.Select(n => n.Id == "op:00000"
        ? n with { ModuleId = "../../etc" } : n).ToArray()
}), "unresolved module identity rejected");
var cancelled = new CancellationTokenSource();
cancelled.Cancel();
Throws<OperationCanceledException>(() => layout.Create(Graph(1), cancelled.Token),
    "cancellation checks before layout");

Check(SvgDisplaySanitizer.TryCreate(SafeFixture, out var safe, out _) &&
      safe?.Markup.Contains("<rect", StringComparison.Ordinal) == true,
    "safe SVG passed static display gate");
foreach (var malicious in new[]
{
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject/></svg>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"evil()\"/>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"https://evil.invalid/i\"/></svg>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"https://evil.invalid\"/></svg>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect fill=\"url(https://evil.invalid/x)\"/></svg>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect style=\"fill: red\"/></svg>",
    "<!DOCTYPE svg [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><svg xmlns=\"http://www.w3.org/2000/svg\"/>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><use href=\"#x\"/></svg>",
    "<svg xmlns=\"http://www.w3.org/2000/svg\"><animate attributeName=\"x\"/></svg>",
    new string(' ', SvgDisplaySanitizer.MaximumSvgBytes + 1)
})
    Check(!SvgDisplaySanitizer.TryCreate(malicious, out var denied, out _) &&
          denied is null, "malicious SVG blocked");

var legacy = new DotGraphExporter();
Check(legacy.Export(Graph(1)) == legacy.Export(Graph(1)),
    "legacy DOT exporter output unchanged");

// The trusted host session is composed from a local profile and a fake runner;
// provider inputs and action argv never come from the graph/project.
var ownExe = Path.Combine(AppContext.BaseDirectory, "CircuitWeave.Studio.GraphLayout.Smoke.exe");
var hostRoot = Directory.CreateTempSubdirectory("cw-graphviz-host-smoke-");
{
    var dotExe = Path.Combine(hostRoot.FullName, "dot.exe");
    File.Copy(ownExe, dotExe);
    var hostSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(dotExe)));
    var pluginRoot = Path.Combine(hostRoot.FullName, "lib", "graphviz");
    Directory.CreateDirectory(pluginRoot);
    await File.WriteAllTextAsync(Path.Combine(pluginRoot, "config6"), "fixture plugin index\n");
    var graphvizRuntimeSnapshot = await GraphvizRuntimeSnapshot.CaptureAsync(dotExe, pluginRoot);
    var graphvizRuntime = new GraphvizRuntimeProfile(pluginRoot,
        graphvizRuntimeSnapshot.FileSha256, graphvizRuntimeSnapshot.IdentitySha256);
    var profile = new ExternalToolProfile(Path.Combine(hostRoot.FullName, "installation-report.json"),
        [new ExternalToolProfileEntry("graphviz", "S07-TEST-FIXTURE-1", dotExe, hostSha)],
        GraphvizRuntime: graphvizRuntime);
    var fakeRunner = new GraphvizToolFakeRunner(FixtureVersion, SafeFixture);
    var session = ExternalToolHostSession.Create(profile, hostRoot.FullName, fakeRunner);
    var host = new GraphvizApprovedHost(session);
    var noConsent = await host.RenderAsync(Graph(1), FixtureVersion, userApproved: false);
    Check(noConsent.Outcome == GraphvizLayoutOutcome.Blocked && noConsent.DisplaySvg is null && fakeRunner.Count == 0,
        "shared bridge host refuses without explicit user consent");
    var callerSuppliedWrongPin = await host.RenderAsync(Graph(1), "dot - graphviz version S07-TEST-FIXTURE-10", userApproved: true);
    Check(callerSuppliedWrongPin.Outcome == GraphvizLayoutOutcome.Blocked && fakeRunner.Count == 0,
        "caller cannot substitute a version token that differs from the profile pin");
    var callerSuppliedUnrecognized = await host.RenderAsync(Graph(1), "S07-TEST-FIXTURE-1", userApproved: true);
    Check(callerSuppliedUnrecognized.Outcome == GraphvizLayoutOutcome.Blocked && fakeRunner.Count == 0,
        "caller-supplied version output must match the exact Graphviz version grammar");
    var bridgeGood = await host.RenderAsync(Graph(1, "STANDARD_GRAPHVIZ_SVG"), FixtureVersion, userApproved: true);
    Check(bridgeGood.Outcome == GraphvizLayoutOutcome.CandidateReady &&
          bridgeGood.DisplaySvg is not null &&
          !bridgeGood.DisplaySvg.Markup.Contains("<!DOCTYPE", StringComparison.Ordinal) &&
          !bridgeGood.SourceIsVerified && fakeRunner.Arguments.All(x =>
              x.SequenceEqual(["-V"]) || x.SequenceEqual(["-Tsvg"])),
        "shared registry/bridge passes bounded DOT to fixed Graphviz actions and sanitizes SVG: " + bridgeGood.Diagnostic);
    var bridgeWrongVersion = await host.RenderAsync(Graph(1), "unexpected version", userApproved: true);
    Check(bridgeWrongVersion.Outcome == GraphvizLayoutOutcome.Blocked && bridgeWrongVersion.DisplaySvg is null,
        "shared bridge blocks Graphviz version mismatch before producing SVG");
    var bridgeMalicious = await host.RenderAsync(Graph(1, "MALICIOUS_SVG"), FixtureVersion, userApproved: true);
    Check(bridgeMalicious.Outcome == GraphvizLayoutOutcome.Blocked && bridgeMalicious.DisplaySvg is null,
        "shared bridge refuses malicious Graphviz SVG before display");
    var cancellationRunner = new GraphvizToolFakeRunner(FixtureVersion, SafeFixture) { HangOnRender = true };
    var cancellationHost = new GraphvizApprovedHost(
        ExternalToolHostSession.Create(profile, hostRoot.FullName, cancellationRunner));
    using var bridgeCancellation = new CancellationTokenSource();
    Task cancelAfterStart = Task.Run(async () =>
    {
        while (cancellationRunner.RenderCount == 0) await Task.Delay(10);
        bridgeCancellation.Cancel();
    });
    try
    {
        await cancellationHost.RenderAsync(Graph(1, "HANG_OUTPUT"), FixtureVersion, userApproved: true,
            bridgeCancellation.Token);
        Check(false, "shared bridge cancellation propagates");
    }
    catch (OperationCanceledException) when (bridgeCancellation.IsCancellationRequested)
    { Check(true, "shared bridge cancellation propagates through fake runner"); }
    await cancelAfterStart;
}
hostRoot.Delete(recursive: true);
var provider = new PinnedGraphvizLayoutProvider();
var actualSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(ownExe)));
var approval = new GraphvizToolApproval(Path.GetFullPath(ownExe), actualSha, FixtureVersion, TimeSpan.FromSeconds(5));
var good = await provider.RenderAsync(Graph(1), approval);
Check(good.Outcome == GraphvizLayoutOutcome.CandidateReady &&
      good.DisplaySvg?.Markup.Contains("<svg", StringComparison.Ordinal) == true &&
      good.CandidateSvgSha256?.Length == 64 &&
      good.DisplaySvgSha256 == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
          System.Text.Encoding.UTF8.GetBytes(good.DisplaySvg.Markup))).ToLowerInvariant() &&
      !string.Equals(good.CandidateSvgSha256, good.DisplaySvgSha256,
          StringComparison.OrdinalIgnoreCase) &&
      !good.SourceIsVerified,
    "approved fixture returns sanitized candidate SVG, never verified");
var canonical = layout.Create(Graph(1));
Check(good.CacheIdentity ==
    PinnedGraphvizLayoutProvider.ComputeProviderCacheIdentity(canonical, approval),
    "SVG cache identity includes tool pin, version and sanitizer policy");
Check(good.CacheIdentity != canonical.CacheIdentity &&
    good.CacheIdentity != PinnedGraphvizLayoutProvider.ComputeProviderCacheIdentity(
        canonical, approval with { ExactVersionOutput = "different version" }) &&
    good.CacheIdentity != PinnedGraphvizLayoutProvider.ComputeProviderCacheIdentity(
        canonical, approval with { ExecutableSha256 = new string('0', 64) }),
    "SVG cache identity must change for different versions and executable hashes");
Check(good.CacheIdentity == PinnedGraphvizLayoutProvider.ComputeProviderCacheIdentity(
    canonical, approval with { ExecutableSha256 = actualSha.ToLowerInvariant() }),
    "equivalent hexadecimal hash casing must not fragment the cache");

var graphvizStandard = await provider.RenderAsync(Graph(1, "STANDARD_GRAPHVIZ_SVG"), approval);
Check(graphvizStandard.Outcome == GraphvizLayoutOutcome.CandidateReady &&
      graphvizStandard.DisplaySvg is not null &&
      !graphvizStandard.DisplaySvg.Markup.Contains("<!DOCTYPE", StringComparison.Ordinal) &&
      !graphvizStandard.SourceIsVerified,
    "real Graphviz-style fixed doctype is stripped before strict display gate");
foreach (var marker in new[] { "FAKE_GRAPHVIZ_DOCTYPE", "REPEATED_GRAPHVIZ_DOCTYPE" })
{
    var rejected = await provider.RenderAsync(Graph(1, marker), approval);
    Check(rejected.Outcome == GraphvizLayoutOutcome.Blocked &&
          rejected.DisplaySvg is null,
        "nonstandard or repeated doctypes remain blocked");
}
foreach (var marker in new[] { "OVERSIZED_OUTPUT", "OVERSIZED_STDERR" })
{
    var rejected = await provider.RenderAsync(Graph(1, marker), approval);
    Check(rejected.Outcome == GraphvizLayoutOutcome.Blocked &&
          rejected.DisplaySvg is null,
        "process output and stderr have strict bounds");
}

var absent = await provider.RenderAsync(Graph(1), null);
Check(absent.Outcome == GraphvizLayoutOutcome.Blocked && absent.DisplaySvg is null,
    "no approved provider is blocked");
var missing = await provider.RenderAsync(Graph(1), approval with
{
    AbsoluteExecutablePath = Path.Combine(Path.GetTempPath(), "s07-missing-tool")
});
Check(missing.Outcome == GraphvizLayoutOutcome.Blocked,
    "missing Graphviz binary blocked");
var badSha = await provider.RenderAsync(Graph(1), approval with
{
    ExecutableSha256 = new string('0', 64)
});
Check(badSha.Outcome == GraphvizLayoutOutcome.Blocked,
    "hash mismatch blocked");
var badVersion = await provider.RenderAsync(Graph(1), approval with
{
    ExactVersionOutput = "dot - graphviz version UNKNOWN"
});
Check(badVersion.Outcome == GraphvizLayoutOutcome.Blocked,
    "version mismatch blocked");
var exeDir = Path.GetDirectoryName(ownExe)!;
var traversal = Path.Combine(exeDir, "..", Path.GetFileName(exeDir), Path.GetFileName(ownExe));
var badPath = await provider.RenderAsync(Graph(1), approval with
{
    AbsoluteExecutablePath = traversal
});
Check(badPath.Outcome == GraphvizLayoutOutcome.Blocked,
    "noncanonical path traversal blocked");
var exit = await provider.RenderAsync(Graph(1, "FAIL_EXIT"), approval);
Check(exit.Outcome == GraphvizLayoutOutcome.Blocked && exit.DisplaySvg is null,
    "nonzero exit blocked");
var timeout = await provider.RenderAsync(Graph(1, "HANG_OUTPUT"),
    approval with { Timeout = TimeSpan.FromMilliseconds(500) });
Check(timeout.Outcome == GraphvizLayoutOutcome.Blocked &&
      timeout.Diagnostic.Contains("timed out", StringComparison.Ordinal),
    "provider timeout blocked");
var queued = await Task.WhenAll(Enumerable.Range(0, 5)
    .Select(_ => provider.RenderAsync(Graph(1, "HANG_OUTPUT"),
        approval with { Timeout = TimeSpan.FromMilliseconds(500) })));
Check(queued.All(x => x.Outcome == GraphvizLayoutOutcome.Blocked &&
                      x.DisplaySvg is null),
    "bounded process slots and deadline while waiting");
var maliciousOutput = await provider.RenderAsync(Graph(1, "MALICIOUS_SVG"), approval);
Check(maliciousOutput.Outcome == GraphvizLayoutOutcome.Blocked &&
      maliciousOutput.DisplaySvg is null && !maliciousOutput.SourceIsVerified,
    "provider malicious SVG cannot be displayed");
var dtdOutput = await provider.RenderAsync(Graph(1, "DTD_SVG"), approval);
Check(dtdOutput.Outcome == GraphvizLayoutOutcome.Blocked &&
      dtdOutput.DisplaySvg is null, "Graphviz DTD-bearing SVG blocked");
using var cancellation = new CancellationTokenSource();
cancellation.Cancel();
try
{
    await provider.RenderAsync(Graph(1), approval, cancellation.Token);
    throw new Exception("Expected cancellation");
}
catch (OperationCanceledException) { }

Console.WriteLine("S07 DOT/layout/provider/security smoke PASS (native fixture only; NO HW verification).");

sealed class GraphvizToolFakeRunner(string versionOutput, string safeSvg) : CircuitWeave.Studio.ToolProviders.IToolProcessRunner
{
    public int Count { get; private set; }
    public int RenderCount { get; private set; }
    public bool HangOnRender { get; set; }
    public List<IReadOnlyList<string>> Arguments { get; } = [];

    public async Task<CircuitWeave.Studio.ToolProviders.ToolProcessResult> RunAsync(
        CircuitWeave.Studio.ToolProviders.ToolLaunchSpec launch, CancellationToken cancellationToken)
    {
        Count++;
        Arguments.Add(launch.Arguments.ToArray());
        if (launch.Arguments.SequenceEqual(["-V"]))
            return new(0, [], System.Text.Encoding.UTF8.GetBytes(versionOutput), false);
        if (!launch.Arguments.SequenceEqual(["-Tsvg"]))
            throw new InvalidDataException("Graphviz fake received an unregistered argv.");
        RenderCount++;
        string dot = System.Text.Encoding.UTF8.GetString(launch.StandardInput ?? []);
        if (HangOnRender || dot.Contains("HANG_OUTPUT", StringComparison.Ordinal))
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        string svg = dot.Contains("MALICIOUS_SVG", StringComparison.Ordinal)
            ? "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>"
            : dot.Contains("STANDARD_GRAPHVIZ_SVG", StringComparison.Ordinal)
                ? "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\n" +
                  "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\"\n \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">\n" + safeSvg
                : safeSvg;
        return new(0, System.Text.Encoding.UTF8.GetBytes(svg), [], false);
    }
}



