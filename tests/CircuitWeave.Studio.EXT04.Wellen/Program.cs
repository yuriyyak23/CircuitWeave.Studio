// SPDX-License-Identifier: GPL-3.0-only
// Isolated executable smoke tests. A real native process is started ONLY by explicit
// test CLI argument in CI, never by Studio or a loaded project.
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Traces.External;
using CircuitWeave.Studio.Traces.External.Wellen;
using CircuitWeave.Studio.Traces.VcdIndex;

static void Check(bool condition, string what)
{
    if (!condition) throw new Exception("EXT04 failed: " + what);
}
static async Task Reject(Func<Task> action, string name)
{
    try { await action(); throw new Exception("Unexpected acceptance: " + name); }
    catch (Exception ex) when (ex is InvalidDataException or ArgumentException or EndOfStreamException)
    {
        Console.WriteLine("REJECTED: " + name);
    }
}
static byte[] Frame(object reply)
{
    var json = JsonSerializer.SerializeToUtf8Bytes(reply);
    var bytes = new byte[json.Length + 4];
    BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)json.Length);
    json.CopyTo(bytes.AsSpan(4));
    return bytes;
}
const string Sha = "aabbccdd00112233445566778899aabbccdd00112233445566778899aabbccdd";
const string RequestId = "00000000000000000000000000000000";
var inputPath = Path.Combine(Path.GetTempPath(), "ext04-fake.vcd");
var query = new ExternalWaveformQuery(Sha, ["top.clk"], 0, 8, 4, null);

async Task QueryFake(object response, Action<ExternalWaveformPage>? check = null)
{
    using var input = new MemoryStream(Frame(response));
    using var output = new MemoryStream();
    using var adapter = new WellenIpcQueryBackend(output, input, inputPath, Sha);
    if (check is null)
        await Reject(() => adapter.QueryAsync(query, default), "malformed/mismatched response");
    else
        check(await adapter.QueryAsync(query, default));
    // Confirm no host-generated PATH commands, native handles or shell arguments.
    if (output.Length > 0)
    {
        output.Position = 0;
        var header = new byte[4];
        await output.ReadExactlyAsync(header);
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(header);
        Check(n <= 32768, "bounded request frame");
        var body = new byte[(int)n];
        await output.ReadExactlyAsync(body);
        using var request = JsonDocument.Parse(body);
        Check(request.RootElement.GetProperty("path").GetString() == inputPath,
            "exact pinned input path");
        Check(request.RootElement.GetProperty("waveform_sha256").GetString() == Sha,
            "exact pinned digest");
    }
}

object Valid(string value = "X", string unit = "PicoSeconds", string digest = Sha,
    string status = "ok") =>
    new
    {
        protocol_version = 1,
        request_id = RequestId,
        status,
        waveform_sha256 = digest,
        reader_version = WellenIpcQueryBackend.PinnedReaderVersion,
        timebase = new { factor = 10, unit },
        transitions = new[] { new { signal_id = "top.clk", tick = 5, value } },
        continuation_token = (string?)null,
        error = (string?)null
    };

// Fake frames use fixed nonce; the client must reject replayed or spoofed responses.
await QueryFake(Valid());
await QueryFake(Valid("U"));
await QueryFake(Valid("X", "Unknown"));
await QueryFake(Valid("X", "PicoSeconds", "0" + Sha[1..]));
await QueryFake(new { protocol_version = 999, request_id = RequestId,
    waveform_sha256 = Sha, status = "ok", reader_version = WellenIpcQueryBackend.PinnedReaderVersion,
    transitions = Array.Empty<object>(), timebase = new { factor = 10, unit = "PicoSeconds" },
    continuation_token = (string?)null, error = (string?)null });
using (var output = new MemoryStream())
using (var response = new MemoryStream([0xFF, 0xFF, 0xFF, 0x7F]))
using (var adapter = new WellenIpcQueryBackend(output, response, inputPath, Sha))
    await Reject(() => adapter.QueryAsync(query, default), "oversized response length");
using (var output = new MemoryStream())
using (var response = new MemoryStream([0x02, 0x00, 0x00, 0x00, 0x7b]))
using (var adapter = new WellenIpcQueryBackend(output, response, inputPath, Sha))
    await Reject(() => adapter.QueryAsync(query, default), "truncated response frame");
using (var output = new MemoryStream())
using (var response = new MemoryStream())
using (var adapter = new WellenIpcQueryBackend(output, response, inputPath, Sha))
{
    await Reject(() => adapter.QueryAsync(query with { WaveformSha256 = "1" + Sha[1..] }, default),
        "wrong request waveform digest");
    await Reject(() => adapter.QueryAsync(query with { WaveformSha256 = null! }, default),
        "null request waveform digest");
    await Reject(() => adapter.QueryAsync(query with { SourceCatalogDigest = "1" + Sha[1..] }, default),
        "wrong request catalog digest");
    await Reject(() => adapter.QueryAsync(query with { SignalIds = ["top.clk", "top.clk"] }, default),
        "duplicated signals");
    await Reject(() => adapter.QueryAsync(query with { MaximumTransitions = 4097 }, default),
        "overwide result budget");
    await Reject(() => adapter.QueryAsync(query with { StartTick = 9 }, default),
        "reversed time window");
    using var cancelled = new CancellationTokenSource();
    cancelled.Cancel();
    try
    {
        await adapter.QueryAsync(query, cancelled.Token);
        throw new Exception("Pre-cancelled request accepted");
    }
    catch (OperationCanceledException) { }
    Check(output.Length == 0, "cancelled request must never reach child");
}
foreach (var unsafeSignal in new[] { "top.\u202Eclk", "top.\u2066clk", "top.\u2028clk", "top.\u2029clk" })
{
    using var output = new MemoryStream();
    using var response = new MemoryStream();
    using var adapter = new WellenIpcQueryBackend(output, response, inputPath, Sha);
    await Reject(() => adapter.QueryAsync(query with { SignalIds = [unsafeSignal] }, default),
        "display-unsafe Unicode signal ID");
    Check(output.Length == 0, "unsafe signal ID rejected before native IPC");
}
await PositiveIpcSmoke.RunAsync();
Console.WriteLine("EXT04 .NET IPC negative tests PASS (no native tool started).");

if (args.Length == 1)
{
    string bridge = Path.GetFullPath(args[0]);
    Check(File.Exists(bridge), "explicitly supplied native bridge executable exists");
    string root = Path.Combine(Path.GetTempPath(), "ext04-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try
    {
        string path = Path.Combine(root, "fixture.vcd");
        string vcd = """
            $timescale 10 ps $end
            $scope module top $end
            $var wire 1 ! clk $end
            $var wire 1 ! alias $end
            $upscope $end
            $enddefinitions $end
            $dumpvars
            x!
            $end
            #5
            1!
            #7
            0!
            #8
            z!
            """ + "\n";
        await File.WriteAllTextAsync(path, vcd);
        var structural = await new VcdIndexedReader().BuildIndexAsync(path);
        Check(structural.Success, "existing bounded VCD structural reader still works");
        string sha = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)))
            .ToLowerInvariant();

        async Task<ExternalWaveformPage> RunNative(string file, string digest,
            ExternalWaveformQuery q)
        {
            var info = new ProcessStartInfo(bridge)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(info) ?? throw new Exception("Test bridge did not start");
            try
            {
                using var adapter = new WellenIpcQueryBackend(
                    proc.StandardInput.BaseStream, proc.StandardOutput.BaseStream, file, digest);
                return await adapter.QueryAsync(q, new CancellationTokenSource(
                    TimeSpan.FromSeconds(20)).Token);
            }
            finally
            {
                if (!proc.HasExited) proc.Kill(entireProcessTree: true);
                await proc.WaitForExitAsync();
            }
        }
        var q = new ExternalWaveformQuery(sha, ["top.clk", "top.alias"], 0, 8, 8, null);
        var page = await RunNative(path, sha, q);
        Check(page.Transitions.Count == 8, "actual bridge alias sample yields eight changes");
        Check(page.Transitions.Count(t => t.FourStateValue == "X") == 2 &&
              page.Transitions.Count(t => t.FourStateValue == "1") == 2 &&
              page.Transitions.Count(t => t.FourStateValue == "0") == 2 &&
              page.Transitions.Count(t => t.FourStateValue == "Z") == 2,
            "real wellen four-state + alias parity");
        Check(page.Timebase?.Factor == 10 && page.Timebase.Unit == "PicoSeconds",
            "exact source timescale 10ps");
        if (OperatingSystem.IsWindows())
        {
            // A directory junction does not require Developer Mode or the
            // symlink privilege. It must be rejected before the target VCD is
            // opened, even though the target bytes and digest are valid.
            string junction = Path.Combine(Path.GetDirectoryName(root)!,
                Path.GetFileName(root) + "-junction");
            var createJunction = new ProcessStartInfo(
                Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                Arguments = $"/d /c mklink /J \"{junction}\" \"{root}\""
            };
            using (var linkProcess = Process.Start(createJunction)
                ?? throw new Exception("Could not start junction positive control"))
            {
                await linkProcess.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                Check(linkProcess.ExitCode == 0 && Directory.Exists(junction),
                    "Windows junction positive control created");
            }
            try
            {
                await Reject(() => RunNative(Path.Combine(junction, "fixture.vcd"), sha, q),
                    "real Windows directory junction path component");
                Console.WriteLine("PASS native Windows bridge refused a junction path component");
            }
            finally
            {
                Directory.Delete(junction);
            }
        }
        await Reject(() => RunNative(path, sha, q with { MaximumTransitions = 7 }),
            "real native hard transition budget");
        await File.AppendAllTextAsync(path, "#9\n0!\n");
        await Reject(() => RunNative(path, sha, q), "modified artifact digest blocked");
        await File.WriteAllTextAsync(path, "\0garbage");
        var corruptHash = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path)))
            .ToLowerInvariant();
        await Reject(() => RunNative(path, corruptHash,
            q with { WaveformSha256 = corruptHash }), "corrupt native file is contained");
        Console.WriteLine("EXT04 actual native VCD integration PASS (explicit test invocation).");
    }
    finally { Directory.Delete(root, recursive: true); }
}
else if (args.Length != 0)
    throw new ArgumentException("Usage: dotnet run --project ... [explicit bridge executable path]");
else
    Console.WriteLine("EXT04 native tool NOT RUN: no explicitly supplied compiled bridge.");
