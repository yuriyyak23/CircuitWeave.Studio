using CircuitWeave.Studio.Traces;
using CircuitWeave.Studio.Traces.VcdIndex;

namespace CircuitWeave.Studio.UIv2.Waveforms;

public enum WaveformCursorState { Observed, BeforeFirstObservation, Unresolved }

/// <summary>
/// An observed VCD value may persist between transitions, but only across a
/// proven-complete interval. No missing page or unknown carry-in may be bridged.
/// </summary>
public sealed record WaveformCursorReading(
    WaveformCursorState State, string? Bits, ulong? ObservedAt)
{
    public static WaveformCursorReading Unresolved { get; } =
        new(WaveformCursorState.Unresolved, null, null);
    public static WaveformCursorReading BeforeFirst { get; } =
        new(WaveformCursorState.BeforeFirstObservation, null, null);
}

public static class WaveformCursorResolution
{
    public static WaveformCursorReading FromProbe(VcdIndexedCarryIn probe, ulong tick)
    {
        ArgumentNullException.ThrowIfNull(probe);
        if (!probe.Complete) return WaveformCursorReading.Unresolved;
        if (probe.Transition is not { } sample) return WaveformCursorReading.BeforeFirst;
        if (sample.Timestamp > tick)
            throw new InvalidDataException("VCD cursor probe returns a future observation.");
        return new(WaveformCursorState.Observed, sample.Value, sample.Timestamp);
    }

    public static WaveformCursorReading FromIndexed(WaveformIndexedRow? row, ulong tick)
    {
        if (row is null || tick < row.Window.Start || tick > row.Window.End)
            return WaveformCursorReading.Unresolved;
        if (!row.PageComplete &&
            (row.ObservedPage.Count == 0 || tick >= row.ObservedPage[^1].Timestamp))
            return WaveformCursorReading.Unresolved;

        StudioVcdTransition? sample = row.CarryIn.Complete ? row.CarryIn.Transition : null;
        foreach (StudioVcdTransition next in row.ObservedPage)
        {
            if (next.Timestamp > tick) break;
            sample = next;
        }
        if (sample is null)
            return row.CarryIn.Complete
                ? WaveformCursorReading.BeforeFirst : WaveformCursorReading.Unresolved;
        return new(WaveformCursorState.Observed, sample.Value, sample.Timestamp);
    }

    public static WaveformCursorReading FromPreview(WaveformPreviewIndex index,
        string exactCode, ulong tick)
    {
        ArgumentNullException.ThrowIfNull(index);
        if (!index.CoversCompleteTick(tick) || !index.HasDeclaredCode(exactCode))
            return WaveformCursorReading.Unresolved;
        StudioVcdTransition? sample = index.AtOrBefore(exactCode, tick);
        return sample is null ? WaveformCursorReading.BeforeFirst :
            new(WaveformCursorState.Observed, sample.Value, sample.Timestamp);
    }
}
