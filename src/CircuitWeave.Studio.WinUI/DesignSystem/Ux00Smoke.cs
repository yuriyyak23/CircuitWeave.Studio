namespace CircuitWeave.Studio.WinUI.DesignSystem;

/// <summary>
/// WinUI-local, no-GUI semantic regression checks. Invoke the WinExe with
/// --ux00-self-test on a compatible Windows/.NET 11 host.
/// GUI, High Contrast, Narrator and DPI acceptance are separate manual gates.
/// </summary>
internal static class Ux00Smoke
{
    internal static int Run(TextWriter output)
    {
        int failed = 0;
        void Check(bool ok, string scenario)
        {
            output.WriteLine((ok ? "PASS " : "FAIL ") + scenario);
            if (!ok) failed++;
        }

        foreach (StudioDisplayStatus status in Enum.GetValues<StudioDisplayStatus>())
        {
            StudioStatusSpec spec = StudioStatusSemantics.Describe(status);
            Check(!string.IsNullOrWhiteSpace(spec.English) &&
                  !string.IsNullOrWhiteSpace(spec.Russian) &&
                  !string.IsNullOrWhiteSpace(spec.FluentGlyph) &&
                  !string.IsNullOrWhiteSpace(spec.Definition),
                  "named/icon/tooltip status: " + status);
            Check(!StudioStatusSemantics.ImpliesIndependentVerification(status),
                  "no independent evidence inferred: " + status);
        }

        Check(Enum.GetValues<StudioDisplayStatus>()
                .Select(StudioStatusSemantics.Describe)
                .Select(spec => spec.FluentGlyph)
                .Distinct(StringComparer.Ordinal).Count() ==
              Enum.GetValues<StudioDisplayStatus>().Length,
              "each non-proving trust status has a distinct Fluent glyph");

        Check(StudioStatusSemantics.FromReceipt("CompletedUnqualified") ==
              StudioDisplayStatus.Unqualified, "completed-unqualified is never pass");
        Check(StudioStatusSemantics.FromReceipt("NOT RUN") ==
              StudioDisplayStatus.NotRun, "not-run is not pass");
        Check(StudioStatusSemantics.FromReceipt("blocked by native policy") ==
              StudioDisplayStatus.Blocked, "blocked remains blocked");
        Check(StudioStatusSemantics.FromReceipt("last snapshot STALE") ==
              StudioDisplayStatus.Stale, "stale remains stale");
        Check(StudioStatusSemantics.FromReceipt("verified") ==
              StudioDisplayStatus.Unknown, "untrusted text cannot grant verification");
        Check(StudioStatusSemantics.FromReceipt("PASS") ==
              StudioDisplayStatus.Unknown, "tool pass string cannot grant verification");
        Check(StudioStatusSemantics.FromReceipt(null) ==
              StudioDisplayStatus.Unknown, "missing status remains unknown");
        Check(StudioAppearanceStore.Parse("{\"Version\":1,\"Theme\":\"Dark\",\"Density\":\"Compact\"}") ==
              new StudioAppearance(StudioThemeChoice.Dark, StudioDensity.Compact),
              "versioned preferences parse");
        Check(StudioAppearanceStore.Parse("{\"Version\":2,\"Theme\":\"Dark\",\"Density\":\"Compact\"}") ==
              StudioAppearance.Default, "unknown version fails closed");
        Check(StudioAppearanceStore.Parse("{\"Version\":1,\"Theme\":\"invalid\",\"Density\":\"Compact\"}") ==
              StudioAppearance.Default, "untrusted theme fails closed");
        Check(StudioAppearanceStore.Parse("not json") ==
              StudioAppearance.Default, "corrupt settings fail closed");
        Check(StudioAppearanceStore.Parse(new string('x', 2048)) ==
              StudioAppearance.Default, "oversized settings fail closed");
        Check(StudioAppearanceStore.Parse("{\"Version\":1,\"Theme\":\"System\",\"Density\":\"Balanced\"}") ==
              StudioAppearance.Default, "system default preserves OS setting");
        Check(StudioAppearanceStore.Parse("{\"Version\":1,\"Theme\":\"Light\",\"Density\":\"Comfortable\"}") ==
              new StudioAppearance(StudioThemeChoice.Light, StudioDensity.Comfortable),
              "light/comfortable settings parse");
        Check(StudioAppearanceStore.Parse("{\"Version\":1,\"Theme\":\"dArK\",\"Density\":\"compact\"}") ==
              new StudioAppearance(StudioThemeChoice.Dark, StudioDensity.Compact),
              "case-insensitive known enums parse without launching anything");
        Check(StudioStatusSemantics.FromReceipt("UNKNOWN STATUS") ==
              StudioDisplayStatus.Unknown, "unrecognized native tool status is unknown");
        Check(StudioStatusSemantics.FromReceipt("StructuralOnly") ==
              StudioDisplayStatus.StructuralOnly, "structure is never verified");
        Check(StudioStatusSemantics.FromReceipt("Truncated") ==
              StudioDisplayStatus.Truncated, "bounded preview is explicitly incomplete");
        Check(StudioStatusSemantics.FromReceipt("unsupported") ==
              StudioDisplayStatus.Unsupported, "unsupported remains unsupported");
        Check(StudioStatusSemantics.FromReceipt("load failed") ==
              StudioDisplayStatus.Error, "corrupt load remains error");
        Check(StudioStatusSemantics.FromReceipt("Blocked · PASS") ==
              StudioDisplayStatus.Blocked, "blocked PASS string cannot override blocked");
        Check(StudioStatusSemantics.FromReceipt("UNQUALIFIED · verified") ==
              StudioDisplayStatus.Unqualified, "unqualified verified string is unqualified");
        Check(StudioStatusSemantics.FormatWithRaw(StudioDisplayStatus.Unqualified, "PASS")
              .StartsWith("Unqualified", StringComparison.Ordinal),
              "raw receipt stays visibly subordinate to trust state");
        Check(Enum.GetValues<StudioDisplayStatus>().All(StudioStatusSemantics.IsIncomplete),
              "every generic presentation state is non-proving");
        Check(StudioToolPanelPolicy.HasNativeToolBoundary("formal") &&
              StudioToolPanelPolicy.HasNativeToolBoundary("yosys") &&
              StudioToolPanelPolicy.HasNativeToolBoundary("inventory") &&
              !StudioToolPanelPolicy.HasNativeToolBoundary("menu-file") &&
              !StudioToolPanelPolicy.HasNativeToolBoundary("catalog") &&
              !StudioToolPanelPolicy.HasNativeToolBoundary(null),
              "tool trust boundaries do not wrap navigation or launch a provider");
        Check(StudioDesignTokens.CornerRadius >= StudioDesignTokens.SmallCornerRadius &&
              StudioDesignTokens.RowGap(StudioDensity.Compact) <
              StudioDesignTokens.RowGap(StudioDensity.Comfortable) &&
              StudioDesignTokens.ButtonHeight(StudioDensity.Compact) >= 40 &&
              StudioDesignTokens.ButtonHeight(StudioDensity.Comfortable) >= 40,
              "radii, density rows and hit target minimum");
        Check(StudioDesignTokens.Space(StudioDensity.Compact) <
              StudioDesignTokens.Space(StudioDensity.Balanced) &&
              StudioDesignTokens.Space(StudioDensity.Balanced) <
              StudioDesignTokens.Space(StudioDensity.Comfortable) &&
              StudioDesignTokens.MinimumTouchTarget >= 40,
              "density alters gaps without shrinking hit targets");
        output.WriteLine(failed == 0 ? "UX00 semantic smoke: PASS" : "UX00 semantic smoke: FAIL " + failed);
        return failed == 0 ? 0 : 1;
    }
}
