using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>One exact tick label positioned within the current native plot width.</summary>
public sealed record WaveformRulerMark(ulong Tick, double X, double LabelLeft, string Label);

/// <summary>
/// Adaptive bounded ruler: no clipping at the right edge, no speculative units,
/// and no duplicate marks in one-tick or zero-duration ranges.
/// </summary>
public static class WaveformRulerProjection
{
    public static IReadOnlyList<WaveformRulerMark> Build(
        WaveformTickWindow window, double width, VcdTimescale? acceptedTimescale)
    {
        if (window.End < window.Start || !double.IsFinite(width) ||
            width is < 220 or > 1600)
            throw new ArgumentOutOfRangeException(nameof(width));

        int divisions = Math.Clamp((int)(width / 155), 1, 4);
        var marks = new List<WaveformRulerMark>(divisions + 1);
        ulong? previousTick = null;
        for (int i = 0; i <= divisions; i++)
        {
            ulong tick = window.Start + (ulong)((decimal)window.Span * i / divisions);
            if (previousTick == tick) continue;
            previousTick = tick;
            string label = WaveformIndexedViewport.FormatTick(tick, acceptedTimescale);
            double x = WaveformPreviewIndex.X(tick, window, (int)width);
            double labelWidth = Math.Min(width, Math.Max(32, Math.Min(140, label.Length * 6.5)));
            double left = Math.Clamp(x - labelWidth / 2, 0, width - labelWidth);
            marks.Add(new WaveformRulerMark(tick, x, left, label));
        }
        return marks;
    }
}
