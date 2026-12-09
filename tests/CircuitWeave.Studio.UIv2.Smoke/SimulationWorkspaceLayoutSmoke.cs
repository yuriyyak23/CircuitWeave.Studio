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
        SimulationExactPageScope? original = SimulationExactPageScope.Resolve(null,
            session, 1, index, "top.a", window, false);
        SimulationExactPageScope? unchanged = SimulationExactPageScope.Resolve(original,
            session, 1, index, "top.a", window, false);
        Check(original is not null && ReferenceEquals(original, unchanged) &&
            SimulationExactPageScope.CanPublish(original, unchanged, false, false),
            "unchanged exact page scope retains the live query token");
        SimulationExactPageScope? otherSignal = SimulationExactPageScope.Resolve(original,
            session, 1, index, "top.b", window, false);
        Check(otherSignal is not null && !SimulationExactPageScope.CanPublish(original, otherSignal, false, false),
            "signal change refuses previous exact page and diagnostics");
        SimulationExactPageScope? back = SimulationExactPageScope.Resolve(otherSignal,
            session, 1, index, "top.a", window, false);
        Check(back is not null && !SimulationExactPageScope.CanPublish(original, back, false, false),
            "A-B-A selection does not resurrect the first query");
        foreach (SimulationExactPageScope? changed in new[]
        {
            SimulationExactPageScope.Resolve(original, new object(), 1, index, "top.a", window, false),
            SimulationExactPageScope.Resolve(original, session, 2, index, "top.a", window, false),
            SimulationExactPageScope.Resolve(original, session, 1, new object(), "top.a", window, false),
            SimulationExactPageScope.Resolve(original, session, 1, index, "top.A", window, false),
            SimulationExactPageScope.Resolve(original, session, 1, index, "top.a", new(1, 100), false),
            SimulationExactPageScope.Resolve(original, session, 1, index, "top.a", new(0, 101), false)
        })
        {
            Check(changed is not null && !SimulationExactPageScope.CanPublish(original, changed, false, false),
                "session/revision/index/exact case/window changes reject the old completion");
        }
        foreach (SimulationExactPageScope? absent in new[]
        {
            SimulationExactPageScope.Resolve(original, null, 1, index, "top.a", window, false),
            SimulationExactPageScope.Resolve(original, session, 1, null, "top.a", window, false),
            SimulationExactPageScope.Resolve(original, session, 1, index, null, window, false),
            SimulationExactPageScope.Resolve(original, session, 1, index, "top.a", window, true)
        })
        {
            Check(absent is null && !SimulationExactPageScope.CanPublish(original, absent, false, false),
                "missing or stale scope refuses exact page publication");
        }
        Check(!SimulationExactPageScope.CanPublish(original, unchanged, true, false) &&
            !SimulationExactPageScope.CanPublish(original, unchanged, false, true) &&
            !SimulationExactPageScope.CanPublish(null, null, false, false),
            "canceled, stale and absent queries cannot publish even on equal scope");
        return checks;
    }
}
