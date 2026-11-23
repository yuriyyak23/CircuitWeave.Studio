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
        return checks;
    }
}
