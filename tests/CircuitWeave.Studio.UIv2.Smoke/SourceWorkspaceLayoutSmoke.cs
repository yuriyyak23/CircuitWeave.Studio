using CircuitWeave.Studio.UIv2.Source;

internal static class SourceWorkspaceLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Sources layout smoke: " + name);
        }

        Check(SourceWorkspaceLayoutProjection.IsCompact(420) &&
            SourceWorkspaceLayoutProjection.IsCompact(759.9),
            "narrow Sources uses transient editor/outline selection");
        Check(!SourceWorkspaceLayoutProjection.IsCompact(760) &&
            !SourceWorkspaceLayoutProjection.IsCompact(1200),
            "wide Sources retains side-by-side outline and editor");
        Check(!SourceWorkspaceLayoutProjection.IsCompact(double.NaN) &&
            !SourceWorkspaceLayoutProjection.IsCompact(double.PositiveInfinity),
            "invalid width keeps stable wide layout");
        Check(SourceWorkspaceLayoutProjection.ClampOutlineWidth(300, 1200) == 300 &&
            SourceWorkspaceLayoutProjection.ClampOutlineWidth(100, 1200) == 200 &&
            SourceWorkspaceLayoutProjection.ClampOutlineWidth(900, 1200) == 600,
            "outline width follows user preference within minimum and maximum");
        Check(SourceWorkspaceLayoutProjection.OutlineMaximumWidthDip(760) == 432 &&
            SourceWorkspaceLayoutProjection.ClampOutlineWidth(600, 760) == 432 &&
            SourceWorkspaceLayoutProjection.ClampOutlineWidth(600, 1200) == 600,
            "narrow viewport reserves editor space without losing preferred width");
        Check(SourceWorkspaceLayoutProjection.ClampOutlineWidth(double.NaN, 1200) == 258 &&
            SourceWorkspaceLayoutProjection.ClampOutlineWidth(double.PositiveInfinity, 1200) == 258 &&
            SourceWorkspaceLayoutProjection.ClampOutlineWidth(600, double.NaN) == 600 &&
            SourceWorkspaceLayoutProjection.OutlineMaximumWidthDip(0) == 200,
            "invalid widths and hidden divider remain bounded");
        return checks;
    }
}
