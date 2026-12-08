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
}
