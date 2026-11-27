using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>One exact tick label positioned within the current native plot width.</summary>
public sealed record WaveformRulerMark(
    ulong Tick, double X, double LabelLeft, string Label, string VisibleLabel);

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
        List<WaveformRulerMark> marks = new List<WaveformRulerMark>(divisions + 1);
        ulong? previousTick = null;
        for (int i = 0; i <= divisions; i++)
        {
            ulong tick = window.Start + (ulong)((decimal)window.Span * i / divisions);
            if (previousTick == tick) continue;
            previousTick = tick;
            string label = WaveformIndexedViewport.FormatTick(tick, acceptedTimescale);
            double x = WaveformPreviewIndex.X(tick, window, (int)width);
            // Labels shrink for narrow native panels, while the full exact
            // timestamp remains exposed through the UIA automation name.
            int maxChars = Math.Max(6, (int)(width / (divisions + 1) / 6.5 - 2));
            string visible = label.Length <= maxChars ? label :
                label[..(maxChars - 1)] + "…";
            double labelWidth = Math.Min(width, Math.Max(32, visible.Length * 6.5));
            double left = Math.Clamp(x - labelWidth / 2, 0, width - labelWidth);
            marks.Add(new WaveformRulerMark(tick, x, left, label, visible));
        }
        return marks;
    }
}
