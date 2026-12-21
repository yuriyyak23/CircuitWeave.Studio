// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Presentation.External.Physical;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

if (args.Length == 5 && args[0] == "--icarus-sample-simulation")
{
    string profilePath = Path.GetFullPath(args[1]);
    string experimentDirectory = Path.GetFullPath(args[2]);
    string rtlPath = Path.GetFullPath(args[3]);
    string top = args[4];
    ExternalToolProfile profile = await ExternalToolProfileReader.ReadAsync(profilePath);
    YosysWslRuntimeProfile cgroupRuntime = profile.YosysWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned Yosys WSL cgroup-controller runtime.");
    OpenRoadWslRuntimeProfile dependencyRuntime = profile.OpenRoadWslRuntime ??
        throw new InvalidDataException("The selected profile has no pinned OpenROAD WSL dependency runtime.");
    byte[] rtl = await File.ReadAllBytesAsync(rtlPath);
    string rtlSha256 = Convert.ToHexString(SHA256.HashData(rtl));
    using CancellationTokenSource cancellation = new();
    ConsoleCancelEventHandler cancel = (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cancellation.Cancel();
    };
    Console.CancelKeyPress += cancel;
    try
    {
        IcarusWslSimulationResult result = await new IcarusWslSimulationRun().RunSampleAsync(
            cgroupRuntime, dependencyRuntime, experimentDirectory, "sample-rtl-candidate", top, rtl, rtlSha256,
            userApproved: true, cancellation.Token);
        Console.WriteLine($"Icarus sample simulation: {result.Status} · {result.Message}");
        Console.WriteLine($"RTL SHA-256: {result.SourceSha256 ?? rtlSha256}");
        Console.WriteLine($"Testbench SHA-256: {result.TestbenchSha256 ?? "unavailable"}");
        Console.WriteLine($"Icarus package SHA-256: {result.IcarusPackageSha256 ?? "unavailable"}");
        Console.WriteLine($"Icarus runtime identity: {result.IcarusRuntimeIdentitySha256 ?? "unavailable"}");
        Console.WriteLine($"Dependency runtime identity: {result.DependencyRuntimeIdentitySha256 ?? "unavailable"}");
        Console.WriteLine($"Cgroup runtime identity: {result.CgroupRuntimeIdentitySha256 ?? "unavailable"}");
        Console.WriteLine($"Simulation checks: {result.Checks?.ToString() ?? "unavailable"}");
        Environment.ExitCode = result.Status == ToolRunStatus.CompletedUnqualified && result.Checks == 263
            ? 0 : result.Status == ToolRunStatus.Cancelled ? 130 : 2;
    }
    finally { Console.CancelKeyPress -= cancel; }
    return;
}

var checks = 0;
void Check(bool predicate, string name)
{
    checks++;
    if (!predicate) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}
void Block(Action test, string name)
{
    try { test(); }
    catch (InvalidDataException ex) when (ex.Message.StartsWith("Blocked:", StringComparison.Ordinal))
    { Check(true, name); return; }
    Check(false, name);
}
string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(value)));
string snap = Digest("current-snapshot"), constraints = Digest("sdc"), lib = Digest("liberty"),
       dev = Digest("device"), tech = Digest("lef"), toolBin = Digest("binary");
var now = new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero);

PhysicalCurrentTarget Current(
    string version = "opensta-2.6",
    string report = "wns -0.125\ntns -1.5\n",
    PhysicalTool tool = PhysicalTool.OpenSta) =>
    new(tool, "sky130", snap, constraints, version, toolBin,
        Digest(report), Encoding.ASCII.GetByteCount(report), now,
        LibertySha256: lib, DeviceSha256: dev, TechnologySha256: tech);
PhysicalReportIdentity Stamp(PhysicalTool tool, string format, string report,
    string version = "opensta-2.6") => new(
    tool, format, "sky130", snap, constraints, version, toolBin,
    Digest(report), Encoding.ASCII.GetByteCount(report), now, lib, dev, tech);
PhysicalReportView Read(string report, PhysicalTool tool, string fmt, string version = "opensta-2.6") =>
    PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(report), Stamp(tool, fmt, report, version),
        Current(version, report, tool));

const string staFormat = "opensta/wns-tns-text/v1";
const string roadFormat = "openroad/placement-text/v1";
const string fpgaFormat = "nextpnr/fpga-text/v1";
const string sta = "wns -0.125\ntns -1.5\n";

var valid = Read(sta, PhysicalTool.OpenSta, staFormat);
Check(valid.Metrics.Count == 2 && valid.Metrics[0].Name == "wns" &&
      valid.Metrics[0].Value == -0.125 && valid.Metrics[1].Value == -1.5 &&
      valid.Metrics.All(m => m.TargetId == "sky130" && m.ToolVersion == "opensta-2.6" &&
          m.ReportSha256 == Digest(sta)) && !valid.IsVerifiedEvidence,
      "OpenSTA WNS/TNS pinned metrics remain UNQUALIFIED");
Check(valid.Body == sta && valid.Notice.Contains("UNQUALIFIED"),
      "plain-text report with no authority upgrade");
var missingTimingMetric = Read("wns -0.125\n", PhysicalTool.OpenSta, staFormat);
Check(missingTimingMetric.Metrics.Count == 0 && !missingTimingMetric.IsVerifiedEvidence &&
      missingTimingMetric.Body == "wns -0.125\n",
    "missing required timing metric leaves report readable with no evidence metrics");
var writableInput = Encoding.ASCII.GetBytes(sta);
var defensivelyCopied = PhysicalReportProjection.Read(writableInput,
    Stamp(PhysicalTool.OpenSta, staFormat, sta), Current());
writableInput[0] = (byte)'X';
Check(defensivelyCopied.Body == sta && defensivelyCopied.Metrics.Count == 2,
    "caller cannot mutate already validated snapshot bytes");
const string forged = "wns 99999\ntns 99999\n";
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(forged),
    Stamp(PhysicalTool.OpenSta, staFormat, forged), Current()),
    "self-consistent attacker-controlled SHA cannot replace selected report digest");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta),
    Current() with { SelectedReportSha256 = Digest("different-selected-artifact") }),
    "current artifact digest mismatch refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta),
    Current() with { SelectedReportBytes = 1 }),
    "current artifact byte length mismatch refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta),
    Current() with { SelectedReportProducedUtc = now.AddDays(-1) }),
    "unmatched trusted report UTC generation rejected");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { ProducedUtc = now.AddDays(1) },
    Current()), "report timestamp mutation rejected");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.NextPnr, fpgaFormat, sta),
    Current()), "cross-tool report substitution rejected");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { ToolVersion = null! },
    Current()), "null tool version fails closed instead of throwing unhandled exception");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta),
    Current() with { TargetId = null! }),
    "null current target fails closed instead of projecting a nullable target");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta),
    Current() with { ToolVersion = null! }),
    "null current tool version fails closed instead of projecting a nullable version");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { TargetId = null! },
    Current()),
    "null report target identity fails closed before projection");

Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { SnapshotSha256 = Digest("stale") },
    Current()), "stale snapshot refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { ConstraintsSha256 = Digest("old-sdc") },
    Current()), "stale constraints refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { ToolVersion = "unknown" },
    Current()), "tool version mismatch refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { LibertySha256 = null },
    Current()), "missing liberty refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { ReportSha256 = Digest("fake") },
    Current()), "report content SHA mismatch refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(sta),
    Stamp(PhysicalTool.OpenSta, staFormat, sta) with { ReportBytes = 0 },
    Current()), "report byte count mismatch refused");
Block(() => Read(sta, PhysicalTool.OpenSta, "opensta/wrong/v9"),
    "unknown format refused");
Block(() => Read("wns 0\nPASS\n", PhysicalTool.OpenSta, staFormat),
    "spoofed PASS cannot replace mandatory TNS line");
Block(() => Read("wns NaN\ntns 0\n", PhysicalTool.OpenSta, staFormat),
    "non-finite timing value refused");
Block(() => Read("wns 0\ntns 2\u001b[31m\n", PhysicalTool.OpenSta, staFormat),
    "terminal escape refused");
Block(() => Read(sta + "\n", PhysicalTool.OpenSta, staFormat),
    "extra trailing OpenSTA lines cannot be silently trimmed");
Block(() => Read("wns 0\ntns 0\r\n\r\n", PhysicalTool.OpenSta, staFormat),
    "extra OpenSTA CRLF after two complete lines refused");
Block(() => Read("wns 0\rtns 0\n", PhysicalTool.OpenSta, staFormat),
    "standalone CR/control-sequence spoof refused");
Block(() => Read(new string('A', PhysicalReportProjection.MaximumReportBytes + 1),
    PhysicalTool.OpenSta, staFormat), "oversized report refused");

const string road = "Design area 1234.25 um^2 45.5% utilization.\n";
var placed = Read(road, PhysicalTool.OpenRoad, roadFormat, "openroad-2");
Check(placed.Metrics.Count == 2 && placed.Metrics[0].Value == 1234.25 &&
      placed.Metrics[1].Value == 45.5 &&
      placed.Metrics.All(m => m.TargetId == "sky130" && m.ToolVersion == "openroad-2"),
      "OpenROAD placement metrics bound to exact target/version");
Block(() => Read(road + road, PhysicalTool.OpenRoad, roadFormat, "openroad-2"),
    "duplicate OpenROAD area stages cannot be misrepresented as one current PPA");
Block(() => Read("Header\rsecret-metric\n", PhysicalTool.OpenRoad, roadFormat, "openroad-2"),
    "OpenROAD standalone CR refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(road),
    Stamp(PhysicalTool.OpenRoad, roadFormat, road, "openroad-2") with { TechnologySha256 = null },
    Current("openroad-2", road, PhysicalTool.OpenRoad)), "missing physical tech constraints refused");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(road),
    Stamp(PhysicalTool.OpenRoad, roadFormat, road, "openroad-2") with { LibertySha256 = null },
    Current("openroad-2", road, PhysicalTool.OpenRoad)), "missing OpenROAD liberty refused");
var unknownRoad = Read("Some OpenROAD layout output\n", PhysicalTool.OpenRoad,
    roadFormat, "openroad-2");
Check(unknownRoad.Metrics.Count == 0 && !unknownRoad.IsVerifiedEvidence,
    "unknown placement layout displayed only as read-only text");

const string fpga = "Info: Device utilisation:\nInfo: LUT4: 12/128\n";
var fpgaView = Read(fpga, PhysicalTool.NextPnr, fpgaFormat, "nextpnr-v1");
Check(fpgaView.Metrics.Count == 0 && fpgaView.Identity.TargetId == "sky130",
    "nextpnr target-specific preview without invented PPA");
Block(() => PhysicalReportProjection.Read(Encoding.ASCII.GetBytes(fpga),
    Stamp(PhysicalTool.NextPnr, fpgaFormat, fpga, "nextpnr-v1") with { DeviceSha256 = null },
    Current("nextpnr-v1", fpga, PhysicalTool.NextPnr)), "missing device pin refused");
Check(new PhysicalReportPanelDescriptors().DescribePanels().Count == 3,
    "three capability descriptors, no activation side effect");

var guiSha = Digest("trusted-layout-bytes");
var gui = new PhysicalGuiProfile(PhysicalGuiTool.KLayout, "klayout", "gui",
    "studio.tools.execute", "klayout-v1", Digest("klayout.exe"),
    "sky130", snap, constraints, Digest(sta), guiSha,
    Path.GetFullPath(Path.GetTempPath()), new[] { "--plain" }, TimeSpan.FromSeconds(2));
var mock = new RecordingExecutor();
var approved = 0;
void Approve(StudioToolRequest request, string action, string permission)
{
    Check(request.ToolId == "klayout" && action == "gui" &&
          permission == "studio.tools.execute", "existing approval contract parameters");
    approved++;
}
var denied = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid, gui, "sky130",
    guiSha, false, Approve, mock);
Check(!denied.InvocationAttempted && approved == 0 && mock.Calls == 0,
    "denied consent cannot grant or execute");
var deniedDigest = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid, gui,
    "sky130", Digest("swapped-layout"), true, Approve, mock);
Check(!deniedDigest.InvocationAttempted && mock.Calls == 0,
    "native database digest mismatch blocks GUI");
var deniedTarget = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid, gui,
    "other-target", guiSha, true, Approve, mock);
Check(!deniedTarget.InvocationAttempted && mock.Calls == 0,
    "wrong target blocks GUI");
var urlInjection = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid,
    gui with { ExactArguments = new[] { "javascript:alert(1)" } },
    "sky130", guiSha, true, Approve, mock);
Check(!urlInjection.InvocationAttempted && mock.Calls == 0,
    "URL injection blocked without invoking executor");
var url2 = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid,
    gui with { ExactArguments = new[] { "https://attacker.test/db.gds" } },
    "sky130", guiSha, true, Approve, mock);
Check(!url2.InvocationAttempted && mock.Calls == 0,
    "remote URL argument blocked");
var nestedUrl = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid,
    gui with { ExactArguments = new[] { "--open=javascript:alert(1)" } },
    "sky130", guiSha, true, Approve, mock);
Check(!nestedUrl.InvocationAttempted && mock.Calls == 0,
    "URI scheme nested inside fixed argv is blocked");
var unsafeAttempt = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid, gui,
    "sky130", guiSha, true, Approve, mock);
Check(!unsafeAttempt.InvocationAttempted && !unsafeAttempt.VerifiedEvidence &&
      unsafeAttempt.Diagnostic.Contains("secure handle-pinned input broker") &&
      approved == 0 && mock.Calls == 0,
    "unqualified native GUI must stay BLOCKED even after claimed valid consent/input digest");
var mutableArguments = new List<string> { "--plain" };
var swapped = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid,
    gui with { ExactArguments = mutableArguments }, "sky130", guiSha, true,
    (_, _, _) => mutableArguments[0] = "javascript:late-change", mock);
Check(!swapped.InvocationAttempted && mock.Calls == 0 &&
      mutableArguments[0] == "--plain",
    "no approval callback or executor is invoked without secure native input broker");
var gateReject = await PhysicalGuiHandoff.LaunchFromUserGestureAsync(valid, gui,
    "sky130", guiSha, true, (_, _, _) => throw new UnauthorizedAccessException(), mock);
Check(!gateReject.InvocationAttempted && mock.Calls == 0,
    "broker prerequisite is checked before touching any approval gate");
Console.WriteLine($"EXT13 assertions: {checks} PASS; native EDA invocations: NOT RUN.");

sealed class RecordingExecutor : IStudioToolExecutor
{
    public int Calls { get; private set; }
    public StudioToolRequest? Last { get; private set; }
    public Task<StudioToolResult> RunAsync(StudioToolRequest request,
        CancellationToken cancellationToken = default)
    {
        Calls++;
        Last = request;
        return Task.FromResult(new StudioToolResult(request.ToolId, 0,
            DigestFakeBinary(), false, "UNQUALIFIED; fake executor, no native launch"));
    }
    private static string DigestFakeBinary() =>
        Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes("fake-binary")));
}
