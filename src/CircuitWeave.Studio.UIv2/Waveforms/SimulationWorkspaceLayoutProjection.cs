namespace CircuitWeave.Studio.UIv2.Waveforms;

internal static class SimulationWorkspaceLayoutProjection
{
    internal const double CompactWidthDip = 760;

    internal static bool IsCompact(double widthDip) => ResolveCompact(widthDip, false);

    // Ignore transient unmeasured/invalid sizes. Only a valid measurement can
    // select a different pane layout; the DIP boundary is exact, not rounded.
    internal static bool ResolveCompact(double widthDip, bool currentCompact) =>
        double.IsFinite(widthDip) && widthDip > 0
            ? widthDip < CompactWidthDip
            : currentCompact;

    // A successful explicit reveal switches to the waveform in a single-pane
    // layout. Failed requests, removals and wide-layout navigation retain the browser.
    internal static bool ResolveBrowserAfterReveal(bool compact, bool browserVisible, bool revealSucceeded) =>
        browserVisible && (!compact || !revealSucceeded);
}

// Render-local query identity, not an artifact/producer identity. Reuse only
// across unchanged renders; a return to a previous selection gets a new token.
internal sealed class SimulationExactPageScope
{
    private readonly object _session;
    private readonly long _revision;
    private readonly object _index;
    private readonly string _signal;
    private readonly WaveformTickWindow _window;

    private SimulationExactPageScope(object session, long revision, object index,
        string signal, WaveformTickWindow window)
    {
        _session = session;
        _revision = revision;
        _index = index;
        _signal = signal;
        _window = window;
    }

    internal static SimulationExactPageScope? Resolve(SimulationExactPageScope? previous,
        object? session, long revision, object? index, string? signal,
        WaveformTickWindow window, bool stale)
    {
        if (stale || session is null || index is null || signal is null)
            return null;
        return previous is not null && ReferenceEquals(previous._session, session) &&
            previous._revision == revision && ReferenceEquals(previous._index, index) &&
            string.Equals(previous._signal, signal, StringComparison.Ordinal) && previous._window == window
            ? previous : new SimulationExactPageScope(session, revision, index, signal, window);
    }

    internal static bool CanPublish(SimulationExactPageScope? captured,
        SimulationExactPageScope? current, bool canceled, bool stale) =>
        captured is not null && ReferenceEquals(captured, current) && !canceled && !stale;
}
