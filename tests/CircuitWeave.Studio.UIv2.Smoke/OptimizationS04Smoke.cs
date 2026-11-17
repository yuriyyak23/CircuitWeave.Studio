using CircuitWeave.Studio.UIv2.Optimization;
using CircuitWeave.Studio.UIv2.Safety;

internal static class OptimizationS04Smoke
{
    // All fixtures are TEST-ONLY decoded strings, NOT published hardware or pass evidence.
    internal static int Run()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("S04 TEST-ONLY: " + name);
        }

        string shaA = new('a', 64);
        string shaB = new('b', 64);
        string textA = "module {\n  hw.module @SameName() {\n    %a = arith.addi %x, %y : i32\n    hw.output %a : i32\n  }\n}\n";
        string textB = "module {\n  hw.module @SameName() {\n    %a = arith.subi %x, %y : i32\n    hw.output %a : i32\n  }\n}\n";
        OptimizationArtifactCapture A(string sha = "") => new("mlir-a",
            "/test-only/first/common.mlir", shaA, 101, true,
            sha.Length == 0 ? shaA : sha, 101);
        var b = new OptimizationArtifactCapture("mlir-b",
            "/test-only/second/common.mlir", shaB, 99, true, shaB, 99);
        var ap = new OptimizationPreviewCapture("mlir-a",
            "/test-only/first/common.mlir", shaA, 101, true, textA, null);
        var bp = new OptimizationPreviewCapture("mlir-b",
            "/test-only/second/common.mlir", shaB, 99, true, textB, null);

        IReadOnlyList<OptimizationPreviewDocument> docs =
            OptimizationPreviewProjector.Capture("test-project", 42, [A(), b], [ap, bp]);
        Check(docs.Count == 2 && docs.All(d => d.HasText), "two distinct accepted capture identities");
        Check(docs[0].Key != docs[1].Key &&
              docs[0].Key.Sha256 == shaA && docs[1].Key.Sha256 == shaB,
            "same lexical module/filename does not join distinct digests");
        Check(docs[0].Lines[1].Offset > docs[0].Lines[0].Offset &&
              docs[0].Lines[1].OriginalLength > 0, "decoded line offsets are captured");
        Check(docs[0].Markers.Count == 2 &&
              docs[0].Markers.Any(m => m.Label.Contains("hw.module")),
            "lexical module/function outline only");

        var all = OptimizationWorkbenchProjector.SearchAll(docs, "SameName");
        Check(all.Count == 2 && all.Select(h => h.Key).Distinct().Count() == 2,
            "global search groups by exact inspected artifact");
        Check(all.All(h => h.LexicalGroup.Contains("hw.module")),
            "search hit carries lexical group, not semantic specialization");
        Check(OptimizationWorkbenchProjector.SearchAll(docs, "").Count == 0,
            "empty global search has no fabricated hits");
        Check(OptimizationWorkbenchProjector.SearchAll(docs, new string('x', 129)).Count == 0,
            "oversize global search refused");

        var diff = OptimizationWorkbenchProjector.ComparePage(docs[0], docs[1], 0, 0);
        Check(diff.Available && diff.Rows.Any(r => r.Kind == "Unchanged text") &&
              diff.Rows.Any(r => r.Kind.Contains("unpaired")),
            "window LCS identifies exact matching text and nonmatched text");
        Check(diff.Reason.Contains("Independent") && diff.Reason.Contains("no pass") &&
              !diff.Reason.Contains("equivalent", StringComparison.OrdinalIgnoreCase),
            "independent capture diff never promoted into executed optimization");
        Check(!OptimizationWorkbenchProjector.ComparePage(docs[0], docs[0], 0, 0).Available,
            "cannot compare identical selected artifact to itself");
        var otherRevision = docs[1] with {
            Key = docs[1].Key with { AcceptedRevision = 43 }
        };
        Check(!OptimizationWorkbenchProjector.ComparePage(docs[0], otherRevision, 0, 0).Available,
            "different accepted revision blocks comparison");
        var otherProject = docs[1] with { Key = docs[1].Key with { ProjectId = "other" } };
        Check(!OptimizationWorkbenchProjector.ComparePage(docs[0], otherProject, 0, 0).Available,
            "different project blocks independent comparison");
        var wrongHash = docs[1] with { Key = docs[1].Key with { Sha256 = "bad" } };
        Check(!OptimizationWorkbenchProjector.ComparePage(docs[0], wrongHash, 0, 0).Available,
            "wrong SHA identity blocks comparison");

        Check(OptimizationWorkbenchProjector.TryCopyRange(docs[0], 1, 3, out string copy) &&
              copy.Contains("SHA-256: " + shaA) &&
              copy.Contains("execution NotRun") &&
              copy.Contains("L2 @"), "copy carries artifact provenance and offsets");
        Check(!OptimizationWorkbenchProjector.TryCopyRange(docs[0], 1, 129, out _),
            "copy exceeds bounded range and refuses");
        var partial = OptimizationPreviewProjector.Capture("test-project", 42, [A()],
            [ap with { Text = new string('z', 1_000_000) }])[0];
        Check(partial.HasText && partial.Truncated && partial.Lines[0].Partial &&
              partial.Lines[0].Text.Length <= OptimizationPreviewProjector.MaxLineCharacters,
            "1MB loader-size decoded preview bounded with partial-line visibility");
        Check(!OptimizationWorkbenchProjector.TryCopyRange(partial, 1, 2, out _),
            "cannot fabricate a contiguous multiline copy through a partial line");
        Check(OptimizationWorkbenchProjector.TryCopyRange(partial, 1, 1, out var prefix) &&
              prefix.Contains("PARTIAL PREFIX ONLY"),
            "one partial prefix copied with explicit boundary warning");

        var badDigest = OptimizationPreviewProjector.Capture("test-project", 42,
            [A(shaB)], [ap]);
        Check(badDigest.Count == 1 && !badDigest[0].HasText &&
              !OptimizationWorkbenchProjector.ComparePage(badDigest[0], docs[1], 0, 0).Available,
            "declared/observed digest mismatch cannot participate in diff");
        var badPreview = OptimizationPreviewProjector.Capture("test-project", 42,
            [A()], [ap with { Sha256 = shaB }]);
        Check(!badPreview[0].HasText, "preview differing from inspection is unsupported");
        var duplicate = OptimizationPreviewProjector.Capture("test-project", 42,
            [A(), A()], [ap]);
        Check(duplicate.All(d => !d.HasText), "duplicate artifact identity rejected");
        Check(OptimizationDocumentTabs.Empty.Select(duplicate[0].Key, duplicate).Open.Count == 0,
            "duplicate identity cannot open a document");

        var tabs = OptimizationDocumentTabs.Empty.Select(docs[0].Key, docs)
            .Select(docs[1].Key, docs).PinComparison(docs[0].Key, docs);
        Check(tabs.Open.Count == 2 && tabs.Active == docs[1].Key &&
              tabs.Comparison == docs[0].Key, "exact tabs and independent peer pin");
        Check(tabs.Select(otherRevision.Key, docs).Active == docs[1].Key,
            "stale revision cannot open tab");
        Check(tabs.PinComparison(otherProject.Key, docs).Comparison == docs[0].Key,
            "foreign project cannot replace comparison side");
        var closed = tabs.Close(docs[1].Key, docs);
        Check(closed.Active == docs[0].Key && closed.Open.Count == 1,
            "closing active tab selects remaining exact document");
        Check(closed.Comparison is null,
            "closing active tab must not retain a self-comparison peer");
        Check(tabs.Close(docs[0].Key, docs).Comparison is null,
            "closing pinned peer clears comparison selection");

        var many = Enumerable.Range(0, 110).Select(i =>
            A() with { ArtifactId = "mlir-" + i }).ToArray();
        var limit = OptimizationPreviewProjector.Capture("test-project", 42, many, []);
        Check(limit.Count == OptimizationPreviewProjector.MaxArtifacts,
            "many MLIR inspected artifacts page/capture cap");
        var dense = OptimizationPreviewProjector.Capture("test-project", 42, [A()],
            [ap with { Text = string.Concat(Enumerable.Repeat("hw.module @SameName()\n", 20_100)) }])[0];
        Check(dense.Lines.Count <= OptimizationPreviewProjector.MaxLines &&
              dense.Markers.Count <= OptimizationPreviewProjector.MaxMarkers &&
              dense.Truncated, "large lexical inventory bounded");
        Check(OptimizationPreviewProjector.Page(dense, int.MaxValue).Count <=
              OptimizationPreviewProjector.PageLines, "out-of-range page clamped");
        var hits = OptimizationWorkbenchProjector.SearchAll([dense, dense], "hw.module");
        Check(hits.Count <= OptimizationWorkbenchProjector.MaxGlobalHits,
            "global search bounded across duplicate-sized captures");
        var mixedHits = OptimizationWorkbenchProjector.SearchAll([dense, docs[1]], "hw.module");
        Check(mixedHits.Any(h => h.Key == docs[1].Key),
            "per-artifact search budget cannot mask later accepted captures");

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            OptimizationPreviewProjector.Capture("test-project", 42, [A()], [ap], cancelled.Token);
            Check(false, "cancelled projection must refuse");
        }
        catch (OperationCanceledException) { Check(true, "cancelled projection refused"); }
        try
        {
            OptimizationWorkbenchProjector.ComparePage(docs[0], docs[1], 0, 0, cancelled.Token);
            Check(false, "cancelled comparison must refuse");
        }
        catch (OperationCanceledException) { Check(true, "cancelled comparison refused"); }
        Check(!UiSafetyPolicy.CanCompileSources && !UiSafetyPolicy.CanExecuteExternalTools &&
              !UiSafetyPolicy.CanVerifyHardware,
            "S04 opens only read-only consumer, not EDA or verifier");

        return checks;
    }
}
