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
        return checks;
    }
}
