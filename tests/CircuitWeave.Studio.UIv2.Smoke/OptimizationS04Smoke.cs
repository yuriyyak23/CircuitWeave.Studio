using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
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

        const string lexicalLine = """  %r = arith.constant 12 : i32 // @x "literal" """;
        var lexemes = MlirLexicalHighlight.Classify(lexicalLine);
        Check(lexemes.Select(x => (lexicalLine.Substring(x.Start, x.Length), x.Kind))
            .SequenceEqual(new[]
            {
                ("%r", MlirLexemeKind.Symbol), ("arith.constant", MlirLexemeKind.Operation),
                ("12", MlirLexemeKind.Number), ("i32", MlirLexemeKind.Type),
                ("""// @x "literal" """, MlirLexemeKind.Comment)
            }), "highlight preserves exact token spans and comment precedence");

        const string stringLine = """  "builtin.foo // literal" @handle // tail""";
        var quoted = MlirLexicalHighlight.Classify(stringLine);
        Check(quoted.Count == 3 && quoted[0].Kind == MlirLexemeKind.String &&
            quoted[1].Kind == MlirLexemeKind.Symbol && quoted[2].Kind == MlirLexemeKind.Comment &&
            MlirLexicalHighlight.Classify(new string('%', OptimizationPreviewProjector.MaxLineCharacters + 1)).Count == 0,
            "quoted slash stays in string and over-limit lines stay plain");

        string pageText = string.Concat(Enumerable.Repeat("module {}\r\n", OptimizationPreviewProjector.PageLines)) +
            "  %r = arith.constant 12 : i32 // tail\r\n";
        var pageDocument = OptimizationPreviewProjector.Capture("test-project", 42,
            [A()], [ap with { Text = pageText }]).Single();
        var pageLine = OptimizationPreviewProjector.Page(pageDocument, 1)[0];
        var pageLexemes = MlirLexicalHighlight.Classify(pageLine.Text);
        Check(pageLine.Number == OptimizationPreviewProjector.PageLines + 1 &&
            pageLine.Text == "  %r = arith.constant 12 : i32 // tail" &&
            pageLexemes.Any(x => x.Kind == MlirLexemeKind.Operation &&
                pageLine.Text.Substring(x.Start, x.Length) == "arith.constant") &&
            pageLexemes.Any(x => x.Kind == MlirLexemeKind.Comment &&
                pageLine.Text.Substring(x.Start, x.Length) == "// tail"),
            "second CRLF page preserves exact decoded line and classifies operation and comment");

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
        Check(docs.All(d => d.Detail.Contains("no admitted pass journal", StringComparison.Ordinal) &&
              !d.Detail.Contains("Completed", StringComparison.OrdinalIgnoreCase)) &&
              !diff.Reason.Contains("completed pass", StringComparison.OrdinalIgnoreCase),
            "S04 missing per-pass digests/receipts cannot fabricate completed timeline");
        Check(diff.Available && diff.Rows.Any(r => r.Kind == "Unchanged text") &&
              diff.Rows.Any(r => r.Kind.Contains("unpaired")),
            "window LCS identifies exact matching text and nonmatched text");
        Check(diff.Reason.Contains("Independent") && diff.Reason.Contains("no pass") &&
              !diff.Reason.Contains("equivalent", StringComparison.OrdinalIgnoreCase),
            "independent capture diff never promoted into executed optimization");
        Check(!OptimizationWorkbenchProjector.ComparePage(docs[0], docs[0], 0, 0).Available,
            "cannot compare identical selected artifact to itself");
        var tabsToSwap = OptimizationDocumentTabs.Empty.Select(docs[0].Key, docs)
            .PinComparison(docs[1].Key, docs);
        var swapped = tabsToSwap.SwapComparison(docs);
        Check(swapped.Active == docs[1].Key && swapped.Comparison == docs[0].Key &&
              swapped.SwapComparison(docs).Active == docs[0].Key,
            "comparison sides reverse independently admitted captures");
        Check(ReferenceEquals(tabsToSwap.SwapComparison([docs[0]]), tabsToSwap) &&
              ReferenceEquals(tabsToSwap.SwapComparison([docs[0], docs[1], docs[1]]), tabsToSwap),
            "comparison side swap rejects missing or ambiguous capture");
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

        var reconciled = tabs.Reconcile([docs[0]], "test-project", 42);
        Check(reconciled.Open.SequenceEqual([docs[0].Key]) &&
              reconciled.Active is null && reconciled.Comparison is null,
            "removed active is not silently replaced during catalog reconciliation");
        Check(tabs.Close(docs[0].Key, [docs[0]]).Active is null,
            "closing remaining tab cannot retain an orphan active");
        var replaced = docs[1] with { Key = docs[1].Key with { Sha256 = shaA } };
        Check(tabs.Reconcile([docs[0], replaced], "test-project", 42).Active is null &&
              OptimizationDocumentTabs.Resolve(docs[1].Key, [docs[0], replaced],
                  "test-project", 42) is null,
            "same artifact ID with new digest cannot restore stale selection");
        Check(OptimizationDocumentTabs.Resolve(docs[0].Key, [docs[0], docs[0]],
                  "test-project", 42) is null,
            "duplicate exact document key cannot resolve");
        var conflicting = docs[0] with { Key = docs[0].Key with { Sha256 = shaB },
            State = OptimizationPreviewState.Unsupported };
        Check(OptimizationDocumentTabs.Resolve(docs[0].Key, [docs[0], conflicting],
                  "test-project", 42) is null &&
              OptimizationDocumentTabs.Empty.Select(docs[0].Key, [docs[0], conflicting]).Active is null,
            "unsupported same-ID alias still makes selection ambiguous");
        Check(OptimizationDocumentTabs.Resolve(docs[0].Key, [docs[0], otherRevision],
                  "test-project", 42) is null &&
              OptimizationDocumentTabs.Resolve(docs[0].Key, docs, "test-project", 43) is null,
            "mixed catalog and stale accepted revision refuse exact selection");
        var unavailable = docs[0] with { State = OptimizationPreviewState.Unsupported };
        Check(OptimizationDocumentTabs.Resolve(unavailable.Key, [unavailable], "test-project", 42)
                  == unavailable &&
              OptimizationDocumentTabs.Empty.Select(unavailable.Key, [unavailable]).Active == unavailable.Key,
            "unique unsupported artifact remains selectable for refusal details");
        var orphan = tabs with { Open = [docs[0].Key] };
        Check(orphan.Reconcile(docs, "test-project", 42).Active is null,
            "active not in open tabs cannot be revived by matching catalog");
        var tabCatalog = Enumerable.Range(0, 10).Select(n =>
            docs[0] with { Key = docs[0].Key with { ArtifactId = "tab-" + n } }).ToArray();
        var boundedTabs = OptimizationDocumentTabs.Empty;
        foreach (var item in tabCatalog) boundedTabs = boundedTabs.Select(item.Key, tabCatalog);
        Check(boundedTabs.Open.Count == OptimizationDocumentTabs.MaxOpen &&
              boundedTabs.Active == tabCatalog[^1].Key &&
              !boundedTabs.Open.Contains(tabCatalog[0].Key),
            "explicit selection preserves eight-tab bound");
        Check((boundedTabs with { Open = tabCatalog.Select(d => d.Key).ToArray() })
                .Reconcile(tabCatalog, "test-project", 42).Open.Count == 0,
            "oversized stored tab state is refused rather than revived");
        Check(OptimizationDocumentTabs.Resolve(docs[0].Key,
            Enumerable.Repeat(docs[0], OptimizationPreviewProjector.MaxArtifacts + 1).ToArray(),
            "test-project", 42) is null, "over-budget catalog refuses selection");

        var many = Enumerable.Range(0, 110).Select(i =>
            A() with { ArtifactId = "mlir-" + i }).ToArray();
        var limit = OptimizationPreviewProjector.Capture("test-project", 42, many, []);
        Check(limit.Count == 0,
            "over-budget MLIR catalog refuses instead of selecting an arbitrary prefix");
        var hiddenDuplicate = Enumerable.Range(0, OptimizationPreviewProjector.MaxArtifacts)
            .Select(i => A() with { ArtifactId = i == 0 ? "mlir-a" : "other-" + i })
            .Append(A()).ToArray();
        Check(OptimizationPreviewProjector.Capture("test-project", 42, hiddenDuplicate, [ap]).Count == 0,
            "duplicate outside former catalog prefix cannot authorize a preview");
        Check(OptimizationPreviewProjector.Capture("test-project", 42, [A()],
            Enumerable.Repeat(ap, OptimizationPreviewProjector.MaxDecodedPreviews + 1)).Count == 0,
            "decoded preview count beyond loader budget refuses");
        Check(!OptimizationPreviewProjector.Capture("test-project", 42, [A()],
            [ap with { UnavailableReason = "Refused" }]).Single().HasText &&
            !OptimizationPreviewProjector.Capture("test-project", 42, [A()],
            [ap with { Text = "module\0" }]).Single().HasText,
            "contradictory text/refusal or binary text cannot enter workbench");
        long huge = OptimizationPreviewProjector.MaxCharacters + 1L;
        Check(!OptimizationPreviewProjector.Capture("test-project", 42,
            [A() with { ActualSize = huge, DeclaredSize = huge }],
            [ap with { Size = huge }]).Single().HasText,
            "short decoded string cannot bypass raw byte preview budget");
        var inspectionOnly = OptimizationPreviewProjector.Capture("test-project", 42,
            [A() with { DeclaredSize = null }], [ap]).Single();
        Check(inspectionOnly.HasText && !inspectionOnly.ExactDeclaredIdentity &&
            docs[0].ExactDeclaredIdentity,
            "legacy read-only text remains visible without claiming declared SHA+size");

        var manifestRef = new StudioArtifactReference("mlir-a", StudioArtifactKind.Mlir,
            "first/common.mlir", shaA, 101);
        var inspectedRef = new StudioArtifactInspection(manifestRef, ap.AbsolutePath, shaA, true, 101);
        var manifest = new StudioProjectManifest(StudioContractVersions.Project, "test-project",
            "TEST ONLY", [manifestRef]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "test", "top", "TEST ONLY", [], []);
        var session = new StudioWorkspaceSession("/test-only/studio.project.json", manifest, graph,
            [inspectedRef], null, null, null, null, [],
            MlirPreviews: [new StudioMlirPreview(ap.ArtifactId, ap.AbsolutePath, ap.Sha256,
                ap.HasDeclaredDigest, ap.Size, ap.Text, ap.UnavailableReason)],
            ProjectManifestSha256: shaB) with { SelectedCSharpHlsRootId = "test-root" };
        var publication = OptimizationPreviewProjector.CapturePublication(session, 42);
        Check(publication.Refusal is null && publication.Documents.Single().ExactDeclaredIdentity &&
            publication.RawManifestSha256 == shaB && publication.TotalMlirArtifacts == 1 &&
            OptimizationPublicationPreview.Scope.Contains("relation NotEstablished"),
            "publication projection preserves distinct raw manifest / artifact identity and no root relation");
        Check(OptimizationPreviewProjector.CapturePublication(session with {
            Artifacts = [inspectedRef, inspectedRef with { Artifact = manifestRef with {
                Kind = StudioArtifactKind.SystemVerilog } }]
        }, 42).Refusal is not null, "cross-kind duplicate inspection ID refuses catalog");
        Check(OptimizationPreviewProjector.CapturePublication(session with { Artifacts = [] }, 42).Refusal is not null &&
            OptimizationPreviewProjector.CapturePublication(session with {
                Project = manifest with { Artifacts = [] }
            }, 42).Refusal is not null, "missing inspection or manifest declaration refuses catalog");
        Check(OptimizationPreviewProjector.CapturePublication(session with {
            Project = manifest with { Artifacts = [manifestRef with { RelativePath = "different.mlir" }] }
        }, 42).Refusal is not null, "same ID and digest cannot substitute different manifest reference");
        Check(OptimizationPreviewProjector.CapturePublication(session with {
            MlirPreviews = [new StudioMlirPreview("foreign", ap.AbsolutePath, shaA, true, 101, textA, null)]
        }, 42).Refusal is not null, "foreign preview refuses publication catalog");
        Check(OptimizationPreviewProjector.CapturePublication(session with {
            Project = manifest with { Artifacts = Enumerable.Repeat(manifestRef,
                OptimizationPreviewProjector.MaxInventoryItems + 1).ToArray() }
        }, 42).Refusal?.StartsWith("OverBudget", StringComparison.Ordinal) == true,
            "publication manifest work budget checked before indexing");
        var dense = OptimizationPreviewProjector.Capture("test-project", 42, [A()],
            [ap with { Text = string.Concat(Enumerable.Repeat("hw.module @SameName()\n", 20_100)) }])[0];
        Check(dense.Lines.Count <= OptimizationPreviewProjector.MaxLines &&
              dense.Markers.Count <= OptimizationPreviewProjector.MaxMarkers &&
              dense.Truncated, "large lexical inventory bounded");
        Check(OptimizationPreviewProjector.Page(dense, int.MaxValue).Count <=
              OptimizationPreviewProjector.PageLines, "out-of-range page clamped");
        var hits = OptimizationWorkbenchProjector.SearchAll([dense, dense], "hw.module");
        Check(hits.Count == 0,
            "duplicate artifact identity refuses global search rather than picking a capture");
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

        return checks + OptimizationS04DSmoke.Run() + OptimizationS04ESmoke.Run();
    }
}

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
        var alias = right with { Key = right.Key with { ArtifactId = left.Key.ArtifactId } };
        Check(!OptimizationWorkbenchProjector.ComparePage(left, alias, 0, 0).Available &&
              !OptimizationNavigationProjection.TryCopyDiffWindow(
                  diff with { RightKey = alias.Key }, out _),
            "same artifact ID with contradictory digest is not a distinct comparison");
        var sameBytes = right with { Key = right.Key with { Sha256 = left.Key.Sha256 },
            Lines = left.Lines };
        Check(OptimizationWorkbenchProjector.ComparePage(left, sameBytes, 0, 0).Available,
            "different artifact IDs with equal inspected digest may still be compared lexically");
        foreach (var invalid in new[] {
            left.Key with { ProjectId = "" },
            left.Key with { AcceptedRevision = -1 },
            left.Key with { ArtifactId = " " },
            left.Key with { ArtifactId = null! },
            left.Key with { ViewKind = "rtl-text" }
        })
        {
            var bad = left with { Key = invalid };
            var peer = right with { Key = right.Key with {
                ProjectId = invalid.ProjectId, AcceptedRevision = invalid.AcceptedRevision } };
            Check(!OptimizationWorkbenchProjector.ComparePage(bad, peer, 0, 0).Available &&
                  !OptimizationWorkbenchProjector.TryCopyRange(bad, 1, 1, out _) &&
                  !OptimizationNavigationProjection.TryCopyDiffWindow(diff with {
                      LeftKey = bad.Key, RightKey = peer.Key }, out _),
                "invalid accepted MLIR identity refused consistently");
        }
        var tab = OptimizationDocumentTabs.Empty.Select(left.Key, [left, right, alias]);
        Check(tab.PinComparison(right.Key, [left, right, alias]).Comparison is null &&
              tab.PinComparison(alias.Key, [left, alias]).Comparison is null,
            "pin refuses contradictory identity even when full keys differ");
        Check(OptimizationDocumentTabs.Empty.Select(left.Key, [left, right])
                  .PinComparison(right.Key, [left, right]).Comparison == right.Key,
            "valid distinct admitted peers still pin");
        var malformed = left with { Lines = [left.Lines[0] with { Number = 0 }] };
        Check(!OptimizationWorkbenchProjector.ComparePage(malformed, right, 0, 0).Available &&
              !OptimizationWorkbenchProjector.TryCopyRange(malformed, 1, 1, out _),
            "invalid decoded coordinate never becomes a display or copy claim");
        using (var preCancelled = new CancellationTokenSource())
        {
            preCancelled.Cancel();
            try
            {
                OptimizationWorkbenchProjector.ComparePage(left, alias, 0, 0, preCancelled.Token);
                Check(false, "cancelled invalid comparison must throw");
            }
            catch (OperationCanceledException) { Check(true, "cancellation precedes identity refusal"); }
        }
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
        foreach (var badRow in new[] {
            new OptimizationDiffRow(1, left.Lines[2], right.Lines[2], "Unchanged text"),
            new OptimizationDiffRow(1, left.Lines[0] with { Partial = true }, right.Lines[0], "Unchanged text"),
            new OptimizationDiffRow(1, left.Lines[0], right.Lines[0], "Left only / unpaired"),
            new OptimizationDiffRow(1, null, null, "Right only / unpaired"),
            new OptimizationDiffRow(1, left.Lines[0] with { OriginalLength = 0 }, null, "Left only / unpaired"),
            new OptimizationDiffRow(1, left.Lines[0] with { Number = 0 }, null, "Left only / unpaired")
        })
            Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
                    diff with { Rows = [badRow] }, out _),
                "malformed lexical row shape, equality or coordinate cannot be exported");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(diff with {
            Rows = [new(1, left.Lines[0], null, "Left only / unpaired"),
                new(2, left.Lines[0], null, "Left only / unpaired")] }, out _),
            "repeated decoded coordinates cannot be exported as a window");
        Check(OptimizationNavigationProjection.TryCopyDiffWindow(diff with {
            Rows = [new(1, left.Lines[0] with { Partial = true }, null, "Left only / unpaired")] },
            out string partialReport) && partialReport.Contains("PARTIAL decoded prefix"),
            "partial unpaired prefix remains visibly partial");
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


internal static class OptimizationS04ESmoke
{
    // These decoded string fixtures are TEST-ONLY; no MLIR pass execution,
    // canonical IR, upstream tool, or hardware evidence is involved.
    internal static int Run()
    {
        int count = 0;
        void Check(bool valid, string description)
        {
            count++;
            if (!valid) throw new InvalidOperationException("S04-E TEST-ONLY: " + description);
        }

        string shaA = new('a', 64);
        string shaB = new('b', 64);
        OptimizationPreviewDocument Capture(string id, string sha, string text)
        {
            var artifact = new OptimizationArtifactCapture(id, "/test-only/" + id + ".mlir",
                sha, text.Length, true, sha, text.Length);
            var preview = new OptimizationPreviewCapture(id, artifact.AbsolutePath, sha,
                text.Length, true, text, null);
            return OptimizationPreviewProjector.Capture("exact-test-project", 88,
                [artifact], [preview]).Single();
        }

        var previewA = Capture("mlir-A", shaA, "ab\r\ncd\n" + new string('x', 500) + "\n");
        var previewB = Capture("mlir-B", shaB, "module {\n}");
        var blocked = previewB with {
            State = OptimizationPreviewState.Unsupported,
            Detail = "Loader did not admit decoded bytes"
        };
        var catalog = new[] { previewA, previewB, blocked with {
            Key = blocked.Key with { ArtifactId = "unavailable" }
        } };

        Check(OptimizationCatalogProjection.Filter(catalog, "", OptimizationCatalogMode.All)
            .Count == 3, "all inspected catalog rows remain visible");
        Check(OptimizationCatalogProjection.Filter(catalog, "", OptimizationCatalogMode.Decoded)
            .Count == 2, "decoded-only filter does not promote unsupported artifacts");
        Check(OptimizationCatalogProjection.Filter(catalog, "", OptimizationCatalogMode.Unsupported)
            .Single().Key.ArtifactId == "unavailable",
            "unavailable previews are actionable and separately filterable");
        Check(OptimizationCatalogProjection.Filter(catalog, "MLIR-b", OptimizationCatalogMode.All)
            .Single().Key == previewB.Key,
            "catalog filters exact artifact IDs case-insensitively, not same-name filenames");
        Check(OptimizationCatalogProjection.Filter(catalog, new string('q', 129),
            OptimizationCatalogMode.All).Count == 0,
            "oversized catalog query is refused");
        Check(OptimizationCatalogProjection.Filter(catalog, "", (OptimizationCatalogMode)99)
            .Count == 0, "unknown filter discriminator cannot masquerade as All");

        OptimizationOffsetLocation At(int offset) => OptimizationTextNavigator.Locate(previewA, offset);
        Check(At(0) is { Status: OptimizationOffsetStatus.Found, Line: 1, Column: 1 },
            "UTF-16 offset zero resolves exact first visible character");
        Check(At(1) is { Status: OptimizationOffsetStatus.Found, Line: 1, Column: 2 },
            "visible columns are one-based, offsets zero-based");
        Check(At(2).Status == OptimizationOffsetStatus.Separator &&
              At(3).Status == OptimizationOffsetStatus.Separator,
            "CRLF decoder offsets are a separator, never silently snapped to a line");
        Check(At(4) is { Status: OptimizationOffsetStatus.Found, Line: 2, Column: 1 },
            "next line starts after exact CRLF pair");
        Check(At(6).Status == OptimizationOffsetStatus.Separator &&
              At(7) is { Status: OptimizationOffsetStatus.Found, Line: 3, Column: 1 },
            "LF separator and later exact line coordinates are distinct");
        Check(At(7 + 383) is { Status: OptimizationOffsetStatus.Found, Line: 3, Column: 384 },
            "last displayed UTF-16 character is navigable");
        Check(At(7 + 384).Status == OptimizationOffsetStatus.HiddenPrefix &&
              At(7 + 499).Status == OptimizationOffsetStatus.HiddenPrefix,
            "hidden suffix of 500-char decoded line is explicitly refused");
        Check(At(1_000_000).Status == OptimizationOffsetStatus.OutsideCapture &&
              At(-1).Status == OptimizationOffsetStatus.OutsideCapture,
            "noncaptured and negative offsets are not mapped");
        Check(OptimizationTextNavigator.Locate(blocked, 0).Status ==
              OptimizationOffsetStatus.Unavailable,
            "unsupported preview cannot produce a decoded coordinate");
        Check(OptimizationTextNavigator.Locate(previewA with {
            Key = previewA.Key with { Sha256 = "wrong" }
        }, 0).Status == OptimizationOffsetStatus.Unavailable,
            "invalid inspected SHA refuses coordinate navigation");
        Check(OptimizationTextNavigator.Locate(previewA with {
            Key = previewA.Key with { ViewKind = "rtl-text" }
        }, 0).Status == OptimizationOffsetStatus.Unavailable,
            "other document kinds cannot be interpreted as decoded MLIR");

        var maliciousKey = previewB with {
            Key = previewB.Key with { ArtifactId = "published\\nStatus: Verified".Replace("\\n", "\n") }
        };
        Check(OptimizationWorkbenchProjector.TryCopyRange(maliciousKey, 1, 1,
                out string copied) &&
              copied.Contains("published Status: Verified") &&
              !copied.Contains("\nStatus: Verified"),
            "read-only text copy sanitizes forged provenance header lines");
        Check(!OptimizationWorkbenchProjector.TryCopyRange(
                previewB with {
                    Lines = [previewB.Lines[0] with { Text = "rogue\\nVerified".Replace("\\n", "\n") },
                        .. previewB.Lines.Skip(1)]
                }, 1, 1, out _),
            "decoded line containing injected newline is refused");
        Check(!OptimizationWorkbenchProjector.TryCopyRange(
                previewB with {
                    Lines = [previewB.Lines[0] with {
                        Text = new string('X', OptimizationPreviewProjector.MaxLineCharacters + 1)
                    }, .. previewB.Lines.Skip(1)]
                }, 1, 1, out _),
            "forged oversized preview text cannot be copied");

        var diff = OptimizationWorkbenchProjector.ComparePage(previewA, previewB, 0, 0);
        Check(diff.Available, "two inspected previews can produce independent text-only comparison");
        Check(!OptimizationNavigationProjection.TryCopyDiffWindow(
            diff with {
                Rows = [new OptimizationDiffRow(1,
                    previewB.Lines[0] with { Text = "text\\nFORGED: PASS".Replace("\\n", "\n") },
                    null, "Left only / unpaired")]
            }, out _),
            "malicious multiline text cannot inject a proof claim into diff clipboard");
        var unicode = Capture("unicode", shaA, "a😀b");
        Check(OptimizationTextNavigator.Locate(unicode, 1).Column == 2 &&
              OptimizationTextNavigator.Locate(unicode, 2).Column == 3,
            "UTF-16 decoded offset counts surrogate code units, not Unicode graphemes");
        Check(OptimizationCatalogProjection.Filter([previewA with {
            Key = previewA.Key with { ArtifactId = null! }
        }], "", OptimizationCatalogMode.All).Count == 0,
            "malformed null artifact ID is excluded from filtered Explorer");

        string denseText = string.Concat(Enumerable.Repeat("hw.module @same\n", 100));
        var dense = Capture("first", shaA, denseText);
        OptimizationPreviewDocument[] many = Enumerable.Range(0, 8).Select(i =>
            dense with { Key = dense.Key with { ArtifactId = "dense-" + i } }).ToArray();
        var fair = OptimizationWorkbenchProjector.SearchAll(many, "hw.module");
        Check(fair.Count == OptimizationWorkbenchProjector.MaxGlobalHits &&
              fair.Select(h => h.Key).Distinct().Count() == 8,
            "round-robin global search does not starve later exact captures");
        Check(fair.GroupBy(h => h.Key).All(g => g.Count() == 12),
            "global result budget distributed deterministically across eight captures");
        Check(fair.Take(8).Select(h => h.Key).Distinct().Count() == 8,
            "first page includes a hit from each distinct admitted capture");
        var duplicateAndForeign = many.Concat([many[0], many[0] with {
            Key = many[0].Key with { AcceptedRevision = 89 }
        }]).ToArray();
        OptimizationGlobalSearchResult Search(IEnumerable<OptimizationPreviewDocument> items,
            string query = "hw.module") =>
            OptimizationWorkbenchProjector.SearchCatalog(items, query, "exact-test-project", 88);
        void Refused(IEnumerable<OptimizationPreviewDocument> items, string label)
        {
            var result = Search(items);
            Check(result.Hits.Count == 0 && result.Refusal is not null, label);
        }
        Check(OptimizationWorkbenchProjector.SearchAll(duplicateAndForeign, "hw.module").Count == 0 &&
              OptimizationWorkbenchProjector.SearchAll(duplicateAndForeign.Reverse(), "hw.module").Count == 0,
            "scope inference never picks first document from mixed or duplicate catalog");
        Refused(duplicateAndForeign, "mixed and duplicate catalog refused before any hits");
        Refused(many.Concat([many[0]]), "identical duplicate key is ambiguous for navigation");
        Refused([many[0], many[0] with { Key = many[0].Key with { Sha256 = shaB } }],
            "same artifact ID with contradictory digest refused");
        Refused([many[0], many[0] with { State = OptimizationPreviewState.Unsupported }],
            "unsupported duplicate cannot hide an ambiguous inspected identity");
        Refused([many[0] with { Key = many[0].Key with { AcceptedRevision = 89 } }, many[1]],
            "foreign revision first cannot choose search scope");
        Refused([many[0], many[1] with { Key = many[1].Key with { ProjectId = "foreign" } }],
            "mixed project refused independently of order");
        Refused([many[0] with { Key = many[0].Key with { ArtifactId = null! } }],
            "missing artifact identity refused");
        Refused([many[0] with { Lines = [many[0].Lines[0] with { Number = 0 }] }],
            "invalid decoded coordinate refused before matching");
        Refused([many[0] with { Markers = [new OptimizationLexicalMarker(0, "marker")] }],
            "invalid marker coordinate refused");
        Refused([many[0] with { Markers = [new OptimizationLexicalMarker(1, new string('x', 102))] }],
            "oversized lexical marker refused");
        Refused([many[0] with { Lines = Enumerable.Repeat(many[0].Lines[0],
            OptimizationPreviewProjector.MaxLines + 1).ToArray() }],
            "oversized decoded line catalog refused");
        Refused(many.Concat([dense with { Key = dense.Key with { ArtifactId = "ninth" } }]),
            "ninth decoded preview refused before hits");
        var unsupported = dense with { State = OptimizationPreviewState.Unsupported,
            Key = dense.Key with { ArtifactId = "not-decoded" } };
        var acceptedWithUnsupported = Search(many.Concat([unsupported]));
        Check(acceptedWithUnsupported.Refusal is null &&
              acceptedWithUnsupported.Hits.SequenceEqual(fair),
            "unique unsupported catalog row does not starve valid decoded captures");
        var noMatches = Search(many, "absent-token");
        Check(noMatches.Refusal is null && noMatches.Hits.Count == 0,
            "successful empty search remains distinct from refusal");
        int enumerated = 0;
        IEnumerable<OptimizationPreviewDocument> OversizedCatalog()
        {
            for (int i = 0; i < OptimizationPreviewProjector.MaxArtifacts + 10; i++)
            {
                enumerated++;
                yield return unsupported with { Key = unsupported.Key with { ArtifactId = "item-" + i } };
            }
        }
        Refused(OversizedCatalog(), "oversized inventory refused instead of searching arbitrary prefix");
        Check(enumerated == OptimizationPreviewProjector.MaxArtifacts + 1,
            "inventory preflight enumerates at most budget plus sentinel");
        using (var duringPreflight = new CancellationTokenSource())
        {
            IEnumerable<OptimizationPreviewDocument> CancelDuringCatalog()
            {
                yield return many[0];
                duringPreflight.Cancel();
                yield return many[1];
            }
            try
            {
                OptimizationWorkbenchProjector.SearchCatalog(CancelDuringCatalog(), "hw.module",
                    "exact-test-project", 88, duringPreflight.Token);
                Check(false, "cancelled catalog enumeration must not return partial hits");
            }
            catch (OperationCanceledException) { Check(true, "catalog cancellation refused"); }
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            OptimizationWorkbenchProjector.SearchAll(many, "hw.module", cancelled.Token);
            Check(false, "cancellation must stop global search before first hit");
        }
        catch (OperationCanceledException)
        {
            Check(true, "cancelled global search refused");
        }
        Check(!UiSafetyPolicy.CanCompileSources && !UiSafetyPolicy.CanExecuteExternalTools &&
              !UiSafetyPolicy.CanVerifyHardware,
            "S04-E remains read-only with no EDA process or verifier");
        return count;
    }
}
