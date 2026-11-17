using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// UI-local deterministic semantic checks. Invoked only on explicit user action; not
/// an alternative to a Windows Release build, UIA run or existing Workbench smoke.
/// </summary>
internal static class WaveformTimelineProjectionChecks
{
    public static string Run()
    {
        try
        {
            StudioSignalDescription one = new StudioSignalDescription("top.u.clk", "!", 1, "wire");
            StudioSignalDescription alias = new StudioSignalDescription("top.alias", "!", 1, "reg");
            StudioSignalDescription bus = new StudioSignalDescription("top.data", "#", 4, "wire");
            StudioSignalCatalog catalog = new StudioSignalCatalog("test", "fixture.vcd",
                new[] { one, alias, bus }, true);
            StudioVcdTransition[] samples = new StudioVcdTransition[]
            {
                new(0, one.HierarchicalName, "!", "0"),
                new(10, one.HierarchicalName, "!", "1"),
                new(20, one.HierarchicalName, "!", "X"),
                new(30, one.HierarchicalName, "!", "Z"),
                new(40, bus.HierarchicalName, "#", "1010"),
                new(50, one.HierarchicalName, "!", "0")
            };
            StudioVcdTimeline timeline = new StudioVcdTimeline("test", catalog, samples, 80);
            WaveformTimelineProjection p = WaveformTimelineProjection.Create(timeline);
            static void Check(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException(message);
            }

            Check(p.AtOrBefore("!", 19)?.Value == "1", "exact prior sample");
            Check(p.AtOrBefore("!", 5)?.Value == "0", "no inferred edges");
            Check(p.AtOrBefore("#", 39) is null, "unknown before first sample");
            Check(p.Adjacent("!", 20, true)?.Timestamp == 30, "next strictly greater");
            Check(p.Adjacent("!", 20, false)?.Timestamp == 10, "previous strictly lower");
            Check(p.Slice(one, 15, 45).Changes.Select(x => x.Value).SequenceEqual(new[] { "X", "Z" }),
                "X/Z transitions preserved");
            Check(p.Slice(alias, 15, 45).Changes.Count == 2, "alias same VCD code");
            Check(p.Slice(bus, 0, 30).ValueAtStart is null, "no invented bus value");
            Check(WaveformTimelineProjection.Logic("X", 1) == "X" &&
                WaveformTimelineProjection.Logic("Z", 1) == "Z", "unknown distinction");
            Check(WaveformTimelineProjection.Display("10XZ", 4, "hex").StartsWith("Unavailable", StringComparison.Ordinal),
                "no numeric reinterpretation of X/Z");
            Check(WaveformTimelineProjection.Display("1010", 4, "hex") == "0xA" &&
                WaveformTimelineProjection.Display("1010", 4, "dec") == "10", "exact bus decoding");
            VcdTimescale scale = new VcdTimescale(10, "ns", 10_000_000);
            Check(WaveformTimelineProjection.Delta(ulong.MaxValue, 0, scale) ==
                "184467440737095516150 ns (18446744073709551615 ticks)", "no overflow/rounding");
            Check(WaveformTimelineProjection.SelectSignals(catalog, "alias", null, 0).Count == 1,
                "name lookup");
            Check(WaveformTimelineProjection.SelectSignals(catalog, "#", null, 0).Count == 1,
                "exact VCD code lookup");
            Check(WaveformTimelineProjection.X(15, 0, 30) == WaveformTimelineProjection.Width / 2,
                "shared coordinate projection");
            Check(WaveformTimelineProjection.TryParseTimestamp("20 ns", scale, 100, out ulong unitTick, out _) &&
                unitTick == 2, "physical time 20 ns = two 10 ns ticks");
            Check(!WaveformTimelineProjection.TryParseTimestamp("25 ns", scale, 100, out _, out _),
                "fractional ticks must fail closed");
            Check(WaveformTimelineProjection.TryParseTimestamp("0.3 ns",
                new VcdTimescale(100, "ps", 100_000), 100, out ulong fineTick, out _) &&
                fineTick == 3, "fractional physical values accepted only on exact tick boundaries");
            Check(!WaveformTimelineProjection.TryParseTimestamp("20 ns", null, 100, out _, out _),
                "unindexed timescale prevents physical unit conversion");
            Check(!WaveformTimelineProjection.TryParseTimestamp("500", scale, 100, out _, out _),
                "timestamp beyond admitted boundary refused");
            Check(WaveformTimelineProjection.Logic("10XZ", 4) == "X/Z",
                "mixed X and Z are distinct from pure unknown states");
            Check(p.Slice(one, 0, 0).Changes.Count == 1 && p.Slice(one, 0, 0).Spans.Count == 0,
                "zero duration does not introduce an invented time tick");
            WaveformSignalHierarchy tree = WaveformSignalHierarchy.Build(catalog);
            Check(tree.Children(null).SequenceEqual(new[] { "top" }), "scope root from published paths");
            Check(tree.Children("top").SequenceEqual(new[] { "top.u" }), "hierarchical child scope");
            Check(WaveformSignalHierarchy.Parent("top.u") == "top", "parent scope navigation");
            Check(tree.AliasNotice("!").Contains("top.alias", StringComparison.Ordinal),
                "shared VCD code alias displayed");
            WaveformSignalHierarchy ambiguous = WaveformSignalHierarchy.Build(new StudioSignalCatalog("test", "same.vcd",
                new[] { one, one }, true));
            Check(!ambiguous.UniqueSignals.ContainsKey(one.HierarchicalName),
                "duplicate flattened signal names fail closed");
            StudioVcdTransition[] denseSamples = Enumerable.Range(0, 100_000)
                .Select(i => new StudioVcdTransition((ulong)i, one.HierarchicalName, "!", (i & 1) == 0 ? "0" : "1"))
                .ToArray();
            WaveformTimelineProjection dense = WaveformTimelineProjection.Create(
                new StudioVcdTimeline("test", catalog, denseSamples, 100_000));
            WaveformVisibleRow row = dense.Slice(one, 0, 100_000);
            Check(row.Dense && row.Spans.Count == 0 && row.Changes.Count == 0,
                "100k events must not produce XAML lines");
            StudioVcdTransition[] simultaneous = Enumerable.Range(0, 100_000)
                .Select(i => new StudioVcdTransition(5, one.HierarchicalName, "!", (i & 1) == 0 ? "0" : "1"))
                .ToArray();
            WaveformTimelineProjection sameTick = WaveformTimelineProjection.Create(
                new StudioVcdTimeline("test", catalog, simultaneous, 5));
            Check(sameTick.AtOrBefore("!", 5)?.Value == "1" &&
                sameTick.Adjacent("!", 5, true) is null &&
                sameTick.Slice(one, 5, 5).Dense,
                "100k simultaneous events do not create XAML elements or a slow linear search");
            Check(WaveformTimelineProjection.Svg(new[] { p.Slice(one, 0, 30) }, 0, 30, scale,
                    "UI only; no proof").Contains("UI only; no proof", StringComparison.Ordinal),
                "SVG source notice");
            return "PASS · 30 checks (synthetic UI semantics; NOT independent evidence)";
        }
        catch (Exception ex)
        {
            return "FAIL · " + ex.GetType().Name + ": " + ex.Message;
        }
    }
}
