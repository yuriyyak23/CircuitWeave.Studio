using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.UIv2.Bindings;

internal static class BindingLockComparisonChecks
{
    internal static void Run(Action<bool, string> check,
        BindingMatrixSnapshot baseline, BindingsInspection baselineReport)
    {
        // S02 TEST-ONLY DTOs. No synthetic lock or manifest constitutes hardware evidence.
        string a = new('a', 64), b = new('b', 64), c = new('c', 64), d = new('d', 64);
        var old = new BindingLockDetails(a, b, c, "proposed");
        var changed = old with { SemanticContractDigest = d };
        var onlyB = new BindingLockDetails(b, c, d, "blocked");
        var lockA = new BindingsLockDocument(
            baselineReport.ManifestDigest!, d, baselineReport.ToolchainDigest!, a,
            new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal)
            {
                ["shared"] = old, ["removed"] = old
            });
        var lockB = lockA with
        {
            TargetDigest = b,
            Bindings = new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal)
            {
                ["shared"] = changed, ["added"] = onlyB
            }
        };
        var sideA = baseline with { LockArtifactId = "accepted-A", LockSha256 = a };
        var sideB = baseline with { LockArtifactId = "accepted-B", LockSha256 = b };
        var reportA = baselineReport with { LockDocument = lockA, LockContentSha256 = a };
        var reportB = baselineReport with { LockDocument = lockB, LockContentSha256 = b };
        var diff = BindingLockComparisonProjection.Compare(sideA, reportA, sideB, reportB);
        check(diff.Availability == "Inspected" && diff.Changes.Count == 3,
            "S02 independently admitted lock DTO comparison has three exact-ID changes");
        check(diff.Added == 1 && diff.Removed == 1 && diff.Changed == 1,
            "S02 lock changed/added/removed classification");
        check(diff.Changes.Select(x => x.BindingId)
            .SequenceEqual(["added", "removed", "shared"]),
            "S02 ordinal exact-ID ordering, no filename/name join");
        check(diff.Changes.Single(x => x.BindingId == "shared").Fields == "Semantic contract",
            "S02 differences identify changed semantic pin without interpreting it as a hardware mismatch");
        check(diff.HasIncompatibleAssumptions &&
            diff.ScopeDifferences.Any(x => x.Contains("Target digest", StringComparison.Ordinal)),
            "S02 scope changed: incompatible assumptions surfaced");
        check(BindingLockComparisonProjection.Count(diff, "shar", "Changed") == 1 &&
            BindingLockComparisonProjection.Page(diff, "shar", "Changed", 0).Count == 1,
            "S02 bounded exact ID search/count consistency");
        check(BindingLockComparisonProjection.Page(diff, "", "All", 1).Count == 0,
            "S02 diff paging is bounded");

        check(BindingLockComparisonProjection.Compare(sideA, reportA,
            sideA, reportB).Availability == "Blocked",
            "S02 same lock ID cannot be compared against itself");
        check(BindingLockComparisonProjection.Compare(
            sideA with { LockSha256 = "not-a-sha" }, reportA, sideB, reportB)
            .Availability == "Blocked", "S02 malformed observed SHA refused");
        check(BindingLockComparisonProjection.Compare(
            sideA, reportA, sideB with { ProjectId = "other-publication" }, reportB)
            .Availability == "Blocked", "S02 cross-project lock comparison refused");
        check(BindingLockComparisonProjection.Compare(
            sideA, reportA with { ManifestDigest = b }, sideB, reportB)
            .Availability == "Blocked", "S02 stale lock canonical digest refused");
        check(BindingLockComparisonProjection.Compare(
            sideA, reportA with { LockContentSha256 = b }, sideB, reportB)
            .Availability == "Blocked", "S02 stale raw lock byte digest refused");
        check(BindingLockComparisonProjection.Compare(
            sideA, reportA with { LockArtifactHashChecked = false }, sideB, reportB)
            .Availability == "Blocked", "S02 undigested lock side refused");
        check(BindingLockComparisonProjection.Compare(
            sideA, reportA with { LockDocument = null }, sideB, reportB)
            .Availability == "Blocked", "S02 missing typed lock refused");
        check(BindingLockComparisonProjection.Compare(
            sideA, reportA with
            {
                Bindings = [baselineReport.Bindings[0] with { LockMatch = BindingLockMatch.Stale }]
            }, sideB, reportB).Availability == "Blocked",
            "S02 reader-reported stale entry refuses diff");
        using (var cancelled = new CancellationTokenSource())
        {
            cancelled.Cancel();
            bool refusedCancellation = false;
            try { _ = BindingLockComparisonProjection.Compare(sideA, reportA,
                sideB, reportB, cancelled.Token); }
            catch (OperationCanceledException) { refusedCancellation = true; }
            check(refusedCancellation, "S02 canceled diff never returns a comparison");
        }
        check(diff.Changes.All(x => x.Before?.DeclaredStatus != "Qualified" &&
            x.After?.DeclaredStatus != "Qualified"),
            "S02 untrusted authoring status never upgrades to IP qualification");
    }
}
