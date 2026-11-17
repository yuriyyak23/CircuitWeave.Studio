using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.TraceComparison;

static void Check(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException("S13 trace compare smoke: " + name);
}
static string Header(string source, string? digest = null) => JsonSerializer.Serialize(new
{
    schemaVersion = StudioCandidateRetireTraceReader.Schema,
    sourceKind = source,
    evidenceDigest = digest,
    disposition = "candidateUnqualified"
});
static string Event(long sequence, int contextId, ulong pc = 0, ulong instruction = 0,
    long? cycle = null, string slotClass = "scalar", string registerWrite = "",
    string memoryEffects = "", string trap = "") => JsonSerializer.Serialize(new
    { sequence, contextId, pc, instruction, cycle, slotClass, registerWrite, memoryEffects, trap });

var root = Path.Combine(Path.GetTempPath(), "cwstudio-s13-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var traceFile = Path.Combine(root, "trace.jsonl");
    var parser = new StudioCandidateRetireTraceReader();
    var aligner = new StudioCandidateTraceAligner();

    async Task<StudioLoadResult<StudioRetireTraceDocument>> Parse(params string[] lines)
    {
        await File.WriteAllTextAsync(traceFile, string.Join("\n", lines) + "\n");
        return await parser.ReadDocumentAsync(traceFile);
    }
    async Task Reject(string name, params string[] lines)
    {
        var result = await Parse(lines);
        Check(!result.Success && result.Value is null, name);
    }
    static void Mismatch(StudioTraceDiagnostic diag, StudioTraceDifferenceKind kind,
        long? sequence, string name)
    {
        Check(diag.Kind == kind && diag.FirstMismatchSequence == sequence &&
            diag.Status == StudioEvidenceStatus.NotRun && diag.Message.Contains("NOT RUN",
            StringComparison.Ordinal), name);
    }

    // Producer-compatible JSONL with all four explicit SMT contexts, 64-bit extremes.
    var lines = new[]
    {
        Header("golden"),
        Event(0, 0, ulong.MaxValue, ulong.MaxValue, 0, "scalar", "r0=0xffffffffffffffff"),
        Event(1, 1, 0, 1, 1, "scalar", "r1=1"),
        Event(2, 2, 2, 2, 2, "scalar", "r2=2"),
        Event(3, 3, 3, 3, 3, "scalar", "r3=3"),
        Event(4, 0, 4, 4, 4, "load", "", "read:0x4000=0x3"),
        Event(5, 1, 5, 5, 5, "store", "", "write:0x4008=0x5"),
        Event(6, 2, 6, 6, 6, "scalar"),
        Event(7, 3, 7, 7, 7, "trap", "", "", "fault:7")
    };
    var loaded = await Parse(lines);
    Check(loaded.Success && loaded.Value is not null, "valid 4-context producer trace");
    var golden = loaded.Value!;
    Check(golden.Events.Count == 8 &&
        golden.Events[0].Pc == "0xffffffffffffffff" &&
        golden.Events[0].Instruction == "0xffffffffffffffff" &&
        golden.Events[7].ContextId == 3, "exact uint64 and stable sequence ordering");

    var rtl = golden with { SourceKind = "rtl" };
    Mismatch(aligner.Align(golden, rtl, new(4)), StudioTraceDifferenceKind.None,
        null, "matching four-context traces are still NOT RUN");
    var repeat = aligner.Align(golden, rtl, new(4));
    Check(repeat == aligner.Align(golden, rtl, new(4)), "stable deterministic diagnostics");
    var legacy = new StudioCandidateRetireDiff().Describe(golden.Events, rtl.Events,
        new string('f', 64));
    Check(legacy.Status == StudioEvidenceStatus.NotRun &&
        legacy.FirstMismatchSequence is null &&
        legacy.GoldenDigest is null && legacy.RtlDigest is null,
        "legacy projection cannot promote self-reported evidence");

    StudioRetireTraceDocument Edit(int index, Func<StudioRetireEvent, StudioRetireEvent> edit) =>
        rtl with { Events = rtl.Events.Select((e, i) => i == index ? edit(e) : e).ToArray() };

    Mismatch(aligner.Align(golden, Edit(3, e => e with { RegisterWrite = "r3=4" }),
        new(4)), StudioTraceDifferenceKind.RegisterMismatch, 3, "first register mismatch");
    Mismatch(aligner.Align(golden, Edit(5, e => e with { MemoryEffects = "write:0x4008=0x6" }),
        new(4)), StudioTraceDifferenceKind.MemoryMismatch, 5, "memory mismatch");
    Mismatch(aligner.Align(golden, Edit(7, e => e with { Trap = "fault:8" }),
        new(4)), StudioTraceDifferenceKind.TrapMismatch, 7, "trap mismatch");
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Pc = "0x0" }),
        new(4)), StudioTraceDifferenceKind.PcMismatch, 0, "uint64 PC mismatch");
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Instruction = "0x0" }),
        new(4)), StudioTraceDifferenceKind.InstructionMismatch, 0, "instruction mismatch");
    Mismatch(aligner.Align(golden, Edit(2, e => e with { ContextId = 3 }),
        new(4)), StudioTraceDifferenceKind.ContextMismatch, 2, "context participates in alignment");
    Mismatch(aligner.Align(golden, Edit(4, e => e with { Cycle = 100 }),
        new(4)), StudioTraceDifferenceKind.CycleMismatch, 4, "distinct cycles must not stutter");
    Mismatch(aligner.Align(golden, Edit(4, e => e with { Cycle = null }),
        new(4)), StudioTraceDifferenceKind.CycleMismatch, 4, "missing cycle cannot be inferred");
    Mismatch(aligner.Align(golden, Edit(4, e => e with { SlotClass = "scalar" }),
        new(4)), StudioTraceDifferenceKind.SlotMismatch, 4, "slot participates in alignment");

    Mismatch(aligner.Align(golden, Edit(7, e => e with { ContextId = 4 }),
        new(4)), StudioTraceDifferenceKind.OutOfDomainContext, 7,
        "reject non-four-SMT context with explicit bounds");

    var withoutMiddle = rtl with
    {
        Events = rtl.Events.Where(e => e.Sequence != 3).ToArray()
    };
    Mismatch(aligner.Align(golden, withoutMiddle, new(4)),
        StudioTraceDifferenceKind.MissingRtlEvent, 3, "missing RTL event");
    Mismatch(aligner.Align(withoutMiddle.Events, rtl.Events, new(4)),
        StudioTraceDifferenceKind.MissingGoldenEvent, 3, "missing Golden event");
    var withoutLast = rtl with { Events = rtl.Events.Take(7).ToArray() };
    Mismatch(aligner.Align(golden, withoutLast, new(4)),
        StudioTraceDifferenceKind.EventCountMismatch, 7, "trailing number-of-events");
    var reorder = rtl with
    {
        Events = rtl.Events.Take(2).Reverse().Concat(rtl.Events.Skip(2)).ToArray()
    };
    Mismatch(aligner.Align(golden, reorder, new(4)),
        StudioTraceDifferenceKind.ReorderedEvent, 0, "reordering not silently sorted");
    var duplicates = rtl with
    {
        Events = rtl.Events.Take(1).Concat(rtl.Events.Take(1))
            .Concat(rtl.Events.Skip(2)).ToArray()
    };
    Mismatch(aligner.Align(golden, duplicates, new(4)),
        StudioTraceDifferenceKind.DuplicateSequence, 0, "direct input duplicate");
    Mismatch(aligner.Align(golden, golden, new(4)),
        StudioTraceDifferenceKind.InvalidSource, null, "source identity required");
    Mismatch(aligner.Align(golden, rtl with { EvidenceDigest = new string('a', 64) }, new(4)),
        StudioTraceDifferenceKind.None, null, "header evidence digest cannot prove equality");

    // String values, including X/Z and capitalization, are opaque and compared exactly.
    Mismatch(aligner.Align(golden, Edit(1, e => e with { RegisterWrite = "r1=X" }),
        new(4)), StudioTraceDifferenceKind.RegisterMismatch, 1, "X register remains distinct");
    Mismatch(aligner.Align(golden, Edit(5, e => e with { MemoryEffects = "write:0x4008=Z" }),
        new(4)), StudioTraceDifferenceKind.MemoryMismatch, 5, "Z memory remains distinct");
    Mismatch(aligner.Align(golden, Edit(1, e => e with { RegisterWrite = "R1=1" }),
        new(4)), StudioTraceDifferenceKind.RegisterMismatch, 1, "no case normalization");

    await Reject("unsupported header schema",
        Header("golden").Replace("cwstudio.retire-trace/v1", "cwstudio.retire-trace/v2"),
        lines[1]);
    await Reject("header cannot claim passed",
        Header("golden").Replace("candidateUnqualified", "Passed"), lines[1]);
    await Reject("unsupported proof key",
        Header("golden").Replace("\"disposition\"", "\"verificationPassed\":true,\"disposition\""),
        lines[1]);
    await Reject("duplicate header key",
        Header("golden").Replace("\"sourceKind\":\"golden\"",
            "\"sourceKind\":\"golden\",\"sourceKind\":\"rtl\""), lines[1]);
    await Reject("duplicate event property",
        Header("golden"), lines[1].Replace("\"sequence\":0",
            "\"sequence\":0,\"sequence\":1"));
    await Reject("unknown event property",
        Header("golden"), lines[1].Replace("\"cycle\":0",
            "\"evidenceDigest\":\"passed\",\"cycle\":0"));
    await Reject("reordered JSONL",
        Header("golden"), Event(2, 0), Event(1, 1));
    await Reject("duplicate sequence JSONL",
        Header("golden"), Event(1, 0), Event(1, 1));
    await Reject("negative sequence", Header("golden"), Event(-1, 0));
    await Reject("out-of-range context", Header("golden"), Event(0, 1024));
    await Reject("negative cycle", Header("golden"), Event(0, 0, cycle: -1));
    await Reject("pc uint64 overflow",
        Header("golden"), Event(0, 0).Replace("\"pc\":0",
            "\"pc\":18446744073709551616"));
    await Reject("instruction uint64 overflow",
        Header("golden"), Event(0, 0).Replace("\"instruction\":0",
            "\"instruction\":18446744073709551616"));
    await Reject("reject numeric string coercion",
        Header("golden"), Event(0, 0).Replace("\"pc\":0", "\"pc\":\"0x0\""));
    await Reject("reject X/Z numeric coercion",
        Header("golden"), Event(0, 0).Replace("\"instruction\":0", "\"instruction\":\"XZ\""));
    await Reject("malformed JSONL", Header("golden"), "{not-json}");
    await Reject("blank event", Header("golden"), "");
    await Reject("excessive line", Header("golden"), new string('x', 32769));
    await Reject("null required payload",
        Header("golden"), Event(0, 0).Replace("\"trap\":\"\"", "\"trap\":null"));
    await Reject("noncanonical evidenceDigest", Header("golden", "passed"), lines[1]);

    var digest = new string('e', 64);
    var forged = await Parse(Header("golden", digest), lines[1]);
    Check(forged.Success && forged.Value!.EvidenceDigest == digest &&
        forged.Value.Disposition == "candidateUnqualified",
        "well-formed digest is untrusted candidate metadata");

    // S13 audit regression: the public comparison API must not silently
    // call arbitrary PC/instruction text a valid 64-bit candidate observation.
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Pc = "0x10000000000000000" }),
        new(4)), StudioTraceDifferenceKind.InvalidEvent, 0, "direct API uint64 overflow");
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Instruction = "0xXZ" }),
        new(4)), StudioTraceDifferenceKind.InvalidEvent, 0, "direct API X/Z coercion refused");
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Pc = "0Xff" }),
        new(4)), StudioTraceDifferenceKind.InvalidEvent, 0, "noncanonical PC case refused");
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Pc = "0x00" }),
        new(4)), StudioTraceDifferenceKind.InvalidEvent, 0, "noncanonical PC padding refused");
    Mismatch(aligner.Align(golden, Edit(0, e => e with { Pc = "18446744073709551615" }),
        new(4)), StudioTraceDifferenceKind.InvalidEvent, 0, "direct API decimal string refused");
    Mismatch(aligner.Align(golden,
        rtl with { Events = Enumerable.Repeat(rtl.Events[0], 100_001).ToArray() },
        new(4)), StudioTraceDifferenceKind.EventLimitExceeded, null,
        "direct API bounded number of events");

    // Strict raw UTF-8 and byte-scanned newline boundaries.
    await File.WriteAllTextAsync(traceFile, Header("golden") + "\r\n" + Event(0, 0) + "\r\n");
    var crlf = await parser.ReadDocumentAsync(traceFile);
    Check(crlf.Success && crlf.Value?.Events.Count == 1, "CRLF producer compatibility");
    await File.WriteAllTextAsync(traceFile, Header("golden") + "\r" + Event(0, 0) + "\r");
    var crOnly = await parser.ReadDocumentAsync(traceFile);
    Check(crOnly.Success && crOnly.Value?.Events.Count == 1,
        "bare-CR legacy StreamReader compatibility");
    await File.WriteAllTextAsync(traceFile, Header("golden") + "\n" + Event(0, 0));
    var noFinalNewline = await parser.ReadDocumentAsync(traceFile);
    Check(noFinalNewline.Success && noFinalNewline.Value?.Events.Count == 1,
        "unterminated final JSONL line compatibility");

    var invalidUtf8 = Encoding.UTF8.GetBytes(Header("golden") + "\n" + Event(0, 0) + "\n");
    var scalarIndex = invalidUtf8.AsSpan().IndexOf("scalar"u8);
    Check(scalarIndex >= 0, "UTF-8 fixture locates slot value");
    invalidUtf8[scalarIndex] = 0xff;
    await File.WriteAllBytesAsync(traceFile, invalidUtf8);
    Check(!(await parser.ReadDocumentAsync(traceFile)).Success,
        "malformed UTF-8 is rejected, never replaced");
    await File.WriteAllBytesAsync(traceFile,
        new byte[] { 0xef, 0xbb, 0xbf }.Concat(
            Encoding.UTF8.GetBytes(Header("golden") + "\n" + Event(0, 0) + "\n")).ToArray());
    Check(!(await parser.ReadDocumentAsync(traceFile)).Success,
        "BOM is not silently stripped from source-tagged JSONL");

    await Reject("valid JSON overlong line bound",
        Header("golden"), Event(0, 0, slotClass: new string('s', 32_769)));
    await File.WriteAllBytesAsync(traceFile, new byte[16 * 1024 * 1024 + 1]);
    Check(!(await parser.ReadDocumentAsync(traceFile)).Success,
        "entire file over 16 MiB rejected on opened handle");

    var target = Path.Combine(root, "legitimate.jsonl");
    await File.WriteAllTextAsync(target, Header("golden") + "\n" + Event(0, 0) + "\n");
    var linked = Path.Combine(root, "trace-symlink.jsonl");
    try
    {
        File.CreateSymbolicLink(linked, target);
        Check(!(await parser.ReadDocumentAsync(linked)).Success,
            "trace file symbolic link refused");
    }
    catch (Exception ex) when (ex is UnauthorizedAccessException or PlatformNotSupportedException
        or IOException)
    {
        // Environments unable to create symlinks do not qualify the symlink test.
        Console.WriteLine("S13 symlink creation unavailable; test NOT RUN: " + ex.GetType().Name);
    }

    var traversal = await parser.ReadDocumentAsync(Path.Combine(root, "..", "escape.jsonl"));
    Check(!traversal.Success &&
        traversal.Error?.Contains("traversal", StringComparison.Ordinal) == true,
        "reject traversal before opening file");

    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        bool thrown = false;
        try { await parser.ReadDocumentAsync(traceFile, canceled.Token); }
        catch (OperationCanceledException) { thrown = true; }
        Check(thrown, "cancellation propagates");
    }
}
finally
{
    Directory.Delete(root, recursive: true);
}
Console.WriteLine("S13 candidate trace smoke PASS (diagnostic only, Golden/RTL equivalence NOT RUN).");
