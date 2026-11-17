using System.Text;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Traces.VcdIndex;

static void Check(bool yes, string label)
{
    if (!yes) throw new InvalidOperationException("S11 VCD smoke: " + label);
}
static async Task MustReject(string path, string value, string label)
{
    await File.WriteAllTextAsync(path, value);
    var result = await new VcdTimelineReader().BuildIndexAsync(path);
    Check(!result.Success && result.Value is null && !string.IsNullOrWhiteSpace(result.Error),
        label + " refused with diagnostic");
}
static async Task MustRejectCatalog(string path, string value, string label)
{
    await File.WriteAllTextAsync(path, value, new UTF8Encoding(false));
    var result = await new VcdCatalogReader().ReadHeaderAsync(path);
    Check(!result.Success && result.Value is null && !string.IsNullOrWhiteSpace(result.Error),
        label + " refused with diagnostic");
}
static async Task MustCancel(Task task, string label)
{
    try { await task; throw new InvalidOperationException(label + " failed to cancel"); }
    catch (OperationCanceledException) { }
}

var root = Path.Combine(Path.GetTempPath(), "cwstudio-s11-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var file = Path.Combine(root, "wave.vcd");
    var catalogPath = Path.Combine(root, "catalog-encoding.vcd");
    await File.WriteAllTextAsync(catalogPath,
        "$scope module top $end\n$var wire 1 ! café $end\n$upscope $end\n$enddefinitions $end\n", Encoding.UTF8);
    var strictCatalog = await new VcdCatalogReader().ReadHeaderAsync(catalogPath);
    Check(strictCatalog.Success && strictCatalog.Value?.Signals.Single().HierarchicalName == "top.café",
        "strict catalog accepts valid UTF-8 identifiers");
    await File.WriteAllTextAsync(catalogPath,
        "$date\n 2026-11-15 $end\n$comment\n multiline metadata $end\n" +
        "$scope\n module\n top\n $end\n$var\n wire\n 4\n #\n bus\n [3:0]\n $end\n" +
        "$upscope\n $end\n$enddefinitions\n $end\n", new UTF8Encoding(false));
    var multilineCatalog = await new VcdCatalogReader().ReadHeaderAsync(catalogPath);
    Check(multilineCatalog.Success && multilineCatalog.Value?.Signals.Single() is
          { HierarchicalName: "top.bus", Width: 4 },
        "declaration-only catalog accepts bounded multiline directives and metadata");
    string[] malformedCatalogHeaders =
    [
        "$scope module top $end extra\n$upscope $end\n$enddefinitions $end\n",
        "$scope module top\n$upscope $end\n$enddefinitions $end\n",
        "$scope module top $end\n$upscope $end extra\n$enddefinitions $end\n",
        "$scope module top $end\n$var wire 1 ! clk notend\n$upscope $end\n$enddefinitions $end\n",
        "$scope module top $end\n$var wire 4 ! bus [3:0] notend\n$upscope $end\n$enddefinitions $end\n",
        "$scope module top $end\n$var wire 4 ! bus [2:0] $end\n$upscope $end\n$enddefinitions $end\n",
        "$enddefinitions garbage\n"
    ];
    string[] malformedCatalogLabels =
    [
        "scope declaration with trailing tokens",
        "scope declaration missing its terminator",
        "upscope directive with trailing tokens",
        "scalar variable missing its exact terminator",
        "vector declaration missing its exact terminator",
        "vector range inconsistent with declared width",
        "enddefinitions directive with an invalid terminator"
    ];
    for (int i = 0; i < malformedCatalogHeaders.Length; i++)
        await MustRejectCatalog(catalogPath, malformedCatalogHeaders[i],
            "strict declaration-only catalog rejects " + malformedCatalogLabels[i]);
    await MustRejectCatalog(catalogPath,
        "$comment\n" + new string('x', 2 * 1024 * 1024) + "\n$end\n$enddefinitions $end\n",
        "strict declaration-only catalog enforces its header-size cap");
    await File.WriteAllBytesAsync(catalogPath, new byte[]
        { (byte)'$', (byte)'e', (byte)'n', (byte)'d', (byte)'d', (byte)'e', (byte)'f', (byte)'i', (byte)'n', (byte)'i', (byte)'t', (byte)'i', (byte)'o', (byte)'n', (byte)'s', (byte)' ', 0xc3, 0x28, (byte)' ', (byte)'$', (byte)'e', (byte)'n', (byte)'d', (byte)'\n' });
    var malformedCatalog = await new VcdCatalogReader().ReadHeaderAsync(catalogPath);
    Check(!malformedCatalog.Success && malformedCatalog.Value is null,
        "malformed UTF-8 catalog is refused rather than replacement-decoded");

    var sample = """
        $date test $end
        $timescale
          10 ps
        $end
        $scope module top $end
        $var wire 1 ! clk $end
        $var wire 4 # bus [3:0] $end
        $var wire 4 # alias [3:0] $end
        $upscope $end
        $enddefinitions $end
        $dumpvars
        x!
        b10xz #
        $end
        #5
        1!
        #8
        b0010 #
        hA #
        o7 #
        #8
        z!
        """ + "\n";
    await File.WriteAllTextAsync(file, sample);
    var shortVectors = Path.Combine(root, "short-vectors.vcd");
    await File.WriteAllTextAsync(shortVectors,
        "$timescale 1ns $end\n$scope module top $end\n$var wire 8 ! bus [7:0] $end\n$upscope $end\n$enddefinitions $end\n" +
        "#0\nb1 !\nbx !\nbz !\nbx10 !\nbzx0 !\nb0x10 !\n");
    var shortIndex = await new VcdIndexedReader().BuildIndexAsync(shortVectors);
    Check(shortIndex.Success && shortIndex.Value is not null, "short vectors accepted");
    var shortPage = await new VcdIndexedReader().ReadRangeAsync(shortIndex.Value!, 0, 0, "top.bus");
    Check(shortPage.Success && shortPage.Value!.Transitions.Select(t => t.Value).SequenceEqual(
        new[] { "00000001", "XXXXXXXX", "ZZZZZZZZ", "XXXXXX10", "ZZZZZZX0", "00000X10" }),
        "short binary vector extension preserves X/Z and zero extension");
    var wideVectors = Path.Combine(root, "wide-vectors.vcd");
    await File.WriteAllTextAsync(wideVectors,
        "$scope module top $end\n$var wire 65536 ! bus [65535:0] $end\n$upscope $end\n$enddefinitions $end\n#0\n" +
        string.Concat(Enumerable.Repeat("b1 !\n", 65)));
    var wideIndex = await new VcdIndexedReader().BuildIndexAsync(wideVectors);
    Check(wideIndex.Success && wideIndex.Value is not null, "wide vectors indexed");
    var wideFirst = await new VcdIndexedReader().ReadRangeAsync(wideIndex.Value!, 0, 0, "top.bus", 100);
    Check(wideFirst.Success && wideFirst.Value!.Transitions.Count == 64 && wideFirst.Value.NextCursor is not null &&
        wideFirst.Value.Transitions.All(t => t.Value.Length == 65536 && t.Value[^1] == '1'),
        "expanded value page is bounded at four MiB");
    var wideNext = await new VcdIndexedReader().ReadRangeAsync(wideIndex.Value!, 0, 0, "top.bus", 100, wideFirst.Value!.NextCursor);
    Check(wideNext.Success && wideNext.Value!.Transitions.Count == 1 && wideNext.Value.NextCursor is null,
        "value budget continuation preserves the last transition");
    var sparseWide = Path.Combine(root, "sparse-wide.vcd");
    await File.WriteAllTextAsync(sparseWide,
        "$scope module top $end\n$var wire 1 ! selected $end\n$var wire 65536 # other [65535:0] $end\n$upscope $end\n$enddefinitions $end\n#0\n0!\n" +
        string.Concat(Enumerable.Repeat("b1 #\n", 2048)) + "1!\n");
    var sparseIndex = await new VcdIndexedReader().BuildIndexAsync(sparseWide);
    Check(sparseIndex.Success && sparseIndex.Value is not null, "sparse wide fixture indexed");
    var allocatedBefore = GC.GetTotalAllocatedBytes(true);
    var sparsePage = await new VcdIndexedReader().ReadRangeAsync(sparseIndex.Value!, 0, 0, "top.selected");
    var allocatedForPage = GC.GetTotalAllocatedBytes(true) - allocatedBefore;
    Check(sparsePage.Success && sparsePage.Value!.Transitions.Select(t => t.Value).SequenceEqual(new[] { "0", "1" }) &&
          sparsePage.Value.NextCursor is null, "filtered query returns both selected events across wide unrelated activity");
    Check(allocatedForPage < 64L * 1024 * 1024,
        "filtered query must not expand every unrelated 65536-bit event (allocated " + allocatedForPage + ")");
    var pagingFile = Path.Combine(root, "paging.vcd");
    var pagingText = "$timescale 1 ns $end\n$scope module top $end\n$var wire 1 ! clk $end\n$upscope $end\n$enddefinitions $end\n#0\n" +
        string.Concat(Enumerable.Range(0, 205).Select(i => (i % 2 == 0 ? "0!\n" : "1!\n")));
    await File.WriteAllTextAsync(pagingFile, pagingText);
    var pagingHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(pagingFile)));
    var pagingIndex = await PinnedVcdSummary.CaptureAsync(pagingFile, pagingHash);
    var firstPage = await PinnedVcdSummary.ReadSignalPageAsync(pagingIndex, "top.clk", 0, 0, null);
    Check(firstPage.Transitions.Count == 100 && firstPage.NextCursor is not null, "pinned first page");
    var secondPage = await PinnedVcdSummary.ReadSignalPageAsync(pagingIndex, "top.clk", 0, 0, firstPage.NextCursor);
    var thirdPage = await PinnedVcdSummary.ReadSignalPageAsync(pagingIndex, "top.clk", 0, 0, secondPage.NextCursor);
    Check(secondPage.Transitions.Count == 100 && thirdPage.Transitions.Count == 5 && thirdPage.NextCursor is null,
        "pinned pagination preserves same-tick transitions");
    try { await PinnedVcdSummary.ReadSignalPageAsync(pagingIndex, "top.clk", 0, 1, firstPage.NextCursor); throw new Exception("Mismatched cursor accepted"); }
    catch (InvalidDataException) { }
    await File.AppendAllTextAsync(pagingFile, "\n");
    try { await PinnedVcdSummary.ReadSignalPageAsync(pagingIndex, "top.clk", 0, 0, firstPage.NextCursor); throw new Exception("Stale page accepted"); }
    catch (InvalidDataException) { }
    var pinnedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(file)));
    var selectedIndex = await PinnedVcdSummary.CaptureSelectedAsync(file);
    Check(selectedIndex.ObservedSha256 == pinnedHash && selectedIndex.Index.Catalog.Signals.Count == 3,
        "explicit local VCD capture without viewer reports observed digest");
    if (OperatingSystem.IsWindows())
    {
        try { await PinnedVcdSummary.CaptureSelectedAsync(file + ":hidden"); throw new Exception("VCD alternate stream accepted"); }
        catch (ArgumentException ex) { Check(ex.Message.Contains("Alternate data streams"), "VCD stream rejected before open"); }
    }
    using (var stoppedCapture = new CancellationTokenSource())
    {
        stoppedCapture.Cancel();
        await MustCancel(PinnedVcdSummary.CaptureSelectedAsync(file, stoppedCapture.Token), "selected VCD capture cancellation");
    }
    var pinnedIndex = await PinnedVcdSummary.BuildAsync(file, pinnedHash);
    Check(pinnedIndex.Catalog.Signals.Count == 3, "pinned VCD summary");
    var pinnedPage = await PinnedVcdSummary.ReadSignalAsync(file, pinnedHash, "top.clk", 0, 8);
    Check(pinnedPage.Transitions.Count > 0 && pinnedPage.NextCursor is null, "pinned VCD signal query");
    var reusable = await PinnedVcdSummary.CaptureAsync(file, pinnedHash);
    var reusedPage = await PinnedVcdSummary.ReadSignalAsync(reusable, "top.clk", 0, 8);
    Check(reusedPage.Transitions.SequenceEqual(pinnedPage.Transitions), "reused pinned index returns identical transitions");
    var originalTime = File.GetLastWriteTimeUtc(file);
    await File.WriteAllTextAsync(file, sample.Replace("1!", "0!"));
    File.SetLastWriteTimeUtc(file, originalTime);
    try { await PinnedVcdSummary.ReadSignalAsync(reusable, "top.clk", 0, 8); throw new Exception("Changed VCD accepted by reused index"); }
    catch (InvalidDataException) { }
    await File.WriteAllTextAsync(file, sample);
    try { await PinnedVcdSummary.ReadSignalAsync(file, pinnedHash, "missing", 0, 8); throw new Exception("Unknown signal accepted"); }
    catch (InvalidDataException) { }
    try { await PinnedVcdSummary.BuildAsync(file, new string('0', 64)); throw new Exception("Stale digest accepted"); }
    catch (InvalidDataException) { }
    try { await PinnedVcdSummary.BuildAsync(Path.Combine(root, "..", Path.GetFileName(root), "wave.vcd"), pinnedHash); throw new Exception("Noncanonical path accepted"); }
    catch (ArgumentException) { }
    var summaryLink = Path.Combine(root, "linked.vcd");
    var linkCreated = false;
    try { File.CreateSymbolicLink(summaryLink, file); linkCreated = true; }
    catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
    { Console.WriteLine("SKIP symlink creation unavailable"); }
    if (linkCreated)
    {
        try { await PinnedVcdSummary.BuildAsync(summaryLink, pinnedHash); throw new Exception("Symlink accepted"); }
        catch (InvalidDataException) { }
        finally { File.Delete(summaryLink); }
    }
    using (var stopped = new CancellationTokenSource())
    {
        stopped.Cancel();
        await MustCancel(PinnedVcdSummary.BuildAsync(file, pinnedHash, stopped.Token), "pinned summary cancellation");
    }
    var reader = new VcdTimelineReader();
    var built = await reader.BuildIndexAsync(file);
    Check(built.Success && built.Value is not null, "multiline header and dumpvars");
    var index = built.Value!;
    Check(index.EventCount == 7 && index.LastTimestamp == 8, "monotonic counts and ticks");
    Check(index.Timescale?.Magnitude == 10 && index.Timescale.Unit == "ps" &&
        index.Timescale.FemtosecondsPerTick == 10_000, "exact VCD timescale");
    Check(index.Catalog.Signals.Count == 3, "aliases remain in catalog");

    var all = await reader.ReadRangeAsync(index, 0, 8, pageSize: 2);
    Check(all.Success && all.Value?.Transitions.Count == 2 &&
        all.Value.NextCursor is not null, "bounded first page");
    var values = new List<StudioVcdTransition>();
    VcdRangeCursor? cursor = null;
    do
    {
        var page = await reader.ReadRangeAsync(index, 0, 8, pageSize: 2, cursor: cursor);
        Check(page.Success && page.Value is not null, "page succeeds");
        values.AddRange(page.Value!.Transitions);
        cursor = page.Value.NextCursor;
    } while (cursor is not null);
    Check(values.Count == 7 &&
        values.Select(v => v.Timestamp).SequenceEqual(new ulong[] { 0, 0, 5, 8, 8, 8, 8 }),
        "stable paging over repeated timestamps");
    Check(values.Select(v => v.Value).SequenceEqual(
            new[] { "X", "10XZ", "1", "0010", "1010", "0111", "Z" }),
        "0/1/X/Z, binary, hex and octal bits");
    Check(values[0].HierarchicalName == "top.clk" &&
        values[1].HierarchicalName == "top.bus", "primary names retained");
    var aliasPage = await reader.ReadRangeAsync(index, 8, 8, "top.alias", pageSize: 4);
    Check(aliasPage.Success && aliasPage.Value?.Transitions.Count == 3 &&
        aliasPage.Value.Transitions.All(v => v.HierarchicalName == "top.alias"),
        "exact signal lookup and shared-code aliases");
    var singleTime = await reader.ReadRangeAsync(index, 5, 5, "top.clk", pageSize: 1);
    Check(singleTime.Success && singleTime.Value?.Transitions.Single().Value == "1" &&
        singleTime.Value.NextCursor is null, "inclusive single-time range");
    Check(!(await reader.ReadRangeAsync(index, 0, 8, "top.missing")).Success,
        "exact (not suffix) signal ID");
    Check(!(await reader.ReadRangeAsync(index, 9, 8)).Success, "reverse time range");
    Check(!(await reader.ReadRangeAsync(index, 0, 8, pageSize: 4097)).Success,
        "unbounded page refused");
    Check(!(await reader.ReadRangeAsync(index, 0, 9, cursor: all.Value!.NextCursor)).Success,
        "cursor cannot be used with another range");
    var authentic = all.Value!.NextCursor!;
    Check(!(await reader.ReadRangeAsync(index, 0, 8, cursor:
        authentic with { Timestamp = 7 })).Success,
        "changing cursor timestamp invalidates MAC");
    Check(!(await reader.ReadRangeAsync(index, 0, 8, cursor:
        authentic with { ByteOffset = index.ByteLength })).Success,
        "changing cursor byte offset invalidates MAC");
    Check(!(await reader.ReadRangeAsync(index, 0, 8, cursor:
        new VcdRangeCursor(index.IndexId, index.ByteLength, 0, false, 0, 8, null))).Success,
        "fabricated cursor without MAC refused");
    var preview = await reader.ReadAsync(file);
    Check(preview.Success && preview.Value?.Transitions.SequenceEqual(values) == true &&
        preview.Value.Truncated == false && preview.Value.LastTimestamp == 8,
        "legacy small-fixture event equality and untruncated preview");
    var decorated = new TestCatalogReader(index.Catalog with { Notice = "injected catalog" });
    var decoratedPreview = await new VcdTimelineReader(decorated).ReadAsync(file);
    Check(decorated.Calls == 1 && decoratedPreview.Success &&
        decoratedPreview.Value?.Catalog.Notice == "injected catalog",
        "injected catalog is honored by legacy preview");
    var mismatched = new TestCatalogReader(index.Catalog with { Signals = [] });
    Check(!(await new VcdTimelineReader(mismatched).ReadAsync(file)).Success,
        "mismatched injected catalog refused");

    const string header = "$scope module top $end\n$var wire 1 ! clk $end\n" +
        "$upscope $end\n$enddefinitions $end\n";
    Check(preview.Value!.Catalog.HasValueTransitions == false,
        "legacy catalog remains declaration-only");
    foreach (var (unit, femtoseconds) in new[] {
        ("1ns", 1_000_000UL), ("100 fs", 100UL), ("10 us", 10_000_000_000UL)
    })
    {
        await File.WriteAllTextAsync(file, "$timescale " + unit + " $end\n" + header + "#0\n0!\n");
        var scaleResult = await reader.BuildIndexAsync(file);
        Check(scaleResult.Success &&
            scaleResult.Value?.Timescale?.FemtosecondsPerTick == femtoseconds,
            "timescale variant " + unit);
    }
    await File.WriteAllTextAsync(file, header + "$comment\nmultiple\nlines\n$end\n#0\n0!\n");
    Check((await reader.BuildIndexAsync(file)).Success, "multiline event comment");
    await MustReject(file, header + "#3\n0!\n#2\n1!\n", "decreasing time");
    await MustReject(file, header + "#18446744073709551616\n0!\n",
        "timestamp overflow");
    await MustReject(file, header + "bé !\n", "non-ASCII encoding refused");
    await MustReject(file, "$scope module top $end\n" +
        "$var wire 1 ! clk $end\n$var wire 4 ! bus [3:0] $end\n" +
        "$upscope $end\n$enddefinitions $end\n0!\n", "alias width conflict");
    await File.WriteAllTextAsync(file, "$scope module top $end\n" +
        "$var reg 1 ! source $end\n$scope module child $end\n$var wire 1 ! input $end\n" +
        "$upscope $end\n$upscope $end\n$enddefinitions $end\n#0\n0!\n#1\n1!\n");
    var mixedAlias = await reader.BuildIndexAsync(file);
    Check(mixedAlias.Success && mixedAlias.Value is not null && mixedAlias.Value.Catalog.Signals.Count == 2, "mixed digital declaration aliases accepted");
    var mixedPage = await reader.ReadRangeAsync(mixedAlias.Value!, 0, 1, "top.child.input");
    Check(mixedPage.Success && mixedPage.Value!.Transitions.Select(t => t.Value).SequenceEqual(new[] { "0", "1" }), "mixed alias reads same changes");
    await MustReject(file, header + "b102 !\n", "bad binary radix digit");
    await MustReject(file, header + "b01 !\n", "oversized binary vector");
    await MustReject(file, header + "hG !\n", "malformed hex");
    await MustReject(file, header + "r1.5 !\n", "real values");
    await MustReject(file, header + "p0! 0 0\n", "strength syntax");
    await MustReject(file, "$scope module top $end\n$var real 1 ! x $end\n" +
        "$upscope $end\n$enddefinitions $end\n", "real variable");
    await MustReject(file, header + "$dumpon\n", "unsupported directive");
    await MustReject(file, "$scope module top $end\n$var wire 1 ! clk $end\n",
        "missing enddefinitions");
    await MustReject(file, "$timescale 7ns $end\n" + header,
        "invalid timescale");
    await MustReject(file, header + "$dumpvars\nx!\n", "unclosed dumpvars");
    await MustReject(file, header + "0?\n", "unknown VCD code");
    await MustReject(file, "$scope module top $end\n" +
        "$var wire 4 ! bus [2:0] $end\n$upscope $end\n$enddefinitions $end\n",
        "variable range width contradiction");
    await MustReject(file, "$scope module top $end\n" +
        "$var wire 4 ! bus bogus $end\n$upscope $end\n$enddefinitions $end\n",
        "malformed variable range token");
    await MustReject(file, "$scope module top $end\n" +
        "$var wire 4 ! bus [9223372036854775807:-9223372036854775808] $end\n" +
        "$upscope $end\n$enddefinitions $end\n",
        "extreme signed range bounded without arithmetic overflow");
    await MustReject(file, "$scope module top $end\n" +
        "$var wire 1 ! clk ignored metadata $end\n" +
        "$upscope $end\n$enddefinitions $end\n",
        "extraneous VCD var tokens");

    // A 2 MiB raw header can expand nested scope names into hundreds of MiB:
    // enforce a separate budget on the actual retained canonical name strings.
    var amplified = new StringBuilder();
    for (int n = 0; n < 64; n++)
        amplified.Append("$scope module ").Append(new string('s', 250))
            .Append(n % 10).Append(" $end\n");
    for (int n = 0; n < 600; n++)
        amplified.Append("$var wire 1 C").Append(n).Append(" sig")
            .Append(n).Append(" $end\n");
    for (int n = 0; n < 64; n++) amplified.Append("$upscope $end\n");
    amplified.Append("$enddefinitions $end\n");
    await MustReject(file, amplified.ToString(), "expanded hierarchy memory budget");

    if (OperatingSystem.IsLinux())
    {
        var target = Path.Combine(root, "symlink-target.vcd");
        var link = Path.Combine(root, "symlink.vcd");
        await File.WriteAllTextAsync(target, header + "0!\n");
        File.CreateSymbolicLink(link, target);
        Check(!(await reader.BuildIndexAsync(link)).Success,
            "VCD leaf symlink refused");
        File.Delete(link);
    }

    // A million changes must not cause a million retained event objects.
    var big = Path.Combine(root, "million.vcd");
    await using (var stream = new FileStream(big, FileMode.CreateNew, FileAccess.Write))
    await using (var writer = new StreamWriter(stream))
    {
        await writer.WriteAsync(header);
        for (int block = 0; block < 100; block++)
        {
            var chunk = new StringBuilder(30_010);
            chunk.Append('#').Append(block).Append('\n');
            for (int n = 0; n < 10_000; n++) chunk.Append((n & 1) == 0 ? "0!\n" : "1!\n");
            await writer.WriteAsync(chunk.ToString());
        }
    }
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    long before = GC.GetTotalMemory(true);
    var largeResult = await reader.BuildIndexAsync(big);
    Check(largeResult.Success && largeResult.Value is not null, "million-event index");
    var large = largeResult.Value!;
    long retainedBytes = GC.GetTotalMemory(true) - before;
    Check(large.EventCount == 1_000_000 && large.CheckpointCount < 4000 &&
        retainedBytes < 64L * 1024 * 1024,
        "sparse index memory instead of 1M events");
    var tail = await reader.ReadRangeAsync(large, 99, 99, "top.clk", pageSize: 17);
    Check(tail.Success && tail.Value?.Transitions.Count == 17 &&
        tail.Value.NextCursor is not null &&
        tail.Value.Transitions.All(v => v.Timestamp == 99),
        "million-event tail page (not full-file objects)");
    // Exercise sparse global/per-code checkpoints and continuation through thousands
    // of equal-time events, beyond page size and both checkpoint strides.
    long tailCount = 0;
    VcdRangeCursor? longCursor = null;
    do
    {
        var tailPage = await reader.ReadRangeAsync(large, 99, 99, "top.clk",
            pageSize: 4096, cursor: longCursor);
        Check(tailPage.Success && tailPage.Value is not null &&
            tailPage.Value.Transitions.All(v => v.Timestamp == 99),
            "large sparse tail pages preserve timestamp");
        tailCount += tailPage.Value!.Transitions.Count;
        longCursor = tailPage.Value.NextCursor;
    } while (longCursor is not null);
    Check(tailCount == 10_000, "no dropped/duplicated events across 4k page boundary");

    var largePreview = await reader.ReadAsync(big);
    Check(largePreview.Success && largePreview.Value?.Transitions.Count ==
        VcdTimelineReader.MaxPreviewTransitions && largePreview.Value.Truncated,
        "bounded legacy preview truncates without claiming full waveform");

    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        await MustCancel(reader.BuildIndexAsync(big, cancelled.Token), "index cancellation");
        await MustCancel(reader.ReadRangeAsync(large, 0, 99, cancellationToken: cancelled.Token),
            "query cancellation");
    }
    using (var duringScan = new CancellationTokenSource(TimeSpan.FromMilliseconds(10)))
        await MustCancel(reader.BuildIndexAsync(big, duringScan.Token),
            "in-flight million-event indexing cancellation");

    await File.AppendAllTextAsync(big, "#100\n0!\n");
    var stale = await reader.ReadRangeAsync(large, 99, 99);
    Check(!stale.Success, "stale file invalidates index");

    // Sparse 1 GiB file tests the rejection without allocating a GiB of RAM.
    var huge = Path.Combine(root, "one-gib.vcd");
    using (var sparse = new FileStream(huge, FileMode.CreateNew, FileAccess.Write))
        sparse.SetLength(VcdIndexedReader.MaxFileBytes);
    var hugeResult = await reader.BuildIndexAsync(huge);
    Check(!hugeResult.Success && hugeResult.Error?.Contains("1 GiB", StringComparison.Ordinal) == true,
        "file >= 1 GiB refused before reading");

    Console.WriteLine("S11 VCD smoke PASS: paging, exact aliases, timescale, radix, " +
        "1M sparse index, memory, cancellation, 1GiB guard, negative/fail-closed inputs.");
}
finally
{
    Directory.Delete(root, recursive: true);
}

if (args.Length == 3 && args[0] == "--inspect-signal")
{
    string path = Path.GetFullPath(args[1]);
    string signal = args[2];
    PinnedVcdIndex pinned = await PinnedVcdSummary.CaptureSelectedAsync(path);
    VcdTimelineIndex index = pinned.Index;
    Check(index.Catalog.Signals.Any(s => s.HierarchicalName == signal),
        "selected exact signal exists in captured VCD catalog");
    VcdRangePage first = await PinnedVcdSummary.ReadSignalPageAsync(
        pinned, signal, 0, index.LastTimestamp, null);
    Check(first.Transitions.Count is > 0 and <= 100,
        "first selected signal page is nonempty and bounded to 100 rows");
    int secondCount = 0;
    bool continued = first.NextCursor is not null;
    if (first.NextCursor is not null)
    {
        VcdRangePage second = await PinnedVcdSummary.ReadSignalPageAsync(
            pinned, signal, 0, index.LastTimestamp, first.NextCursor);
        Check(second.Transitions.Count is > 0 and <= 100,
            "continuation signal page is nonempty and bounded to 100 rows");
        Check(second.NextCursor is null || second.NextCursor != first.NextCursor,
            "continuation cursor advances");
        secondCount = second.Transitions.Count;
    }
    Console.WriteLine($"PASS selected VCD · {index.Catalog.Signals.Count} signals · {index.EventCount} transitions · " +
        $"last tick {index.LastTimestamp} · signal {signal} · page rows {first.Transitions.Count}+{secondCount} · " +
        $"continued={continued} · observed SHA-256 {pinned.ObservedSha256} · UNQUALIFIED / NotRun");
}
else if (args.Length == 2 && args[0] == "--rohd-vcd")
{
    var path = Path.GetFullPath(args[1]);
    await using var input = File.OpenRead(path);
    var digest = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input));
    var index = await PinnedVcdSummary.BuildAsync(path, digest);
    var selected = await PinnedVcdSummary.CaptureSelectedAsync(path);
    Check(selected.ObservedSha256.Equals(digest, StringComparison.OrdinalIgnoreCase) &&
          selected.Index.EventCount == index.EventCount, "viewer-independent real VCD capture");
    Check(index.Catalog.Signals.Count == 4 && index.LastTimestamp == 190 &&
          index.Timescale?.Magnitude == 1 && index.Timescale.Unit == "ns", "ROHD fixture summary");
    var page = await new VcdTimelineReader().ReadRangeAsync(index, 0, 190, "test.bin_xz", pageSize: 100);
    var pinnedPage = await PinnedVcdSummary.ReadSignalAsync(path, digest, "test.bin_xz", 0, 190);
    var reuse = await PinnedVcdSummary.CaptureAsync(path, digest);
    var reused = await PinnedVcdSummary.ReadSignalAsync(reuse, "test.bin_xz", 0, 190);
    Check(reused.Transitions.SequenceEqual(pinnedPage.Transitions), "reused ROHD VCD index");
    Check(pinnedPage.Transitions.Any(t => t.Value.Equals("x", StringComparison.OrdinalIgnoreCase)) &&
          pinnedPage.Transitions.Any(t => t.Value.Equals("z", StringComparison.OrdinalIgnoreCase)), "pinned ROHD X/Z query");
    Check(page.Success && page.Value is not null && page.Value.NextCursor is null &&
          page.Value.Transitions.Any(t => t.Value.Equals("x", StringComparison.OrdinalIgnoreCase)) &&
          page.Value.Transitions.Any(t => t.Value.Equals("z", StringComparison.OrdinalIgnoreCase)), "ROHD X/Z signal transitions");
    Console.WriteLine($"PASS root ROHD VCD · {index.Catalog.Signals.Count} signals · {index.EventCount} changes · last tick {index.LastTimestamp} · SHA-256 {digest}");
}
else if (args.Length == 3 && args[0] == "--compare-roundtrip")
{
    var reader = new VcdTimelineReader();
    var original = await reader.BuildIndexAsync(Path.GetFullPath(args[1]));
    var converted = await reader.BuildIndexAsync(Path.GetFullPath(args[2]));
    Check(original.Success && converted.Success && original.Value is not null && converted.Value is not null,
        "original and round-trip VCD must be readable: " + original.Error + " " + converted.Error);
    var left = original.Value!; var right = converted.Value!;
    Check(left.Timescale == right.Timescale && left.LastTimestamp == right.LastTimestamp,
        "round-trip timebase or duration differs");
    foreach (var name in new[] { "top.clk", "top.bus", "top.alias" })
    {
        var leftSignal = left.Catalog.Signals.Single(x => x.HierarchicalName == name);
        var rightSignal = right.Catalog.Signals.Single(x => x.HierarchicalName == name);
        Check(leftSignal.Width == rightSignal.Width, "round-trip signal width differs: " + name);
        var leftPage = await reader.ReadRangeAsync(left, 0, left.LastTimestamp, name, pageSize: 100);
        var rightPage = await reader.ReadRangeAsync(right, 0, right.LastTimestamp, name, pageSize: 100);
        Check(leftPage.Success && rightPage.Success && leftPage.Value?.NextCursor is null && rightPage.Value?.NextCursor is null,
            "round-trip signal query failed: " + name);
        Check(leftPage.Value!.Transitions.Select(x => (x.Timestamp, x.Value)).SequenceEqual(
                rightPage.Value!.Transitions.Select(x => (x.Timestamp, x.Value))),
            "round-trip transition differs: " + name);
    }
    Check(right.Catalog.Signals.Single(x => x.HierarchicalName == "top.bus").VcdCode ==
        right.Catalog.Signals.Single(x => x.HierarchicalName == "top.alias").VcdCode, "alias identity lost");
    Console.WriteLine("PASS actual VCD-FST-VCD: per-signal 0/1/X/Z, alias and timescale observations match");
}
else if (args.Length == 3 && args[0] == "--compare-rohd-fst-conversion")
{
    var reader = new VcdTimelineReader();
    var vcd = await reader.BuildIndexAsync(Path.GetFullPath(args[1]));
    var converted = await reader.BuildIndexAsync(Path.GetFullPath(args[2]));
    Check(vcd.Success && converted.Success && vcd.Value is not null && converted.Value is not null,
        "ROHD source and converted FST must be readable: " + vcd.Error + " " + converted.Error);
    var original = vcd.Value!; var fromFst = converted.Value!;
    var originalNames = original.Catalog.Signals.Select(s => s.HierarchicalName).OrderBy(s => s, StringComparer.Ordinal).ToArray();
    var fstNames = fromFst.Catalog.Signals.Select(s => s.HierarchicalName).OrderBy(s => s, StringComparer.Ordinal).ToArray();
    Check(!originalNames.SequenceEqual(fstNames) && originalNames.Contains("test.bin_xz") && !fstNames.Contains("test.bin_xz"),
        "same-named ROHD fixtures have different signal catalogs");
    var left = await reader.ReadRangeAsync(original, 0, Math.Min(original.LastTimestamp, fromFst.LastTimestamp), "test.clk", 4096);
    var right = await reader.ReadRangeAsync(fromFst, 0, Math.Min(original.LastTimestamp, fromFst.LastTimestamp), "test.clk", 4096);
    Check(left.Success && right.Success && left.Value is not null && right.Value is not null &&
          left.Value.NextCursor is null && right.Value.NextCursor is null &&
          !left.Value.Transitions.Select(t => (t.Timestamp, t.Value)).SequenceEqual(right.Value.Transitions.Select(t => (t.Timestamp, t.Value))),
        "same-named ROHD fixtures have different clock transitions");
    Console.WriteLine($"PASS real ROHD fixtures differ: VCD signals={originalNames.Length}, last={original.LastTimestamp}; " +
        $"converted FST signals={fstNames.Length}, last={fromFst.LastTimestamp}; no parity claimed");
}
else if (args.Length != 0) throw new ArgumentException("Use --inspect-signal <path> <exact-signal-name>, --rohd-vcd <path>, --compare-roundtrip <original.vcd> <converted.vcd> or --compare-rohd-fst-conversion <vcd> <converted>.");

sealed class TestCatalogReader(StudioSignalCatalog catalog) : IVcdSignalCatalogReader
{
    public int Calls { get; private set; }

    public Task<StudioLoadResult<StudioSignalCatalog>> ReadHeaderAsync(
        string filePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return Task.FromResult(new StudioLoadResult<StudioSignalCatalog>(catalog, null));
    }
}
