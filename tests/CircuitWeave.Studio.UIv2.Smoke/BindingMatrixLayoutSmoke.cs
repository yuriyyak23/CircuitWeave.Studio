using CircuitWeave.Studio.UIv2.Bindings;

internal static class BindingMatrixLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Binding matrix layout smoke: " + name);
        }

        Check(BindingMatrixLayoutProjection.ForWidth(420) == BindingMatrixLayoutMode.Compact &&
            BindingMatrixLayoutProjection.ForWidth(759.9) == BindingMatrixLayoutMode.Compact,
            "narrow matrix uses stacked contract cards");
        Check(BindingMatrixLayoutProjection.ForWidth(760) == BindingMatrixLayoutMode.Wide &&
            BindingMatrixLayoutProjection.ForWidth(1200) == BindingMatrixLayoutMode.Wide,
            "threshold and wide matrix preserve sortable table");
        Check(BindingMatrixLayoutProjection.ForWidth(double.NaN) == BindingMatrixLayoutMode.Wide &&
            BindingMatrixLayoutProjection.ForWidth(double.PositiveInfinity) == BindingMatrixLayoutMode.Wide,
            "invalid width keeps stable layout");
        var compact = BindingMatrixLayoutMode.Compact;
        var wide = BindingMatrixLayoutMode.Wide;
        Check(BindingMatrixLayoutProjection.ResolveWidth(759.75, wide) == compact,
            "fractional crossing from wide to compact is not suppressed");
        Check(BindingMatrixLayoutProjection.ResolveWidth(760.0, compact) == wide &&
            BindingMatrixLayoutProjection.ResolveWidth(760.25, compact) == wide,
            "fractional crossing back to wide includes exact boundary");
        Check(BindingMatrixLayoutProjection.ResolveWidth(759.99, compact) == compact &&
            BindingMatrixLayoutProjection.ResolveWidth(760.01, wide) == wide,
            "valid measurements within the current mode keep the layout");
        foreach (double invalid in new[] { 0d, -1d, double.NaN,
                     double.NegativeInfinity, double.PositiveInfinity })
        {
            Check(BindingMatrixLayoutProjection.ResolveWidth(invalid, compact) == compact &&
                BindingMatrixLayoutProjection.ResolveWidth(invalid, wide) == wide,
                "invalid/unmeasured width preserves either previously measured layout");
        }
        Check(BindingMatrixLayoutProjection.DeclaredTiming(0, 1) == ("0", "1"),
            "zero latency and declared II are preserved independently");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(3, 1) == ("3", "1") &&
            BindingMatrixLayoutProjection.DeclaredTiming(3, 5) == ("3", "5"),
            "II is not inferred from latency or clamped to it");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(3, null) == ("3", "N/A"),
            "missing II remains unavailable");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(null, 2) == ("N/A", "2"),
            "missing latency does not erase the declared II");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(null, null) == ("N/A", "N/A"),
            "missing timing declarations do not become zero or one");
        Check(BindingMatrixLayoutProjection.DeclaredTiming(int.MaxValue, int.MaxValue) ==
            ("2147483647", "2147483647"), "large declared values remain exact");
        return checks;
    }
}
