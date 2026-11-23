namespace CircuitWeave.Studio.UIv2.Comparison;

internal static class ComparisonLayoutProjection
{
    internal const double CompactWidthDip = 760;

    internal static bool IsCompact(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip;
}
