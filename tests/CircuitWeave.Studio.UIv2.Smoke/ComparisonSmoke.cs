using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.Review;

/// <summary>Test-only UXV2-COMPARE identity, paging, state and privacy scenarios.</summary>
internal static class ComparisonSmoke
{
    public static int Run()
    {
        int count = 0;
        void Check(bool value, string name)
        {
            count++;
            if (!value) throw new InvalidOperationException("UXV2-COMPARE smoke: " + name);
        }

        static StudioWorkspaceSession Capture(string project, char shaChar, int extraArtifacts = 0,
            char? graphActualShaChar = null, long graphActualSize = 120,
            bool duplicateGraphReference = false, int graphNodeCount = 1)
        {
            string sha = new(shaChar, 64);
            var artifact = new StudioArtifactReference("graph", StudioArtifactKind.HardwareIr,
                "graph.json", sha, 120);
            StudioArtifactReference[] artifacts = [artifact,
                .. (duplicateGraphReference ? new[] { artifact } : Array.Empty<StudioArtifactReference>()),
                .. Enumerable.Range(0, extraArtifacts)
                .Select(i => new StudioArtifactReference("extra-" + i, StudioArtifactKind.HardwareIr,
                    "extra-" + i + ".json", sha, 120))];
            var manifest = new StudioProjectManifest(StudioContractVersions.Project,
                project, "TEST-ONLY synthetic", artifacts, "graph");
            // Repeated graph node ID and name deliberately do NOT establish identity.
            var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
                project, "same-id", "TEST-ONLY",
                Enumerable.Range(0, graphNodeCount).Select(i => new StudioGraphNode(
                    i == 0 ? "same-id" : "node-" + i,
                    i == 0 ? "same-name" : "node-" + i,
                    i == 0 ? StudioGraphNodeKind.Module : StudioGraphNodeKind.Operation)).ToArray(),
                [], Trust: StudioDocumentTrust.StructuralOnly);
            return new StudioWorkspaceSession(
                @"C:\private\pii\" + project + @"\studio.project.json",
                manifest, graph,
                artifacts.Select(reference => new StudioArtifactInspection(reference,
                    @"C:\private\pii\" + reference.Id + ".json",
                    reference.Id == "graph" && graphActualShaChar is char actualSha
                        ? new string(actualSha, 64)
                        : reference.Id == "extra-23" ? new string('f', 64) : sha,
                    true, reference.Id == "graph" ? graphActualSize : 120)).ToArray(),
                null, null, null, null, []);
        }

        var a = Capture("project-a", 'a');
        var b = Capture("project-b", 'b');
        ComparisonPair pinned = ComparisonPair.Empty.PinPrimary(a, 7);
        ComparisonPair accepted = pinned.AcceptSecondary(b, 1);
        ComparisonScope scope = new(accepted.Primary!, accepted.Secondary!);
        ComparisonInventory report = ComparisonProjection.Build(scope);

        Check(!scope.SameExactGraphBytes && !scope.CanPairGraphObjects &&
              report.Primary.Nodes == 1 && report.Secondary.Nodes == 1 &&
              report.SameExactGraphBytes == false,
            "unrelated graphs sharing node names/IDs must not be paired");

        var duplicateGraph = Capture("duplicate-graph", 'd', duplicateGraphReference: true);
        var duplicateGraphScope = new ComparisonScope(new(duplicateGraph, 1), new(duplicateGraph, 1));
        ComparisonInventory duplicateGraphReport = ComparisonProjection.Build(duplicateGraphScope);
        Check(!duplicateGraphScope.SameExactGraphBytes && !duplicateGraphReport.SameExactGraphBytes &&
              duplicateGraphReport.Primary.GraphArtifactId == "NotAvailable" &&
              duplicateGraphReport.Primary.GraphStatus.Contains("Unqualified", StringComparison.Ordinal),
            "duplicate graph artifact identity stays unqualified even when duplicate bytes match");

        var exactA = Capture("same-project", 'a');
        var digestDrift = Capture("same-project", 'a', graphActualShaChar: 'f');
        var sizeDrift = Capture("same-project", 'a', graphActualSize: 121);
        Check(!new ComparisonScope(new(exactA, 1), new(digestDrift, 1)).SameExactGraphBytes &&
              !new ComparisonScope(new(exactA, 1), new(sizeDrift, 1)).SameExactGraphBytes,
            "same project and declared graph identity cannot claim exact-byte coincidence after inspected SHA or size drift");

        // Same separate gate and admission guard as the native comparison picker.
        using (ProjectLoadGate gate = new())
        {
            var ticket = gate.Begin();
            gate.Cancel();
            ComparisonPair afterCanceledAdmission = gate.IsCurrent(ticket)
                ? pinned.AcceptSecondary(b, 1) : pinned;
            ComparisonPair afterCanceledReload = gate.IsCurrent(ticket)
                ? accepted.AcceptSecondary(a, 2) : accepted;
            Check(ReferenceEquals(afterCanceledAdmission.Primary?.Session, a) &&
                  afterCanceledAdmission.Secondary is null &&
                  ReferenceEquals(afterCanceledReload.Primary?.Session, a) &&
                  ReferenceEquals(afterCanceledReload.Secondary?.Session, b),
                "cancelled comparison leaves primary pin and previously accepted pair intact");
        }

        string preview = report.PreviewMarkdown();
        Check(preview.Contains("UNQUALIFIED", StringComparison.Ordinal) &&
              preview.Contains("NOT PROOF/SIGNOFF", StringComparison.Ordinal) &&
              preview.Contains("NOT PAIRED", StringComparison.Ordinal) &&
              !preview.Contains(@"C:\private", StringComparison.OrdinalIgnoreCase) &&
              !preview.Contains("graph.json", StringComparison.Ordinal) &&
              preview.Length < 12_000,
            "explicit redacted clipboard report stays unqualified; pure preview has no disk writer");

        var larger = Capture("project-paged", 'c', 24);
        var paged = ComparisonProjection.Build(new(new(larger, 8), new(b, 1)));
        var first = paged.UnmappedPage(false, 0);
        var last = paged.UnmappedPage(false, int.MaxValue);
        Check(first.Rows.Count == 24 && first.PageCount == 2 &&
              last.Index == 1 && last.Rows is [{ ArtifactId: "extra-23", ExactInspected: false }] &&
              paged.UnmappedPage(true, 1).Rows is [{ ArtifactId: "graph" }] &&
              !paged.PreviewMarkdown().Contains("extra-23", StringComparison.Ordinal),
            "inventory pages are side-local and bounded; wrong SHA remains unqualified and preview stays capped");

        var overBudget = Capture("over-budget", 'e', graphNodeCount: ComparisonProjection.MaxItemsPerSide);
        ComparisonInventory overBudgetReport = ComparisonProjection.Build(
            new(new(overBudget, 9), new(b, 1)));
        Check(overBudgetReport.OverBudget && overBudgetReport.Primary.Nodes == ComparisonProjection.MaxItemsPerSide &&
              overBudgetReport.Primary.Artifacts.Count == 0 && overBudgetReport.Secondary.Artifacts.Count == 0 &&
              overBudgetReport.UnmappedPage(false, 0) is { Rows.Count: 0, PageCount: 0 } &&
              overBudgetReport.PreviewMarkdown().Contains("only count summaries shown", StringComparison.Ordinal),
            "over-budget comparison exposes aggregate counts only and has no artifact pages");

        // Use the existing selected-root capture guard. These are test-local
        // snapshots, not producer receipts or comparable physical measurements.
        var raw = Capture("scope-project", 'a');
        string canonical = new('b', 64), manifest = new('c', 64);
        var root = new StudioCSharpHlsRoot("root-a", "CandidateHwirPublished", "CWHLS0000",
            "TEST ONLY", "same-name", "graph", new string('a', 64), canonical,
            "CandidateOnly", "Unmapped", null, null, "NotRun", "TEST ONLY");
        var design = new StudioCSharpHlsDesignIndex(CSharpHlsDesignIndexReader.Schema,
            new string('d', 64), new string('e', 64), "root-a", [root, root with { RootId = "root-b" }]);
        var scoped = raw with { SelectedCSharpHlsRootId = "root-a",
            CSharpHlsDesignIndex = design, ProjectManifestSha256 = manifest };
        var otherRoot = scoped with { SelectedCSharpHlsRootId = "root-b" };
        var sameRootReport = ComparisonProjection.Build(new(new(scoped, 1), new(scoped, 2)));
        Check(sameRootReport.Primary.RawManifestSha256 == manifest &&
            sameRootReport.Primary.GraphSha256 == new string('a', 64) &&
            sameRootReport.Primary.DeclaredCanonicalHwirSha256 == canonical &&
            sameRootReport.Primary.SelectedRootId == "root-a" &&
            sameRootReport.Primary.ObservedNodes == 1 && sameRootReport.Primary.ObservedEdges == 0,
            "E raw manifest, inspected raw HWIR and declared canonical digest remain separate");
        var crossRoot = ComparisonProjection.Build(new(new(scoped, 1), new(otherRoot, 2)));
        Check(crossRoot.SameExactGraphBytes &&
            crossRoot.RootScope.StartsWith("Incomparable", StringComparison.Ordinal) &&
            crossRoot.Swap().RootScope == crossRoot.RootScope &&
            !crossRoot.PreviewMarkdown().Contains("| Delta", StringComparison.Ordinal),
            "E same raw bytes across different roots never establish a comparable scope");
        var wrongRoot = scoped with { SelectedCSharpHlsRootId = "missing" };
        var unavailable = ComparisonProjection.Build(new(new(scoped, 1), new(wrongRoot, 2)));
        Check(unavailable.Secondary.ObservedNodes is null && unavailable.Secondary.ObservedEdges is null &&
            unavailable.Secondary.DeclaredCanonicalHwirSha256 is null &&
            unavailable.Secondary.SelectedRootId is null && !unavailable.SameExactGraphBytes &&
            unavailable.RootScope.StartsWith("NotEstablished", StringComparison.Ordinal),
            "E invalid root refuses structural measurement rather than displaying zero");
        Check(overBudgetReport.Primary.NotDigestBound is null &&
            overBudgetReport.Primary.ObservedNodes is null && !overBudgetReport.SameExactGraphBytes,
            "E over-budget inspection does not scan graph or claim integrity/count provenance");
        Check(sameRootReport.PreviewMarkdown().Contains("separate domain", StringComparison.Ordinal) &&
            sameRootReport.PreviewMarkdown().Contains("no numeric ranking or delta", StringComparison.Ordinal) &&
            !sameRootReport.PreviewMarkdown().Contains("root-a", StringComparison.Ordinal),
            "E export keeps digest provenance and omits selected root ID");
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            bool cancelled = false;
            try { _ = ComparisonProjection.Build(new(new(scoped, 1), new(scoped, 2)), cts.Token); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "E cancelled comparison does not return a result");
        }

        ComparisonArtifactRow graphRow = report.Primary.Artifacts.Single();
        ReviewBookmarkTarget? bookmark = ReviewBookmarkTarget.Capture(accepted.Primary, graphRow);
        var replacement = Capture("project-a", 'a');
        Check(bookmark is not null && bookmark.IsPinned(accepted.Swap()) &&
              !bookmark.IsPinned(accepted.PinPrimary(replacement, 7)) &&
              !bookmark.IsPinned(accepted.PinPrimary(a, 8)),
            "review bookmark follows an exact pin across swap and orphans on replacement or revision change");
        Check(ReviewBookmarkTarget.Capture(accepted.Primary, graphRow with { Sha256 = new string('f', 64) }) is null &&
              ReviewBookmarkTarget.Capture(accepted.Primary, graphRow with { Bytes = 121 }) is null &&
              ReviewBookmarkTarget.Capture(accepted.PinPrimary(Capture("project-a", 'a', 24), 7).Primary,
                  last.Rows.Single()) is null,
            "review bookmark requires exact admitted SHA and size");
        const string privateNote = "private-review-note";
        Check(ReviewBookmark.Sanitize("\u202E" + privateNote + "\0") == privateNote &&
              ReviewBookmark.Sanitize(new string('x', 401)).Length == ReviewBookmark.MaxNoteLength &&
              !report.PreviewMarkdown().Contains(privateNote, StringComparison.Ordinal),
            "review notes are bounded plain text and the comparison copy has no note input");

        var originalNote = new ReviewBookmark(bookmark!, privateNote);
        ReviewBookmark? edited = originalNote.EditNote(accepted.Swap(), "updated\0");
        Check(edited is { Note: "updated" } && ReferenceEquals(edited.Target, bookmark) &&
              originalNote.Note == privateNote,
            "note editing sanitizes text and retains the exact bookmark target");
        Check(originalNote.EditNote(accepted.PinPrimary(replacement, 7), "updated") is null,
            "orphaned bookmarks reject note edits");

        return count;
    }
}
