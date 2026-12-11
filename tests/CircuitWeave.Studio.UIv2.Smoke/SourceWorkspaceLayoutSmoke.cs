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
        Check(!SourceWorkspaceLayoutProjection.TryResizePreference(600, 432, 760, out double unchanged) &&
            unchanged == 600 &&
            !SourceWorkspaceLayoutProjection.TryResizePreference(600, 464, 760, out double saturated) &&
            saturated == 600,
            "no-op pointer release and saturated resize retain wider preference");
        Check(SourceWorkspaceLayoutProjection.TryResizePreference(600, 400, 760, out double resized) &&
            resized == 400 && SourceWorkspaceLayoutProjection.ClampOutlineWidth(resized, 1200) == 400,
            "intentional visible resize updates preferred width");
        Check(!SourceWorkspaceLayoutProjection.TryResizePreference(600, 300, 420, out double compact) &&
            compact == 600 &&
            !SourceWorkspaceLayoutProjection.TryResizePreference(600, double.NaN, 1200, out _) &&
            !SourceWorkspaceLayoutProjection.TryResizePreference(600, 300, double.NaN, out _),
            "compact and invalid viewport or input cannot overwrite preference");
        Check(!SourceWorkspaceLayoutProjection.TryResizePreference(300, 300.25, 1200, out _) &&
            SourceWorkspaceLayoutProjection.TryResizePreference(300, 308, 1200, out double keyboard) &&
            keyboard == 308, "subpixel noise ignored but keyboard step persists");
        Check(SourceWorkspaceLayoutProjection.ShouldRevealEditorAfterOpen(420,
                "file-key", "file-key", "member-A", "member-A") &&
            !SourceWorkspaceLayoutProjection.ShouldRevealEditorAfterOpen(760,
                "file-key", "file-key", "member-A", "member-A"),
            "only compact layout reveals editor after exact file/member open");
        Check(!SourceWorkspaceLayoutProjection.ShouldRevealEditorAfterOpen(420,
                null, null, "member-A", "member-A") &&
            !SourceWorkspaceLayoutProjection.ShouldRevealEditorAfterOpen(420,
                "new-file", "old-file", "member-A", "member-A") &&
            !SourceWorkspaceLayoutProjection.ShouldRevealEditorAfterOpen(420,
                "file-key", "file-key", "member-A", "member-B"),
            "metadata-only, refused file and wrong member retain outline");
        return checks;
    }
}
