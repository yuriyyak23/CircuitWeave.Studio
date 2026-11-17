using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.UIv2.Integrations;
using CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>TEST-ONLY synthetic observations; these tests cannot qualify hardware proof.</summary>
internal static class WaveformSmoke
{
    internal static void Run(Action<bool, string> check)
    {
        static bool Reject(Action action)
        {
            try { action(); return false; }
            catch (InvalidDataException) { return true; }
        }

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

        const ulong max = ulong.MaxValue;
        var huge = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [new(max - 1, a.HierarchicalName, "!", "1"),
             new(max, a.HierarchicalName, "!", "0")], max));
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
              Reject(() => truncated.Slice(a, new WaveformTickWindow(0, 10_000))),
            "S06 truncated preview tail does not become observed");
        var empty = WaveformPreviewIndex.Create(new StudioVcdTimeline("test-only/v1", catalog,
            [], 0, Truncated: true));
        check(empty.PreviewEnd == 0 && empty.AtOrBefore("!", 0) is null,
            "S06 empty VCD does not manufacture value");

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
    }
}
