using CircuitWeave.Studio.UIv2.Optimization;
using CircuitWeave.Studio.UIv2.Safety;

internal static class OptimizationS04DSmoke
{
    // TEST-ONLY decoded MLIR strings, never observed pass-execution or proof.
    internal static int Run()
    {
        int count = 0;
        void Check(bool ok, string label)
        {
            count++;
            if (!ok) throw new InvalidOperationException("S04-D TEST-ONLY: " + label);
        }

        const string leftSha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string rightSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string leftPath = "/fixture-only/one.mlir";
        const string rightPath = "/fixture-only/two.mlir";
        OptimizationPreviewDocument Make(string id, string path, string sha, string decoded)
        {
            var inspected = new OptimizationArtifactCapture(id, path, sha, 80, true, sha, 80);
            var preview = new OptimizationPreviewCapture(id, path, sha, 80, true, decoded, null);
            return OptimizationPreviewProjector.Capture("test-only-project", 101, [inspected], [preview]).Single();
        }
        var left = Make("left", leftPath, leftSha,
            "module {\n  hw.module @same() {\n    %x = arith.addi %a, %b : i32\n  }\n}\n");
        var right = Make("right", rightPath, rightSha,
            "module {\n  hw.module @same() {\n    %x = arith.subi %a, %b : i32\n  }\n}\n");
        var diff = OptimizationWorkbenchProjector.ComparePage(left, right, 0, 0);
        Check(diff.Available && OptimizationNavigationProjection.ChangedRows(diff) >= 2,
            "only independently admitted previews produce bounded lexical change rows");
        var next = OptimizationNavigationProjection.NextChange(diff, 0, true);
        Check(next is not null && next.Kind != "Unchanged text",
            "first text delta navigation returns an unpaired row");
        Check(OptimizationNavigationProjection.NextChange(diff, next!.Number, false) is null,
            "previous delta from first changed row is unavailable");
        var later = OptimizationNavigationProjection.NextChange(diff, next.Number, true);
        Check(later is not null && later.Number > next.Number &&
              OptimizationNavigationProjection.NextChange(diff, later.Number, false)?.Number ==
              next.Number, "forward/backward change navigation preserves window row coordinates");
        Check(OptimizationNavigationProjection.NextChange(null, 0, true) is null,
            "absent journal/diff yields no fabricated navigation");

        Check(OptimizationNavigationProjection.TryCopyDiffWindow(diff, out string report) &&
              report.Contains("LEFT artifact: left") &&
              report.Contains("RIGHT artifact: right") &&
              report.Contains(leftSha) && report.Contains(rightSha) &&
              report.Contains("No observed pass order") &&
              report.Contains("L3 @"),
            "explicit independent diff report includes both identities and decoded offsets");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { RightKey = diff.RightKey with { AcceptedRevision = 102 } }, out _),
            "cross-revision diff export refused");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { RightKey = diff.RightKey with { Sha256 = "bad" } }, out _),
            "invalid opposite inspected SHA refused");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { RightKey = diff.LeftKey }, out _),
            "same-key diff export refused");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { Available = false }, out _),
            "absent comparison cannot become a valid clipboard export");
        var injectedLabel = diff with {
            LeftKey = diff.LeftKey with { ArtifactId = "left\\nFORGED: Verified".Replace("\\n", "\n") }
        };
        Check(OptimizationNavigationProjection.TryCopyDiffWindow(injectedLabel, out string safe) &&
              !safe.Contains("\nFORGED: Verified") &&
              safe.Contains("left FORGED: Verified"),
            "untrusted artifact names cannot inject new-line proof claims in diff exports");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { Rows = Enumerable.Range(0,
                    2 * OptimizationPreviewProjector.PageLines + 1)
                    .Select(i => new OptimizationDiffRow(i + 1, null, null, "Left only / unpaired"))
                    .ToArray() }, out _),
            "forged oversized diff row list cannot export unbounded text");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { Rows = [new OptimizationDiffRow(99, left.Lines[0],
                    right.Lines[0], "Unchanged text")] }, out _),
            "noncanonical displayed row numbering cannot be copied as a report");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { Rows = [new OptimizationDiffRow(1, left.Lines[0],
                    right.Lines[0], "Verified")] }, out _),
            "foreign or proof-like diff row status is refused");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                diff with { Rows = [new OptimizationDiffRow(1,
                    left.Lines[0] with { Text = new string('x',
                        OptimizationPreviewProjector.MaxLineCharacters + 1) },
                    right.Lines[0], "Unchanged text")] }, out _),
            "oversized decoded line cannot cause unbounded clipboard export");

        Check(OptimizationNavigationProjection.PageCount(0, 12) == 1 &&
              OptimizationNavigationProjection.PageCount(96, 12) == 8,
            "empty artifact list and 96-item catalog have correct page counts");
        var catalog = Enumerable.Range(0, 96).ToArray();
        Check(OptimizationNavigationProjection.Page(catalog, 999, 12).SequenceEqual(
            Enumerable.Range(84, 12)), "last catalog page is reachable without 96 UI buttons");
        Check(OptimizationNavigationProjection.Page(catalog, -100, 12).SequenceEqual(
            Enumerable.Range(0, 12)), "negative page is clamped");
        Check(OptimizationNavigationProjection.Page(Array.Empty<int>(), 0, 12).Count == 0,
            "empty result page is harmless");
        Check(OptimizationNavigationProjection.PageCount(25, 10) == 3 &&
              OptimizationNavigationProjection.Page(Enumerable.Range(0, 25).ToArray(), 1, 10)
              .SequenceEqual(Enumerable.Range(10, 10)),
            "all search hits can be reached, not just the first ten");
        Check(OptimizationNavigationProjection.PageCount(160, 12) == 14,
            "all 160 lexical markers can be paged");
        try
        {
            OptimizationNavigationProjection.Page(catalog, 0, 10_000);
            Check(false, "unbounded page request should throw");
        }
        catch (ArgumentOutOfRangeException) { Check(true, "oversized page refused"); }

        var catalogDocs = Enumerable.Range(0, 14).Select(i =>
            left with { Key = left.Key with { ArtifactId = "capture-" + i } }).ToArray();
        Check(OptimizationNavigationProjection.ArtifactPage(
            catalogDocs, catalogDocs[13].Key) == 1,
            "artifact navigation reaches later exact-key catalog pages");
        var foreign = catalogDocs[13].Key with { AcceptedRevision = 102 };
        Check(OptimizationNavigationProjection.ArtifactPage(catalogDocs, foreign) == 0,
            "foreign revision cannot be treated as current artifact");

        string manyLines = string.Concat(Enumerable.Repeat("hw.module @x\n",
            OptimizationPreviewProjector.MaxLines));
        var capped = Make("limit", leftPath, leftSha, manyLines);
        Check(capped.Lines.Count == OptimizationPreviewProjector.MaxLines &&
              capped.Truncated, "exactly max lines followed by terminal EOL is labeled truncated");
        Check(capped.Markers.Count == OptimizationPreviewProjector.MaxMarkers,
            "lexical markers are bounded even if their real count is larger");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            OptimizationPreviewProjector.Search(capped, "not-present", cancellation.Token);
            Check(false, "cancelled local search should throw");
        }
        catch (OperationCanceledException) { Check(true, "cancelled local search refused"); }
        try
        {
            OptimizationPreviewProjector.Search(left, "module", cancellation.Token);
            Check(false, "cancelled immediate-hit search should throw");
        }
        catch (OperationCanceledException) { Check(true, "cancelled immediate-hit search refused"); }

        Check(!UiSafetyPolicy.CanCompileSources && !UiSafetyPolicy.CanExecuteExternalTools &&
              !UiSafetyPolicy.CanVerifyHardware, "no EDA process, verifier or compiler authority");
        return count;
    }
}
