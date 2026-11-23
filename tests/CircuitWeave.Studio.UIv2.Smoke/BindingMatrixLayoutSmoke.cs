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
        return checks;
    }
}
