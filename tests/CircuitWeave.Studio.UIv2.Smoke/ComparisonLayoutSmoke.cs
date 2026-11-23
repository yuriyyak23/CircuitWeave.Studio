using CircuitWeave.Studio.UIv2.Comparison;

internal static class ComparisonLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Comparison layout smoke: " + name);
        }

        Check(ComparisonLayoutProjection.IsCompact(420) &&
            ComparisonLayoutProjection.IsCompact(759.9),
            "narrow comparison stacks commands and publication cards");
        Check(!ComparisonLayoutProjection.IsCompact(760) &&
            !ComparisonLayoutProjection.IsCompact(1200),
            "wide comparison retains side-by-side cards");
        Check(!ComparisonLayoutProjection.IsCompact(double.NaN) &&
            !ComparisonLayoutProjection.IsCompact(double.PositiveInfinity),
            "invalid width keeps stable wide layout");
        return checks;
    }
}
