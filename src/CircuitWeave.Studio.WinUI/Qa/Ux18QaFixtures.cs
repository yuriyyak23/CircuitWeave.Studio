using CircuitWeave.Studio.WinUI.Components;
using CircuitWeave.Studio.WinUI.DesignSystem;

namespace CircuitWeave.Studio.WinUI.Qa;

/// <summary>
/// Trusted UI-only fixtures. These are NOT StudioWorkspaceSession or verified
/// evidence, and intentionally contain no source, RTL, HWIR or physical data.
/// </summary>
internal sealed record Ux18Scenario(string Id, StudioDisplayStatus State, string Explanation);

internal static class Ux18QaFixtures
{
    internal const int PageSize = 32;
    // Preserve the eleven historical views, but include every later WinUI panel.
    // A fixed count of 11 was a real regression after UX06/UX10/UX17 merged.
    internal static readonly IReadOnlyList<string> LegacyPanels = Array.AsReadOnly(
        new[] { "Architecture", "HWIR Graph", "Source Map", "SystemVerilog",
            "Waveforms", "Retire Traces", "CPU Inspector", "Verification",
            "IP Providers", "Diagnostics", "Settings" });
    internal static readonly IReadOnlyList<string> Views = Array.AsReadOnly(
        WorkbenchNavigation.AvailablePanels.Append(WorkbenchNavigation.AnalyticsPanel)
            .Distinct(StringComparer.Ordinal).ToArray());
    internal static readonly int[] Tiers = [0, 10, 100, 884, 10_000, 100_000];
    internal static readonly IReadOnlyList<Ux18Scenario> Scenarios = Array.AsReadOnly(
        new Ux18Scenario[]
        {
            new("NoProject", StudioDisplayStatus.NoProject, "No publication is loaded. No hardware diagram or proof exists."),
            new("Loaded", StudioDisplayStatus.StructuralOnly, "A validated publication can show structure only; loading is not verification."),
            new("Stale", StudioDisplayStatus.Stale, "The last accepted snapshot remains visible; current files may differ."),
            new("Blocked", StudioDisplayStatus.Blocked, "An external tool or physical handoff remains denied by the current policy."),
            new("Unqualified", StudioDisplayStatus.Unqualified, "A completed tool receipt does not establish independent proof."),
            new("MissingSource", StudioDisplayStatus.NoArtifact, "No exact producer-backed source relation exists."),
            new("NameOnlyMatch", StudioDisplayStatus.Unknown, "Equal names do not establish an exact source/HWIR/RTL relation."),
            new("WrongDigest", StudioDisplayStatus.Blocked, "An artifact from another SHA/snapshot must not cross-probe."),
            new("StaleScope", StudioDisplayStatus.Stale, "Old scope cannot be presented as the current revision."),
            new("PassWithoutProof", StudioDisplayStatus.Unqualified, "Raw PASS without an independent qualified issuer is not Verified."),
            new("DifferentPhysicalCorner", StudioDisplayStatus.Unknown, "Physical corners and target/PDK/constraints are not interchangeable."),
            new("MissingPhysicalUnits", StudioDisplayStatus.Unknown, "A number without source, units or corner cannot enter PPA charts."),
            new("CorruptPublication", StudioDisplayStatus.Error, "Invalid source/digest refuses the load; prior accepted snapshot is kept.")
        });

    internal static int PageCount(int tier)
    {
        if (!Tiers.Contains(tier)) throw new ArgumentOutOfRangeException(nameof(tier));
        return Math.Max(1, (tier + PageSize - 1) / PageSize);
    }

    internal static IEnumerable<int> PageIndices(int tier, int page)
    {
        int count = PageCount(tier);
        if (page < 0 || page >= count) return Array.Empty<int>();
        int first = checked(page * PageSize);
        return Enumerable.Range(first, Math.Min(PageSize, tier - first));
    }
}

/// <summary>Headless semantic self-test; does not exercise or certify Windows GUI.</summary>
internal static class Ux18SemanticSmoke
{
    internal static int Run(TextWriter writer)
    {
        int failures = 0;
        void Test(bool result, string label)
        {
            writer.WriteLine((result ? "PASS " : "FAIL ") + label);
            if (!result) failures++;
        }

        Test(Ux18QaFixtures.LegacyPanels.All(view =>
                 Ux18QaFixtures.Views.Contains(view, StringComparer.Ordinal)) &&
             Ux18QaFixtures.Views.Count >= Ux18QaFixtures.LegacyPanels.Count &&
             Ux18QaFixtures.Views.Distinct(StringComparer.Ordinal).Count() ==
                 Ux18QaFixtures.Views.Count &&
             Ux18QaFixtures.Views.Contains("Traceability") &&
             Ux18QaFixtures.Views.Contains("Physical") &&
             Ux18QaFixtures.Views.Contains(WorkbenchNavigation.AnalyticsPanel),
             "all legacy and current traceability, physical and analytics views covered");
        string[] required = ["NoProject", "Loaded", "Stale", "Blocked", "Unqualified",
            "NameOnlyMatch", "WrongDigest", "StaleScope", "PassWithoutProof",
            "DifferentPhysicalCorner", "MissingPhysicalUnits"];
        Test(required.All(id => Ux18QaFixtures.Scenarios.Any(x => x.Id == id)),
             "all mandatory status/provenance negative fixtures included");
        Test(Ux18QaFixtures.Scenarios.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() ==
             Ux18QaFixtures.Scenarios.Count, "fixture IDs unique");
        Test(Ux18QaFixtures.Scenarios.All(x =>
             !string.IsNullOrWhiteSpace(x.Explanation) &&
             StudioStatusSemantics.IsIncomplete(x.State) &&
             !StudioStatusSemantics.ImpliesIndependentVerification(x.State)),
             "fixtures never assert independent verification");
        Test(Ux18QaFixtures.PageIndices(10, -1).Count() == 0 &&
             Ux18QaFixtures.PageIndices(10, 2).Count() == 0,
             "invalid page indexes do not materialize rows");
        Test(Ux18QaFixtures.Tiers.SequenceEqual([0, 10, 100, 884, 10_000, 100_000]),
             "six required synthetic tiers");
        foreach (int tier in Ux18QaFixtures.Tiers)
        {
            int pages = Ux18QaFixtures.PageCount(tier);
            int total = 0;
            bool bounded = true;
            foreach (int page in Enumerable.Range(0, pages))
            {
                int[] indices = Ux18QaFixtures.PageIndices(tier, page).ToArray();
                bounded &= indices.Length <= Ux18QaFixtures.PageSize &&
                    (indices.Length == 0 || indices[0] == page * Ux18QaFixtures.PageSize);
                total += indices.Length;
            }
            Test(bounded && total == tier && !Ux18QaFixtures.PageIndices(tier, pages).Any(),
                 $"tier {tier} bounded, disjoint, full window coverage");
        }

        using (WorkbenchLoadGate gate = new WorkbenchLoadGate())
        {
            WorkbenchLoadTicket manual = gate.Begin();
            Test(gate.TryBeginAutomatic() is null && gate.IsCurrent(manual),
                 "watcher cannot preempt manual load");
            WorkbenchLoadTicket replacement = gate.Begin();
            Test(!gate.IsCurrent(manual) && gate.IsCurrent(replacement),
                 "superseded async callback rejected");
            Test(gate.Cancel() && !gate.IsCurrent(replacement),
                 "cancellation cannot commit");
            gate.Dispose();
            Test(!gate.IsAlive && gate.TryBeginAutomatic() is null,
                 "window teardown rejects callbacks");
        }

        WorkbenchNavigation nav = WorkbenchNavigation.Initial.ReconcileSnapshot("qa|revision-1", ["same"], "same");
        long oldRevision = nav.SnapshotRevision;
        nav = nav.ReconcileSnapshot("qa|revision-2", ["same"], "same");
        Test(nav.SelectNode("same", ["same"], oldRevision) == nav,
             "old snapshot callback cannot cross revision by reused name");
        writer.WriteLine(failures == 0 ? "UX18 semantic checks: PASS (not Windows GUI)" :
            $"UX18 semantic checks: FAIL {failures}");
        return failures == 0 ? 0 : 1;
    }
}
