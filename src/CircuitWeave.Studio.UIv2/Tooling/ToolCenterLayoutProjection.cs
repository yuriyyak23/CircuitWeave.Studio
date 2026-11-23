namespace CircuitWeave.Studio.UIv2.Tooling;

internal enum ToolCenterLayoutMode { Wide, Compact }

internal static class ToolCenterLayoutProjection
{
    internal const double CompactWidthDip = 760;

    internal static ToolCenterLayoutMode ForWidth(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip
            ? ToolCenterLayoutMode.Compact
            : ToolCenterLayoutMode.Wide;
}
