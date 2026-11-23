using CircuitWeave.Studio.UIv2.Tooling;

internal static class ToolCenterLayoutSmoke
{
    public static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Tool Center layout smoke: " + name);
        }

        Check(ToolCenterLayoutProjection.ForWidth(420) == ToolCenterLayoutMode.Compact &&
            ToolCenterLayoutProjection.ForWidth(759.9) == ToolCenterLayoutMode.Compact,
            "narrow Tool Center uses stacked pin and catalog rows");
        Check(ToolCenterLayoutProjection.ForWidth(ToolCenterLayoutProjection.CompactWidthDip) ==
                ToolCenterLayoutMode.Wide &&
            ToolCenterLayoutProjection.ForWidth(1200) == ToolCenterLayoutMode.Wide,
            "threshold and wide Tool Center keep the column layout");
        Check(ToolCenterLayoutProjection.ForWidth(double.NaN) == ToolCenterLayoutMode.Wide &&
            ToolCenterLayoutProjection.ForWidth(double.PositiveInfinity) == ToolCenterLayoutMode.Wide,
            "non-finite viewport falls back to stable wide layout");

        return checks;
    }
}
