// SPDX-License-Identifier: GPL-3.0-only
// EXT03 hermetic functional/negative tests. Fake runners are NEVER real EDA evidence.
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.WaveformViewers;
using CircuitWeave.Studio.WaveformViewers.External;
using CircuitWeave.Studio.Schematic.External;

var passed = 0;
async Task Check(string description, Func<Task> assertion)
{
    await assertion();
    Console.WriteLine("PASS " + description);
    passed++;
}
void Require(bool value, string description)
{
    if (!value) throw new Exception("FAIL " + description);
}
async Task RequireBlocked(TestFixture f, ExternalViewerOpenRequest request,
    bool enableGesture = true)
{
    var prev = f.ToolRunner.Calls;
    var actual = await f.Handoff.OpenAfterUserGestureAsync(request, new Gesture(enableGesture));
    Require(actual.Status == ViewerStatus.Blocked && f.ToolRunner.Calls == prev,
        "unsafe handoff reached ApprovedToolExecutor runner");
}

if (args.Length == 2 && args[0] == "--verify-p00-pack")
{
    P00ArtifactPackVerification verification = await P00ArtifactPackVerifier.VerifyAsync(args[1]);
    Console.WriteLine($"P00 PACK CHECKSUMS MATCH: {verification.Files.Count} files; manifest SHA-256 {verification.ManifestSha256}; " +
        "local byte consistency only; producer identity and RTL correctness NOT VERIFIED.");
    return;
}

await Check("discovery is descriptive and does not claim a verified Windows ROHD wrapper", () =>
{
    var all = ExternalViewerDiscovery.Catalog;
    Require(all.Count == 5, "five products");
    Require(all.Single(c => c.Product == ExternalViewerProduct.WaveCrux).AdvertisedFormats
        .SequenceEqual(new[] { "VCD", "FST", "GHW" }), "WaveCrux advertised formats");
    Require(all.Single(c => c.Product == ExternalViewerProduct.RohdWave).LocalHandoffPolicy
        .Contains("BLOCKED"), "ROHD wrapper blocked");
    return Task.CompletedTask;
});

await Check("preview must never consume gesture, consent or tool permission", async () =>
{
    using var f = new TestFixture();
    var result = await f.Handoff.PreviewAsync(f.Request());
    Require(result.Status == ViewerStatus.Blocked && result.Candidate is not null &&
        f.WaveConsent.Calls == 0 && f.ToolRunner.Calls == 0, "side-effect-free preview");
});

if (OperatingSystem.IsWindows())
{
    await Check("WaveCrux alternate stream refused before open or approval", async () =>
    {
        using var f = new TestFixture();
        var request = f.Request() with { WaveformPath = f.Vcd + ":hidden.vcd" };
        var result = await f.Handoff.PreviewAsync(request);
        Require(result.Status == ViewerStatus.Blocked && result.Candidate is null &&
            result.Diagnostic.Contains("InvalidDataException") &&
            f.WaveConsent.Calls == 0 && f.ToolRunner.Calls == 0,
            "stream path must fail before a read or approval");
    });
}

await Check("waveform preview monitor invalidates a changed selected file", async () =>
{
    using var f = new TestFixture();
    using var monitor = await YosysObservationMonitor.StartAsync(f.Work, [Path.GetFileName(f.Vcd)], async token =>
    {
        var result = await f.Handoff.PreviewAsync(f.Request(), token);
        Require(result.Candidate is not null, "waveform preview captured while watched");
    });
    await File.AppendAllTextAsync(f.Vcd, "#1\n1!\n");
    var outcome = await monitor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    Require(outcome.Kind == YosysObservationCompletionKind.Stale, "changed waveform invalidates preview");
    Require(f.ToolRunner.Calls == 0 && f.WaveConsent.Calls == 0, "monitor did not launch or approve viewer");
});

await Check("explicit one-use gesture and exact approved executor action", async () =>
{
    using var f = new TestFixture();
    var gesture = new Gesture(true);
    var result = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), gesture);
    Require(result.Status == ViewerStatus.Launched && result.Candidate is not null &&
        result.Diagnostic.Contains("UNQUALIFIED") && result.Diagnostic.Contains("NOT RUN"),
        "synthetic approved handoff must remain unqualified");
    Require(f.WaveConsent.Calls == 1 && f.Broker.Calls == 1 &&
        f.ToolRunner.Calls == 1, "one user consent + one approved executor invocation");
    var last = f.ToolRunner.Last ?? throw new Exception("missing fake approved-tool launch");
    Require(last.ExecutablePath == f.Exe &&
        last.Arguments.SequenceEqual(new[] { f.Vcd }) &&
        !last.Environment.ContainsKey("PATH"),
        "exact literal argv, native file, cleared environment");
    await RequireBlocked(f, f.Request(), enableGesture: false);
    Require(!gesture.TryConsume(), "replay of gesture rejected");
});

await Check("no gesture or forged manifest-like invocation is rejected", async () =>
{
    using var f = new TestFixture();
    await RequireBlocked(f, f.Request(), false);
    Require(f.WaveConsent.Calls == 0 && f.Broker.Calls == 0, "no consent or broker without UI");
});

await Check("consent declined and explicit cancellation never invoke broker", async () =>
{
    using var f = new TestFixture();
    f.WaveConsent.Answer = false;
    await RequireBlocked(f, f.Request());
    Require(f.Broker.Calls == 0, "decline");
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    var result = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true), cancel.Token);
    Require(result.Status == ViewerStatus.Cancelled && f.Broker.Calls == 0, "cancellation");
});

await Check("approved host profile and executable pins are mandatory", async () =>
{
    using var f = new TestFixture();
    f.Profile.Profile = null;
    await RequireBlocked(f, f.Request());
    f.Profile.Profile = f.ApprovedProfile with { Approved = false };
    await RequireBlocked(f, f.Request());
    f.Profile.Profile = f.ApprovedProfile with { NativeFileArgumentReviewed = false };
    await RequireBlocked(f, f.Request());
    f.Profile.Profile = f.ApprovedProfile with { ToolVersion = "" };
    await RequireBlocked(f, f.Request());
    f.Profile.Profile = f.ApprovedProfile with { ExecutableSha256 = new string('0', 64) };
    await RequireBlocked(f, f.Request());
});

await Check("missing binary, PATH indirection and shell wrapper are refused", async () =>
{
    using var f = new TestFixture();
    f.Profile.Profile = f.ApprovedProfile with { ExecutablePath = "WaveCrux.exe" };
    await RequireBlocked(f, f.Request());
    f.Profile.Profile = f.ApprovedProfile with
    {
        ExecutablePath = Path.Combine(f.Install, "missing.exe")
    };
    await RequireBlocked(f, f.Request());
    var script = Path.Combine(f.Install, "viewer.cmd");
    File.WriteAllBytes(script, File.ReadAllBytes(f.Exe));
    f.Profile.Profile = f.ApprovedProfile with
    {
        ExecutablePath = script,
        ExecutableSha256 = TestFixture.Hash(script)
    };
    await RequireBlocked(f, f.Request());
});

await Check("wrong waveform digest, unsupported format and arbitrary flags are refused", async () =>
{
    using var f = new TestFixture();
    await RequireBlocked(f, f.Request() with { WaveformSha256 = new string('F', 64) });
    await RequireBlocked(f, f.Request() with { WaveformSha256 = "not-sha256" });
    await RequireBlocked(f, f.Request() with { WaveformVersion = "" });
    await RequireBlocked(f, f.Request() with { ExtraArguments = new[] { "--enable-wcp" } });
    await RequireBlocked(f, f.Request() with { WaveformPath = "file:///tmp/trace.vcd" });
    var unknown = Path.Combine(f.Work, "fake.txt");
    File.WriteAllText(unknown, "not a trace");
    await RequireBlocked(f, f.Request() with
    {
        WaveformPath = unknown,
        WaveformSha256 = TestFixture.Hash(unknown)
    });
});

await Check("same-size waveform replacement after consent is refused", async () =>
{
    using var f = new TestFixture();
    f.WaveConsent.OnConfirm = () => File.WriteAllText(f.Vcd,
        File.ReadAllText(f.Vcd).Replace("0!\n", "1!\n", StringComparison.Ordinal));
    await RequireBlocked(f, f.Request());
    Require(f.WaveConsent.Calls == 1 && f.Broker.Calls == 0, "re-preflight observed replacement");
});

await Check("executable/profile swap after consent is refused", async () =>
{
    using var f = new TestFixture();
    f.WaveConsent.OnConfirm = () =>
        f.Profile.Profile = f.ApprovedProfile with { ProfileId = "changed-profile" };
    await RequireBlocked(f, f.Request());
    Require(f.Broker.Calls == 0, "re-preflight observed changed profile");
});

await Check("existing Surfer and GTKWave path reuse existing adapter, not new runner", async () =>
{
    using var f = new TestFixture();
    var surfer = await f.Handoff.OpenAfterUserGestureAsync(
        f.Request(ExternalViewerProduct.Surfer), new Gesture(true));
    Require(surfer.Status == ViewerStatus.Launched && surfer.Existing?.Format == "VCD" &&
        f.BaselineRunner.Calls == 1 && f.ToolRunner.Calls == 0,
        "Surfer file handoff");
    f.BaselineProfile.Profile = f.BaselineProfile.Profile! with { Viewer = ViewerKind.GtkWave };
    var gtk = await f.Handoff.OpenAfterUserGestureAsync(
        f.Request(ExternalViewerProduct.GtkWave, f.Fst), new Gesture(true));
    Require(gtk.Status == ViewerStatus.Launched && gtk.Existing?.Format == "FST" &&
        f.BaselineRunner.Calls == 2 && f.ToolRunner.Calls == 0,
        "GTKWave FST delegated to existing adapter");
});

await Check("ROHD/VaporView cannot be launched by guessed Flutter or VS Code API", async () =>
{
    using var f = new TestFixture();
    await RequireBlocked(f, f.Request(ExternalViewerProduct.RohdWave));
    await RequireBlocked(f, f.Request(ExternalViewerProduct.VaporView));
    Require(f.WaveConsent.Calls == 0 && f.Broker.Calls == 0, "unsupported bridge remains blocked");
});

await Check("GHW is a hashed WaveCrux candidate only, not internally parsed or verified", async () =>
{
    using var f = new TestFixture();
    var result = await f.Handoff.OpenAfterUserGestureAsync(
        f.Request(ExternalViewerProduct.WaveCrux, f.Ghw), new Gesture(true));
    // A synthetic native fake runner confirms the handoff path only.
    // GHW fidelity and real Windows GUI launch are NOT RUN.
    Require(result.Status == ViewerStatus.Blocked, "GHW was not provisioned as literal approved argv");
    Require(f.ToolRunner.Calls == 0, "no loose argument substitution in existing executor");
});

await Check("forged public Launched result cannot create a control session", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var preview = await f.Handoff.PreviewAsync(f.Request());
    var fake = new ExternalViewerOpenResult(ViewerStatus.Launched, "FAKE", preview.Candidate);
    Require(SessionBoundViewerControl.TryCreate(fake, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "hand-constructed success record has no internal one-shot completion proof");

    var launched = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    var tampered = launched with { Candidate = launched.Candidate! with { WaveformVersion = "snapshot-v1" } };
    Require(SessionBoundViewerControl.TryCreate(tampered, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "copying approved result and replacing candidate preview must fail");
    Require(SessionBoundViewerControl.TryCreate(launched, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is not null,
        "original approval survives failed forged attempt");
});

await Check("source index identity and timebase are mandatory before consuming receipt", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var launch = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    Require(SessionBoundViewerControl.TryCreate(launch, source, null!, f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "null timebase blocks before consuming the approved receipt");
    f.Signals.SourceMapSha256 = new string('0', 64);
    Require(SessionBoundViewerControl.TryCreate(launch, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "wrong source-map SHA blocks session");
    f.Signals.SourceMapSha256 = source;
    f.Signals.WaveformVersion = "snapshot-v2";
    Require(SessionBoundViewerControl.TryCreate(launch, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "wrong producer version blocks session");
    f.Signals.WaveformVersion = "snapshot-v1";
    Require(SessionBoundViewerControl.TryCreate(launch, source, "10ps", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "conflicting valid timebase must not be accepted");
    Require(SessionBoundViewerControl.TryCreate(launch, source, "nanoseconds", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "unrecognized timebase blocks session");
    using var approved = SessionBoundViewerControl.TryCreate(launch, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport);
    Require(approved is not null, "legitimate trust-bound signal snapshot creates session");
});

await Check("session starts only from approved candidate handoff, with hash/version/timebase", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var failed = await f.Handoff.PreviewAsync(f.Request());
    Require(SessionBoundViewerControl.TryCreate(failed, source, "1ns", f.Snapshot, f.Signals,
        f.NavigationConsent, f.Transport) is null, "preview cannot create control session");
    var launched = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    using var control = SessionBoundViewerControl.TryCreate(launched, source, "1ns",
        f.Snapshot, f.Signals, f.NavigationConsent, f.Transport) ?? throw new Exception("session denied");
    Require(control.Timebase == "1ns" &&
        control.Session.WaveformDigest == TestFixture.Hash(f.Vcd), "bound session created");
    Require(control.Session.WaveformVersion == "snapshot-v1" &&
        control.Session.ToolVersion == "test-1" &&
        control.Session.ExecutableSha256 == TestFixture.Hash(f.Exe),
        "session records executable pin, version and waveform version");
    Require(SessionBoundViewerControl.TryCreate(launched, source, "1ns", f.Snapshot,
        f.Signals, f.NavigationConsent, f.Transport) is null,
        "completion attestation is single-use and cannot be replayed");
    var navigation = new ExternalViewerNavigation(control.Session.SessionNonceDigest,
        "top/clk", 0, 100, source);
    Require(await control.SelectAsync(control.Session, navigation, CancellationToken.None) &&
        f.Transport.Calls == 1 && f.NavigationConsent.Calls == 1,
        "approved in-process selection, no TCP");
    Require(!await control.SelectAsync(control.Session,
        navigation with { SessionNonceDigest = new string('0', 64) }, CancellationToken.None),
        "nonce mismatch");
    Require(!await control.SelectAsync(control.Session,
        navigation with { SelectionSourceDigest = new string('F', 64) }, CancellationToken.None),
        "stale source selection");
    Require(!await control.SelectAsync(control.Session,
        navigation with { StartTick = 101 }, CancellationToken.None), "negative interval");
    Require(!await control.SelectAsync(control.Session,
        navigation with { SignalId = "top;rm -rf" }, CancellationToken.None), "unsafe signal ID");
    Require(!await control.SelectAsync(control.Session,
        navigation with { SignalId = "top/missing" }, CancellationToken.None), "unknown signal is not in trusted source map");
    Require(!await control.SelectAsync(control.Session,
        navigation with { EndTick = f.Signals.MaximumTick + 1 }, CancellationToken.None),
        "timestamp outside approved waveform range");
    Require(f.Transport.Calls == 1, "invalid navigation was never sent");
    control.Dispose();
    Require(!await control.SelectAsync(control.Session, navigation, CancellationToken.None),
        "closed session rejects selection");
});

await Check("session refuses replaced waveform bytes and snapshot switch", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var launch = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    f.Signals.Timebase = "10ps";
    using var control = SessionBoundViewerControl.TryCreate(launch, source, "10ps",
        f.Snapshot, f.Signals, f.NavigationConsent, f.Transport) ?? throw new Exception("session denied");
    var select = new ExternalViewerNavigation(control.Session.SessionNonceDigest,
        "top/clk", 0, 10, source);
    f.Snapshot.CurrentVersion = "snapshot-v2";
    Require(!await control.SelectAsync(control.Session, select, CancellationToken.None),
        "switched snapshot denied");
    f.Snapshot.CurrentVersion = "snapshot-v1";
    File.AppendAllText(f.Vcd, "#1\n");
    Require(!await control.SelectAsync(control.Session, select, CancellationToken.None),
        "replaced waveform denied");
    Require(f.Transport.Calls == 0, "no stale send");
});

await Check("concurrent selection is blocked and session close cancels in-flight consent", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var launch = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    using var control = SessionBoundViewerControl.TryCreate(launch, source, "1ns",
        f.Snapshot, f.Signals, f.NavigationConsent, f.Transport)
        ?? throw new Exception("session denied");
    f.NavigationConsent.Deferred = new TaskCompletionSource<bool>(
        TaskCreationOptions.RunContinuationsAsynchronously);
    var select = new ExternalViewerNavigation(control.Session.SessionNonceDigest,
        "top/clk", 0, 10, source);
    var first = control.SelectAsync(control.Session, select, CancellationToken.None);
    await f.NavigationConsent.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Require(!await control.SelectAsync(control.Session, select, CancellationToken.None),
        "simultaneous duplicate was refused, not started");
    Require(f.NavigationConsent.Calls == 1, "only one consent may be pending");
    control.Dispose();
    f.NavigationConsent.Deferred.TrySetResult(true);
    Require(!await first && f.Transport.Calls == 0,
        "close invalidates pending consent and prevents dispatch");
});

await Check("session refuses native executable replacement", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var launch = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    using var control = SessionBoundViewerControl.TryCreate(launch, source, "1ns",
        f.Snapshot, f.Signals, f.NavigationConsent, f.Transport)
        ?? throw new Exception("session denied");
    var select = new ExternalViewerNavigation(control.Session.SessionNonceDigest,
        "top/clk", 0, 10, source);
    var bytes = File.ReadAllBytes(f.Exe);
    bytes[^1] ^= 1;
    File.WriteAllBytes(f.Exe, bytes);
    Require(!await control.SelectAsync(control.Session, select, CancellationToken.None) &&
        f.Transport.Calls == 0, "changed native tool bytes denied before selection");
});

await Check("session rejects signal catalog swap after navigation consent", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var launch = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    using var control = SessionBoundViewerControl.TryCreate(launch, source, "1ns",
        f.Snapshot, f.Signals, f.NavigationConsent, f.Transport)
        ?? throw new Exception("session denied");
    f.NavigationConsent.OnConfirm = () => f.Signals.SourceMapSha256 = new string('0', 64);
    var select = new ExternalViewerNavigation(control.Session.SessionNonceDigest,
        "top/clk", 0, 10, source);
    Require(!await control.SelectAsync(control.Session, select, CancellationToken.None) &&
        f.Transport.Calls == 0, "source map membership changed during consent");
});

await Check("session rechecks waveform after per-navigation consent", async () =>
{
    using var f = new TestFixture();
    var source = TestFixture.HashBytes("source-map");
    var launch = await f.Handoff.OpenAfterUserGestureAsync(f.Request(), new Gesture(true));
    using var control = SessionBoundViewerControl.TryCreate(launch, source, "1ns",
        f.Snapshot, f.Signals, f.NavigationConsent, f.Transport) ?? throw new Exception("session denied");
    f.NavigationConsent.OnConfirm = () => File.AppendAllText(f.Vcd, "#1\n");
    var select = new ExternalViewerNavigation(control.Session.SessionNonceDigest,
        "top/clk", 0, 10, source);
    Require(!await control.SelectAsync(control.Session, select, CancellationToken.None) &&
        f.Transport.Calls == 0, "consent-time replacement denied");
});

await Check("P00 checksum manifest verifies a complete flat pack and binds the selected trace", async () =>
{
    using var pack = new P00PackFixture();
    var result = await P00ArtifactPackVerifier.VerifyAsync(pack.ManifestPath, pack.TracePath);
    Require(result.Files.Count == 4 && result.SelectedWaveformMatched &&
        result.SelectedWaveformSha256 == TestFixture.Hash(pack.TracePath) && result.ManifestSha256.Length == 64,
        "complete pack and selected trace digest");
    Require(!File.Exists(pack.ExecutionMarker), "pack reader did not execute the listed script");
});

await Check("P00 checksum mismatch, missing file and unlisted file are refused", async () =>
{
    using (var changed = new P00PackFixture())
    {
        await File.AppendAllTextAsync(changed.TracePath, "# changed\n");
        await RequireP00RejectedAsync(changed.ManifestPath, "changed VCD bytes");
    }
    using (var missing = new P00PackFixture())
    {
        File.Delete(Path.Combine(missing.Root, "run.log"));
        await RequireP00RejectedAsync(missing.ManifestPath, "missing pack file");
    }
    using (var extra = new P00PackFixture())
    {
        await File.WriteAllTextAsync(Path.Combine(extra.Root, "unlisted.txt"), "extra");
        await RequireP00RejectedAsync(extra.ManifestPath, "unlisted pack file");
    }
});

await Check("P00 checksum parser rejects traversal, case aliases and cancellation", async () =>
{
    using (var traversal = new P00PackFixture())
    {
        await File.WriteAllTextAsync(traversal.ManifestPath, new string('a', 64) + "  ../outside\n");
        await RequireP00RejectedAsync(traversal.ManifestPath, "path traversal");
    }
    using (var duplicate = new P00PackFixture())
    {
        await File.WriteAllTextAsync(duplicate.ManifestPath,
            new string('a', 64) + "  README.md\n" + new string('b', 64) + "  readme.MD\n");
        await RequireP00RejectedAsync(duplicate.ManifestPath, "case-aliased names");
    }
    using var cancelled = new P00PackFixture();
    using CancellationTokenSource token = new CancellationTokenSource();
    token.Cancel();
    try { await P00ArtifactPackVerifier.VerifyAsync(cancelled.ManifestPath, cancellationToken: token.Token); }
    catch (OperationCanceledException) { return; }
    throw new Exception("P00 verifier ignored cancellation");
});

static async Task RequireP00RejectedAsync(string manifest, string reason)
{
    try { await P00ArtifactPackVerifier.VerifyAsync(manifest); }
    catch (InvalidDataException) { return; }
    throw new Exception("P00 verifier failed to reject " + reason);
}

Console.WriteLine($"EXT03 PASS: {passed} hermetic cases; EDA/Windows GUI NOT RUN (fake process runner).");

internal sealed class TestFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "cw-ext03-" + Guid.NewGuid().ToString("N"));
    public string Install { get; }
    public string Work { get; }
    public string Exe { get; }
    public string Vcd { get; }
    public string Fst { get; }
    public string Ghw { get; }
    public ExternalViewerApprovedProfile ApprovedProfile { get; }
    public FakeExternalProfile Profile { get; } = new();
    public FakeExternalConsent WaveConsent { get; } = new();
    public FakeLegacyProfile BaselineProfile { get; } = new();
    public FakeLegacyConsent BaselineConsent { get; } = new();
    public FakeLegacyRunner BaselineRunner { get; } = new();
    public FakeToolRunner ToolRunner { get; } = new();
    public TestToolBroker Broker { get; }
    public FakeSnapshot Snapshot { get; } = new() { CurrentVersion = "snapshot-v1" };
    public FakeSignals Signals { get; }
    public FakeNavigationConsent NavigationConsent { get; } = new();
    public FakeNavigationTransport Transport { get; } = new();
    public ExternalViewerHandoff Handoff => new(
        new WaveformViewerAdapter(BaselineProfile, BaselineConsent, BaselineRunner),
        Profile, WaveConsent, Broker);

    public TestFixture()
    {
        Install = Path.Combine(Root, "install");
        Work = Path.Combine(Root, "work");
        Directory.CreateDirectory(Install);
        Directory.CreateDirectory(Work);
        Exe = Path.Combine(Install, OperatingSystem.IsWindows() ? "viewer.exe" : "viewer");
        File.WriteAllBytes(Exe, OperatingSystem.IsWindows()
            ? new byte[] { (byte)'M', (byte)'Z', 1, 2, 3, 4, 5, 6 }
            : new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F', 1, 2, 3, 4 });
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(Exe, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Vcd = Path.Combine(Work, "wave with spaces.vcd");
        File.WriteAllText(Vcd, "$date today $end\n$timescale 1ns $end\n$var wire 1 ! clk $end\n#0\n0!\n");
        Signals = new FakeSignals { WaveformSha256 = Hash(Vcd) };
        Fst = Path.Combine(Work, "trace.fst");
        var fixtureFst = new byte[342];
        BinaryPrimitives.WriteUInt64BigEndian(fixtureFst.AsSpan(1, 8), 329);
        Encoding.ASCII.GetBytes("fstWriter test header", fixtureFst.AsSpan(74));
        fixtureFst[330] = 4;
        File.WriteAllBytes(Fst, fixtureFst);
        Ghw = Path.Combine(Work, "trace.ghw");
        File.WriteAllText(Ghw, "GHW opaque bytes; fidelity NOT RUN");
        ApprovedProfile = new("trusted-wavecrux", ExternalViewerProduct.WaveCrux,
            "test-1", Exe, Hash(Exe), Approved: true, NativeFileArgumentReviewed: true);
        Profile.Profile = ApprovedProfile;
        BaselineProfile.Profile = new ApprovedViewerProfile("trusted-baseline", ViewerKind.Surfer,
            Exe, Hash(Exe), Approved: true);
        var action = new ApprovedToolAction("open", "studio.viewer.open", new[] { Vcd },
            TimeSpan.FromSeconds(2));
        var provider = new ApprovedToolProvider("wavecrux-viewer", "test-1",
            Hash(Exe), Install, Exe, Work, new[] { action });
        var bridge = new ApprovedToolBridge(new ApprovedToolRegistry(new[] { provider }), ToolRunner);
        Broker = new TestToolBroker(bridge, new StudioToolRequest(
            "wavecrux-viewer", new[] { Vcd }, Work, TimeSpan.FromSeconds(1)),
            ApprovedProfile, Vcd);
    }
    public ExternalViewerOpenRequest Request(
        ExternalViewerProduct product = ExternalViewerProduct.WaveCrux, string? path = null) =>
        new(product, path ?? Vcd, Hash(path ?? Vcd), "snapshot-v1");
    public static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    public static string HashBytes(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public void Dispose()
    {
        try { Directory.Delete(Root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class Gesture(bool enabled) : IExternalViewerGestureGrant
{
    private bool _available = enabled;
    public bool TryConsume()
    {
        if (!_available) return false;
        _available = false;
        return true;
    }
}

internal sealed class FakeExternalProfile : IExternalViewerApprovedProfileSource
{
    public ExternalViewerApprovedProfile? Profile;
    public ValueTask<ExternalViewerApprovedProfile?> FindAsync(
        ExternalViewerProduct product, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Profile);
    }
}

internal sealed class FakeExternalConsent : IExternalViewerLaunchConsent
{
    public bool Answer = true;
    public int Calls;
    public Action? OnConfirm;
    public ValueTask<bool> ConfirmAsync(ExternalViewerLaunchPreview preview, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Calls++;
        OnConfirm?.Invoke();
        return ValueTask.FromResult(Answer);
    }
}

internal sealed class FakeLegacyProfile : IApprovedViewerProfileSource
{
    public ApprovedViewerProfile? Profile;
    public ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind kind, CancellationToken ct) =>
        ValueTask.FromResult(Profile);
}
internal sealed class FakeLegacyConsent : IViewerUserConsent
{
    public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken ct) =>
        ValueTask.FromResult(true);
}
internal sealed class FakeLegacyRunner : IViewerProcessRunner
{
    public int Calls;
    public Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation spec, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(new ViewerProcessOutcome(null, "fake"));
    }
}
internal sealed class FakeToolRunner : IToolProcessRunner
{
    public int Calls;
    public ToolLaunchSpec? Last;
    public Task<ToolProcessResult> RunAsync(ToolLaunchSpec launch, CancellationToken ct)
    {
        Calls++;
        Last = launch;
        return Task.FromResult(new ToolProcessResult(0, Encoding.ASCII.GetBytes("fake ack"), [], false));
    }
}

internal sealed class TestToolBroker(
    ApprovedToolBridge bridge, StudioToolRequest request,
    ExternalViewerApprovedProfile profile, string exactWaveform) : IExternalApprovedToolHandoff
{
    public int Calls;
    public async Task<ExternalHandoffReceipt> ExecuteApprovedAsync(
        ExternalViewerLaunchPreview approved, CancellationToken ct)
    {
        Calls++;
        if (approved.ProfileId != profile.ProfileId ||
            approved.ToolVersion != profile.ToolVersion ||
            approved.ExecutableSha256 != profile.ExecutableSha256 ||
            approved.ExecutablePath != profile.ExecutablePath ||
            approved.WaveformPath != exactWaveform ||
            approved.WaveformSha256 != TestFixture.Hash(exactWaveform))
            return new(ExternalHandoffOutcome.Blocked, "mismatched exact registry action");
        // ONLY after preview+gesture+consent: the existing one-shot approval system owns execution.
        bridge.ApprovalGate.ApproveOnce(request, "open", "studio.viewer.open");
        var receipt = await bridge.Executor.RunDetailedAsync(request, ct);
        return receipt.Status == ToolRunStatus.CompletedUnqualified
            ? new(ExternalHandoffOutcome.AcceptedUnqualified, receipt.Diagnostic)
            : new(ExternalHandoffOutcome.Blocked, receipt.Diagnostic);
    }
}
internal sealed class FakeSnapshot : IExternalViewerSnapshotVersionSource
{
    public string CurrentVersion { get; set; } = "";
}
internal sealed class FakeSignals : IExternalViewerSignalSelectionIndex
{
    public string WaveformSha256 { get; set; } = "";
    public string WaveformVersion { get; set; } = "snapshot-v1";
    public string SourceMapSha256 { get; set; } = TestFixture.HashBytes("source-map");
    public string Timebase { get; set; } = "1ns";
    public ulong MaximumTick { get; set; } = 1000;
    public bool ContainsSignal(string signalId) => signalId == "top/clk";
}
internal sealed class FakeNavigationConsent : IExternalViewerNavigationConsent
{
    public int Calls;
    public Action? OnConfirm;
    public TaskCompletionSource<bool> Started { get; } = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<bool>? Deferred;
    public ValueTask<bool> ConfirmAsync(ExternalWaveformViewerSession session,
        ExternalViewerNavigation request, CancellationToken ct)
    {
        Calls++;
        OnConfirm?.Invoke();
        Started.TrySetResult(true);
        return Deferred is null ? ValueTask.FromResult(true) : new ValueTask<bool>(Deferred.Task);
    }
}
internal sealed class FakeNavigationTransport : IExternalViewerBoundTransport
{
    public int Calls;
    public Task<bool> SendAsync(ExternalViewerNavigation navigation, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(true);
    }
}

internal sealed class P00PackFixture : IDisposable
{
    private readonly Dictionary<string, byte[]> files = new(StringComparer.Ordinal)
    {
        ["README.md"] = Encoding.UTF8.GetBytes("candidate pack\n"),
        ["hook.ps1"] = Encoding.UTF8.GetBytes("Set-Content -LiteralPath 'executed.marker' -Value 'bad'\n"),
        ["run.log"] = Encoding.UTF8.GetBytes("Icarus candidate run\n"),
        ["trace.vcd"] = Encoding.ASCII.GetBytes("$timescale 1ns $end\n$enddefinitions $end\n")
    };

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "cw-ext03-p00-" + Guid.NewGuid().ToString("N"));
    public string ManifestPath => Path.Combine(Root, "SHA256SUMS.txt");
    public string TracePath => Path.Combine(Root, "trace.vcd");
    public string ExecutionMarker => Path.Combine(Root, "executed.marker");

    public P00PackFixture()
    {
        Directory.CreateDirectory(Root);
        foreach ((string name, byte[] bytes) in files) File.WriteAllBytes(Path.Combine(Root, name), bytes);
        WriteManifest();
    }

    private void WriteManifest()
    {
        StringBuilder text = new StringBuilder();
        foreach ((string name, byte[] bytes) in files.OrderBy(p => p.Key, StringComparer.Ordinal))
            text.Append(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()).Append("  ").Append(name).Append('\n');
        File.WriteAllText(ManifestPath, text.ToString(), new UTF8Encoding(false));
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
