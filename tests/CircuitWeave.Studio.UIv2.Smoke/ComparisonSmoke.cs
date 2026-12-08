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
        // HWIR admission and RTL disposition are independent. Named arguments
        // prevent the diagnostic code slot from being mistaken for RtlStatus.
        var root = new StudioCSharpHlsRoot(
            RootId: "root-a", Status: "CandidateHwirPublished", Code: "CWHLS0000",
            Message: "TEST ONLY", ModuleName: "same-name", HwirArtifactId: "graph",
            HwirSha256: new string('a', 64), CanonicalHwirSha256: canonical,
            RtlStatus: "NotRun", RtlMapping: "Unmapped", RtlArtifactId: null,
            RtlSha256: null, RtlCode: "CWHLS2100", RtlMessage: "TEST ONLY");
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

        // Stage observations are scoped artifact identities, not replay receipts.
        var rtlRef = new StudioArtifactReference("rtl", StudioArtifactKind.SystemVerilog,
            "private-rtl.sv", new string('f', 64), 8);
        var mlirRef = new StudioArtifactReference("mlir", StudioArtifactKind.Mlir,
            "private-mlir.mlir", new string('e', 64), 9);
        StudioArtifactInspection Inspect(StudioArtifactReference item) =>
            new(item, "TEST-ONLY/" + item.RelativePath, item.Sha256!, true, item.ByteLength!.Value);
        var stageRoot = root with { RtlArtifactId = rtlRef.Id, RtlSha256 = rtlRef.Sha256,
            RtlStatus = "CandidateOnly", RtlCode = "CWHLS0000" };
        var stageSession = scoped with {
            Project = scoped.Project with { Artifacts = [.. scoped.Project.Artifacts, rtlRef, mlirRef] },
            Artifacts = [.. scoped.Artifacts, Inspect(rtlRef), Inspect(mlirRef)],
            CSharpHlsDesignIndex = design with { Roots = [stageRoot, root with { RootId = "root-b" }] }
        };
        ComparisonSideInventory StageSide(StudioWorkspaceSession session) =>
            ComparisonProjection.Build(new(new(session, 1), new(session, 2))).Primary;
        ComparisonStageObservation Stage(ComparisonSideInventory side, string name) =>
            side.StageObservations.Single(row => row.Stage == name);
        var observations = StageSide(stageSession);
        Check(observations.StageObservations.Count == 8 &&
            Stage(observations, "HWIR").Scope == "Selected root only" &&
            Stage(observations, "RTL") is { ArtifactCount: 1, ArtifactId: "rtl", Bytes: 8 } &&
            Stage(observations, "RTL").RawSha256 == rtlRef.Sha256 &&
            Stage(observations, "Optimization").Scope == "Publication-wide only" &&
            Stage(observations, "Physical").ArtifactCount is null,
            "E stage inventory exposes only exact scoped artifact facts");
        // Every negative case keeps root-a's valid RTL in the publication.
        // None may borrow that artifact or report zero as a measured result.
        static bool NoSelectedRtl(ComparisonStageObservation row, string state) =>
            row.Scope == "Selected root only" && row.State == state &&
            row.ArtifactCount is null && row.ArtifactId is null &&
            row.RawSha256 is null && row.Bytes is null;

        var otherSession = stageSession with { SelectedCSharpHlsRootId = "root-b" };
        var otherStages = StageSide(otherSession);
        Check(otherStages.SelectedRootId == "root-b" &&
            NoSelectedRtl(Stage(otherStages, "RTL"), "Producer-declared NotRun; no selected RTL bytes"),
            "E missing selected root RTL never falls back to another publication artifact");

        var refusedRoot = root with { RootId = "root-b", RtlStatus = "Refused", RtlCode = "CWHLS2105" };
        var refusedStages = StageSide(otherSession with {
            CSharpHlsDesignIndex = design with { Roots = [stageRoot, refusedRoot] }
        });
        Check(refusedStages.SelectedRootId == "root-b" &&
            NoSelectedRtl(Stage(refusedStages, "RTL"), "Producer-declared Refused; no selected RTL bytes"),
            "E producer-declared refusal remains distinct from NotRun");

        // Deliberately invalid in-memory DTO: the ordinary loader would reject
        // CandidateOnly without a pinned RTL artifact. Projection must fail closed too.
        var inconsistentRoot = root with { RootId = "root-b", RtlStatus = "CandidateOnly" };
        var inconsistentStages = StageSide(otherSession with {
            CSharpHlsDesignIndex = design with { Roots = [stageRoot, inconsistentRoot] }
        });
        Check(NoSelectedRtl(Stage(inconsistentStages, "RTL"), "NotEstablished"),
            "E contradictory CandidateOnly without RTL pins never becomes NotRun or borrows RTL");

        var missingRootStages = StageSide(stageSession with { SelectedCSharpHlsRootId = "missing" });
        Check(missingRootStages.SelectedRootId is null &&
            NoSelectedRtl(Stage(missingRootStages, "RTL"), "NotEstablished"),
            "E missing root cannot inherit publication RTL");

        var duplicateRoot = root with { RootId = "root-b" };
        var duplicateRootStages = StageSide(otherSession with {
            CSharpHlsDesignIndex = design with { Roots = [stageRoot, duplicateRoot, duplicateRoot] }
        });
        Check(duplicateRootStages.SelectedRootId is null &&
            NoSelectedRtl(Stage(duplicateRootStages, "RTL"), "NotEstablished"),
            "E ambiguous root cannot inherit publication RTL");

        var unpinnedRoot = root with { RootId = "root-b", RtlStatus = "CandidateOnly",
            RtlArtifactId = "missing-rtl", RtlSha256 = rtlRef.Sha256 };
        var unpinnedStages = StageSide(otherSession with {
            CSharpHlsDesignIndex = design with { Roots = [stageRoot, unpinnedRoot] }
        });
        Check(NoSelectedRtl(Stage(unpinnedStages, "RTL"), "NotEstablished"),
            "E missing selected RTL artifact cannot be substituted by identical digest on another ID");
        var driftStages = StageSide(stageSession with {
            Artifacts = [.. scoped.Artifacts, Inspect(rtlRef) with { ActualSha256 = canonical }, Inspect(mlirRef)]
        });
        Check(Stage(driftStages, "RTL").ArtifactCount is null &&
            Stage(driftStages, "RTL").RawSha256 is null, "E selected RTL byte drift refuses provenance");
        var duplicateStages = StageSide(stageSession with {
            Artifacts = [.. stageSession.Artifacts, Inspect(mlirRef) with { Artifact = mlirRef with {
                Kind = StudioArtifactKind.SystemVerilog } }]
        });
        Check(Stage(duplicateStages, "Optimization").ArtifactCount is null,
            "E cross-kind duplicate artifact ID cannot supply stage provenance");
        var missingStages = StageSide(stageSession with { Artifacts = [.. scoped.Artifacts, Inspect(rtlRef)] });
        Check(Stage(missingStages, "Optimization").State == "Ambiguous or unpinned artifact" &&
            Stage(missingStages, "Optimization").ArtifactCount is null &&
            Stage(missingStages, "Verification").State == "NoArtifact",
            "E missing declared inspection differs from absent stage role");
        Check(overBudgetReport.Primary.StageObservations.Count == 0 &&
            overBudgetReport.Secondary.StageObservations.Count == 0,
            "E over-budget sessions do not expose partial stage provenance");
        string stagePreview = ComparisonProjection.Build(new(new(stageSession, 1), new(stageSession, 2)))
            .PreviewMarkdown();
        Check(stagePreview.Contains("Stage artifact observations only", StringComparison.Ordinal) &&
            stagePreview.Contains("Publication-wide only", StringComparison.Ordinal) &&
            !stagePreview.Contains("private-rtl.sv", StringComparison.Ordinal) &&
            !stagePreview.Contains("private-mlir.mlir", StringComparison.Ordinal) &&
            !stagePreview.Contains("root-a", StringComparison.Ordinal),
            "E stage export disclaims execution and excludes paths and root IDs");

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
