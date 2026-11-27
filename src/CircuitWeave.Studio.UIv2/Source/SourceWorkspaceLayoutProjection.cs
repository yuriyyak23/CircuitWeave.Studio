namespace CircuitWeave.Studio.UIv2.Source;

internal static class SourceWorkspaceLayoutProjection
{
    internal const double CompactWidthDip = 760;
    internal const double DefaultOutlineWidthDip = 258;
    internal const double MinOutlineWidthDip = 200;
    internal const double MaxOutlineWidthDip = 600;
    internal const double SplitterWidthDip = 8;
    internal const double MinEditorWidthDip = 320;

    internal static bool IsCompact(double widthDip) =>
        double.IsFinite(widthDip) && widthDip < CompactWidthDip;

    // The compact layout hides the divider. A temporary narrow viewport must not
    // overwrite the user's preferred width, which can be restored when it grows.
    internal static double OutlineMaximumWidthDip(double viewportWidthDip) =>
        double.IsFinite(viewportWidthDip)
            ? Math.Clamp(viewportWidthDip - SplitterWidthDip - MinEditorWidthDip,
                MinOutlineWidthDip, MaxOutlineWidthDip)
            : MaxOutlineWidthDip;

    internal static double ClampOutlineWidth(double desiredWidthDip, double viewportWidthDip)
    {
        double desired = double.IsFinite(desiredWidthDip) ? desiredWidthDip : DefaultOutlineWidthDip;
        return Math.Clamp(desired, MinOutlineWidthDip, OutlineMaximumWidthDip(viewportWidthDip));
    }
}
