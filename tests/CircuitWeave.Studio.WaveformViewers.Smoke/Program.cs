using System.Buffers.Binary;
using System.Security.Cryptography;
using CircuitWeave.Studio.WaveformViewers;

namespace CircuitWeave.Studio.WaveformViewers.Smoke;

internal static class Program
{
    private static int _passed;

    private static async Task Main()
    {
        await Check("preview has no side effects", async () =>
        {
            using var h = new Harness();
            var result = await h.Adapter.PreviewAsync(h.Request());
            Require(result.Status == ViewerStatus.Blocked && result.Preview is not null, "preview");
            Require(result.Preview!.WaveformSha256 == Harness.Hash(h.Vcd), "preview actual waveform bytes");
            Require(h.Runner.Calls == 0 && h.Consent.Calls == 0, "automatic execution");
        });
        await Check("published waveform digest must match the observed bytes before preview", async () =>
        {
            using var h = new Harness();
            string expected = Harness.Hash(h.Vcd);
            var accepted = await h.Adapter.PreviewAsync(h.Request(digest: expected));
            Require(accepted.Preview?.WaveformSha256 == expected &&
                h.Runner.Calls == 0 && h.Consent.Calls == 0, "matching publication pin remains preview-only");
            var stale = await h.Adapter.PreviewAsync(h.Request(digest: new string('0', 64)));
            Require(stale.Status == ViewerStatus.Blocked && stale.Preview is null &&
                h.Runner.Calls == 0 && h.Consent.Calls == 0, "stale publication pin fails before viewer launch");
        });
        if (OperatingSystem.IsWindows())
        {
            await Check("alternate stream refused before preview or approval", async () =>
            {
                using var h = new Harness();
                var result = await h.Adapter.PreviewAsync(h.Request(path: h.Vcd + ":hidden.vcd"));
                Require(result.Preview is null && result.Diagnostic.Contains("Alternate data streams") &&
                    h.Runner.Calls == 0 && h.Consent.Calls == 0, "alternate stream must fail before open or approval");
            });
        }
        await Check("Surfer exact argv and no shell", async () =>
        {
            using var h = new Harness();
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request());
            Require(result.Launched && h.Runner.Calls == 1 && h.Consent.Calls == 1, "handoff");
            Require(h.Runner.Last!.ExecutablePath == h.Tool, "absolute pinned tool");
            Require(h.Runner.Last.Arguments.SequenceEqual(new[] { h.Vcd }), "only absolute waveform argv");
            Require(result.Diagnostic.Contains("NOT RUN"), "never claims verification");
        });
        await Check("GTKWave file-level FST selection", async () =>
        {
            using var h = new Harness();
            h.Profiles.Profile = h.ValidProfile with { Viewer = ViewerKind.GtkWave };
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(ViewerKind.GtkWave, h.Fst));
            Require(result.Launched && result.Preview?.Format == "FST", "FST handoff");
            Require(h.Runner.Last!.Arguments.SequenceEqual(new[] { h.Fst }), "GTKWave argv");
        });
        await Check("GHW header handoff and invalid input refusal", async () =>
        {
            using var h = new Harness();
            var ghw = Path.Combine(h.Root, "trace.ghw");
            var bytes = new byte[] { 71, 72, 68, 76, 119, 97, 118, 101, 10, 16, 0, 1, 1, 4, 1, 0, 83 };
            File.WriteAllBytes(ghw, bytes);
            h.Profiles.Profile = h.ValidProfile with { Viewer = ViewerKind.GtkWave };
            var result = await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, ghw));
            Require(result.Preview?.Format == "GHW" && h.Runner.Calls == 0 && h.Consent.Calls == 0, "GHW preview only");
            File.WriteAllBytes(ghw, bytes[..16]);
            Require((await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, ghw))).Preview is null, "header-only GHW blocked");
            File.WriteAllBytes(ghw, [0x1f, 0x8b, .. bytes]);
            Require((await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, ghw))).Preview is null, "compressed GHW blocked");
            bytes[0] = 0;
            File.WriteAllBytes(ghw, bytes);
            Require((await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, ghw))).Preview is null, "bad GHW signature blocked");
            bytes[0] = 71;
            bytes[12] = 3;
            File.WriteAllBytes(ghw, bytes);
            Require((await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, ghw))).Preview is null, "bad GHW header blocked");
            Require((await h.Adapter.PreviewAsync(h.Request(ViewerKind.Surfer, ghw))).Preview is null, "Surfer GHW remains blocked");
        });
        await Check("gzip-wrapped FST is accepted for file handoff", async () =>
        {
            using var h = new Harness();
            h.Profiles.Profile = h.ValidProfile with { Viewer = ViewerKind.GtkWave };
            // Header-only fake: not a parsed or independently validated FST.
            var wrapped = new byte[40];
            wrapped[0] = 254; // FST_BL_ZWRAPPER, libfst
            BinaryPrimitives.WriteUInt64BigEndian(wrapped.AsSpan(1, 8), (ulong)wrapped.Length - 1);
            BinaryPrimitives.WriteUInt64BigEndian(wrapped.AsSpan(9, 8), 512);
            wrapped[17] = 0x1f;
            wrapped[18] = 0x8b; // gzip magic
            File.WriteAllBytes(h.Fst, wrapped);
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(ViewerKind.GtkWave, h.Fst));
            Require(result.Launched && h.Runner.Last!.Arguments.Single() == h.Fst, "wrapped FST handoff");
            BinaryPrimitives.WriteUInt64BigEndian(wrapped.AsSpan(1, 8), 0);
            File.WriteAllBytes(h.Fst, wrapped);
            var incomplete = await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, h.Fst));
            Require(incomplete.Preview is null, "unfinished wrapped file must be blocked");
            BinaryPrimitives.WriteUInt64BigEndian(wrapped.AsSpan(1, 8), 38);
            File.WriteAllBytes(h.Fst, wrapped);
            var truncated = await h.Adapter.PreviewAsync(h.Request(ViewerKind.GtkWave, h.Fst));
            Require(truncated.Preview is null, "incorrect wrapped length must be blocked");
        });
        await Check("spaces and literal quotes cannot inject argv", async () =>
        {
            using var h = new Harness();
            var quoted = Path.Combine(h.Root,
                OperatingSystem.IsWindows() ? "wave with extra spaces.vcd" : "wave \"quoted\" name.vcd");
            File.Copy(h.Vcd, quoted);
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(path: quoted, digest: Harness.Hash(quoted)));
            Require(result.Launched && h.Runner.Last!.Arguments.Count == 1 &&
                h.Runner.Last.Arguments[0] == quoted, "argv path preserved verbatim");
        });
        await Check("consent denied and missing approval blocked", async () =>
        {
            using var h = new Harness();
            h.Consent.Answer = false;
            await Block(h);
            h.Consent.Answer = true;
            h.Profiles.Profile = null;
            await Block(h);
            h.Profiles.Profile = h.ValidProfile with { Approved = false };
            await Block(h);
        });
        await Check("missing digest, wrong digest and viewer mismatch blocked", async () =>
        {
            using var h = new Harness();
            h.Profiles.Profile = h.ValidProfile with { ExecutableSha256 = "" };
            await Block(h);
            h.Profiles.Profile = h.ValidProfile with { ExecutableSha256 = new string('0', 64) };
            await Block(h);
            h.Profiles.Profile = h.ValidProfile with { Viewer = ViewerKind.GtkWave };
            await Block(h);
        });
        await Check("PATH tool hijack, absent binary and shell wrapper blocked", async () =>
        {
            using var h = new Harness();
            h.Profiles.Profile = h.ValidProfile with { ExecutablePath = "surfer" };
            await Block(h);
            h.Profiles.Profile = h.ValidProfile with { ExecutablePath = Path.Combine(h.Root, "missing.exe") };
            await Block(h);
            var wrapper = Path.Combine(h.Root, "wrapper.sh");
            File.Copy(h.Tool, wrapper);
            h.Profiles.Profile = h.ValidProfile with { ExecutablePath = wrapper };
            await Block(h);
        });
        await Check("native header for another OS is refused even with approved digest", async () =>
        {
            using var h = new Harness();
            File.WriteAllBytes(h.Tool, OperatingSystem.IsWindows()
                ? new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F' }
                : new byte[] { (byte)'M', (byte)'Z', 0, 0 });
            h.Profiles.Profile = h.ValidProfile with { ExecutableSha256 = Harness.Hash(h.Tool) };
            await Block(h);
        });
        await Check("shebang script and non-executable tools blocked", async () =>
        {
            using var h = new Harness();
            File.WriteAllText(h.Tool, "#!/bin/sh\necho not trusted");
            h.Profiles.Profile = h.ValidProfile with { ExecutableSha256 = Harness.Hash(h.Tool) };
            await Block(h);
            if (!OperatingSystem.IsWindows())
            {
                File.WriteAllBytes(h.Tool, new byte[] { 0x7f, 69, 76, 70, 1, 2, 3 });
                File.SetUnixFileMode(h.Tool, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                h.Profiles.Profile = h.ValidProfile with { ExecutableSha256 = Harness.Hash(h.Tool) };
                await Block(h);
            }
        });
        await Check("tool and waveform symlinks denied when supported", async () =>
        {
            using var h = new Harness();
            var toolLink = Path.Combine(h.Root, "tool_link" + (OperatingSystem.IsWindows() ? ".exe" : ""));
            var waveLink = Path.Combine(h.Root, "wave_link.vcd");
            try
            {
                File.CreateSymbolicLink(toolLink, h.Tool);
                File.CreateSymbolicLink(waveLink, h.Vcd);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                Console.WriteLine("SKIP symbolic-link creation: filesystem does not permit it");
                return;
            }
            h.Profiles.Profile = h.ValidProfile with { ExecutablePath = toolLink };
            await Block(h);
            h.Profiles.Profile = h.ValidProfile;
            await Block(h, h.Request(path: waveLink));
        });
        await Check("all extra flags rejected, including whitespace/quotes", async () =>
        {
            using var h = new Harness();
            foreach (var arg in new[] { "--script=evil", " ", "--command", "\"--save bad.gtkw\"" })
                await Block(h, h.Request(extra: new[] { arg }));
        });
        await Check("unknown viewer, extension, external URLs and traversal blocked", async () =>
        {
            using var h = new Harness();
            await Block(h, h.Request((ViewerKind)999));
            var other = Path.Combine(h.Root, "fake.txt");
            File.WriteAllText(other, "not VCD");
            await Block(h, h.Request(path: other));
            await Block(h, h.Request(path: "https://example.test/external.fst"));
            await Block(h, h.Request(path: "file:///tmp/external.vcd"));
            await Block(h, h.Request(path: Path.Combine(h.Root, "..", "wave.vcd")));
        });
        await Check("incomplete native FST header and invalid gzip wrapper are blocked", async () =>
        {
            using var h = new Harness();
            var headerOnly = new byte[330];
            BinaryPrimitives.WriteUInt64BigEndian(headerOnly.AsSpan(1, 8), 329);
            File.WriteAllBytes(h.Fst, headerOnly);
            await Block(h, h.Request(path: h.Fst));
            var badWrapper = new byte[40];
            badWrapper[0] = 254;
            BinaryPrimitives.WriteUInt64BigEndian(badWrapper.AsSpan(9, 8), 512);
            File.WriteAllBytes(h.Fst, badWrapper);
            await Block(h, h.Request(path: h.Fst));
        });
        await Check("placeholder FST and text placeholder VCD blocked", async () =>
        {
            using var h = new Harness();
            File.WriteAllText(h.Fst, "placeholder.fst");
            await Block(h, h.Request(path: h.Fst));
            File.WriteAllText(h.Vcd, "a fake waveform");
            await Block(h);
        });
        await Check("mismatched and malformed waveform byte hash blocked", async () =>
        {
            using var h = new Harness();
            await Block(h, h.Request(digest: new string('0', 64)));
            await Block(h, h.Request(digest: "sha-not-present"));
        });
        await Check("same-size waveform mutation after consent blocked without caller digest", async () =>
        {
            using var h = new Harness();
            var original = File.ReadAllText(h.Vcd);
            var replacement = original.Replace("0!\n", "1!\n", StringComparison.Ordinal);
            Require(replacement.Length == original.Length && replacement != original,
                "fixture must change waveform bytes without changing file length");
            h.Consent.OnConfirm = () => File.WriteAllText(h.Vcd, replacement);
            await Block(h);
        });
        await Check("waveform size changed after consent blocked", async () =>
        {
            using var h = new Harness();
            h.Consent.OnConfirm = () => File.AppendAllText(h.Vcd, "#1\n");
            await Block(h);
        });
        await Check("approved profile swap after consent blocked", async () =>
        {
            using var h = new Harness();
            h.Consent.OnConfirm = () =>
                h.Profiles.Profile = h.ValidProfile with { ProfileId = "changed-profile" };
            await Block(h);
        });
        await Check("runner failure and null outcome do not claim launched", async () =>
        {
            using var h = new Harness();
            h.Runner.Outcome = null!;
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request());
            Require(result.Status == ViewerStatus.Failed && !result.Launched, "null runner result");
        });
        await Check("nonzero exit is failed, never launched", async () =>
        {
            using var h = new Harness();
            h.Runner.Outcome = new ViewerProcessOutcome(9, "failed");
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request());
            Require(result.Status == ViewerStatus.Failed && !result.Launched &&
                result.Diagnostic.Contains("9"), "exit code");
        });
        await Check("untrusted long diagnostics are bounded", async () =>
        {
            using var h = new Harness();
            h.Runner.Outcome = new ViewerProcessOutcome(1, new string('a', 6000) + "\n");
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request());
            Require(result.Status == ViewerStatus.Failed && result.Diagnostic.Length < 300, "diagnostic bound");
        });
        await Check("cancel before approval never launches", async () =>
        {
            using var h = new Harness();
            using var token = new CancellationTokenSource();
            token.Cancel();
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(), token.Token);
            Require(result.Status == ViewerStatus.Cancelled &&
                h.Runner.Calls == 0 && h.Consent.Calls == 0, "cancel");
        });
        await Check("cancellation is respected even if runner returns success after cancellation", async () =>
        {
            using var h = new Harness();
            using var token = new CancellationTokenSource();
            h.Runner.CancelSource = token;
            h.Runner.ReturnAfterCancel = true;
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(), token.Token);
            Require(result.Status == ViewerStatus.Cancelled && !result.Launched, "runner ignored token");
        });
        await Check("committed GTKWave handoff survives late cancellation", async () =>
        {
            using var h = new Harness();
            using var token = new CancellationTokenSource();
            h.Profiles.Profile = h.ValidProfile with { Viewer = ViewerKind.GtkWave };
            h.Runner.CancelSource = token;
            h.Runner.ReturnAfterCancel = true;
            h.Runner.Outcome = new(null, "test-only transferred job") { OwnershipTransferred = true };
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(ViewerKind.GtkWave), token.Token);
            Require(result.Launched && result.StartedAndRunning && h.Runner.Calls == 1,
                "explicit committed handoff is not an exit or a cancellation claim");
        });
        await Check("cancel during process handoff never claims launched", async () =>
        {
            using var h = new Harness();
            using var token = new CancellationTokenSource();
            h.Runner.CancelSource = token;
            var result = await h.Adapter.OpenAfterUserActionAsync(h.Request(), token.Token);
            Require(result.Status == ViewerStatus.Cancelled && !result.Launched, "inflight cancel");
        });
        await Check("timeout from injected profile is bounded as Blocked", async () =>
        {
            using var h = new Harness();
            h.Profiles.ThrowTimeout = true;
            await Block(h);
        });
        await Check("real process runner validates argv before execution", async () =>
        {
            var runner = new NativeViewerProcessRunner();
            try
            {
                await runner.RunAsync(new ViewerProcessInvocation("/not/a/tool",
                    new[] { "--inject", "/tmp/sample.vcd" }, TimeSpan.FromSeconds(10)),
                    CancellationToken.None);
                throw new Exception("runner unexpectedly accepted two arguments");
            }
            catch (InvalidDataException) { }
        });
        Console.WriteLine($"S12 PASS: {_passed} independent positive/negative cases, FakeProcessRunner only.");
    }

    private static async Task Check(string name, Func<Task> action)
    {
        try { await action(); _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + name + ": " + ex);
            throw;
        }
    }

    private static async Task Block(Harness h, ViewerOpenRequest? request = null)
    {
        var calls = h.Runner.Calls;
        var result = await h.Adapter.OpenAfterUserActionAsync(request ?? h.Request());
        Require(result.Status == ViewerStatus.Blocked && h.Runner.Calls == calls, "unsafe input reached runner");
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }
}

internal sealed class Harness : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "cw-s12-" + Guid.NewGuid().ToString("N"));
    public string Vcd { get; }
    public string Fst { get; }
    public string Tool { get; }
    public ApprovedViewerProfile ValidProfile { get; }
    public FakeProfiles Profiles { get; } = new();
    public FakeConsent Consent { get; } = new();
    public FakeRunner Runner { get; } = new();
    public WaveformViewerAdapter Adapter => new(Profiles, Consent, Runner);

    public Harness()
    {
        Directory.CreateDirectory(Root);
        Tool = Path.Combine(Root, OperatingSystem.IsWindows() ? "pinned viewer.exe" : "pinned viewer");
        var nativeHeader = OperatingSystem.IsWindows()
            ? new byte[] { (byte)'M', (byte)'Z', 1, 2, 3, 4 }
            : OperatingSystem.IsMacOS()
                ? new byte[] { 0xcf, 0xfa, 0xed, 0xfe, 1, 2 }
                : new byte[] { 0x7f, (byte)'E', (byte)'L', (byte)'F', 1, 2 };
        File.WriteAllBytes(Tool, nativeHeader);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(Tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Vcd = Path.Combine(Root, "wave with spaces.vcd");
        File.WriteAllText(Vcd, "$date today $end\n$timescale 1ns $end\n$var wire 1 ! clk $end\n#0\n0!\n");
        Fst = Path.Combine(Root, "wave.fst");
        // File-level signature fixture, not an authentic FST simulation.
        var fst = new byte[342];
        BinaryPrimitives.WriteUInt64BigEndian(fst.AsSpan(1, 8), 329);
        System.Text.Encoding.ASCII.GetBytes("fstWriter fixture", fst.AsSpan(74));
        fst[330] = 4; // non-header data, not decoded by the adapter
        File.WriteAllBytes(Fst, fst);
        ValidProfile = new ApprovedViewerProfile("trusted-host-approval", ViewerKind.Surfer, Tool, Hash(Tool), true);
        Profiles.Profile = ValidProfile;
    }

    public ViewerOpenRequest Request(ViewerKind viewer = ViewerKind.Surfer,
        string? path = null, IReadOnlyList<string>? extra = null, string? digest = null) =>
        new(viewer, path ?? Vcd, extra, digest);

    public static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class FakeProfiles : IApprovedViewerProfileSource
{
    public ApprovedViewerProfile? Profile;
    public bool ThrowTimeout;
    public ValueTask<ApprovedViewerProfile?> FindAsync(ViewerKind viewer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (ThrowTimeout) throw new TimeoutException("Simulated unavailable registry.");
        return ValueTask.FromResult(Profile);
    }
}

internal sealed class FakeConsent : IViewerUserConsent
{
    public int Calls;
    public bool Answer = true;
    public Action? OnConfirm;
    public ValueTask<bool> ConfirmAsync(ViewerLaunchPreview preview, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        OnConfirm?.Invoke();
        return ValueTask.FromResult(Answer);
    }
}

internal sealed class FakeRunner : IViewerProcessRunner
{
    public int Calls;
    public ViewerProcessInvocation? Last;
    public ViewerProcessOutcome Outcome = new(null);
    public CancellationTokenSource? CancelSource;
    public bool ReturnAfterCancel;
    public Task<ViewerProcessOutcome> RunAsync(ViewerProcessInvocation invocation, CancellationToken token)
    {
        Calls++;
        Last = invocation;
        if (CancelSource is not null)
        {
            CancelSource.Cancel();
            if (!ReturnAfterCancel) token.ThrowIfCancellationRequested();
        }
        return Task.FromResult(Outcome);
    }
}
