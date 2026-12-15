using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;
using System.Text;
using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>TEST-ONLY synthetic observations; these tests cannot qualify hardware proof.</summary>
internal static class WaveformSmoke
{
    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (InvalidDataException) { return true; }
    }

    private static bool RejectRange(Action action)
    {
        try { action(); return false; }
        catch (ArgumentOutOfRangeException) { return true; }
    }

    internal static void Run(Action<bool, string> check)
    {
        string exportRoot = Path.Combine(Path.GetTempPath(), "cw-export-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(exportRoot, "publication"));
        try
        {
            object page = new();
            check(new WaveformExportContext(page, "top.a") != new WaveformExportContext(page, "top.b") &&
                new WaveformExportContext(page, "top.a") != new WaveformExportContext(new object(), "top.a"),
                "S06 export context changes with selected signal or indexed viewport");
            var exportGate = new WaveformExportGate();
            var exportA = exportGate.Resolve(page, "top.a");
            check(exportA is not null && ReferenceEquals(exportA, exportGate.Resolve(page, "top.a")) &&
                  exportGate.CanBegin(exportA, false) && !exportGate.CanBegin(exportA, true),
                "S06 exact export scope survives unchanged render but refuses stale");
            var exportOwner = exportGate.TryBegin(exportA, false)!;
            check(exportOwner is not null && exportGate.Busy &&
                  exportGate.TryBegin(exportA, false) is null && exportGate.CanComplete(exportA, exportOwner, false),
                "S06 pending picker admits a single owner and current result");
            var exportB = exportGate.Resolve(page, "top.b");
            var exportAgainA = exportGate.Resolve(page, "top.a");
            check(!ReferenceEquals(exportA, exportAgainA) && !ReferenceEquals(exportA, exportB) &&
                  !exportGate.CanComplete(exportA, exportOwner, false) &&
                  !exportGate.CanBegin(exportAgainA, false) && exportGate.Busy,
                "S06 A-B-A export invalidates stale callback without releasing pending picker");
            check(!exportGate.Finish(new object()) && exportGate.Busy && exportGate.Finish(exportOwner) &&
                  exportGate.CanBegin(exportAgainA, false),
                "S06 only actual terminal picker owner releases export custody");
            var nextOwner = exportGate.TryBegin(exportAgainA, false)!;
            check(!exportGate.CanComplete(exportAgainA, nextOwner, true) &&
                  !exportGate.CanComplete(exportAgainA, exportOwner, false),
                "S06 export completion rejects stale state and retired owner");
            exportGate.Invalidate();
            check(!exportGate.CanComplete(exportAgainA, nextOwner, false) && exportGate.Busy &&
                  exportGate.Resolve(null, "top.a") is null && exportGate.Finish(nextOwner) && !exportGate.Busy,
                "S06 unmount or missing viewport invalidates result and retains owner through finally");
            string project = Path.Combine(exportRoot, "publication", "studio.project.json");
            string output = Path.Combine(exportRoot, "observed.csv");
            WaveformFileExport.WriteNew(output, project, ".csv", "bounded");
            bool collision = false;
            try { WaveformFileExport.WriteNew(output, project, ".csv", "replacement"); }
            catch (IOException) { collision = true; }
            check(collision && File.ReadAllText(output) == "bounded" &&
                Reject(() => WaveformFileExport.WriteNew(Path.Combine(exportRoot, "publication", "x.csv"), project, ".csv", "x")),
                "S06 export creates a new file and refuses collision or publication destination");
        }
        finally { Directory.Delete(exportRoot, true); }
        var a = new StudioSignalDescription("top.a", "!", 1, "wire");
        var alias = new StudioSignalDescription("top.alias", "!", 1, "reg");
        var bus = new StudioSignalDescription("top.bus", "#", 4, "wire");
        var catalog = new StudioSignalCatalog("test-only/v1", "test-only.vcd", [a, alias, bus]);
        StudioVcdTransition[] events =
        [
            new(10, a.HierarchicalName, "!", "x"),
            new(20, a.HierarchicalName, "!", "1"),
            new(20, a.HierarchicalName, "!", "0"),
            new(30, bus.HierarchicalName, "#", "10xz"),
            new(40, a.HierarchicalName, "!", "z"),
            new(45, bus.HierarchicalName, "#", "1101")
        ];
        var timeline = new StudioVcdTimeline("test-only/v1", catalog, events, 90);
        var projection = WaveformPreviewIndex.Create(timeline);
        var range = WaveformTickWindow.Fit(projection.PreviewEnd);
        check(projection.PreviewEnd == 90 && range == new WaveformTickWindow(0, 90),
            "S06 test-only full tick range");
        check(projection.AtOrBefore("!", 0) is null &&
              projection.AtOrBefore("!", 9) is null, "S06 no initial sample is Unknown");
        check(projection.AtOrBefore(alias.VcdCode, 20)?.Value == "0" &&
              projection.AtOrBefore("!", 20)?.Value == "0", "S06 alias uses code and same-tick last event");
        check(projection.AtOrBefore("#", 40)?.Value == "10xz", "S06 bus X/Z exact raw bits");
        check(WaveformPreviewIndex.Logic("10xz", 4) == "X/Z" &&
              WaveformPreviewIndex.Logic(null, 1) == "?" &&
              WaveformPreviewIndex.Logic("z", 1) == "Z", "S06 unknown/X/Z preserved");
        var row = projection.Slice(alias, range);
        check(row.Changes.Count == 4 && row.Changes[1].Timestamp == 20 &&
              row.Changes[2].Timestamp == 20, "S06 same tick preserves ordered transitions");
        check(row.Segments[0] == new WaveformSegment(0, 10, null) &&
              !row.Segments.Any(s => s.Start == 20 && s.End == 20),
            "S06 no fabricated zero-time span or first value");
        check(projection.Adjacent("!", 10, true)?.Timestamp == 20 &&
              projection.Adjacent("!", 20, false)?.Timestamp == 10 &&
              projection.Adjacent("!", 40, true) is null, "S06 next/previous strict ticks");
        check(WaveformPreviewIndex.X(45, range) == 290 &&
              WaveformPreviewIndex.X(0, range) == 0, "S06 one shared deterministic tick scale");

        var zoom = range.Zoom(20, 90, true);
        check(zoom.Span == 45 && zoom.Start <= 20 && zoom.End >= 20,
            "S06 zoom anchored at cursor");
        check(zoom.Pan(90, true).End <= 90 && zoom.Pan(90, false).Start <= zoom.Start,
            "S06 bounded pan");
        check(WaveformPreviewIndex.TryTick("90", 90, out ulong tick) && tick == 90 &&
              !WaveformPreviewIndex.TryTick("91", 90, out _) &&
              !WaveformPreviewIndex.TryTick("-1", 90, out _) &&
              !WaveformPreviewIndex.TryTick("20 ns", 90, out _),
            "S06 ticks only; no invented physical units");

        string[] eightPins = Enumerable.Range(0, WaveformIndexedViewport.RowsPerPage)
            .Select(i => "top.pin" + i).ToArray();
        WaveformPinUpdate? ninthPin = WaveformIndexedViewport.TogglePin(eightPins, "top.ninth");
        check(ninthPin is { Page: 1, SelectedSignal: "top.ninth" } &&
            ninthPin.Pins.Take(8).SequenceEqual(eightPins) && ninthPin.Pins[^1] == "top.ninth",
            "S06 pinning the first row of a new page reveals its exact name");
        WaveformPinUpdate? removed = WaveformIndexedViewport.TogglePin(ninthPin!.Pins, "top.ninth");
        check(removed is { Page: 0, SelectedSignal: "top.pin7" } &&
            removed.Pins.SequenceEqual(eightPins) &&
            WaveformIndexedViewport.TogglePin(["top.a"], "top.a") is
                { Page: 0, SelectedSignal: null, Pins.Length: 0 },
            "S06 unpinning the last page selects a remaining row or clears selection");

        const ulong max = ulong.MaxValue;
        var huge = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [new(max - 1, a.HierarchicalName, "!", "1"),
             new(max, a.HierarchicalName, "!", "0")], max));
        check(WaveformTickWindow.Between(max, max - 2, max) == new WaveformTickWindow(max - 2, max) &&
              WaveformTickWindow.Between(max, max, max) is null &&
              WaveformTickWindow.Between(max - 2, max, max - 1) is null &&
              WaveformTickWindow.Between(null, max, max) is null,
            "marker and selection zoom accept reversed exact endpoints and refuse absent or invalid intervals");
        ulong upperAnchor = max - max / 4;
        WaveformTickWindow wideZoom = WaveformTickWindow.Fit(max).Zoom(upperAnchor, max, true);
        check(wideZoom.Span == max / 2 && wideZoom.Start <= upperAnchor && upperAnchor <= wideZoom.End,
            "full unsigned timestamp zoom preserves the anchor without product overflow");
        var tiny = new WaveformTickWindow(max - 2, max);
        check(WaveformPreviewIndex.X(max - 1, tiny) == 290 &&
              tiny.Zoom(max - 1, max, true).End <= max,
            "S06 ulong max coordinates and zoom never overflow");
        check(huge.AtOrBefore("!", max)?.Value == "0", "S06 unsigned max tick exact");
        check(new WaveformTickWindow(0, 0).Zoom(0, 0, true).Span == 0,
            "S06 zero-duration not invented");

        var truncated = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1",
            catalog, [events[0], events[1]], 10_000, Truncated: true));
        check(truncated.PreviewEnd == 20 &&
              RejectRange(() => truncated.Slice(a, new WaveformTickWindow(0, 10_000))),
            "S06 truncated preview tail does not become observed");
        check(WaveformCursorResolution.FromPreview(truncated, "!", 20).State ==
                  WaveformCursorState.Unresolved &&
              WaveformCursorResolution.FromPreview(truncated, "!", 19).Bits == "x" &&
              truncated.ObserveTick(a.HierarchicalName, 20) == WaveformTickObservation.Unavailable &&
              truncated.ObserveTick(a.HierarchicalName, 21) == WaveformTickObservation.Unavailable,
            "S06 truncated final timestamp may contain omitted same-tick events; no final value or edge inferred");
        var empty = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [], 0, Truncated: true));
        check(empty.PreviewEnd == 0 && empty.AtOrBefore("!", 0) is null,
            "S06 empty VCD does not manufacture value");
        check(WaveformCursorResolution.FromPreview(empty, "!", 0).State ==
                  WaveformCursorState.Unresolved &&
              empty.ObserveTick(a.HierarchicalName, 0) == WaveformTickObservation.Unavailable,
            "S06 empty truncated preview cannot establish complete tick zero");
        check(WaveformCursorResolution.FromPreview(projection, "unknown-code", 20).State ==
                  WaveformCursorState.Unresolved &&
              projection.ObserveTick("top.missing", 20) == WaveformTickObservation.Unavailable,
            "S06 unknown signal is unavailable, not a known signal without samples");

        // TEST ONLY: these are raw observed VCD event boundaries, not cycles or
        // reference behavior. Preserve exact ordering and X/Z without inference.
        var observed = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [new(0, a.HierarchicalName, "!", "0"),
             new(5, a.HierarchicalName, "!", "1"),
             new(10, a.HierarchicalName, "!", "0"),
             new(15, a.HierarchicalName, "!", "x"),
             new(20, a.HierarchicalName, "!", "1"),
             new(25, a.HierarchicalName, "!", "0"),
             new(25, a.HierarchicalName, "!", "1"),
             new(30, bus.HierarchicalName, "#", "10xz")], 40));
        check(observed.ObserveTick(a.HierarchicalName, 0) ==
                  new WaveformTickObservation(ObservedTickKind.SingleEvent, null, "0", 1, null) &&
              observed.ObserveTick(alias.HierarchicalName, 5) ==
                  new WaveformTickObservation(ObservedTickKind.SingleEvent, "0", "1", 1, ObservedLogicEdge.Rising) &&
              observed.ObserveTick(a.HierarchicalName, 10) ==
                  new WaveformTickObservation(ObservedTickKind.SingleEvent, "1", "0", 1, ObservedLogicEdge.Falling),
            "S06 first observation is not an edge; exact known rising/falling aliases are observed");
        check(observed.ObserveTick(a.HierarchicalName, 12) ==
                  new WaveformTickObservation(ObservedTickKind.NoEvent, "0", "0", 0, null) &&
              observed.ObserveTick(a.HierarchicalName, 20) ==
                  new WaveformTickObservation(ObservedTickKind.SingleEvent, "x", "1", 1, null) &&
              observed.ObserveTick(a.HierarchicalName, 25) ==
                  new WaveformTickObservation(ObservedTickKind.MultipleEvents, "1", "1", 2, null) &&
              observed.ObserveTick(bus.HierarchicalName, 30) ==
                  new WaveformTickObservation(ObservedTickKind.SingleEvent, null, "10xz", 1, null),
            "S06 hold, unknown-to-known, same-tick pulses and bus values do not become clock edges");
        check(huge.ObserveTick(a.HierarchicalName, max) ==
                  new WaveformTickObservation(ObservedTickKind.SingleEvent, "1", "0", 1, ObservedLogicEdge.Falling) &&
              observed.ObserveTick(a.HierarchicalName, 41) == WaveformTickObservation.Unavailable,
            "S06 full unsigned final tick and out-of-range observation remain exact");

        // TEST ONLY: navigation uses only the same known single-event
        // edges accepted by ObserveTick, with strict direction and polarity.
        check(observed.AdjacentLogicEdge(a.HierarchicalName, 0, ObservedLogicEdge.Rising, true) == 5 &&
              observed.AdjacentLogicEdge(alias.HierarchicalName, 5, ObservedLogicEdge.Rising, false) is null &&
              observed.AdjacentLogicEdge(alias.HierarchicalName, 5, ObservedLogicEdge.Rising, true) is null &&
              observed.AdjacentLogicEdge(a.HierarchicalName, 5, ObservedLogicEdge.Falling, true) == 10 &&
              observed.AdjacentLogicEdge(a.HierarchicalName, 10, ObservedLogicEdge.Falling, false) is null &&
              observed.AdjacentLogicEdge(a.HierarchicalName, 40, ObservedLogicEdge.Falling, false) == 10,
            "S06 strict preview edge navigation skips unknowns and same-tick multiple events, respects aliases");
        check(observed.AdjacentLogicEdge(bus.HierarchicalName, 0, ObservedLogicEdge.Rising, true) is null &&
              observed.AdjacentLogicEdge("top.missing", 0, ObservedLogicEdge.Rising, true) is null &&
              empty.AdjacentLogicEdge(a.HierarchicalName, 0, ObservedLogicEdge.Rising, true) is null &&
              huge.AdjacentLogicEdge(a.HierarchicalName, max - 1, ObservedLogicEdge.Falling, true) == max &&
              huge.AdjacentLogicEdge(a.HierarchicalName, max, ObservedLogicEdge.Falling, true) is null,
            "S06 edge navigation refuses buses/missing signals and does not overflow at uint64 max");
        var truncatedClock = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [new(0, a.HierarchicalName, "!", "0"),
             new(5, a.HierarchicalName, "!", "1"),
             new(10, a.HierarchicalName, "!", "0")], 50, Truncated: true));
        check(truncatedClock.AdjacentLogicEdge(a.HierarchicalName, 0, ObservedLogicEdge.Rising, true) == 5 &&
              truncatedClock.AdjacentLogicEdge(a.HierarchicalName, 5, ObservedLogicEdge.Falling, true) is null &&
              truncatedClock.AdjacentLogicEdge(a.HierarchicalName, 50, ObservedLogicEdge.Rising, false) == 5,
            "S06 truncated final tick is excluded, backward preview navigation from indexed tail is bounded");

        object clockSession = new(), clockArtifact = new();
        var clockCandidate = PreviewClockSelection.Capture(clockSession, 7, observed,
            clockArtifact, alias.HierarchicalName, false);
        check(clockCandidate is not null && clockCandidate.SignalName == alias.HierarchicalName &&
              clockCandidate.IsCurrent(clockSession, 7, observed, clockArtifact, false) &&
              !clockCandidate.IsCurrent(clockSession, 8, observed, clockArtifact, false) &&
              !clockCandidate.IsCurrent(new object(), 7, observed, clockArtifact, false) &&
              !clockCandidate.IsCurrent(clockSession, 7, observed, new object(), false) &&
              !clockCandidate.IsCurrent(clockSession, 7, WaveformPreviewIndex.Create(observed.Source), clockArtifact, false) &&
              !clockCandidate.IsCurrent(clockSession, 7, observed, clockArtifact, true),
            "S06 explicit clock candidate requires exact session, revision, preview, artifact and current state");
        check(PreviewClockSelection.Capture(clockSession, 7, observed, null, a.HierarchicalName, false) is null &&
              PreviewClockSelection.Capture(clockSession, 7, observed, clockArtifact, bus.HierarchicalName, false) is null &&
              PreviewClockSelection.Capture(clockSession, 7, observed, clockArtifact, "top.missing", false) is null &&
              PreviewClockSelection.Capture(clockSession, 7, observed, clockArtifact, a.HierarchicalName, true) is null,
            "S06 clock candidate cannot be inferred from a bus, missing association or stale publication");

        // TEST ONLY: the observation set is one covered timestamp, not a
        // sampled hardware cycle or an expected-vs-observed comparison.
        var edgePreview = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [new(0, a.HierarchicalName, "!", "0"),
             new(5, bus.HierarchicalName, "#", "0011"),
             new(10, a.HierarchicalName, "!", "1"),
             new(10, bus.HierarchicalName, "#", "10xz"),
             new(10, bus.HierarchicalName, "#", "1010"),
             new(20, a.HierarchicalName, "!", "0")], 20));
        var edgeClock = PreviewClockSelection.Capture(clockSession, 7, edgePreview,
            clockArtifact, a.HierarchicalName, false)!;
        var edgeSnapshot = edgeClock.ObserveAt(clockSession, 7, edgePreview, clockArtifact,
            false, 10, [bus.HierarchicalName, alias.HierarchicalName, a.HierarchicalName]);
        check(edgeSnapshot is { Status: ClockEdgeSnapshotStatus.Ready, Tick: 10,
                  Edge: ObservedLogicEdge.Rising, Rows.Count: 3 } &&
              edgeSnapshot.Rows[0].SignalName == bus.HierarchicalName &&
              edgeSnapshot.Rows[0].Width == 4 &&
              edgeSnapshot.Rows[0].Observation ==
                  new WaveformTickObservation(ObservedTickKind.MultipleEvents, "0011", "1010", 2, null) &&
              edgeSnapshot.Rows[1].SignalName == alias.HierarchicalName &&
              edgeSnapshot.Rows[1].VcdCode == edgeSnapshot.Rows[2].VcdCode &&
              edgeSnapshot.Rows[1].Observation == edgeSnapshot.Rows[2].Observation,
            "S06 clock edge snapshot preserves requested row order, same-tick event count and alias identity");
        var fallingSnapshot = edgeClock.ObserveAt(clockSession, 7, edgePreview,
            clockArtifact, false, 20, [bus.HierarchicalName]);
        check(fallingSnapshot is { Status: ClockEdgeSnapshotStatus.Ready, Edge: ObservedLogicEdge.Falling } &&
              fallingSnapshot.Rows[0].Observation ==
                  new WaveformTickObservation(ObservedTickKind.NoEvent, "1010", "1010", 0, null) &&
              clockCandidate!.ObserveAt(clockSession, 7, observed, clockArtifact,
                  false, 5, [bus.HierarchicalName])?.Rows[0].Observation ==
                  new WaveformTickObservation(ObservedTickKind.NoEvent, null, null, 0, null),
            "S06 clock edge observations retain no-event hold and missing first sample as Unknown");
        check(edgeClock.ObserveAt(clockSession, 7, edgePreview, clockArtifact,
                  false, 11, [bus.HierarchicalName]) is { Status: ClockEdgeSnapshotStatus.NotKnownEdge, Rows.Count: 0 } &&
              observed.ObserveClockEdge(a.HierarchicalName, 25, [bus.HierarchicalName]) is
                  { Status: ClockEdgeSnapshotStatus.NotKnownEdge, Rows.Count: 0 } &&
              truncatedClock.ObserveClockEdge(a.HierarchicalName, 10, [bus.HierarchicalName]) is
                  { Status: ClockEdgeSnapshotStatus.Unavailable, Rows.Count: 0 } &&
              edgePreview.ObserveClockEdge(bus.HierarchicalName, 10, [a.HierarchicalName]) is
                  { Status: ClockEdgeSnapshotStatus.Unavailable, Rows.Count: 0 },
            "S06 observation set refuses non-edge, ambiguous clock, incomplete terminal tick and bus clock");
        check(edgePreview.ObserveClockEdge(a.HierarchicalName, 10,
                  [bus.HierarchicalName, "top.missing"]) is
                  { Status: ClockEdgeSnapshotStatus.InvalidSignalPage, Rows.Count: 0 } &&
              edgePreview.ObserveClockEdge(a.HierarchicalName, 10,
                  [bus.HierarchicalName, bus.HierarchicalName]) is
                  { Status: ClockEdgeSnapshotStatus.InvalidSignalPage, Rows.Count: 0 } &&
              edgePreview.ObserveClockEdge(a.HierarchicalName, 10,
                  Enumerable.Repeat(bus.HierarchicalName, WaveformPreviewIndex.VisibleRows + 1).ToArray()) is
                  { Status: ClockEdgeSnapshotStatus.InvalidSignalPage, Rows.Count: 0 } &&
              edgePreview.ObserveClockEdge(a.HierarchicalName, 10, []) is
                  { Status: ClockEdgeSnapshotStatus.Ready, Rows.Count: 0 },
            "S06 bounded snapshot never silently drops invalid, duplicate or oversized requested rows");
        check(edgeClock.ObserveAt(clockSession, 8, edgePreview, clockArtifact,
                  false, 10, [a.HierarchicalName]) is null &&
              edgeClock.ObserveAt(clockSession, 7, edgePreview, clockArtifact,
                  true, 10, [a.HierarchicalName]) is null &&
              edgeClock.ObserveAt(clockSession, 7, observed, clockArtifact,
                  false, 10, [a.HierarchicalName]) is null &&
              edgeClock.ObserveAt(clockSession, 7, edgePreview, new object(),
                  false, 10, [a.HierarchicalName]) is null,
            "S06 clock observation set refuses stale, replaced preview, revision or artifact");

        var denseEvents = Enumerable.Range(0, 1_000)
            .Select(i => new StudioVcdTransition((ulong)i, "top.a", "!", (i % 2).ToString()))
            .ToArray();
        var dense = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1",
            catalog, denseEvents, 999));
        var slice = dense.Slice(a, new(0, 999));
        check(slice.Dense && slice.ObservedTransitions == 1_000 &&
              slice.Segments.Count == 0 && slice.Changes.Count == 0,
            "S06 dense range explicitly refuses lossy plotting");

        var bound = Enumerable.Range(0, VcdTimelineReader.MaxPreviewTransitions)
            .Select(i => new StudioVcdTransition((ulong)i, a.HierarchicalName, "!", (i % 2).ToString()))
            .ToArray();
        check(WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1",
            catalog, bound, 100_000, Truncated: true)).PreviewEnd == 99_999,
            "S06 bounded 100k preview accepted without native event elements");
        check(Reject(() => WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1",
            catalog, [.. bound, new(100_000, a.HierarchicalName, "!", "0")], 100_000))),
            "S06 over-cap timeline refused");
        check(Reject(() => WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1",
            catalog, [events[1], events[0]], 90))),
            "S06 out-of-order preview refused");
        check(Reject(() => WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1",
            catalog, [new(10, bus.HierarchicalName, bus.VcdCode, "1")], 90))),
            "S06 wrong vector width refused");
        var badAliases = catalog with { Signals = [a, alias with { Width = 2 }] };
        check(Reject(() => WaveformPreviewIndex.Create(new StudioVcdTimeline(
            "test-only/v1", badAliases, [], 0))), "S06 conflicting alias widths refused");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        bool cancelledCorrectly = false;
        try { _ = WaveformPreviewIndex.Create(timeline, cancelled.Token); }
        catch (OperationCanceledException) { cancelledCorrectly = true; }
        check(cancelledCorrectly, "S06 cancelled index projection rejected");

        // Exact artifact tests are TEST-ONLY: metadata matching is not simulator provenance.
        string digest = new string('a', 64);
        var vcdRef = new StudioArtifactReference("test-vcd", StudioArtifactKind.VcdWaveform,
            "test-only.vcd", digest, 42);
        var inspected = new StudioArtifactInspection(vcdRef,
            Path.Combine(Path.GetTempPath(), "test-only.vcd"), digest, true, 42);
        check(ReferenceEquals(WaveformArtifactAssociation.FindUnique(
            [inspected], catalog, timeline), inspected),
            "S06 unique digest and size-qualified catalog association");
        check(WaveformArtifactAssociation.FindUnique(
            [inspected, inspected with { Artifact = vcdRef with { Id = "second" } }],
            catalog, timeline) is null,
            "S06 duplicate same-basename VCD identity refused");
        check(WaveformArtifactAssociation.FindUnique(
            [inspected with { ActualSha256 = new string('b', 64) }],
            catalog, timeline) is null,
            "S06 mismatching SHA-256 refused");
        check(WaveformArtifactAssociation.FindUnique(
            [inspected with { ActualSize = 43 }], catalog, timeline) is null,
            "S06 mismatching declared size refused");
        check(WaveformArtifactAssociation.FindUnique(
            [inspected with { HasDeclaredDigest = false }], catalog, timeline) is null,
            "S06 missing declared digest refused");
        check(WaveformArtifactAssociation.FindUnique(
            [inspected], catalog with { Signals = [a] }, timeline) is null,
            "S06 catalog mismatch refused");
        check(WaveformArtifactAssociation.FindUnique(
            [inspected], catalog, null) is null,
            "S06 no accepted timeline prevents association");

        check(!ExternalViewerPolicy.IsAuthorizedForLaunch(new ExternalViewerIntent(
            "gtkwave", "test-only", "fake-vcd", new string('a', 64), 1)),
            "S06 UI cannot authorize EDA viewer launch");
        RunIndexedAsync(check).GetAwaiter().GetResult();
    }

    private static async Task RunIndexedAsync(Action<bool, string> check)
    {
        // Temporary on-disk VCD is TEST-ONLY. It is not a producer simulation.
        var directory = Path.Combine(Path.GetTempPath(), "cw-s06-bounded-" +
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.GetFullPath(Path.Combine(directory, "test-only.vcd"));
            var header = "$date test $end\n$version smoke $end\n" +
                "$timescale 1 ns $end\n$scope module top $end\n" +
                "$var wire 1 ! a $end\n$var wire 1 ! alias $end\n" +
                "$var wire 4 # bus [3:0] $end\n$upscope $end\n" +
                "$enddefinitions $end\n";
            var samples = "#10\nx!\n#20\n1!\n0!\n#30\nb10xz #\n" +
                "#40\nz!\n#45\nb1101 #\n";
            var tail = new StringBuilder();
            for (int i = 0; i < 161; i++)
                tail.Append("#").Append(50 + i).Append("\n")
                    .Append(i % 2 == 0 ? "0!\n" : "1!\n");
            await File.WriteAllTextAsync(path, header + samples + tail, Encoding.ASCII);
            var pinned = await PinnedVcdSummary.CaptureSelectedAsync(path);
            check(pinned.Index.Timescale is { FemtosecondsPerTick: 1_000_000 },
                "S06 indexed accepted VCD timescale");
            var batch = await PinnedVcdSummary.ReadViewportAsync(pinned,
                ["top.a", "top.alias", "top.bus"], 25, 45);
            var rows = WaveformIndexedViewport.Project(batch);
            check(rows.Count == 3 && rows.All(x => x.PageComplete),
                "S06 atomic indexed three-row viewport complete");
            check(WaveformCursorResolution.FromIndexed(rows[2], 25).State ==
                    WaveformCursorState.BeforeFirstObservation,
                "S06 exact known pre-first-value is distinct from unresolved data");
            check(rows[0].CarryIn.Complete && rows[0].CarryIn.Transition?.Value == "0" &&
                rows[1].CarryIn.Transition?.Value == "0" &&
                rows[0].ValueAt(25) == "0",
                "S06 exact carry-in and alias code identity");
            check(rows[2].CarryIn.Complete && rows[2].CarryIn.Transition is null &&
                rows[2].ValueAt(25) is null && rows[2].ValueAt(30) == "10XZ" &&
                rows[0].ValueAt(40) == "Z",
                "S06 unknown before sample and exact X/Z bus/edge");
            check(WaveformIndexedViewport.FormatTick(25, pinned.Index.Timescale) == "25 ns" &&
                WaveformIndexedViewport.FormatTick(25, null) == "25 ticks" &&
                WaveformIndexedViewport.FormatTick(ulong.MaxValue,
                    pinned.Index.Timescale).EndsWith(" ns", StringComparison.Ordinal),
                "S06 only SHA-pinned timescale converts physical units with uint64");
            var sameTick = WaveformIndexedViewport.Project(
                await PinnedVcdSummary.ReadViewportAsync(pinned, ["top.a", "top.alias"], 20, 20));
            check(sameTick[0].ObservedPage.Count == 2 &&
                sameTick[0].ValueAt(20) == "0" &&
                sameTick[1].ValueAt(20) == "0",
                "S06 exact order of same-tick edges in two alias rows");
            // TEST ONLY: full-capture point read can observe a known edge past
            // the preview, with the selected clock included even if unpinned.
            object querySession = new(), queryArtifact = new();
            var shortPreview = WaveformPreviewIndex.Create(new StudioVcdTimeline(
                "test-only/v1", pinned.Index.Catalog, [], 0, Truncated: true));
            var queryClock = PreviewClockSelection.Capture(querySession, 1, shortPreview,
                queryArtifact, "top.a", false)!;
            var query = ClockIndexedQuery.Resolve(null, querySession, 1, pinned, queryClock,
                51, ["top.bus", "top.alias"], true)!;
            var indexedSnapshot = await query.ReadAsync(CancellationToken.None);
            check(indexedSnapshot is { Status: ClockEdgeSnapshotStatus.Ready, Tick: 51,
                  Edge: ObservedLogicEdge.Rising, Rows.Count: 2 } &&
                indexedSnapshot.Rows[0].SignalName == "top.bus" &&
                indexedSnapshot.Rows[0].Observation ==
                    new WaveformTickObservation(ObservedTickKind.NoEvent, "1101", "1101", 0, null) &&
                indexedSnapshot.Rows[1].Observation ==
                    new WaveformTickObservation(ObservedTickKind.SingleEvent, "0", "1", 1, ObservedLogicEdge.Rising),
                "S06 indexed clock observation beyond preview uses exact point and ordered visible rows");
            var nonEdgeQuery = ClockIndexedQuery.Resolve(query, querySession, 1, pinned, queryClock,
                20, ["top.bus"], true)!;
            check((await nonEdgeQuery.ReadAsync(CancellationToken.None)) is
                { Status: ClockEdgeSnapshotStatus.NotKnownEdge, Rows.Count: 0 },
                "S06 indexed ambiguous same-tick clock is not a single edge");
            var exactBatch = await PinnedVcdSummary.ReadViewportAsync(pinned,
                ["top.a", "top.bus", "top.alias"], 51, 51);
            var incompleteCarry = exactBatch.Rows[1] with { CarryIn = new VcdIndexedCarryIn(null, false) };
            var incompletePage = exactBatch.Rows[1] with
            {
                Page = exactBatch.Rows[1].Page with
                {
                    NextCursor = new VcdRangeCursor(pinned.Index.IndexId, 0, 51, false, 51, 51, "top.bus")
                }
            };
            check(query.Project(exactBatch with { Rows = [exactBatch.Rows[0], incompleteCarry, exactBatch.Rows[2]] }) is
                    { Status: ClockEdgeSnapshotStatus.Unavailable, Rows.Count: 0 } &&
                query.Project(exactBatch with { Rows = [exactBatch.Rows[0], incompletePage, exactBatch.Rows[2]] }) is
                    { Status: ClockEdgeSnapshotStatus.Unavailable, Rows.Count: 0 } &&
                query.Project(exactBatch with { IndexId = Guid.NewGuid() }) is
                    { Status: ClockEdgeSnapshotStatus.Unavailable, Rows.Count: 0 } &&
                query.Project(exactBatch with { Rows = [exactBatch.Rows[0], exactBatch.Rows[2], exactBatch.Rows[1]] }) is
                    { Status: ClockEdgeSnapshotStatus.Unavailable, Rows.Count: 0 },
                "S06 indexed point refuses whole result on incomplete carry/page, wrong index or reordered rows");
            var changedScope = ClockIndexedQuery.Resolve(query, querySession, 1, pinned, queryClock,
                52, ["top.bus", "top.alias"], true);
            check(ReferenceEquals(query, ClockIndexedQuery.Resolve(query, querySession, 1, pinned, queryClock,
                    51, ["top.bus", "top.alias"], true)) &&
                !ReferenceEquals(query, ClockIndexedQuery.Resolve(changedScope, querySession, 1, pinned, queryClock,
                    51, ["top.bus", "top.alias"], true)) &&
                !ReferenceEquals(query, ClockIndexedQuery.Resolve(query, querySession, 1, pinned, queryClock,
                    51, ["top.alias", "top.bus"], true)) &&
                ClockIndexedQuery.Resolve(query, querySession, 1, pinned, queryClock,
                    51, ["top.bus"], false) is null,
                "S06 indexed point query scope refuses A-B-A, row reorder and ineligible capture");
            bool stoppedPoint = false;
            using (var stopPoint = new CancellationTokenSource())
            {
                stopPoint.Cancel();
                try { _ = await query.ReadAsync(stopPoint.Token); }
                catch (OperationCanceledException) { stoppedPoint = true; }
            }
            check(stoppedPoint, "S06 cancelled indexed point never publishes a snapshot");

            var partial = WaveformIndexedViewport.Project(
                await PinnedVcdSummary.ReadViewportAsync(pinned, ["top.a", "top.bus"], 50, 210));
            check(!partial[0].PageComplete && partial[0].NextCursor is not null &&
                partial[0].Plot.Dense && partial[0].ValueAt(210) is null &&
                partial[1].PageComplete,
                "S06 partial page cannot claim unobserved tail; other row complete");
            check(WaveformCursorResolution.FromIndexed(partial[0], 210).State ==
                    WaveformCursorState.Unresolved &&
                WaveformCursorResolution.FromIndexed(partial[1], 45).State ==
                    WaveformCursorState.Unresolved,
                "S06 partial tail and outside-window cursor never gain fabricated values");

            string? csv = WaveformIndexedViewport.FormatObservedCsv(sameTick[0], pinned.ObservedSha256);
            check(csv is not null && csv.Contains("sha256:" + pinned.ObservedSha256, StringComparison.Ordinal) &&
                csv.Contains("\"signal:top.a\",20,20,20,bits:1\r\n", StringComparison.Ordinal) &&
                csv.EndsWith("\"signal:top.a\",20,20,20,bits:0\r\n", StringComparison.Ordinal),
                "S06 visible CSV preserves exact digest and ordered same-tick observations");
            check(WaveformIndexedViewport.FormatObservedCsv(partial[0], pinned.ObservedSha256) is null &&
                WaveformIndexedViewport.FormatObservedCsv(sameTick[0], "unverified") is null,
                "S06 visible CSV rejects partial and unpinned observations");

            string? svg = WaveformIndexedViewport.FormatObservedSvg(sameTick[0], pinned.ObservedSha256);
            var svgDocument = svg is null ? null : System.Xml.Linq.XDocument.Parse(svg);
            System.Xml.Linq.XNamespace svgNamespace = "http://www.w3.org/2000/svg";
            check(svgDocument?.Root?.Name == svgNamespace + "svg" &&
                svg!.Contains(pinned.ObservedSha256, StringComparison.Ordinal) &&
                svgDocument!.Descendants(svgNamespace + "circle")
                    .Select(marker => marker.Element(svgNamespace + "title")!.Value)
                    .SequenceEqual(["Event 1; tick 20; bits 1", "Event 2; tick 20; bits 0"]),
                "S06 SVG carries exact digest and ordered same-tick event markers");
            check(WaveformIndexedViewport.FormatObservedSvg(partial[0], pinned.ObservedSha256) is null &&
                WaveformIndexedViewport.FormatObservedSvg(sameTick[0], "unverified") is null,
                "S06 SVG rejects partial and unpinned observations");

            // Every edge query uses the same pinned on-disk bytes. Neither
            // missing events nor an exhausted 100-event UI page imply a signal.
            VcdIndexedAdjacent beforeFirst = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.a", 10, forward: false);
            VcdIndexedAdjacent tiedBefore = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.alias", 20, forward: false);
            VcdIndexedAdjacent tiedAfter = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.alias", 20, forward: true);
            VcdIndexedAdjacent inGap = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.a", 49, forward: true);
            VcdIndexedAdjacent acrossPages = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.a", 149, forward: true);
            VcdIndexedAdjacent backAcross = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.a", 149, forward: false);
            VcdIndexedAdjacent end = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.a", 210, forward: true);
            VcdIndexedAdjacent quiet = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.bus", 30, forward: true);
            VcdIndexedAdjacent quietEnd = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.bus", 45, forward: true);
            check(beforeFirst.Complete && beforeFirst.Transition is null &&
                tiedBefore.Complete && tiedBefore.Transition?.Timestamp == 10 &&
                tiedAfter.Complete && tiedAfter.Transition?.Timestamp == 40,
                "S06 prev/next excludes current tick and same-tick aliases");
            check(inGap.Complete && inGap.Transition?.Timestamp == 50 &&
                acrossPages.Complete && acrossPages.Transition?.Timestamp == 150 &&
                backAcross.Complete && backAcross.Transition?.Timestamp == 148,
                "S06 indexed edge navigation spans outside first 100-event viewport");
            check(end.Complete && end.Transition is null &&
                quiet.Complete && quiet.Transition?.Timestamp == 45 &&
                quietEnd.Complete && quietEnd.Transition is null,
                "S06 true end-of-trace and quiet-signal gaps are not interpolated");
            using var edgeCancelled = new CancellationTokenSource();
            edgeCancelled.Cancel();
            bool edgeStopped = false;
            try { _ = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "top.a", 80, true, edgeCancelled.Token); }
            catch (OperationCanceledException) { edgeStopped = true; }
            check(edgeStopped, "S06 cancelled edge query never returns a stale timestamp");
            bool badEdgeName = false;
            try { _ = await PinnedVcdSummary.ReadAdjacentAsync(
                pinned, "TOP.A", 20, true); }
            catch (InvalidDataException) { badEdgeName = true; }
            check(badEdgeName, "S06 edge search refuses non-exact signal identity");

            VcdIndexedCarryIn beginning = await PinnedVcdSummary.ReadCursorAsync(pinned, "top.a", 0);
            VcdIndexedCarryIn tied = await PinnedVcdSummary.ReadCursorAsync(pinned, "top.alias", 20);
            VcdIndexedCarryIn tailValue = await PinnedVcdSummary.ReadCursorAsync(pinned, "top.a", 210);
            VcdIndexedCarryIn busBefore = await PinnedVcdSummary.ReadCursorAsync(pinned, "top.bus", 29);
            VcdIndexedCarryIn busAfter = await PinnedVcdSummary.ReadCursorAsync(pinned, "top.bus", 30);
            check(beginning.Complete && beginning.Transition is null &&
                WaveformCursorResolution.FromProbe(beginning, 0).State ==
                    WaveformCursorState.BeforeFirstObservation,
                "S06 exact cursor before first transition remains Unknown");
            check(tied.Complete && tied.Transition?.Timestamp == 20 &&
                tied.Transition.Value == "0" &&
                WaveformCursorResolution.FromProbe(tied, 20).Bits == "0",
                "S06 exact alias cursor returns LAST same-tick observed event");
            check(tailValue.Complete && tailValue.Transition?.Timestamp == 210 &&
                tailValue.Transition.Value == "0",
                "S06 exact cursor probes beyond first 100-row page without interpolation");
            check(busBefore.Complete && busBefore.Transition is null &&
                busAfter.Complete && busAfter.Transition?.Value == "10XZ" &&
                WaveformCursorResolution.FromProbe(new VcdIndexedCarryIn(null, false), 30).State ==
                    WaveformCursorState.Unresolved,
                "S06 exact vector X/Z and incomplete index state remain distinct");
            check(WaveformCursorResolution.FromPreview(
                    WaveformPreviewIndex.Create(new StudioVcdTimeline(
                        "test-only/v1", pinned.Index.Catalog, [], 0)), "!", 0).State ==
                WaveformCursorState.BeforeFirstObservation, "S06 preview cursor does not imply zero");
            var searchCatalog = new StudioSignalCatalog("test-only/v1", "search-only.vcd",
                Enumerable.Range(0, 15).Select(i =>
                    new StudioSignalDescription("top.unit.s" + i, "C" + i, 1, "wire")).ToArray());
            WaveformSignalSearchPage first = WaveformSignalSearch.Find(searchCatalog, "top", "", 0);
            WaveformSignalSearchPage second = WaveformSignalSearch.Find(searchCatalog, "top", "", 1);
            WaveformSignalSearchPage third = WaveformSignalSearch.Find(searchCatalog, "top", "", 2);
            check(first.Signals.Count == 6 && first.HasNext &&
                second.Signals.Count == 6 && second.HasNext &&
                third.Signals.Count == 3 && !third.HasNext &&
                first.Signals[0].HierarchicalName == "top.unit.s0" &&
                second.Signals[0].HierarchicalName == "top.unit.s6",
                "S06 worker signal pages have exact boundaries and no duplicate rows");
            check(WaveformSignalSearch.Find(searchCatalog, "top.unit", "code:C9", 0)
                    .Signals.Single().HierarchicalName == "top.unit.s9" &&
                WaveformSignalSearch.Find(searchCatalog, "top.unit", "code:C", 0)
                    .Signals.Count == 0 &&
                WaveformSignalSearch.Find(searchCatalog, "top.other", "", 0)
                    .Signals.Count == 0,
                "S06 scope and VCD code match only exact ordinal identities");
            check(WaveformSignalSearch.Find(searchCatalog, "top", "S14", 0)
                    .Signals.Single().VcdCode == "C14",
                "S06 case-insensitive name search never creates code identity");
            bool refusedSearch = Reject(() =>
                WaveformSignalSearch.Find(searchCatalog, "", new string('x', 257), 0));
            check(refusedSearch, "S06 invalid oversized filter is blocked");
            using var searchCancel = new CancellationTokenSource();
            searchCancel.Cancel();
            bool searchStopped = false;
            try { _ = WaveformSignalSearch.Find(searchCatalog, "", "", 0, searchCancel.Token); }
            catch (OperationCanceledException) { searchStopped = true; }
            check(searchStopped, "S06 stale signal search cancellation prevents a new page");

            // Synthetic catalog at the documented 100k bound; browser must
            // return a six-row page without constructing 100k native controls.
            StudioSignalDescription[] largeSignals = Enumerable.Range(0, 100_000)
                .Select(i => new StudioSignalDescription(
                    "top.worker.s" + i, "code" + i, 1, "wire")).ToArray();
            var largeCatalog = new StudioSignalCatalog("test-only/v1",
                "worker-only.vcd", largeSignals);
            WaveformSignalSearchPage broad = WaveformSignalSearch.Find(
                largeCatalog, "top.worker", "", 0);
            WaveformSignalSearchPage sparse = WaveformSignalSearch.Find(
                largeCatalog, "top.worker", "code:code99999", 0);
            check(broad.Signals.Count == WaveformSignalSearch.PageSize && broad.HasNext &&
                sparse.Signals.Count == 1 &&
                sparse.Signals[0].HierarchicalName == "top.worker.s99999",
                "S06 100k-worker bounded search and sparse exact-code lookup");

            IReadOnlyList<WaveformRulerMark> compactRuler =
                WaveformRulerProjection.Build(new(0, ulong.MaxValue), 220, null);
            IReadOnlyList<WaveformRulerMark> wideRuler =
                WaveformRulerProjection.Build(new(0, 90), 580, pinned.Index.Timescale);
            IReadOnlyList<WaveformRulerMark> oneTickRuler =
                WaveformRulerProjection.Build(new(ulong.MaxValue - 1, ulong.MaxValue),
                    400, null);
            IReadOnlyList<WaveformRulerMark> zeroRuler =
                WaveformRulerProjection.Build(new(0, 0), 220, null);
            check(compactRuler.Count == 2 &&
                compactRuler[1].Tick == ulong.MaxValue &&
                compactRuler[1].Label == ulong.MaxValue + " ticks" &&
                compactRuler.All(mark => mark.LabelLeft >= 0 &&
                    mark.LabelLeft + mark.VisibleLabel.Length * 6.5 <= 220 + 0.1) &&
                compactRuler[1].VisibleLabel.Length < compactRuler[1].Label.Length,
                "S06 compact ruler retains exact UIA ticks and bounded visible labels");
            check(wideRuler.Count >= 3 && wideRuler[^1].Tick == 90 &&
                wideRuler[^1].Label.EndsWith(" ns", StringComparison.Ordinal) &&
                oneTickRuler.Count == 2 &&
                oneTickRuler[^1].Tick == ulong.MaxValue && zeroRuler.Count == 1,
                "S06 adaptive ruler timescale, uint64 and duplicate-tick suppression");

            check(Reject(() => WaveformSignalSearch.Find(
                largeCatalog with { Signals = [.. largeSignals, largeSignals[0]] },
                "", "", 0)), "S06 >100k signal catalog explicitly refused");

            bool rejectedDuplicate = false;
            try
            {
                _ = await PinnedVcdSummary.ReadViewportAsync(pinned,
                    ["top.a", "top.a"], 0, 20);
            }
            catch (InvalidDataException) { rejectedDuplicate = true; }
            check(rejectedDuplicate, "S06 exact duplicate row identities refused");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            bool stopped = false;
            try
            {
                _ = await PinnedVcdSummary.ReadViewportAsync(pinned,
                    ["top.a", "top.alias"], 0, 20, cancelled.Token);
            }
            catch (OperationCanceledException) { stopped = true; }
            check(stopped, "S06 cancelled grouped query never commits");
            bool badIdentityRefused = false;
            try { _ = await PinnedVcdSummary.ReadCursorAsync(pinned, "TOP.A", 20); }
            catch (InvalidDataException) { badIdentityRefused = true; }
            check(badIdentityRefused, "S06 cursor never resolves signal by case or approximate name");

            bool wrongDigest = false;
            try
            {
                _ = await PinnedVcdSummary.CaptureAsync(path, new string('0', 64));
            }
            catch (InvalidDataException) { wrongDigest = true; }
            check(wrongDigest, "S06 wrong SHA-256 VCD refused");
            await File.AppendAllTextAsync(path, "#211\n0!\n");
            bool changed = false;
            try
            {
                _ = await PinnedVcdSummary.ReadViewportAsync(pinned,
                    ["top.a", "top.alias"], 0, 20);
            }
            catch (InvalidDataException) { changed = true; }
            check(changed, "S06 stale indexed bytes refuse atomic multirow batch");
            bool stalePointRefused = false;
            try { _ = await query.ReadAsync(CancellationToken.None); }
            catch (InvalidDataException) { stalePointRefused = true; }
            check(stalePointRefused, "S06 indexed clock point refuses mutated SHA-pinned bytes");

            bool staleCursorRefused = false;
            try { _ = await PinnedVcdSummary.ReadCursorAsync(pinned, "top.a", 20); }
            catch (InvalidDataException) { staleCursorRefused = true; }
            check(staleCursorRefused, "S06 exact cursor also refuses stale SHA after mutation");
            bool staleEdgeRefused = false;
            try { _ = await PinnedVcdSummary.ReadAdjacentAsync(pinned, "top.a", 50, true); }
            catch (InvalidDataException) { staleEdgeRefused = true; }
            check(staleEdgeRefused, "S06 adjacent edge also refuses mutated pinned VCD bytes");
            string hugePath = Path.GetFullPath(Path.Combine(directory, "max-tick.vcd"));
            await File.WriteAllTextAsync(hugePath,
                header + "#18446744073709551615\n1!\n", Encoding.ASCII);
            PinnedVcdIndex maxPinned = await PinnedVcdSummary.CaptureSelectedAsync(hugePath);
            VcdIndexedCarryIn atMax = await PinnedVcdSummary.ReadCursorAsync(
                maxPinned, "top.a", ulong.MaxValue);
            VcdIndexedCarryIn beforeMax = await PinnedVcdSummary.ReadCursorAsync(
                maxPinned, "top.a", ulong.MaxValue - 1);
            check(maxPinned.Index.LastTimestamp == ulong.MaxValue &&
                atMax.Complete && atMax.Transition?.Timestamp == ulong.MaxValue &&
                atMax.Transition.Value == "1" &&
                beforeMax.Complete && beforeMax.Transition is null,
                "S06 exact cursor handles uint64 max without +1 overflow");
            VcdIndexedAdjacent intoMax = await PinnedVcdSummary.ReadAdjacentAsync(
                maxPinned, "top.a", ulong.MaxValue - 1, true);
            VcdIndexedAdjacent afterMax = await PinnedVcdSummary.ReadAdjacentAsync(
                maxPinned, "top.a", ulong.MaxValue, true);
            VcdIndexedAdjacent beforeMaxEdge = await PinnedVcdSummary.ReadAdjacentAsync(
                maxPinned, "top.a", ulong.MaxValue, false);
            check(intoMax.Complete && intoMax.Transition?.Timestamp == ulong.MaxValue &&
                afterMax.Complete && afterMax.Transition is null &&
                beforeMaxEdge.Complete && beforeMaxEdge.Transition is null,
                "S06 prev/next handles uint64 max without overflow or phantom edge");

            // 1050 real, on-disk test events cross the per-code sparse
            // checkpoint stride of 512. A quiet independent bus must not be
            // skipped by busy global checkpoints for the scalar code.
            var checkpointPath = Path.GetFullPath(
                Path.Combine(directory, "checkpoint-neighbors.vcd"));
            var checkpointBody = new StringBuilder();
            for (int i = 1; i <= 1050; i++)
            {
                checkpointBody.Append('#').Append(i).Append('\n')
                    .Append(i % 2 == 0 ? "0!\n" : "1!\n");
                if (i == 250) checkpointBody.Append("b0011 #\n");
                if (i == 900) checkpointBody.Append("b11XZ #\n");
            }
            await File.WriteAllTextAsync(checkpointPath, header + checkpointBody,
                Encoding.ASCII);
            PinnedVcdIndex checkpointPinned =
                await PinnedVcdSummary.CaptureSelectedAsync(checkpointPath);
            VcdIndexedAdjacent atMarkerNext = await PinnedVcdSummary.ReadAdjacentAsync(
                checkpointPinned, "top.a", 512, true);
            VcdIndexedAdjacent atMarkerPrev = await PinnedVcdSummary.ReadAdjacentAsync(
                checkpointPinned, "top.a", 513, false);
            VcdIndexedAdjacent awayNext = await PinnedVcdSummary.ReadAdjacentAsync(
                checkpointPinned, "top.a", 800, true);
            VcdIndexedAdjacent awayPrev = await PinnedVcdSummary.ReadAdjacentAsync(
                checkpointPinned, "top.a", 800, false);
            VcdIndexedAdjacent quietBefore = await PinnedVcdSummary.ReadAdjacentAsync(
                checkpointPinned, "top.bus", 899, false);
            VcdIndexedAdjacent quietAfter = await PinnedVcdSummary.ReadAdjacentAsync(
                checkpointPinned, "top.bus", 251, true);
            check(atMarkerNext.Complete && atMarkerNext.Transition?.Timestamp == 513 &&
                atMarkerPrev.Complete && atMarkerPrev.Transition?.Timestamp == 512 &&
                awayNext.Complete && awayNext.Transition?.Timestamp == 801 &&
                awayPrev.Complete && awayPrev.Transition?.Timestamp == 799 &&
                checkpointPinned.Index.CheckpointCount >= 4,
                "S06 512-event code markers preserve exact neighbor ordering");
            check(quietBefore.Complete && quietBefore.Transition?.Timestamp == 250 &&
                quietAfter.Complete && quietAfter.Transition?.Timestamp == 900 &&
                quietAfter.Transition.Value == "11XZ",
                "S06 quiet code is never skipped by busy global checkpoints");

            var noScale = Path.GetFullPath(Path.Combine(directory, "without-timescale.vcd"));
            await File.WriteAllTextAsync(noScale,
                header.Replace("$timescale 1 ns $end\n", "", StringComparison.Ordinal) + samples,
                Encoding.ASCII);
            var raw = await PinnedVcdSummary.CaptureSelectedAsync(noScale);
            check(raw.Index.Timescale is null &&
                WaveformIndexedViewport.FormatTick(25, raw.Index.Timescale) == "25 ticks",
                "S06 no timescale never manufactures nanoseconds");
            var hierarchy = CircuitWeave.Studio.UIv2.Graph.WaveformSignalHierarchy.Build(
                pinned.Index.Catalog);
            check(hierarchy.Children("").Contains("top") &&
                hierarchy.UniqueSignals.ContainsKey("top.alias") &&
                hierarchy.AliasNotice("!").Contains("top.alias", StringComparison.Ordinal),
                "S06 legacy pure signal scopes and declared aliases reused");
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { /* Test cleanup cannot alter read-only publication. */ }
        }
    }
}
