using CircuitWeave.Studio.UIv2.Comparison;

/// <summary>UI-only fixtures; no production lock, replay, or measurement receipt.</summary>
internal static class EngineeringReadOnlySmoke
{
    public static int Run()
    {
        int count = 0;
        void Check(bool condition, string name)
        {
            count++;
            if (!condition) throw new InvalidOperationException("E-ui: " + name);
        }

        static ComparisonSideInventory Side(string project) =>
            new(project, 1, "graph", new string('a', 64), "Test only",
                1, 0, 1, 0, []);

        var same = new ComparisonInventory(Side("p"), Side("p"), true, false);
        var other = same with { Secondary = Side("q"), SameExactGraphBytes = false };
        var bounded = same with { OverBudget = true };
        var cases = new[]
        {
            EngineeringReviewAvailability.Inspect(null, true, false),
            EngineeringReviewAvailability.Inspect(same, true, false),
            EngineeringReviewAvailability.Inspect(other, true, false),
            EngineeringReviewAvailability.Inspect(same, false, false),
            EngineeringReviewAvailability.Inspect(same, true, true),
            EngineeringReviewAvailability.Inspect(bounded, true, false)
        };
        Check(cases[0].InventoryScope.Contains("required"), "missing sides");
        Check(cases[1].InventoryScope.Contains("Independent inventory only"), "same graph still review only");
        Check(cases[2].InventoryScope.Contains("Different project"), "different project");
        Check(cases[3].InventoryScope.Contains("Historical"), "stale primary");
        Check(cases[4].InventoryScope.Contains("Pending"), "pending admission");
        Check(cases[5].InventoryScope.Contains("OverBudget"), "bounded summary");
        foreach (var item in cases)
            Check(!item.CanReplay && !item.CanCompareReplay && !item.CanRankVariants,
                "no execution, replay claim or ranking from inventory");
        Check(EngineeringReviewAvailability.LockStatus == "NotEstablished" &&
            EngineeringReviewAvailability.ExecutionStatus == "NotRun" &&
            EngineeringReviewAvailability.Unknown == "Unknown", "explicit unknown, not zero");
        Check(same.PreviewMarkdown().Contains("Engineering lock/replay: NotEstablished / NotRun"),
            "export preserves scope");
        return count;
    }
}
