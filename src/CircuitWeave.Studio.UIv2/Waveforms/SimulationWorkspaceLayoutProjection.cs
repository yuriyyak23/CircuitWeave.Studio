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
internal sealed class SimulationQueryScope
{
    private readonly object _session;
    private readonly long _revision;
    private readonly object _index;
    private readonly string _signal;
    private readonly WaveformTickWindow? _window;
    private readonly ulong? _tick;

    private SimulationQueryScope(object session, long revision, object index,
        string signal, WaveformTickWindow? window, ulong? tick)
    {
        _session = session;
        _revision = revision;
        _index = index;
        _signal = signal;
        _window = window;
        _tick = tick;
    }

    internal static SimulationQueryScope? Resolve(SimulationQueryScope? previous,
        object? session, long revision, object? index, string? signal,
        WaveformTickWindow window, bool stale) =>
        ResolveCore(previous, session, revision, index, signal, window, null, stale);

    internal static SimulationQueryScope? ResolveCursor(SimulationQueryScope? previous,
        object? session, long revision, object? index, string? signal, ulong tick, bool stale) =>
        ResolveCore(previous, session, revision, index, signal, null, tick, stale);

    private static SimulationQueryScope? ResolveCore(SimulationQueryScope? previous,
        object? session, long revision, object? index, string? signal,
        WaveformTickWindow? window, ulong? tick, bool stale)
    {
        if (stale || session is null || index is null || signal is null)
            return null;
        return previous is not null && ReferenceEquals(previous._session, session) &&
            previous._revision == revision && ReferenceEquals(previous._index, index) &&
            string.Equals(previous._signal, signal, StringComparison.Ordinal) &&
            previous._window == window && previous._tick == tick
            ? previous : new SimulationQueryScope(session, revision, index, signal, window, tick);
    }

    internal static bool CanPublish(SimulationQueryScope? captured,
        SimulationQueryScope? current, bool canceled, bool stale) =>
        captured is not null && ReferenceEquals(captured, current) && !canceled && !stale;

    internal static bool CanStartCursor(SimulationQueryScope? captured, SimulationQueryScope? current,
        object? probeOwner, object? edgeOwner, object? indexOwner, bool stale) =>
        CanPublish(captured, current, false, stale) &&
        probeOwner is null && edgeOwner is null && indexOwner is null;

    internal static bool CanCompleteCursor(SimulationQueryScope? captured, SimulationQueryScope? current,
        object? capturedOwner, object? activeOwner, bool canceled, bool stale) =>
        capturedOwner is not null && ReferenceEquals(capturedOwner, activeOwner) &&
        CanPublish(captured, current, canceled, stale);
}

// Local UI handoff scope only. The existing GTKWave host remains the sole
// preview/launch authority. Reference changes invalidate even equal-looking pins.
internal sealed class GtkWaveUiScope(object session, long revision, object artifact, object profile, string profileIdentity)
{
    internal static GtkWaveUiScope? Resolve(GtkWaveUiScope? previous, object? session, long revision,
        object? artifact, object? profile, string? profileIdentity, bool eligible)
    {
        if (!eligible || session is null || artifact is null || profile is null || profileIdentity is null)
            return null;
        return previous is not null && previous.Matches(session, revision, artifact, profile, profileIdentity)
            ? previous : new(session, revision, artifact, profile, profileIdentity);
    }
    private bool Matches(object s, long r, object a, object p, string id) =>
        ReferenceEquals(session, s) && revision == r && ReferenceEquals(artifact, a) &&
        ReferenceEquals(profile, p) && profileIdentity == id;
    internal static bool CanStart(GtkWaveUiScope? captured, GtkWaveUiScope? current, object? owner) =>
        captured is not null && ReferenceEquals(captured, current) && owner is null;
    internal static bool CanComplete(GtkWaveUiScope? captured, GtkWaveUiScope? current,
        object? owner, object? activeOwner) => captured is not null &&
        ReferenceEquals(captured, current) && owner is not null && ReferenceEquals(owner, activeOwner);
}
