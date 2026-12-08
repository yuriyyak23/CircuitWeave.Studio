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
        return checks;
    }
}
