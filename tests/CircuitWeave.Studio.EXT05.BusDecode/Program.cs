// SPDX-License-Identifier: GPL-3.0-only
// Standalone EXT05 smoke / adversarial suite; no EDA binary or TCP is invoked.
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Schematic.External;
using CircuitWeave.Studio.Traces.External;
using CircuitWeave.Studio.Traces.External.WaveCrux;
using CircuitWeave.Studio.Traces.VcdIndex;

static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException("EXT05: " + message);
}
static async Task MustReject(Func<Task> action, string caseName)
{
    try { await action(); }
    catch (InvalidDataException) { Console.WriteLine("REJECT " + caseName); return; }
    throw new InvalidOperationException("EXT05 accepted forbidden " + caseName);
}
static string Sha(byte[] bytes) =>
    Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string H(char c) => new(c, 64);

var root = Path.Combine(Path.GetTempPath(), "cw-ext05-" + Guid.NewGuid().ToString("N"));
var monitorRoot = Path.Combine(Path.GetTempPath(), "cw-ext05-monitor-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(monitorRoot);
try
{
    var monitorFile = Path.Combine(monitorRoot, "selected.csv");
    await File.WriteAllTextAsync(monitorFile, "initial\n");
    static async Task RequireMonitorFile(string path, CancellationToken token)
    {
        _ = await File.ReadAllTextAsync(path, token);
    }
    var stoppedMonitor = await YosysObservationMonitor.StartAsync(monitorRoot, ["selected.csv"],
        token => RequireMonitorFile(monitorFile, token));
    stoppedMonitor.Dispose();
    var stoppedResult = await stoppedMonitor.Completion.WaitAsync(TimeSpan.FromSeconds(2));
    Check(stoppedResult.Kind == YosysObservationCompletionKind.Stopped,
        "monitor disposal reports typed Stopped completion");

    using var monitorStartCancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
    try
    {
        _ = await YosysObservationMonitor.StartAsync(monitorRoot, ["selected.csv"],
            async token => await Task.Delay(TimeSpan.FromSeconds(1), token), monitorStartCancellation.Token);
        Check(false, "cancelled monitor start is refused");
    }
    catch (OperationCanceledException) when (monitorStartCancellation.IsCancellationRequested)
    { Check(true, "cancelled monitor start is refused and disposes its watcher"); }

    var activeMonitor = await YosysObservationMonitor.StartAsync(monitorRoot, ["selected.csv"],
        token => RequireMonitorFile(monitorFile, token));
    await File.AppendAllTextAsync(monitorFile, "changed\n");
    var staleResult = await activeMonitor.Completion.WaitAsync(TimeSpan.FromSeconds(5));
    Check(staleResult.Kind == YosysObservationCompletionKind.Stale,
        "real FileSystemWatcher event reports typed Stale completion");
    activeMonitor.Dispose();
    Console.WriteLine("PASS real CSV watcher stale event and typed disposal completion");
}
finally { Directory.Delete(monitorRoot, recursive: true); }
Directory.CreateDirectory(root);
try
{
    var id = Guid.NewGuid();
    var records = new[]
    {
        ("spi", "SPI"), ("i2c", "I²C"), ("uart", "UART"),
        ("axi4-lite", "AXI4-Lite"), ("apb", "APB")
    };
    var transitions = new ExternalWaveformTransition[]
    {
        new("top.bus.clk", 10, "1"), new("top.bus.clk", 20, "0"),
        new("top.bus.data", 10, "X"), new("top.bus.data", 20, "Z")
    };
    var waveform = new WaveCruxBoundWaveform(
        H('a'), H('b'), H('c'), 1_000_000, 40, transitions);
    var request = new ExternalBusDecodeRequest(H('a'), "spi", H('b'), H('c'), 0, 40);
    var csvPath = Path.Combine(root, "transactions.csv");

    static string Csv(string decoder, string label = "WRITE", string start = "10",
        string end = "20", string error = "false") =>
        "#,Decoder,Start,End,Label,Error,\"data\"\n" +
        "1,\"" + decoder + "\"," + start + "," + end + ",\"" + label +
        "\"," + error + ",\"0x12\"\n";

    var vcdPath = Path.Combine(root, "anchor.vcd");
    const string vcd = "$timescale 1 ns $end\n$scope module top $end\n$scope module bus $end\n" +
        "$var wire 1 ! clk $end\n$var wire 1 # data $end\n$upscope $end\n$upscope $end\n" +
        "$enddefinitions $end\n#10\n1!\nx#\n#20\n0!\nz#\n#40\n";
    await File.WriteAllTextAsync(vcdPath, vcd);
    var vcdSha = Sha(await File.ReadAllBytesAsync(vcdPath));
    var pinnedVcd = await PinnedVcdSummary.CaptureAsync(vcdPath, vcdSha);
    var csvBytes = Encoding.UTF8.GetBytes(Csv("SPI"));
    await File.WriteAllBytesAsync(csvPath, csvBytes);
    var inspectedCsv = await WaveCruxCsvFileDecoder.InspectAsync(csvPath);
    Check(inspectedCsv.Size == csvBytes.Length && inspectedCsv.Sha256.Equals(Sha(csvBytes), StringComparison.OrdinalIgnoreCase),
        "selected CSV byte inspection reports measured hash and length");
    using (var cancelledInspection = new CancellationTokenSource())
    {
        cancelledInspection.Cancel();
        try { await WaveCruxCsvFileDecoder.InspectAsync(csvPath, cancelledInspection.Token); throw new Exception("Cancelled inspection accepted"); }
        catch (OperationCanceledException) { }
    }
    var imported = await WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
        ["top.bus.clk", "top.bus.data"], 0, 40, true);
    Check(imported.Count == 1 && imported[0].StartTick == 10 && imported[0].EndTick == 20,
        "explicit CSV import uses real pinned VCD anchor transitions");
    try
    {
        await WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
            ["top.bus.clk"], 0, 40, false);
        throw new Exception("Unapproved VCD import accepted");
    }
    catch (UnauthorizedAccessException) { }
    await MustReject(() => WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, H('0'), "spi", H('b'), H('c'),
        ["top.bus.clk"], 0, 40, true), "VCD import mismatched CSV digest");
    await MustReject(() => WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
        ["top.bus.missing"], 0, 40, true), "VCD import unknown anchor");
    using (var stopped = new CancellationTokenSource())
    {
        stopped.Cancel();
        try
        {
            await WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
                ["top.bus.clk"], 0, 40, true, stopped.Token);
            throw new Exception("Cancelled VCD import accepted");
        }
        catch (OperationCanceledException) { }
    }
    await File.AppendAllTextAsync(csvPath, "\n");
    await MustReject(() => WaveCruxCsvFileDecoder.RequireCurrentAsync(csvPath, Sha(csvBytes)), "changed CSV recheck");
    await File.WriteAllBytesAsync(csvPath, csvBytes);
    await MustReject(() => WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
        ["top.bus.clk", "top.bus.clk"], 0, 40, true), "duplicate VCD anchors");
    var largeVcdPath = Path.Combine(root, "large-anchor.vcd");
    var largeVcd = "$timescale 1 ns $end\n$scope module top $end\n$var wire 1 ! clk $end\n" +
        "$upscope $end\n$enddefinitions $end\n#10\n" +
        string.Concat(Enumerable.Range(0, 8193).Select(i => i % 2 == 0 ? "0!\n" : "1!\n")) + "#40\n";
    await File.WriteAllTextAsync(largeVcdPath, largeVcd);
    var largeIndex = await PinnedVcdSummary.CaptureAsync(largeVcdPath, Sha(await File.ReadAllBytesAsync(largeVcdPath)));
    await MustReject(() => WaveCruxVcdImport.ImportAsync(largeIndex, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
        ["top.clk"], 0, 40, true), "VCD anchor sample budget");
    await File.AppendAllTextAsync(vcdPath, "\n");
    await MustReject(() => WaveCruxVcdImport.ImportAsync(pinnedVcd, csvPath, Sha(csvBytes), "spi", H('b'), H('c'),
        ["top.bus.clk"], 0, 40, true), "VCD import stale waveform");
    Console.WriteLine("PASS pinned VCD and CSV candidate import, consent, digest, signal and stale refusals");

    static WaveCruxCsvPermit Permit(
        Guid session, string sha, string protocol) =>
        new(session, sha, H('a'), protocol, H('b'), H('c'),
            1_000_000, ["top.bus.clk", "top.bus.data"]);

    async Task<WaveCruxCsvFileDecoder> Decoder(string protocol, string csv)
    {
        var bytes = Encoding.UTF8.GetBytes(csv);
        await File.WriteAllBytesAsync(csvPath, bytes);
        return new WaveCruxCsvFileDecoder(csvPath, Permit(id, Sha(bytes), protocol),
            waveform, id);
    }

    foreach (var (protocol, label) in records)
    {
        var decoder = await Decoder(protocol, Csv(label, "READ \"\"quoted\"\""));
        var tx = await ((IExternalBusTransactionDecoder)decoder).DecodeAsync(
            request with { ProtocolId = protocol }, CancellationToken.None);
        Check(tx.Count == 1 && tx[0].ProtocolId == protocol &&
              tx[0].StartTick == 10 && tx[0].EndTick == 20 &&
              tx[0].TransactionKind == "READ \"quoted\"" &&
              tx[0].PayloadDigest.Length == 64 && tx[0].ReportedFields.Count == 1 &&
              tx[0].ReportedFields["data"] == "0x12",
              protocol + " bound CSV observation");
        Console.WriteLine("PASS " + protocol + " anchored CSV");
    }
    var quotedFields = await Decoder("spi", Csv("SPI").Replace("\"data\"\n", "\"d,ata\",\"note\"\n", StringComparison.Ordinal)
        .Replace("\"0x12\"\n", "\"a,\"\"b\"\"\",\"\"\n", StringComparison.Ordinal));
    var quotedResult = await quotedFields.DecodeAsync(request, CancellationToken.None);
    Check(quotedResult.Single().ReportedFields["d,ata"] == "a,\"b\"" &&
          quotedResult.Single().ReportedFields["note"] == "", "quoted dynamic CSV fields preserved");
    var emptyField = await Decoder("spi", Csv("SPI").Replace("\"data\"\n", "\"\"\n", StringComparison.Ordinal));
    await MustReject(() => emptyField.DecodeAsync(request, CancellationToken.None), "empty dynamic field name");
    var emptyHeaderOnly = await Decoder("spi", "#,Decoder,Start,End,Label,Error,\"\"\n");
    await MustReject(() => emptyHeaderOnly.DecodeAsync(request, CancellationToken.None), "empty dynamic name in zero-row CSV");
    // Decoder error flag is a raw observation, never a verification verdict.
    var flagged = await Decoder("apb", Csv("APB", error: "true"));
    var flaggedResult = await flagged.DecodeAsync(
        request with { ProtocolId = "apb" }, CancellationToken.None);
    Check(flaggedResult.Single().DecoderReportedError, "upstream error flag retained");

    var bidi = await Decoder("spi", Csv("SPI", label: "READ\u202EFAIL"));
    await MustReject(() => bidi.DecodeAsync(request, CancellationToken.None),
        "bidi/format spoofing control");
    var dupHeader = await Decoder("spi",
        Csv("SPI").Replace("\"data\"", "\"Error\"", StringComparison.Ordinal));
    await MustReject(() => dupHeader.DecodeAsync(request, CancellationToken.None),
        "duplicate dynamic CSV column");
    var duplicateIds = await Decoder("spi", Csv("SPI") +
        "1,\"SPI\",10,20,\"READ\",false,\"0x00\"\n");
    await MustReject(() => duplicateIds.DecodeAsync(request, CancellationToken.None),
        "duplicate transaction row IDs");
    var wrongDecoder = await Decoder("spi", Csv("AXI4-Lite"));
    await MustReject(() => wrongDecoder.DecodeAsync(request, CancellationToken.None),
        "mixed or mislabeled decoder");
    var broken = await Decoder("spi", "garbage\n");
    await MustReject(() => broken.DecodeAsync(request, CancellationToken.None),
        "malformed payload/header");
    var badUtf8 = new byte[] { 0xFF, 0xFE, 0x0A };
    await File.WriteAllBytesAsync(csvPath, badUtf8);
    var invalid = new WaveCruxCsvFileDecoder(csvPath,
        Permit(id, Sha(badUtf8), "spi"), waveform, id);
    await MustReject(() => invalid.DecodeAsync(request, CancellationToken.None),
        "invalid UTF-8");

    var stale = await Decoder("spi", Csv("SPI"));
    await File.AppendAllTextAsync(csvPath, "2,\"SPI\",10,20,\"READ\",false,\"0x00\"\n");
    await MustReject(() => stale.DecodeAsync(request, CancellationToken.None),
        "changed report digest");
    var clockPermit = new WaveCruxCsvPermit(id,
        Sha(await File.ReadAllBytesAsync(csvPath)), H('a'), "spi",
        H('b'), H('c'), 1000, ["top.bus.clk", "top.bus.data"]);
    await MustReject(() => new WaveCruxCsvFileDecoder(csvPath, clockPermit,
        waveform, id).DecodeAsync(request, CancellationToken.None),
        "mismatched timebase");

    var unanchored = await Decoder("spi", Csv("SPI", start: "11"));
    await MustReject(() => unanchored.DecodeAsync(request, CancellationToken.None),
        "invented transaction timestamp");
    var reversed = await Decoder("spi", Csv("SPI", start: "20", end: "10"));
    await MustReject(() => reversed.DecodeAsync(request, CancellationToken.None),
        "reversed timestamps");

    var replay = await Decoder("spi", Csv("SPI"));
    await replay.DecodeAsync(request, CancellationToken.None);
    await MustReject(() => replay.DecodeAsync(request, CancellationToken.None),
        "same-object replay");

    // Prior implementation protected only the decoder instance. A second
    // decoder constructed with the *same* grant could re-import the file.
    var oneShotGrant = Permit(id, Sha(await File.ReadAllBytesAsync(csvPath)), "spi");
    var firstDecoder = new WaveCruxCsvFileDecoder(
        csvPath, oneShotGrant, waveform, id);
    var secondDecoder = new WaveCruxCsvFileDecoder(
        csvPath, oneShotGrant, waveform, id);
    await firstDecoder.DecodeAsync(request, CancellationToken.None);
    await MustReject(() => secondDecoder.DecodeAsync(request, CancellationToken.None),
        "same-permit cross-decoder replay");

    // The permit snapshots its mapped list; later mutation by the caller
    // cannot silently change the approved bus anchor set.
    var mutableIds = new List<string> { "top.bus.clk", "top.bus.data" };
    var frozenGrant = new WaveCruxCsvPermit(id, Sha(await File.ReadAllBytesAsync(csvPath)), H('a'),
        "spi", H('b'), H('c'), 1_000_000, mutableIds);
    mutableIds[0] = "top.bus.not-a-clock";
    Check(frozenGrant.AnchorSignalIds[0] == "top.bus.clk",
        "approval captures immutable signal mapping");
    var frozenDecoder = new WaveCruxCsvFileDecoder(csvPath, frozenGrant, waveform, id);
    Check((await frozenDecoder.DecodeAsync(request, CancellationToken.None)).Count == 1,
        "mutating caller list does not alter frozen permit");

    var concurrentGrant = Permit(id, Sha(await File.ReadAllBytesAsync(csvPath)), "spi");
    var concurrentFirst = new WaveCruxCsvFileDecoder(csvPath, concurrentGrant, waveform, id);
    var concurrentSecond = new WaveCruxCsvFileDecoder(csvPath, concurrentGrant, waveform, id);
    async Task<bool> Attempt(WaveCruxCsvFileDecoder decoder)
    {
        try { await decoder.DecodeAsync(request, CancellationToken.None); return true; }
        catch (InvalidDataException) { return false; }
    }
    var concurrent = await Task.WhenAll(
        Attempt(concurrentFirst), Attempt(concurrentSecond));
    Check(concurrent.Count(x => x) == 1, "racing consumers get exactly one permit");
    var fileSha = Sha(await File.ReadAllBytesAsync(csvPath));

    // A valid row referring to an *absent mapped signal* is not a
    // sufficiently identified bus. A clock-only anchor must not make a
    // nonexistent explicit data/signal binding appear valid.
    var missingAnchor = new WaveCruxCsvPermit(id, fileSha, H('a'),
        "spi", H('b'), H('c'), 1_000_000,
        ["top.bus.clk", "top.bus.nonexistent"]);
    await MustReject(() => new WaveCruxCsvFileDecoder(
        csvPath, missingAnchor, waveform, id).DecodeAsync(request, CancellationToken.None),
        "missing explicitly mapped signal");

    // A bounded sample count alone is not sufficient: an attacker could pass
    // thousands of 64K-wide four-state vectors and force a >500 MiB scan.
    var massiveSamples = Enumerable.Range(0, 65)
        .Select(i => new ExternalWaveformTransition(
            i % 2 == 0 ? "top.bus.clk" : "top.bus.data",
            (ulong)(10 + i), new string('0', 65536)))
        .ToArray();
    var massiveWaveform = waveform with { LastTick = 200, Transitions = massiveSamples };
    await MustReject(() => new WaveCruxCsvFileDecoder(
        csvPath, Permit(id, fileSha, "spi"), massiveWaveform, id)
        .DecodeAsync(request, CancellationToken.None), "normalized four-state memory budget");

    // Same CSV data row with a *different dynamic field name* must not
    // preserve payload identity. The digest is scoped to the entire report.
    var firstHeader = await Decoder("spi", Csv("SPI"));
    var firstHash = (await firstHeader.DecodeAsync(request, CancellationToken.None))
        .Single().PayloadDigest;
    var secondHeader = await Decoder("spi",
        Csv("SPI").Replace("\"data\"", "\"address\"", StringComparison.Ordinal));
    var secondHash = (await secondHeader.DecodeAsync(request, CancellationToken.None))
        .Single().PayloadDigest;
    Check(firstHash != secondHash, "payload digest includes the export header");
    await Decoder("spi", Csv("SPI")); // restore baseline CSV before pathname negatives
    await MustReject(() => new WaveCruxCsvFileDecoder(csvPath, Permit(id, fileSha, "spi"),
        waveform, Guid.NewGuid()).DecodeAsync(request, CancellationToken.None),
        "foreign session");
    await MustReject(() => new WaveCruxCsvFileDecoder(csvPath,
        new WaveCruxCsvPermit(id, fileSha, H('d'), "spi",
            H('b'), H('c'), 1_000_000, ["top.bus.clk", "top.bus.data"]),
        waveform, id).DecodeAsync(request, CancellationToken.None),
        "foreign waveform");
    await MustReject(() => new WaveCruxCsvFileDecoder(csvPath,
        Permit(id, fileSha, "axi4"), waveform, id).DecodeAsync(
            request with { ProtocolId = "axi4" }, CancellationToken.None),
        "unsupported AXI4 full");

    foreach (var unsafePath in new[]
    {
        "http://127.0.0.1:54321/transactions.csv",
        "http://192.0.2.4:54322/transactions.csv",
        @"\\evil-host\share\transactions.csv",
        "relative/transactions.csv",
        Path.Combine(root, "transactions.json")
    })
    {
        await MustReject(() => new WaveCruxCsvFileDecoder(
            unsafePath, Permit(id, fileSha, "spi"), waveform, id)
            .DecodeAsync(request, CancellationToken.None),
            "unauthorized port/network/non-local input " + unsafePath);
    }

    if (OperatingSystem.IsWindows())
    {
        var ads = Path.Combine(root, "normal.csv:alternate.csv");
        await MustReject(() => new WaveCruxCsvFileDecoder(
            ads, Permit(id, fileSha, "spi"), waveform, id)
            .DecodeAsync(request, CancellationToken.None),
            "Windows NTFS alternate data stream");
    }

    var empty = Path.Combine(root, "empty.csv");
    await File.WriteAllBytesAsync(empty, Array.Empty<byte>());
    await MustReject(() => new WaveCruxCsvFileDecoder(
        empty, Permit(id, Sha(Array.Empty<byte>()), "spi"), waveform, id)
        .DecodeAsync(request, CancellationToken.None), "empty/special file preflight");

    var huge = Path.Combine(root, "oversized.csv");
    await using (var file = new FileStream(huge, FileMode.CreateNew, FileAccess.Write))
        file.SetLength(WaveCruxCsvFileDecoder.MaxReportBytes + 1L);
    await MustReject(() => new WaveCruxCsvFileDecoder(
        huge, Permit(id, fileSha, "spi"), waveform, id)
        .DecodeAsync(request, CancellationToken.None), "oversized message");

    var cancelled = await Decoder("spi", Csv("SPI"));
    using (var cts = new CancellationTokenSource())
    {
        cts.Cancel();
        try
        {
            await cancelled.DecodeAsync(request, cts.Token);
            throw new InvalidOperationException("Cancellation was ignored.");
        }
        catch (OperationCanceledException) { }
    }

    if (OperatingSystem.IsLinux())
    {
        var link = Path.Combine(root, "link.csv");
        File.CreateSymbolicLink(link, csvPath);
        await MustReject(() => new WaveCruxCsvFileDecoder(link,
            Permit(id, fileSha, "spi"), waveform, id)
            .DecodeAsync(request, CancellationToken.None),
            "symlinked report");
    }

    if (args.Length == 2 && args[0] == "--rohd-vcd")
    {
        var realPath = Path.GetFullPath(args[1]);
        var realIndex = await PinnedVcdSummary.CaptureAsync(realPath, Sha(await File.ReadAllBytesAsync(realPath)));
        var syntheticRows = Encoding.UTF8.GetBytes(Csv("SPI", start: "5", end: "10"));
        await File.WriteAllBytesAsync(csvPath, syntheticRows);
        var bound = await WaveCruxVcdImport.ImportAsync(realIndex, csvPath, Sha(syntheticRows), "spi", H('b'), H('c'),
            ["test.clk"], 0, realIndex.Index.LastTimestamp, true);
        Check(bound.Count == 1 && bound[0].StartTick == 5 && bound[0].EndTick == 10,
            "synthetic CSV anchored to local ROHD VCD transitions");
        Console.WriteLine("PASS synthetic CSV against local ROHD VCD anchors; no WaveCrux export or protocol proof");
    }
    else if (args.Length != 0) throw new ArgumentException("Use --rohd-vcd <local VCD>.");

    Console.WriteLine("EXT05 PASS: five built-ins, error observation, strict CSV, " +
        "report-scoped digests, missing mapping, cross-instance and concurrent replay, " +
        "unsafe port/paths, timebase, four-state/CSV budgets, cancellation.");
}
finally
{
    Directory.Delete(root, recursive: true);
}
