namespace CircuitWeave.Studio.UIv2.Source;

internal static class SourceWorkspaceLayoutProjection
{
    internal const double CompactWidthDip = 760;

    internal static bool IsCompact(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip;
}
