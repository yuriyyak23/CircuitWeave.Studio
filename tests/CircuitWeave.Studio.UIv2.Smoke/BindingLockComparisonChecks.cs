using CircuitWeave.Studio.BindingsExplorer;
using CircuitWeave.Studio.UIv2.Bindings;

internal static class BindingLockComparisonChecks
{
    internal static void Run(Action<bool, string> check,
        BindingMatrixSnapshot baseline, BindingsInspection baselineReport)
    {
        // S02 TEST-ONLY DTOs. No synthetic lock or manifest constitutes hardware evidence.
        string a = new('a', 64), b = new('b', 64), c = new('c', 64), d = new('d', 64);
        string conflictingDigest = new('e', 64);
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
        var reportA = baselineReport with { LockDocument = lockA, LockContentSha256 = a,
            TargetDigest = lockA.TargetDigest, SourceClosureDigest = lockA.SourceClosureDigest };
        var reportB = baselineReport with { LockDocument = lockB, LockContentSha256 = b,
            TargetDigest = lockB.TargetDigest, SourceClosureDigest = lockB.SourceClosureDigest };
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

        // Test-only caller maps can have a nonordinal comparer. The comparison
        // must still use the enumerated exact binding IDs, not that comparer.
        var lower = lockA with {
            Bindings = new Dictionary<string, BindingLockDetails>(StringComparer.OrdinalIgnoreCase)
                { ["shared"] = old }
        };
        var upper = lockB with {
            Bindings = new Dictionary<string, BindingLockDetails>(StringComparer.OrdinalIgnoreCase)
                { ["SHARED"] = changed }
        };
        var caseDiff = BindingLockComparisonProjection.Compare(sideA,
            reportA with { LockDocument = lower }, sideB, reportB with { LockDocument = upper });
        check(caseDiff.Availability == "Inspected" && caseDiff.Added == 1 &&
            caseDiff.Removed == 1 && caseDiff.Changed == 0 &&
            caseDiff.Changes.Single(x => x.BindingId == "shared").Change == BindingLockChange.Removed &&
            caseDiff.Changes.Single(x => x.BindingId == "SHARED").Change == BindingLockChange.Added,
            "E exact ordinal IDs cannot cross-join through a case-insensitive caller map");

        var sameRawSide = sideB with { LockSha256 = a.ToUpperInvariant() };
        var identical = BindingLockComparisonProjection.Compare(sideA, reportA,
            sameRawSide, reportA with { LockDocument = lockA with {
                Bindings = new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal) {
                    ["removed"] = old, ["shared"] = old
                }
            } });
        check(identical.Availability == "Inspected" && identical.Changes.Count == 0 &&
            !identical.HasIncompatibleAssumptions,
            "E equal raw lock pins with distinct artifact IDs and consistent typed facts remain readable");

        var contradictoryEntry = reportA with { LockDocument = lockA with {
            Bindings = new Dictionary<string, BindingLockDetails>(StringComparer.Ordinal) {
                ["shared"] = changed, ["removed"] = old
            }
        } };
        check(BindingLockComparisonProjection.Compare(sideA, reportA, sameRawSide,
            contradictoryEntry).Detail.Contains("equal raw lock pins", StringComparison.Ordinal),
            "E equal raw lock SHA refuses contradictory entry facts");
        check(BindingLockComparisonProjection.Compare(sideA, reportA, sameRawSide,
            reportA with { LockDocument = lockA with { TargetDigest = b }, TargetDigest = b })
            .Detail.Contains("equal raw lock pins", StringComparison.Ordinal),
            "E equal raw lock SHA refuses contradictory target scope");
        check(BindingLockComparisonProjection.Compare(sideA, reportA, sameRawSide,
            reportA with { LockDocument = lockA with { Bindings = new Dictionary<string, BindingLockDetails> {
                ["SHARED"] = old, ["removed"] = old
            } } }).Detail.Contains("equal raw lock pins", StringComparison.Ordinal),
            "E equal raw lock SHA cannot describe different ordinal IDs");
        check(BindingLockComparisonProjection.Compare(sideA, reportA, sideB,
            reportB with { LockDocument = lockB with { ManifestDigest = conflictingDigest }, ManifestDigest = conflictingDigest })
            .Detail.Contains("equal raw manifest pins", StringComparison.Ordinal),
            "E equal raw manifest SHA refuses contradictory canonical manifest digest");
        check(BindingLockComparisonProjection.Compare(sideA, reportA, sideB,
            reportB with { LockDocument = lockB with { ToolchainDigest = c }, ToolchainDigest = c })
            .Detail.Contains("equal raw manifest pins", StringComparison.Ordinal),
            "E equal raw manifest SHA refuses contradictory canonical toolchain facts");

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

        // Exact manifest context is allowed only when BOTH side inventories are admitted
        // and the bindingId is unique within that side. These DTOs are TEST-ONLY.
        var row = baseline.Rows[0];
        var entry = baselineReport.Bindings[0];
        BindingMatrixRow A(string id) => row with { Entry = row.Entry with { BindingId = id } };
        BindingInspectorEntry E(string id) => entry with { BindingId = id };
        var scopedA = sideA with { Rows = [A("shared"), A("removed")] };
        var scopedB = sideB with { Rows = [A("shared"), A("added")] };
        var checkedA = reportA with { Bindings = [E("shared"), E("removed")] };
        var checkedB = reportB with { Bindings = [E("shared"), E("added")] };
        var exact = BindingLockComparisonProjection.Compare(scopedA, checkedA, scopedB, checkedB);
        check(exact.Availability == "Inspected" &&
            exact.Changes.Single(x => x.BindingId == "shared").AuthoredManifestA is not null &&
            exact.Changes.Single(x => x.BindingId == "shared").AuthoredManifestB is not null &&
            exact.Changes.Single(x => x.BindingId == "removed").AuthoredManifestB is null &&
            exact.Changes.Single(x => x.BindingId == "added").AuthoredManifestA is null,
            "S02 exact same-side authored context with missing sides preserved, never inferred");
        check(BindingLockComparisonProjection.Compare(scopedA with
            { Rows = [A("shared"), A("shared")] }, checkedA, scopedB, checkedB)
            .Availability == "Blocked",
            "S02 duplicate binding identity in either side refuses the entire context diff");
        check(BindingLockComparisonProjection.Compare(scopedA with
            { Rows = [A("shared") with { ManifestSha256 = b }, A("removed")] },
            checkedA, scopedB, checkedB).Availability == "Blocked",
            "S02 stale manifest-row digest cannot supply a context link");
        check(BindingLockComparisonProjection.Compare(scopedA, checkedA with
            { Bindings = [E("shared"), E("shared")] }, scopedB, checkedB)
            .Availability == "Blocked",
            "S02 ambiguous producer binding identity cannot masquerade as exact context");

        check(BindingLockComparisonProjection.Compare(sideA,
            reportA with { TargetDigest = b }, sideB, reportB).Availability == "Blocked",
            "E authoring target scope contradicts typed lock");
        check(BindingLockComparisonProjection.Compare(sideA,
            reportA with { SourceClosureDigest = b }, sideB, reportB).Availability == "Blocked",
            "E authoring source scope contradicts typed lock");
        check(BindingLockComparisonProjection.Compare(sideA,
            reportA with { LockDocument = lockA with {
                Bindings = new Dictionary<string, BindingLockDetails> {
                    ["shared"] = old with { SemanticContractDigest = "malformed" }
                }
            } }, sideB, reportB).Availability == "Blocked", "E malformed lock entry pin");
        check(BindingLockComparisonProjection.Compare(scopedA with {
            Rows = [A("shared") with { Entry = E("shared") with { Revision = 999 } }, A("removed")]
        }, checkedA, scopedB, checkedB).Availability == "Blocked",
            "E same ID cannot attach unrelated authored row");
        var tooMany = Enumerable.Range(0, BindingLockComparisonProjection.MaxDiffRows + 1)
            .ToDictionary(i => "test-" + i, _ => old, StringComparer.Ordinal);
        check(BindingLockComparisonProjection.Compare(sideA,
            reportA with { LockDocument = lockA with { Bindings = tooMany } }, sideB, reportB)
            .Detail.Contains("S02_COMPARE_BUDGET", StringComparison.Ordinal),
            "E actual over-budget lock fixture refused before diff");
        check(diff.Changes.All(x => x.Before?.DeclaredStatus != "Qualified" &&
            x.After?.DeclaredStatus != "Qualified"),
            "S02 untrusted authoring status never upgrades to IP qualification");
    }
}
