using CircuitWeave.Studio.Traces;

namespace CircuitWeave.Studio.UIv2.Waveforms;

/// <summary>
/// Exact observed transitions, never a simulated/interpolated continuous signal.
/// The absence of an earlier observation means Unknown, not zero.
/// </summary>
public sealed record ObservedSignalRow(string Name, string Code,
    IReadOnlyList<StudioVcdTransition> Transitions, bool Truncated);

public static class ObservedTimelineModel
{
    public static IReadOnlyList<ObservedSignalRow> Create(
        StudioVcdTimeline timeline, int maxSignals = 8, int maxEventsPerSignal = 128)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        maxSignals = Math.Clamp(maxSignals, 1, 32);
        maxEventsPerSignal = Math.Clamp(maxEventsPerSignal, 1, 1024);
        return timeline.Catalog.Signals.Take(maxSignals)
            .Select(signal =>
            {
                StudioVcdTransition[] events = timeline.Transitions
                    .Where(t => t.VcdCode == signal.VcdCode)
                    .OrderBy(t => t.Timestamp).Take(maxEventsPerSignal + 1).ToArray();
                return new ObservedSignalRow(signal.HierarchicalName, signal.VcdCode,
                    events.Take(maxEventsPerSignal).ToArray(),
                    events.Length > maxEventsPerSignal || timeline.Truncated);
            }).ToArray();
    }
}

