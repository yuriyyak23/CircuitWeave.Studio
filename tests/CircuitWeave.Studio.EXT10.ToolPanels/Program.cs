using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;
using CircuitWeave.Studio.Presentation.External;
using CircuitWeave.Studio.Presentation.External.ToolPanels;

var count = 0;
void Check(bool success, string name)
{
    if (!success) throw new Exception("FAIL: " + name);
    count++;
    Console.WriteLine("PASS: " + name);
}

var root = Path.Combine(Path.GetTempPath(), "cw-ext10-" + Guid.NewGuid().ToString("N"));
var install = Path.Combine(root, "install");
var work = Path.Combine(root, "workspace");
Directory.CreateDirectory(install);
Directory.CreateDirectory(work);
var binary = Path.Combine(install, OperatingSystem.IsWindows() ? "fixture.exe" : "fixture");
var header = OperatingSystem.IsWindows()
    ? new byte[] { (byte)'M', (byte)'Z', 0, 0, 2, 4, 8, 16 }
    : new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F', 2, 4, 8, 16 };
File.WriteAllBytes(binary, header);
var sha = Convert.ToHexString(SHA256.HashData(header));
var action = new ApprovedToolAction("lint", "studio.tools.execute", ["--literal-fixed"],
    TimeSpan.FromSeconds(3));
var provider = new ApprovedToolProvider("fixture", "1.2.3", sha, install, binary, work, [action]);
var registry = new ApprovedToolRegistry([provider]);
var runner = new FakeRunner((_, _) => Task.FromResult(new ToolProcessResult(0,
    Encoding.UTF8.GetBytes("candidate diagnostics"), [], false)));
var bridge = new ApprovedToolBridge(registry, runner);
var os = OperatingSystem.IsWindows() ? "windows" : "linux";
var binding = new ExternalCapabilityBinding(
    new StudioExternalCapability("fixture", "lint-cap", "1.2.3", os, ["sv"], ["diagnostics"]),
    "lint", "hdl", "rtl", "v1");
var workspace = new ExternalWorkspaceBinding("project-a|snapshot-1", work,
    new HashSet<string>(["hdl"], StringComparer.Ordinal),
    new Dictionary<string, string> { ["rtl"] = "v1" });
using var session = new ApprovedCapabilityPanelSession(registry, bridge, [binding]);
Check(runner.Count == 0, "constructing session never executes a tool");

var noWorkspace = (await session.InspectAsync())[0];
Check(noWorkspace.Availability == ExternalToolAvailability.Unsupported && runner.Count == 0,
    "no accepted workspace means unsupported, not imaginary available");

var revision = session.SwitchWorkspace(workspace);
Check(runner.Count == 0 && !session.ApproveOnce("lint-cap", revision),
    "project switch never auto-runs or implicitly approves an uninspected tool");
var installed = (await session.InspectAsync())[0];
Check(installed.Availability == ExternalToolAvailability.Available &&
    installed.ExecutableSha256 == sha && installed.VersionPin == "1.2.3" &&
    runner.Count == 0, "explicit hash-only probe displays real pinned version/digest");

Check(!session.ApproveOnce("lint-cap", revision - 1),
    "stale user gesture cannot grant approval");
Check(session.ApproveOnce("lint-cap", revision),
    "explicit approval admitted once for accepted revision");
Check((await session.InspectAsync())[0].Consent == ExternalToolConsent.ApprovedOnce,
    "consent state visible without invocation");
session.Revoke("lint-cap");
Check((await session.InspectAsync())[0].Consent == ExternalToolConsent.Revoked &&
    (await session.RunApprovedAsync("lint-cap", revision)).Status == ToolRunStatus.Blocked &&
    runner.Count == 0, "revoke clears unused grant and blocks late UI click");

revision = session.Revision;
Check(session.ApproveOnce("lint-cap", revision),
    "revoke can be followed by another explicit approval");
File.WriteAllBytes(binary, [.. header, (byte)0xff]);
var mismatch = await session.RunApprovedAsync("lint-cap", revision);
Check(mismatch.Status == ToolRunStatus.Blocked && runner.Count == 0 &&
    mismatch.Diagnostic.Contains("pin mismatch", StringComparison.OrdinalIgnoreCase),
    "tool pin mismatch rejected by existing executor before runner");
Check((await session.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked,
    "tool digest mismatch surfaced as Blocked, never Available");
File.WriteAllBytes(binary, header);

session.SetDisabled("lint-cap", true);
Check((await session.InspectAsync())[0] is
    { Availability: ExternalToolAvailability.Blocked, Consent: ExternalToolConsent.Disabled },
    "disabled tool has explicit disabled consent state");
session.SetDisabled("lint-cap", false);
revision = session.Revision;
Check((await session.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
    session.ApproveOnce("lint-cap", revision), "re-enabling requires renewed inspection and consent");
var success = await session.RunApprovedAsync("lint-cap", revision);
Check(success.Status == ToolRunStatus.CompletedUnqualified &&
    success.Diagnostic.Contains("NOT RUN") && runner.Count == 1 &&
    runner.Last!.Arguments.SequenceEqual(["--literal-fixed"]) &&
    runner.Last.WorkingDirectory == work, "one approved exact-argv run remains UNQUALIFIED");
Check((await session.RunApprovedAsync("lint-cap", revision)).Status == ToolRunStatus.Blocked &&
    runner.Count == 1, "one-shot authorization cannot replay");

var pendingRunner = new FakeRunner((_, _) => Task.FromResult(new ToolProcessResult(0,
    Encoding.UTF8.GetBytes("must not run"), [], false)));
using (var leavingPanel = new ApprovedCapabilityPanelSession(registry,
           new ApprovedToolBridge(registry, pendingRunner), [binding]))
{
    var leavingRevision = leavingPanel.SwitchWorkspace(workspace);
    await leavingPanel.InspectAsync();
    Check(leavingPanel.ApproveOnce("lint-cap", leavingRevision),
        "navigation fixture creates a pending one-use approval");
    leavingPanel.Cancel(); // ToolCenterPanel unmount cleanup uses this on the shared host session.
    var afterExit = (await leavingPanel.InspectAsync()).Single();
    var afterExitRun = await leavingPanel.RunApprovedAsync("lint-cap", leavingPanel.Revision);
    Check(afterExit.Consent == ExternalToolConsent.None &&
          afterExitRun.Status == ToolRunStatus.Blocked && pendingRunner.Count == 0,
        "leaving Tool Center clears parent-owned pending consent before remount or Run");
}

// A cancelled runner cannot have a success receipt reinterpreted as proof.
var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var blockingRunner = new FakeRunner(async (_, ct) =>
{
    entered.TrySetResult();
    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes("late"), [], false);
});
var blockingBridge = new ApprovedToolBridge(registry, blockingRunner);
using (var active = new ApprovedCapabilityPanelSession(registry, blockingBridge, [binding]))
{
    var activeRevision = active.SwitchWorkspace(workspace);
    await active.InspectAsync();
    Check(active.ApproveOnce("lint-cap", activeRevision), "running fixture was separately approved");
    var pending = active.RunApprovedAsync("lint-cap", activeRevision);
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
    active.Cancel();
    var cancelled = await pending;
    Check(cancelled.Status == ToolRunStatus.Cancelled && cancelled.ArtifactSha256 is null &&
          cancelled.CapturedStdout.Length == 0,
        "explicit cancel is reported as Cancelled and suppresses late output/evidence");
}

var switched = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var switchRunner = new FakeRunner(async (_, ct) =>
{
    switched.TrySetResult();
    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes("stale"), [], false);
});
using (var active = new ApprovedCapabilityPanelSession(registry,
    new ApprovedToolBridge(registry, switchRunner), [binding]))
{
    var oldRevision = active.SwitchWorkspace(workspace);
    await active.InspectAsync();
    active.ApproveOnce("lint-cap", oldRevision);
    var pending = active.RunApprovedAsync("lint-cap", oldRevision);
    await switched.Task.WaitAsync(TimeSpan.FromSeconds(5));
    active.SwitchWorkspace(workspace with { Identity = "project-b|snapshot-2" });
    var stale = await pending;
    Check(stale.Status == ToolRunStatus.Blocked && stale.ArtifactSha256 is null &&
        !active.ApproveOnce("lint-cap", oldRevision), "project switch cancels stale run and approval");
}

// Graphviz capability readiness must include the host-owned runtime map. This
// fixture uses only a copied apphost and inert config bytes; no Graphviz runs.
var graphvizRoot = Path.Combine(root, "graphviz-install");
var graphvizBin = Path.Combine(graphvizRoot, "bin");
var graphvizPluginRoot = Path.Combine(graphvizRoot, "lib", "graphviz");
Directory.CreateDirectory(graphvizBin);
Directory.CreateDirectory(graphvizPluginRoot);
var graphvizExe = Path.Combine(graphvizBin, "dot.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native fixture apphost required."), graphvizExe);
var graphvizConfig = Path.Combine(graphvizPluginRoot, "config6");
await File.WriteAllTextAsync(graphvizConfig, "fixture plugin index\n");
var graphvizSnapshot = await GraphvizRuntimeSnapshot.CaptureAsync(graphvizExe, graphvizPluginRoot);
var graphvizRuntime = new GraphvizRuntimeProfile(graphvizPluginRoot,
    graphvizSnapshot.FileSha256, graphvizSnapshot.IdentitySha256);
var graphvizVersion = "graphviz-fixture-1";
var graphvizPin = new ExternalToolProfileEntry("graphviz", graphvizVersion, graphvizExe,
    graphvizSnapshot.FileSha256["bin/dot.exe"]);
var graphvizProfile = new ExternalToolProfile(Path.Combine(root, "installation-report.json"),
    [graphvizPin], ExecutionLimits: ExternalToolExecutionLimitDefaults.Create(),
    GraphvizRuntime: graphvizRuntime);
var graphvizRunner = new FakeRunner((_, _) => Task.FromResult(new ToolProcessResult(0, [], [], false)));
var graphvizHost = ExternalToolHostSession.Create(graphvizProfile, work, graphvizRunner);
var graphvizCapability = new StudioExternalCapability("graphviz", "graphviz-version", graphvizVersion,
    os, ["dot"], ["version"]);
var graphvizBinding = new ExternalCapabilityBinding(graphvizCapability, "version");
using (var graphvizPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(graphvizHost, [graphvizBinding]))
{
    graphvizPanel.SwitchWorkspace(workspace);
    var current = (await graphvizPanel.InspectAsync())[0];
    Check(current.Availability == ExternalToolAvailability.Available && graphvizRunner.Count == 0,
        "Graphviz catalog readiness accepts current host-owned runtime map without execution");

    var missingRuntimeHost = ExternalToolHostSession.Create(graphvizProfile with { GraphvizRuntime = null }, work, graphvizRunner);
    using var missingRuntimePanel = ApprovedCapabilityPanelSession.CreateFromHostSession(missingRuntimeHost, [graphvizBinding]);
    missingRuntimePanel.SwitchWorkspace(workspace);
    Check((await missingRuntimePanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
          !missingRuntimePanel.ApproveOnce(graphvizCapability.CapabilityId, missingRuntimePanel.Revision),
        "Graphviz catalog blocks a pinned executable without the host runtime map");

    var malformedGraphvizHashes = new Dictionary<string, string>(graphvizRuntime.FileSha256, StringComparer.Ordinal)
        { ["plugins/config6"] = "not-a-sha256" };
    var malformedGraphvizHost = ExternalToolHostSession.Create(graphvizProfile with
    {
        GraphvizRuntime = graphvizRuntime with { FileSha256 = malformedGraphvizHashes }
    }, work, graphvizRunner);
    using var malformedGraphvizPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(malformedGraphvizHost, [graphvizBinding]);
    malformedGraphvizPanel.SwitchWorkspace(workspace);
    Check((await malformedGraphvizPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
          graphvizRunner.Count == 0,
        "Graphviz malformed runtime hash fails closed without throwing or running");

    await File.AppendAllTextAsync(graphvizConfig, "stale\n");
    var staleRuntime = (await graphvizPanel.InspectAsync())[0];
    Check(staleRuntime.Availability == ExternalToolAvailability.Blocked &&
          staleRuntime.Diagnostic.Contains("runtime", StringComparison.OrdinalIgnoreCase) && graphvizRunner.Count == 0,
        "Graphviz catalog detects stale plugin/config bytes before approval");
    await File.WriteAllTextAsync(graphvizConfig, "fixture plugin index\n");

    var refreshed = (await graphvizPanel.InspectAsync())[0];
    var approvedRevision = graphvizPanel.Revision;
    Check(refreshed.Availability == ExternalToolAvailability.Available &&
          graphvizPanel.ApproveOnce(graphvizCapability.CapabilityId, approvedRevision),
        "Graphviz current runtime receives an explicit one-shot panel approval");
    await File.AppendAllTextAsync(graphvizConfig, "changed after approval\n");
    var staleAfterApproval = await graphvizPanel.RunApprovedAsync(graphvizCapability.CapabilityId, approvedRevision);
    Check(staleAfterApproval.Status == ToolRunStatus.Blocked &&
          staleAfterApproval.Diagnostic.Contains("stale after approval", StringComparison.OrdinalIgnoreCase) &&
          !graphvizPanel.ApproveOnce(graphvizCapability.CapabilityId, approvedRevision) && graphvizRunner.Count == 0,
        "Graphviz runtime stale after approval consumes grant and refuses before runner");
    await File.WriteAllTextAsync(graphvizConfig, "fixture plugin index\n");
}
var renderBinding = graphvizBinding with { ActionId = "render" };
using (var graphvizRenderPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(graphvizHost, [renderBinding]))
{
    graphvizRenderPanel.SwitchWorkspace(workspace);
    Check((await graphvizRenderPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
          !graphvizRenderPanel.ApproveOnce(graphvizCapability.CapabilityId, graphvizRenderPanel.Revision) && graphvizRunner.Count == 0,
        "generic capability panel cannot route Graphviz render around the sanitizing host");
}

// CIRCT readiness and execution must use the same host runtime pins and the
// dedicated exact-version probe; generic raw output is never enough.
var circtRoot = Path.Combine(root, "circt-install");
var circtBin = Path.Combine(circtRoot, "bin");
Directory.CreateDirectory(circtBin);
var circtExe = Path.Combine(circtBin, "circt-opt.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native fixture apphost required."), circtExe);
var circtDll = Path.Combine(circtBin, "fixture-runtime.dll");
byte[] circtDllBytes;
if (OperatingSystem.IsWindows())
{
    circtDllBytes = await File.ReadAllBytesAsync(Path.Combine(Environment.SystemDirectory, "kernel32.dll"));
    await File.WriteAllBytesAsync(circtDll, circtDllBytes);
}
else
{
    circtDllBytes = Encoding.UTF8.GetBytes("inert CIRCT runtime fixture");
    await File.WriteAllBytesAsync(circtDll, circtDllBytes);
}
var circtSnapshot = await CirctRuntimeSnapshot.CaptureAsync(circtExe, circtBin);
var circtVersion = "circt-fixture-1";
var circtPin = new ExternalToolProfileEntry("circt", circtVersion, circtExe,
    circtSnapshot.FileSha256["circt-opt.exe"]);
var circtRuntime = new CirctRuntimeProfile(circtBin, circtSnapshot.FileSha256, circtSnapshot.IdentitySha256);
var circtProfile = new ExternalToolProfile(Path.Combine(root, "installation-report.json"),
    [circtPin], ExecutionLimits: ExternalToolExecutionLimitDefaults.Create(), CirctRuntime: circtRuntime);
string circtOutput = "CIRCT " + circtVersion + Environment.NewLine;
bool mutateCirctRuntimeDuringRun = false;
var circtRunner = new FakeRunner(async (_, _) =>
{
    if (mutateCirctRuntimeDuringRun) await File.AppendAllTextAsync(circtDll, "changed while running");
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes(circtOutput), [], false);
});
var circtHost = ExternalToolHostSession.Create(circtProfile, work, circtRunner);
var circtCapability = new StudioExternalCapability("circt", "circt-version", circtVersion,
    os, ["circt"], ["version"]);
var circtBinding = new ExternalCapabilityBinding(circtCapability, "version");
using (var circtPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(circtHost, [circtBinding]))
{
    circtPanel.SwitchWorkspace(workspace);
    Check((await circtPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          circtRunner.Count == 0,
        "CIRCT catalog readiness accepts current host-owned runtime map without execution");

    var missingRuntimeHost = ExternalToolHostSession.Create(circtProfile with { CirctRuntime = null }, work, circtRunner);
    using var missingRuntimePanel = ApprovedCapabilityPanelSession.CreateFromHostSession(missingRuntimeHost, [circtBinding]);
    missingRuntimePanel.SwitchWorkspace(workspace);
    Check((await missingRuntimePanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
          !missingRuntimePanel.ApproveOnce(circtCapability.CapabilityId, missingRuntimePanel.Revision),
        "CIRCT catalog blocks a pinned executable without the host runtime map");

    var malformedCirctHashes = new Dictionary<string, string>(circtRuntime.FileSha256, StringComparer.Ordinal)
        { ["fixture-runtime.dll"] = "not-a-sha256" };
    var malformedCirctProfile = circtProfile with
    {
        CirctRuntime = circtRuntime with { FileSha256 = malformedCirctHashes }
    };
    var malformedCirctHost = ExternalToolHostSession.Create(malformedCirctProfile, work, circtRunner);
    using var malformedCirctPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(malformedCirctHost, [circtBinding]);
    malformedCirctPanel.SwitchWorkspace(workspace);
    Check((await malformedCirctPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
          circtRunner.Count == 0,
        "CIRCT malformed direct runtime hash fails closed without throwing or running");

    await File.AppendAllTextAsync(circtDll, "stale");
    Check((await circtPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
          circtRunner.Count == 0,
        "CIRCT catalog detects stale runtime DLL bytes before approval");
    await File.WriteAllBytesAsync(circtDll, circtDllBytes);

    var current = (await circtPanel.InspectAsync())[0];
    var approvedRevision = circtPanel.Revision;
    Check(current.Availability == ExternalToolAvailability.Available &&
          circtPanel.ApproveOnce(circtCapability.CapabilityId, approvedRevision),
        "CIRCT current runtime receives an explicit one-shot panel approval");
    await File.AppendAllTextAsync(circtDll, "stale after approval");
    var staleAfterApproval = await circtPanel.RunApprovedAsync(circtCapability.CapabilityId, approvedRevision);
    Check(staleAfterApproval.Status == ToolRunStatus.Blocked && circtRunner.Count == 0 &&
          !circtPanel.ApproveOnce(circtCapability.CapabilityId, approvedRevision),
        "CIRCT runtime stale after approval consumes grant and refuses before runner");
    await File.WriteAllBytesAsync(circtDll, circtDllBytes);

    var wrongVersionRevision = circtPanel.Revision;
    Check((await circtPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          circtPanel.ApproveOnce(circtCapability.CapabilityId, wrongVersionRevision),
        "CIRCT wrong-version fixture is separately approved");
    circtOutput = "CIRCT different-version\n";
    var wrongVersion = await circtPanel.RunApprovedAsync(circtCapability.CapabilityId, wrongVersionRevision);
    Check(wrongVersion.Status == ToolRunStatus.Blocked && circtRunner.Count == 1 &&
          circtRunner.Last!.Arguments.SequenceEqual(["--version"]),
        "CIRCT panel run routes through fixed exact-version probe and rejects wrong output");

    var correctVersionRevision = circtPanel.Revision;
    Check((await circtPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          circtPanel.ApproveOnce(circtCapability.CapabilityId, correctVersionRevision),
        "CIRCT exact-version fixture receives a fresh approval");
    circtOutput = "CIRCT " + circtVersion + Environment.NewLine;
    var correctVersion = await circtPanel.RunApprovedAsync(circtCapability.CapabilityId, correctVersionRevision);
    Check(correctVersion.Status == ToolRunStatus.CompletedUnqualified && circtRunner.Count == 2 &&
          correctVersion.Diagnostic.Contains("Observed expected CIRCT version", StringComparison.Ordinal),
        "CIRCT panel returns only the dedicated probe's exact unqualified version observation");

    var mutationRevision = circtPanel.Revision;
    Check((await circtPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          circtPanel.ApproveOnce(circtCapability.CapabilityId, mutationRevision),
        "CIRCT in-run mutation fixture receives a fresh approval");
    mutateCirctRuntimeDuringRun = true;
    var changedDuringRun = await circtPanel.RunApprovedAsync(circtCapability.CapabilityId, mutationRevision);
    mutateCirctRuntimeDuringRun = false;
    Check(changedDuringRun.Status == ToolRunStatus.Blocked && circtRunner.Count == 3 &&
          changedDuringRun.Diagnostic.Contains("changed during version inspection", StringComparison.Ordinal),
        "CIRCT dedicated probe refuses a runtime mutation observed after process completion");
    await File.WriteAllBytesAsync(circtDll, circtDllBytes);
}

// firtool is a distinct pinned executable and dependency snapshot, never a circt-opt alias.
var firtoolRoot = Path.Combine(root, "firtool-install");
var firtoolBin = Path.Combine(firtoolRoot, "bin");
Directory.CreateDirectory(firtoolBin);
var firtoolExe = Path.Combine(firtoolBin, "firtool.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native fixture apphost required."), firtoolExe);
var firtoolDll = Path.Combine(firtoolBin, "fixture-firtool.dll");
byte[] firtoolDllBytes;
if (OperatingSystem.IsWindows())
{
    firtoolDllBytes = await File.ReadAllBytesAsync(Path.Combine(Environment.SystemDirectory, "kernel32.dll"));
    await File.WriteAllBytesAsync(firtoolDll, firtoolDllBytes);
}
else
{
    firtoolDllBytes = Encoding.UTF8.GetBytes("inert firtool runtime fixture");
    await File.WriteAllBytesAsync(firtoolDll, firtoolDllBytes);
}
var firtoolSnapshot = await CirctFirtoolRuntimeSnapshot.CaptureAsync(firtoolExe, firtoolBin);
var firtoolRuntime = new CirctFirtoolRuntimeProfile(firtoolBin, firtoolSnapshot.FileSha256,
    firtoolSnapshot.IdentitySha256);
var firtoolPin = new ExternalToolProfileEntry("circt-firtool", CirctFirtoolVersionProbe.ExpectedRelease,
    firtoolExe, firtoolSnapshot.FileSha256["firtool.exe"]);
var firtoolLimits = new Dictionary<string, ApprovedToolExecutionLimits>(ExternalToolExecutionLimitDefaults.Create(),
    StringComparer.Ordinal)
{
    ["circt-firtool"] = new(250, 16 * 1024, 1024, 1024 * 1024)
};
var firtoolProfile = new ExternalToolProfile(Path.Combine(root, "installation-report.json"),
    [firtoolPin], ExecutionLimits: firtoolLimits, CirctFirtoolRuntime: firtoolRuntime);
int firtoolCalls = 0;
bool mutateFirtoolRuntimeDuringRun = false;
bool delayFirtoolRunner = false;
bool wrongFirtoolOutput = false;
var firtoolRunner = new FakeRunner(async (launch, token) =>
{
    firtoolCalls++;
    if (mutateFirtoolRuntimeDuringRun) await File.AppendAllTextAsync(firtoolDll, "changed during run", token);
    if (delayFirtoolRunner) await Task.Delay(TimeSpan.FromSeconds(5), token);
    Check(Path.GetFileName(launch.ExecutablePath).Equals("firtool.exe", StringComparison.OrdinalIgnoreCase) &&
          launch.Arguments.SequenceEqual(["--version"]),
        "firtool runner receives its exact provider identity and fixed version argv");
    return new ToolProcessResult(0, Encoding.UTF8.GetBytes(wrongFirtoolOutput
        ? "CIRCT different-version\n" : "CIRCT " + CirctFirtoolVersionProbe.ExpectedRelease + "\n"), [], false);
});
var firtoolHost = ExternalToolHostSession.Create(firtoolProfile, work, firtoolRunner);
var firtoolCapability = new StudioExternalCapability("circt-firtool", "circt-firtool-version",
    CirctFirtoolVersionProbe.ExpectedRelease, os, ["circt-firtool"], ["version"]);
var firtoolBinding = new ExternalCapabilityBinding(firtoolCapability, "version");
var directFirtoolProbe = new CirctFirtoolVersionProbe(firtoolHost);
Check((await directFirtoolProbe.RunAsync(userApproved: false)).Status == ToolRunStatus.Blocked && firtoolCalls == 0,
    "firtool version probe refuses without explicit approval");
using (var firtoolPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(firtoolHost, [firtoolBinding]))
{
    firtoolPanel.SwitchWorkspace(workspace);
    var firtoolInspection = (await firtoolPanel.InspectAsync())[0];
    Check(firtoolInspection.Availability == ExternalToolAvailability.Available && firtoolCalls == 0,
        "firtool catalog readiness hashes separate executable and direct DLL pins without execution: " + firtoolInspection.Diagnostic);
    var missingFirtoolRuntime = ExternalToolHostSession.Create(
        firtoolProfile with { CirctFirtoolRuntime = null }, work, firtoolRunner);
    using (var missingPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(missingFirtoolRuntime, [firtoolBinding]))
    {
        missingPanel.SwitchWorkspace(workspace);
        Check((await missingPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked &&
              !missingPanel.ApproveOnce(firtoolCapability.CapabilityId, missingPanel.Revision),
            "firtool profile pin without its typed runtime map is blocked");
    }
    var malformedFirtoolHashes = new Dictionary<string, string>(firtoolRuntime.FileSha256, StringComparer.Ordinal)
        { ["fixture-firtool.dll"] = "not-a-sha256" };
    var malformedFirtoolHost = ExternalToolHostSession.Create(firtoolProfile with
    {
        CirctFirtoolRuntime = firtoolRuntime with { FileSha256 = malformedFirtoolHashes }
    }, work, firtoolRunner);
    using (var malformedPanel = ApprovedCapabilityPanelSession.CreateFromHostSession(malformedFirtoolHost, [firtoolBinding]))
    {
        malformedPanel.SwitchWorkspace(workspace);
        Check((await malformedPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Blocked && firtoolCalls == 0,
            "malformed firtool runtime map fails closed without throwing or running");
    }
    long firtoolRevision = firtoolPanel.Revision;
    Check((await firtoolPanel.RunApprovedAsync(firtoolCapability.CapabilityId, firtoolRevision)).Status == ToolRunStatus.Blocked &&
          firtoolCalls == 0, "firtool panel does not run without one-use approval");
    Check(firtoolPanel.ApproveOnce(firtoolCapability.CapabilityId, firtoolRevision),
        "firtool user gesture grants one explicit version inspection");
    await File.AppendAllTextAsync(firtoolDll, "stale before approval consumption");
    var staleFirtool = await firtoolPanel.RunApprovedAsync(firtoolCapability.CapabilityId, firtoolRevision);
    Check(staleFirtool.Status == ToolRunStatus.Blocked && firtoolCalls == 0,
        "firtool runtime mutation after approval is detected before process start");
    await File.WriteAllBytesAsync(firtoolDll, firtoolDllBytes);

    firtoolRevision = firtoolPanel.Revision;
    Check((await firtoolPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          firtoolPanel.ApproveOnce(firtoolCapability.CapabilityId, firtoolRevision),
        "current firtool identity receives a fresh approval");
    wrongFirtoolOutput = true;
    var wrongFirtoolVersion = await firtoolPanel.RunApprovedAsync(firtoolCapability.CapabilityId, firtoolRevision);
    Check(wrongFirtoolVersion.Status == ToolRunStatus.Blocked && firtoolCalls == 1,
        "firtool probe refuses a wrong observed version");

    wrongFirtoolOutput = false;
    firtoolRevision = firtoolPanel.Revision;
    Check((await firtoolPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          firtoolPanel.ApproveOnce(firtoolCapability.CapabilityId, firtoolRevision),
        "firtool exact-version run requires a separate approval");
    var exactFirtoolVersion = await firtoolPanel.RunApprovedAsync(firtoolCapability.CapabilityId, firtoolRevision);
    Check(exactFirtoolVersion.Status == ToolRunStatus.CompletedUnqualified && firtoolCalls == 2,
        "firtool exact version returns only an unqualified observation");

    firtoolRevision = firtoolPanel.Revision;
    Check((await firtoolPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          firtoolPanel.ApproveOnce(firtoolCapability.CapabilityId, firtoolRevision),
        "firtool in-run mutation check receives explicit approval");
    mutateFirtoolRuntimeDuringRun = true;
    var firtoolChangedDuringRun = await firtoolPanel.RunApprovedAsync(firtoolCapability.CapabilityId, firtoolRevision);
    mutateFirtoolRuntimeDuringRun = false;
    Check(firtoolChangedDuringRun.Status == ToolRunStatus.Blocked && firtoolCalls == 3 &&
          firtoolChangedDuringRun.Diagnostic.Contains("changed during version inspection", StringComparison.Ordinal),
        "firtool runtime mutation observed after process completion is blocked");
    await File.WriteAllBytesAsync(firtoolDll, firtoolDllBytes);

    firtoolRevision = firtoolPanel.Revision;
    Check((await firtoolPanel.InspectAsync())[0].Availability == ExternalToolAvailability.Available &&
          firtoolPanel.ApproveOnce(firtoolCapability.CapabilityId, firtoolRevision),
        "firtool bounded timeout check receives explicit approval");
    delayFirtoolRunner = true;
    var timedFirtool = await firtoolPanel.RunApprovedAsync(firtoolCapability.CapabilityId, firtoolRevision);
    delayFirtoolRunner = false;
    Check(timedFirtool.Status == ToolRunStatus.TimedOut && firtoolCalls == 4,
        "firtool version action respects the tighter local timeout limit");

    using var canceledFirtool = new CancellationTokenSource();
    canceledFirtool.Cancel();
    try
    {
        await directFirtoolProbe.RunAsync(userApproved: true, canceledFirtool.Token);
        Check(false, "firtool version probe observes pre-start cancellation");
    }
    catch (OperationCanceledException) { Check(firtoolCalls == 4, "firtool version probe observes pre-start cancellation"); }
}
try { await CirctFirtoolRuntimeSnapshot.CaptureAsync(circtExe, firtoolBin); Check(false, "firtool runtime rejects circt-opt alias"); }
catch (InvalidDataException) { Check(true, "firtool runtime rejects circt-opt alias"); }
try { await CirctFirtoolRuntimeSnapshot.CaptureAsync(firtoolExe, circtBin); Check(false, "firtool runtime rejects unrelated bin"); }
catch (InvalidDataException) { Check(true, "firtool runtime rejects unrelated bin"); }

// Verible lint/format adapters can share the host-owned registry and one-use bridge.
// The native apphost copies below are inert identity fixtures; the injected runner is fake.
var veribleRoot = Path.Combine(root, "verible-install");
Directory.CreateDirectory(veribleRoot);
var lintExe = Path.Combine(veribleRoot, "verible-verilog-lint.exe");
var formatExe = Path.Combine(veribleRoot, "verible-verilog-format.exe");
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native fixture apphost required."), lintExe);
File.Copy(Environment.ProcessPath ?? throw new InvalidOperationException("Native fixture apphost required."), formatExe);
var veribleVersion = "v0.0-fixture-1";
var lintPin = new ExternalToolProfileEntry("verible", veribleVersion, lintExe,
    Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(lintExe))));
var formatPin = new ExternalToolProfileEntry("verible-format", veribleVersion, formatExe,
    Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(formatExe))));
var veribleProfile = new ExternalToolProfile(Path.Combine(root, "installation-report.json"),
    [lintPin, formatPin], ExecutionLimits: ExternalToolExecutionLimitDefaults.Create());
int veribleCalls = 0;
bool wrongVeribleVersion = false;
bool oversizedVeribleFormatOutput = false;
var veribleRunner = new FakeRunner((launch, _) =>
{
    veribleCalls++;
    if (launch.Arguments.SequenceEqual(["--version"], StringComparer.Ordinal))
        return Task.FromResult(new ToolProcessResult(0,
            Encoding.UTF8.GetBytes("Version\t" + (wrongVeribleVersion ? "wrong-version" : veribleVersion) + "\n"), [], false));
    if (launch.Arguments.Contains("--ruleset=default", StringComparer.Ordinal))
        return Task.FromResult(new ToolProcessResult(0, [], [], false));
    if (launch.Arguments.Contains("--inplace=false", StringComparer.Ordinal))
        return Task.FromResult(new ToolProcessResult(0, oversizedVeribleFormatOutput
            ? new byte[1024 * 1024 + 1]
            : Encoding.UTF8.GetBytes("module fixture; endmodule\n"), [], false));
    throw new InvalidOperationException("Unexpected Verible arguments reached the fake runner.");
});
var veribleHost = ExternalToolHostSession.Create(veribleProfile, work, veribleRunner);
Check(veribleHost.Registry.TryGet("verible", out var sharedLint) &&
      sharedLint.Actions.ContainsKey("lint") && sharedLint.Actions.ContainsKey("version") &&
      veribleHost.Registry.TryGet("verible-format", out var sharedFormat) &&
      sharedFormat.Actions.ContainsKey("preview"),
    "profile-pinned Verible lint and formatter are registered with fixed shared-host actions");
var veribleProbe = new VeribleVersionProbe(veribleHost);
Check((await veribleProbe.RunAsync("verible", userApproved: false)).Status == ToolRunStatus.Blocked &&
      veribleCalls == 0, "Verible version probe refuses without explicit approval");
if (OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64)
{
    var lintVersionProbe = await veribleProbe.RunAsync("verible", userApproved: true);
    var formatVersionProbe = await veribleProbe.RunAsync("verible-format", userApproved: true);
    Check(lintVersionProbe.MatchesExpected && formatVersionProbe.MatchesExpected && veribleCalls == 2 &&
          lintVersionProbe.Status == ToolRunStatus.CompletedUnqualified &&
          formatVersionProbe.Status == ToolRunStatus.CompletedUnqualified,
        "both Verible profile pins use exact-version actions through the shared one-use bridge");
    wrongVeribleVersion = true;
    var wrongVeribleProbe = await veribleProbe.RunAsync("verible", userApproved: true);
    wrongVeribleVersion = false;
    Check(!wrongVeribleProbe.MatchesExpected && wrongVeribleProbe.Status == ToolRunStatus.Blocked && veribleCalls == 3,
        "Verible version observation blocks output that disagrees with the operator pin");
    var cancelledVeribleEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var cancelledVeribleRunner = new FakeRunner(async (_, token) =>
    {
        cancelledVeribleEntered.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new ToolProcessResult(0, [], [], false);
    });
    var cancelledVeribleHost = ExternalToolHostSession.Create(veribleProfile, work, cancelledVeribleRunner);
    using (var cancelledVerible = new CancellationTokenSource())
    {
        var knownVeribleStages = Directory.GetDirectories(Path.GetTempPath(), "cw-verible-*")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Task<VeribleVersionProbeReceipt> pendingProbe = new VeribleVersionProbe(cancelledVeribleHost)
            .RunAsync("verible", userApproved: true, cancelledVerible.Token);
        await cancelledVeribleEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancelledVerible.Cancel();
        var cancelledReceipt = await pendingProbe;
        var leakedVeribleStages = Directory.GetDirectories(Path.GetTempPath(), "cw-verible-*")
            .Where(path => !knownVeribleStages.Contains(path)).ToArray();
        Check(cancelledReceipt.Status == ToolRunStatus.Cancelled && leakedVeribleStages.Length == 0,
            "shared Verible version action supports cancellation and removes its temporary stage");
    }
}
string veribleSource = Path.Combine(work, "shared-verible.sv");
await File.WriteAllTextAsync(veribleSource, "module fixture; endmodule\n", new UTF8Encoding(false));
if (OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64)
{
    var sharedLintResult = await VeribleLint.CreateForHostSession(veribleHost).RunAsync(
        new VeriblePin(lintExe, veribleVersion, lintPin.ExecutableSha256), veribleSource, userApproved: true);
    Check(sharedLintResult.Status == ToolRunStatus.CompletedUnqualified && veribleCalls == 5 &&
          sharedLintResult.SourceSha256 is not null,
        "Verible lint runs its immutable input-tree actions on the shared host bridge");
    var capturedBytes = Encoding.UTF8.GetBytes("module captured_fixture; endmodule\n");
    string capturedSha = Convert.ToHexString(SHA256.HashData(capturedBytes));
    var capturedLintTask = VeribleLint.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(lintExe, veribleVersion, lintPin.ExecutableSha256), capturedBytes,
        capturedSha, userApproved: true);
    Array.Fill(capturedBytes, (byte)0xFF);
    var capturedLint = await capturedLintTask;
    Check(capturedLint.Status == ToolRunStatus.CompletedUnqualified && veribleCalls == 7 &&
          capturedLint.SourceSha256 == capturedSha && capturedLint.Findings?.Count == 0,
        "captured Verible lint uses a private immutable copy bound to the accepted source SHA");

    int inputBindingCalls = 0;
    var inputBindingAction = new ApprovedToolAction("run", "input-binding-test", ["fixed"],
        TimeSpan.FromSeconds(5), 4096);
    var inputBindingProvider = new ApprovedToolProvider("input-binding-test", "fixture",
        firtoolPin.ExecutableSha256, firtoolBin, firtoolExe, work, [inputBindingAction]);
    var inputBindingBridge = new ApprovedToolBridge(new ApprovedToolRegistry([inputBindingProvider]),
        new FakeRunner((_, _) =>
        {
            inputBindingCalls++;
            return Task.FromResult(new ToolProcessResult(0, Encoding.UTF8.GetBytes("ok\n"), [], false));
        }));
    var approvedTree = new AppContainerInputTreeManifest(
        new Dictionary<string, string> { ["input.sv"] = new string('A', 64) }, [""]);
    var alteredTree = new AppContainerInputTreeManifest(
        new Dictionary<string, string> { ["input.sv"] = new string('B', 64) }, [""]);
    Check(approvedTree.IdentitySha256 != alteredTree.IdentitySha256,
        "AppContainer input-tree identity changes when any staged file digest changes");
    var orderedTreeA = new AppContainerInputTreeManifest(
        new Dictionary<string, string> { ["z.sv"] = new string('C', 64), ["a.sv"] = new string('D', 64) },
        ["", "nested"]);
    var orderedTreeB = new AppContainerInputTreeManifest(
        new Dictionary<string, string> { ["a.sv"] = new string('D', 64), ["z.sv"] = new string('C', 64) },
        ["nested", ""]);
    Check(orderedTreeA.IdentitySha256 == orderedTreeB.IdentitySha256,
        "input-tree identity is deterministic across file and directory enumeration order");
    var mutablePins = new Dictionary<string, string> { ["input.sv"] = new string('E', 64) };
    var copiedTree = new AppContainerInputTreeManifest(mutablePins, [""]);
    string copiedTreeIdentity = copiedTree.IdentitySha256;
    mutablePins["input.sv"] = new string('F', 64);
    Check(copiedTree.IdentitySha256 == copiedTreeIdentity && copiedTree.FileSha256["input.sv"] == new string('E', 64),
        "input-tree identity is insulated from caller mutation after manifest construction");
    var inputBoundRequest = approvedTree.Bind(new StudioToolRequest("input-binding-test", ["fixed"], work,
        TimeSpan.FromSeconds(5)));
    inputBindingBridge.ApprovalGate.ApproveOnce(inputBoundRequest, inputBindingAction.Id, inputBindingAction.Permission);
    var mismatchedTreeReceipt = await inputBindingBridge.Executor.RunDetailedWithInputTreeAsync(inputBoundRequest, alteredTree);
    Check(mismatchedTreeReceipt.Status == ToolRunStatus.Blocked && inputBindingCalls == 0,
        "one-use approval bound to an input-tree digest blocks a substituted tree before runner invocation");
    inputBindingBridge.ApprovalGate.ApproveOnce(inputBoundRequest, inputBindingAction.Id, inputBindingAction.Permission);
    var exactTreeReceipt = await inputBindingBridge.Executor.RunDetailedWithInputTreeAsync(inputBoundRequest, approvedTree);
    Check(exactTreeReceipt.Status == ToolRunStatus.CompletedUnqualified && inputBindingCalls == 1,
        "the same exact input tree is admitted only after a fresh one-use approval");
    var capturedMismatch = await VeribleLint.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(lintExe, veribleVersion, lintPin.ExecutableSha256),
        Encoding.UTF8.GetBytes("module changed; endmodule\n"), new string('0', 64), userApproved: true);
    var capturedDenied = await VeribleLint.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(lintExe, veribleVersion, lintPin.ExecutableSha256),
        Encoding.UTF8.GetBytes("module denied; endmodule\n"),
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("module denied; endmodule\n"))),
        userApproved: false);
    Check(capturedMismatch.Status == ToolRunStatus.Blocked &&
          capturedDenied.Status == ToolRunStatus.Blocked && veribleCalls == 7,
        "captured Verible lint refuses wrong artifact SHA and missing user consent before runner");
    var sharedFormatResult = await VeribleFormat.CreateForHostSession(veribleHost).RunAsync(
        new VeriblePin(formatExe, veribleVersion, formatPin.ExecutableSha256), veribleSource, userApproved: true);
    Check(sharedFormatResult.Status == ToolRunStatus.CompletedUnqualified && veribleCalls == 9 &&
          sharedFormatResult.Preview == "module fixture; endmodule\n" &&
          await File.ReadAllTextAsync(veribleSource) == "module fixture; endmodule\n",
        "Verible formatter uses the shared bridge and preserves the selected source");
    var capturedFormatBytes = Encoding.UTF8.GetBytes("module fixture; endmodule\n");
    string capturedFormatSha = Convert.ToHexString(SHA256.HashData(capturedFormatBytes));
    var capturedFormatTask = VeribleFormat.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(formatExe, veribleVersion, formatPin.ExecutableSha256), capturedFormatBytes,
        capturedFormatSha, userApproved: true);
    Array.Fill(capturedFormatBytes, (byte)0xFF);
    var capturedFormat = await capturedFormatTask;
    Check(capturedFormat.Status == ToolRunStatus.CompletedUnqualified && veribleCalls == 11 &&
          capturedFormat.SourceSha256 == capturedFormatSha &&
          capturedFormat.Preview == "module fixture; endmodule\n" &&
          await File.ReadAllTextAsync(veribleSource) == "module fixture; endmodule\n",
        "captured Verible format preview uses private admitted bytes and preserves the original source");
    oversizedVeribleFormatOutput = true;
    var oversizedFormat = await VeribleFormat.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(formatExe, veribleVersion, formatPin.ExecutableSha256),
        Encoding.UTF8.GetBytes("module fixture; endmodule\n"), capturedFormatSha, userApproved: true);
    oversizedVeribleFormatOutput = false;
    Check(oversizedFormat.Status == ToolRunStatus.OutputLimitExceeded && oversizedFormat.Preview is null &&
          veribleCalls == 13 && await File.ReadAllTextAsync(veribleSource) == "module fixture; endmodule\n",
        "Verible formatter refuses output over the host limit and returns no partial preview");
    var capturedFormatMismatch = await VeribleFormat.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(formatExe, veribleVersion, formatPin.ExecutableSha256),
        Encoding.UTF8.GetBytes("module altered; endmodule\n"), capturedFormatSha, userApproved: true);
    var capturedFormatDenied = await VeribleFormat.CreateForHostSession(veribleHost).RunCapturedAsync(
        new VeriblePin(formatExe, veribleVersion, formatPin.ExecutableSha256),
        Encoding.UTF8.GetBytes("module denied; endmodule\n"),
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("module denied; endmodule\n"))),
        userApproved: false);
    Check(capturedFormatMismatch.Status == ToolRunStatus.Blocked &&
          capturedFormatDenied.Status == ToolRunStatus.Blocked && veribleCalls == 13,
        "captured Verible formatting refuses changed source SHA and missing explicit consent before runner");
}
var mismatchedFormatter = ExternalToolHostSession.Create(veribleProfile with
{
    Tools = [lintPin, formatPin with { Version = "different-version" }]
}, work, veribleRunner);
Check(mismatchedFormatter.Registry.TryGet("verible", out _) &&
      !mismatchedFormatter.Registry.TryGet("verible-format", out _) &&
      mismatchedFormatter.VeribleConfigurationProblem is not null,
    "shared host omits a formatter whose pin disagrees with its lint sibling");
var formatterOnly = ExternalToolHostSession.Create(veribleProfile with { Tools = [formatPin] }, work, veribleRunner);
Check(!formatterOnly.Registry.TryGet("verible-format", out _) &&
      formatterOnly.VeribleConfigurationProblem is not null,
    "shared host does not register an orphaned formatter without the pinned lint sibling");

// Icarus compile-only checks consume the accepted artifact snapshot with a fixed
// null target. The fake runner proves policy/approval wiring; no Icarus binary runs.
if (OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64)
{
    string iverilogRoot = Path.Combine(root, "iverilog-install");
    string iverilogBin = Path.Combine(iverilogRoot, "bin");
    Directory.CreateDirectory(iverilogBin);
    string iverilogExe = Path.Combine(iverilogBin, "iverilog.exe");
    File.Copy(Environment.ProcessPath!, iverilogExe);
    string iverilogSha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(iverilogExe)));
    const string iverilogVersion = "fixture-oss-cad-release";
    var iverilogEntry = new ExternalToolProfileEntry("iverilog", iverilogVersion, iverilogExe, iverilogSha);
    var runtimeFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        { ["bin/iverilog.exe"] = iverilogSha };
    var runtime = new IverilogRuntimeProfile(iverilogRoot, runtimeFiles,
        IverilogRuntimeSnapshot.ComputeIdentity(runtimeFiles), iverilogVersion);
    var iverilogProfile = new ExternalToolProfile(Path.Combine(root, "iverilog-report.json"),
        [iverilogEntry], IverilogRuntime: runtime,
        ExecutionLimits: ExternalToolExecutionLimitDefaults.Create());
    int iverilogCalls = 0;
    bool rejectIverilog = false;
    var iverilogRunner = new FakeRunner((launch, _) =>
    {
        iverilogCalls++;
        bool exact = launch.Arguments.SequenceEqual(["-g2012", "-tnull", "input.sv"], StringComparer.Ordinal) &&
            launch.AppContainerInputTree is { FileSha256.Count: 1 } tree &&
            tree.FileSha256.ContainsKey("input.sv") &&
            File.Exists(Path.Combine(launch.WorkingDirectory, "input.sv"));
        if (!exact) throw new InvalidOperationException("Icarus action was not the fixed compile-only input-tree operation.");
        return Task.FromResult(new ToolProcessResult(rejectIverilog ? 1 : 0,
            rejectIverilog ? Encoding.UTF8.GetBytes("stdout: compile rejected\n") : Encoding.UTF8.GetBytes(""),
            rejectIverilog ? Encoding.UTF8.GetBytes("input.sv:2: syntax error\n") : [], false));
    });
    var iverilogHost = ExternalToolHostSession.Create(iverilogProfile, root, iverilogRunner);
    byte[] sourceBytes = Encoding.UTF8.GetBytes("module accepted; endmodule\n");
    string sourceSha = Convert.ToHexString(SHA256.HashData(sourceBytes));
    var syntaxCheck = new IverilogSyntaxCheck(iverilogHost);
    var refusedWithoutConsent = await syntaxCheck.RunCapturedAsync(iverilogEntry, sourceBytes,
        sourceSha, userApproved: false);
    var refusedWrongDigest = await syntaxCheck.RunCapturedAsync(iverilogEntry, sourceBytes,
        new string('0', 64), userApproved: true);
    Check(refusedWithoutConsent.Status == ToolRunStatus.Blocked &&
          refusedWrongDigest.Status == ToolRunStatus.Blocked && iverilogCalls == 0,
        "Icarus compile-only refuses missing consent and changed artifact SHA before runner invocation");
    byte[] outsideIncludeBytes = Encoding.UTF8.GetBytes(
        "module accepted;\n`include \"C:/Windows/win.ini\"\nendmodule\n");
    IverilogSyntaxCheckResult outsideIncludeRefusal = await syntaxCheck.RunCapturedAsync(iverilogEntry,
        outsideIncludeBytes, Convert.ToHexString(SHA256.HashData(outsideIncludeBytes)), userApproved: true);
    byte[] inertIncludeText = Encoding.UTF8.GetBytes(
        "// `include \"C:/Windows/win.ini\"\n/* `include \"also-not-a-file.svh\" */\n" +
        "module accepted; string s = \"`include not_a_file\"; endmodule\n");
    IverilogSyntaxCheckResult inertIncludeResult = await syntaxCheck.RunCapturedAsync(iverilogEntry,
        inertIncludeText, Convert.ToHexString(SHA256.HashData(inertIncludeText)), userApproved: true);
    Check(outsideIncludeRefusal.Status == ToolRunStatus.Blocked &&
          outsideIncludeRefusal.Message.Contains("include closure", StringComparison.Ordinal) &&
          inertIncludeResult.Status == ToolRunStatus.CompletedUnqualified && iverilogCalls == 1,
        "Icarus refuses active includes before launch while comments and string literals do not false-positive");
    var compiled = await syntaxCheck.RunCapturedAsync(iverilogEntry, sourceBytes,
        sourceSha, userApproved: true);
    Check(compiled.Status == ToolRunStatus.CompletedUnqualified && compiled.SourceSha256 == sourceSha &&
          iverilogCalls == 2 && iverilogRunner.Last!.Arguments.SequenceEqual(
              ["-g2012", "-tnull", "input.sv"], StringComparer.Ordinal),
        "Icarus runs only the fixed compile-only action against the exact captured RTL tree");
    rejectIverilog = true;
    var rejectedSyntax = await syntaxCheck.RunCapturedAsync(iverilogEntry, sourceBytes,
        sourceSha, userApproved: true);
    rejectIverilog = false;
    Check(rejectedSyntax.Status == ToolRunStatus.ProcessFailed &&
          rejectedSyntax.Message.Contains("exit code 1", StringComparison.Ordinal) &&
          rejectedSyntax.Output?.Contains("stdout: compile rejected", StringComparison.Ordinal) == true &&
          rejectedSyntax.Output.Contains("syntax error", StringComparison.Ordinal) && iverilogCalls == 3,
        "Icarus nonzero compile status preserves both bounded output streams and remains diagnostic-only");
    var overflowRunner = new FakeRunner((_, _) => Task.FromResult(new ToolProcessResult(0,
        new byte[128 * 1024 + 1], [], false)));
    var overflowHost = ExternalToolHostSession.Create(iverilogProfile, root, overflowRunner);
    var overflow = await new IverilogSyntaxCheck(overflowHost).RunCapturedAsync(
        iverilogEntry, sourceBytes, sourceSha, userApproved: true);
    Check(overflow.Status == ToolRunStatus.OutputLimitExceeded && overflowRunner.Count == 1 &&
          overflow.Output?.Length <= 64 * 1024,
        "Icarus compile-only output overflow is bounded and never returned in full");

    var compileEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var cancelRunner = new FakeRunner(async (_, token) =>
    {
        compileEntered.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new ToolProcessResult(0, [], [], false);
    });
    var cancelHost = ExternalToolHostSession.Create(iverilogProfile, root, cancelRunner);
    var preexistingStages = Directory.GetDirectories(Path.GetTempPath(), "cw-iverilog-*")
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
    using (var cancellation = new CancellationTokenSource())
    {
        Task<IverilogSyntaxCheckResult> pending = new IverilogSyntaxCheck(cancelHost)
            .RunCapturedAsync(iverilogEntry, sourceBytes, sourceSha, userApproved: true, cancellation.Token);
        await compileEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cancellation.Cancel();
        IverilogSyntaxCheckResult cancelled = await pending;
        string[] leakedStages = Directory.GetDirectories(Path.GetTempPath(), "cw-iverilog-*")
            .Where(path => !preexistingStages.Contains(path)).ToArray();
        Check(cancelled.Status == ToolRunStatus.Cancelled && leakedStages.Length == 0,
            "Icarus compile-only cancellation removes the staged source tree");
    }
}

var declared = new[] {
    new ExternalToolPanelDescriptor("lint-panel", "lint-cap", "Trusted lint capability",
        "rtl", "v1", "hdl"),
    new ExternalToolPanelDescriptor("future-viewer", "uninstalled", "Future viewer (not installed)",
        "wave", "v2", "waveform")
};
ExternalPanelCapabilityRow toolRow = new("lint-cap", "fixture",
    ExternalPanelAvailability.Available, ExternalPanelConsent.None, "1.2.3", sha,
    false, revision, "Pinned bytes match");
ExternalPanelScreen Project(IReadOnlySet<string> capabilities,
    IReadOnlyDictionary<string, string> formats) =>
    ExternalToolPanelSelector.Select(declared, [toolRow], "project-a",
        capabilities, formats);
var screen = Project(new HashSet<string>(["hdl"]),
    new Dictionary<string, string> { ["rtl"] = "v1" });
Check(screen.Rows[0].Availability == ExternalPanelAvailability.Available &&
    !screen.Rows[0].ViewerIntegrated &&
    screen.Rows[1].Availability == ExternalPanelAvailability.Unsupported,
    "presenter separates available executable from unintegrated viewer");
Check(Project(new HashSet<string>(["hdl"]), new Dictionary<string, string> {
    ["rtl"] = "v2" }).Rows[0].Availability == ExternalPanelAvailability.Unsupported,
    "unsupported exact format version disables panel");
Check(Project(new HashSet<string>(), new Dictionary<string, string> {
    ["rtl"] = "v1" }).Rows[0].Availability == ExternalPanelAvailability.Unsupported,
    "missing workspace capability disables panel");
Check(ExternalToolPanelSelector.Select(declared, [], "project-a",
    new HashSet<string>(["hdl", "waveform"]),
    new Dictionary<string, string> { ["rtl"] = "v1", ["wave"] = "v2" })
    .Rows.All(x => x.Availability == ExternalPanelAvailability.NotInstalled),
    "missing host registry inspection cannot invent installed viewers");
Check(ExternalToolPanelSelector.Select(declared, [toolRow], null,
    new HashSet<string>(["hdl"]),
    new Dictionary<string, string> { ["rtl"] = "v1" }).Rows[0].Availability ==
    ExternalPanelAvailability.Unsupported, "no committed project is unsupported");

// Missing binary is NotInstalled; unsupported OS never masquerades as Available.
File.Delete(binary);
Check((await session.InspectAsync())[0].Availability == ExternalToolAvailability.NotInstalled,
    "missing trusted binary appears as NotInstalled");
using (var otherOs = new ApprovedCapabilityPanelSession(registry, bridge, [
    binding with { Capability = binding.Capability with {
        TargetOs = OperatingSystem.IsWindows() ? "linux" : "windows" } } ]))
{
    otherOs.SwitchWorkspace(workspace);
    Check((await otherOs.InspectAsync())[0].Availability == ExternalToolAvailability.Unsupported,
        "unsupported OS is distinct from NotInstalled");
}
try { Directory.Delete(root, true); } catch (IOException) { }
Console.WriteLine($"EXT10 completed {count} assertions with fake native headers + mocked runner. EDA NOT RUN.");

sealed class FakeRunner(Func<ToolLaunchSpec, CancellationToken, Task<ToolProcessResult>> call)
    : IToolProcessRunner
{
    public int Count { get; private set; }
    public ToolLaunchSpec? Last { get; private set; }
    public async Task<ToolProcessResult> RunAsync(ToolLaunchSpec spec, CancellationToken token)
    {
        Count++;
        Last = spec;
        return await call(spec, token);
    }
}
