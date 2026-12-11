using CircuitWeave.Studio.UIv2.Waveforms;

internal static class SimulationWorkspaceLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Simulation layout smoke: " + name);
        }

        Check(SimulationWorkspaceLayoutProjection.IsCompact(420) &&
            SimulationWorkspaceLayoutProjection.IsCompact(759.9),
            "compact viewport gives the signal tree or waveform the full workspace");
        Check(!SimulationWorkspaceLayoutProjection.IsCompact(760) &&
            !SimulationWorkspaceLayoutProjection.IsCompact(1200),
            "wide viewport keeps the side-by-side signal tree and waveform");
        Check(!SimulationWorkspaceLayoutProjection.IsCompact(double.NaN) &&
            !SimulationWorkspaceLayoutProjection.IsCompact(double.PositiveInfinity),
            "invalid width preserves stable wide layout");
        Check(SimulationWorkspaceLayoutProjection.ResolveCompact(759.9, false) &&
            !SimulationWorkspaceLayoutProjection.ResolveCompact(760.0, true),
            "sub-DIP crossing selects the correct pane layout in both directions");
        Check(SimulationWorkspaceLayoutProjection.ResolveCompact(759.99, false) &&
            !SimulationWorkspaceLayoutProjection.ResolveCompact(760.01, true),
            "fractional DPI resize cannot suppress a crossing smaller than one DIP");
        foreach (double invalid in new[] { 0d, -1d, double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check(SimulationWorkspaceLayoutProjection.ResolveCompact(invalid, true) &&
                !SimulationWorkspaceLayoutProjection.ResolveCompact(invalid, false),
                "invalid or unmeasured width preserves the active layout");
        }
        Check(!SimulationWorkspaceLayoutProjection.IsCompact(0) &&
            !SimulationWorkspaceLayoutProjection.IsCompact(-1),
            "invalid initial width retains the wide default");
        Check(SimulationWorkspaceLayoutProjection.ResolveCompact(420, true) &&
            !SimulationWorkspaceLayoutProjection.ResolveCompact(1200, false),
            "valid measurements within the same layout preserve it");
        Check(!SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(true, true, true),
            "successful compact reveal shows the waveform instead of hiding the selected row");
        Check(SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(false, true, true),
            "wide reveal retains the visible signal browser");
        Check(SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(true, true, false),
            "compact removal or refused reveal retains the signal browser");
        Check(SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(false, true, false),
            "wide removal or refused reveal retains the signal browser");
        foreach (bool compact in new[] { false, true })
        {
            Check(!SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(compact, false, true) &&
                !SimulationWorkspaceLayoutProjection.ResolveBrowserAfterReveal(compact, false, false),
                "reveal or removal never reopens a hidden signal browser");
        }
        object session = new();
        object index = new();
        WaveformTickWindow window = new(0, 100);
        SimulationQueryScope? original = SimulationQueryScope.Resolve(null,
            session, 1, index, "top.a", window, false);
        SimulationQueryScope? unchanged = SimulationQueryScope.Resolve(original,
            session, 1, index, "top.a", window, false);
        Check(original is not null && ReferenceEquals(original, unchanged) &&
            SimulationQueryScope.CanPublish(original, unchanged, false, false),
            "unchanged exact page scope retains the live query token");
        SimulationQueryScope? otherSignal = SimulationQueryScope.Resolve(original,
            session, 1, index, "top.b", window, false);
        Check(otherSignal is not null && !SimulationQueryScope.CanPublish(original, otherSignal, false, false),
            "signal change refuses previous exact page and diagnostics");
        SimulationQueryScope? back = SimulationQueryScope.Resolve(otherSignal,
            session, 1, index, "top.a", window, false);
        Check(back is not null && !SimulationQueryScope.CanPublish(original, back, false, false),
            "A-B-A selection does not resurrect the first query");
        foreach (SimulationQueryScope? changed in new[]
        {
            SimulationQueryScope.Resolve(original, new object(), 1, index, "top.a", window, false),
            SimulationQueryScope.Resolve(original, session, 2, index, "top.a", window, false),
            SimulationQueryScope.Resolve(original, session, 1, new object(), "top.a", window, false),
            SimulationQueryScope.Resolve(original, session, 1, index, "top.A", window, false),
            SimulationQueryScope.Resolve(original, session, 1, index, "top.a", new(1, 100), false),
            SimulationQueryScope.Resolve(original, session, 1, index, "top.a", new(0, 101), false)
        })
        {
            Check(changed is not null && !SimulationQueryScope.CanPublish(original, changed, false, false),
                "session/revision/index/exact case/window changes reject the old completion");
        }
        foreach (SimulationQueryScope? absent in new[]
        {
            SimulationQueryScope.Resolve(original, null, 1, index, "top.a", window, false),
            SimulationQueryScope.Resolve(original, session, 1, null, "top.a", window, false),
            SimulationQueryScope.Resolve(original, session, 1, index, null, window, false),
            SimulationQueryScope.Resolve(original, session, 1, index, "top.a", window, true)
        })
        {
            Check(absent is null && !SimulationQueryScope.CanPublish(original, absent, false, false),
                "missing or stale scope refuses exact page publication");
        }
        Check(!SimulationQueryScope.CanPublish(original, unchanged, true, false) &&
            !SimulationQueryScope.CanPublish(original, unchanged, false, true) &&
            !SimulationQueryScope.CanPublish(null, null, false, false),
            "canceled, stale and absent queries cannot publish even on equal scope");
        SimulationQueryScope? cursorA = SimulationQueryScope.ResolveCursor(null,
            session, 1, index, "top.a", 10, false);
        SimulationQueryScope? cursorSame = SimulationQueryScope.ResolveCursor(cursorA,
            session, 1, index, "top.a", 10, false);
        object owner = new();
        Check(cursorA is not null && ReferenceEquals(cursorA, cursorSame) &&
            SimulationQueryScope.CanCompleteCursor(cursorA, cursorSame, owner, owner, false, false),
            "unchanged cursor scope and live owner can complete");
        SimulationQueryScope? cursorB = SimulationQueryScope.ResolveCursor(cursorA,
            session, 1, index, "top.a", 11, false);
        SimulationQueryScope? cursorBack = SimulationQueryScope.ResolveCursor(cursorB,
            session, 1, index, "top.a", 10, false);
        Check(cursorB is not null && cursorBack is not null &&
            !SimulationQueryScope.CanCompleteCursor(cursorA, cursorB, owner, owner, false, false) &&
            !SimulationQueryScope.CanCompleteCursor(cursorA, cursorBack, owner, owner, false, false),
            "cursor tick ABA cannot publish an earlier probe or edge result");
        foreach (SimulationQueryScope? changed in new[]
        {
            SimulationQueryScope.ResolveCursor(cursorA, new object(), 1, index, "top.a", 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 2, index, "top.a", 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 1, new object(), "top.a", 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 1, index, "top.b", 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 1, index, "top.A", 10, false),
            SimulationQueryScope.Resolve(cursorA, session, 1, index, "top.a", new(10, 10), false)
        })
        {
            Check(changed is not null &&
                !SimulationQueryScope.CanCompleteCursor(cursorA, changed, owner, owner, false, false),
                "session/revision/index/signal/query kind replacement refuses old cursor completion");
        }
        foreach (SimulationQueryScope? absent in new[]
        {
            SimulationQueryScope.ResolveCursor(cursorA, null, 1, index, "top.a", 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 1, null, "top.a", 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 1, index, null, 10, false),
            SimulationQueryScope.ResolveCursor(cursorA, session, 1, index, "top.a", 10, true)
        })
        {
            Check(absent is null &&
                !SimulationQueryScope.CanCompleteCursor(cursorA, absent, owner, owner, false, false),
                "missing or stale cursor context cannot complete");
        }
        Check(!SimulationQueryScope.CanCompleteCursor(cursorA, cursorSame, owner, new object(), false, false) &&
            !SimulationQueryScope.CanCompleteCursor(cursorA, cursorSame, owner, null, false, false) &&
            !SimulationQueryScope.CanCompleteCursor(cursorA, cursorSame, null, null, false, false),
            "retired, replaced and absent owners cannot complete");
        Check(!SimulationQueryScope.CanCompleteCursor(cursorA, cursorSame, owner, owner, true, false) &&
            !SimulationQueryScope.CanCompleteCursor(cursorA, cursorSame, owner, owner, false, true),
            "canceled or stale cursor callbacks cannot complete");
        Check(SimulationQueryScope.CanStartCursor(cursorA, cursorSame, null, null, null, false),
            "idle current cursor scope admits a request");
        Check(!SimulationQueryScope.CanStartCursor(cursorA, cursorSame, owner, null, null, false),
            "probe owner blocks both cursor actions until retirement");
        Check(!SimulationQueryScope.CanStartCursor(cursorA, cursorSame, null, owner, null, false),
            "edge owner blocks both cursor actions until retirement");
        Check(!SimulationQueryScope.CanStartCursor(cursorA, cursorSame, null, null, owner, false),
            "index owner blocks cursor admission");
        Check(!SimulationQueryScope.CanStartCursor(cursorA, cursorB, null, null, null, false) &&
            !SimulationQueryScope.CanStartCursor(cursorA, cursorSame, null, null, null, true) &&
            !SimulationQueryScope.CanStartCursor(null, null, null, null, null, false),
            "superseded, stale or absent cursor scope blocks admission");
        object artifact = new();
        object profile = new();
        var gtk = GtkWaveUiScope.Resolve(null, session, 1, artifact, profile, "pin", true);
        Check(gtk is not null && ReferenceEquals(gtk,
            GtkWaveUiScope.Resolve(gtk, session, 1, artifact, profile, "pin", true)) &&
            GtkWaveUiScope.CanStart(gtk, gtk, null),
            "unchanged GTKWave scope admits one local action");
        Check(!GtkWaveUiScope.CanStart(gtk, gtk, owner) &&
            GtkWaveUiScope.CanComplete(gtk, gtk, owner, owner) &&
            !GtkWaveUiScope.CanComplete(gtk, gtk, owner, new object()),
            "pending GTKWave owner blocks another action; exact owner alone completes");
        var changedProfile = GtkWaveUiScope.Resolve(gtk, session, 1, artifact, new object(), "pin", true);
        var backProfile = GtkWaveUiScope.Resolve(changedProfile, session, 1, artifact, profile, "pin", true);
        Check(changedProfile is not null && backProfile is not null &&
            !GtkWaveUiScope.CanComplete(gtk, backProfile, owner, owner) &&
            !GtkWaveUiScope.CanStart(backProfile, backProfile, owner),
            "equal-looking profile replacement and ABA cannot revive or release GTKWave owner");
        Check(GtkWaveUiScope.Resolve(gtk, session, 1, artifact, profile, "pin", false) is null &&
            !GtkWaveUiScope.CanComplete(gtk, null, owner, owner),
            "stale or uninspected GTKWave scope cannot publish");
        Check(!ReferenceEquals(gtk, GtkWaveUiScope.Resolve(gtk, session, 2, artifact, profile, "pin", true)) &&
            !ReferenceEquals(gtk, GtkWaveUiScope.Resolve(gtk, session, 1, new object(), profile, "pin", true)) &&
            !ReferenceEquals(gtk, GtkWaveUiScope.Resolve(gtk, session, 1, artifact, profile, "new-pin", true)),
            "GTKWave revision, artifact and profile identity replacements invalidate local scope");
        return checks;
    }
}
