namespace CircuitWeave.Studio.UIv2.Tooling;

/// <summary>Enables only the fixed identity probe for a current, configured nextpnr pin.</summary>
internal static class NextpnrVersionActionPolicy
{
    public static bool CanRun(ToolProfileSnapshot? snapshot, bool busy, bool actionAvailable)
    {
        if (busy || !actionAvailable || snapshot?.Readiness != ToolReadiness.Configured ||
            snapshot.CurrentSettings?.Profile?.NextpnrIce40Runtime is null)
            return false;

        ToolProfileRow? pin = snapshot.Pins.FirstOrDefault(row =>
            string.Equals(row.Id, "nextpnr-ice40", StringComparison.OrdinalIgnoreCase));
        return pin?.Readiness is ToolReadiness.Configured or ToolReadiness.Inspected;
    }
}
