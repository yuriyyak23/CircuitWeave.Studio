using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.WinUI.Components.Comparison;

internal static class Program
{
    private static readonly string SourceA = new('a', 64);
    private static readonly string SourceB = new('b', 64);
    private static readonly string IdentityA = new('c', 64);
    private static readonly string IdentityB = new('d', 64);
    private static int passed;

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + message);
        Console.WriteLine("PASS: " + message);
        passed++;
    }

    private static StudioGraphNode Node(string id, string display, string width = "32") =>
        new(id, display, StudioGraphNodeKind.Module, Width: width);

    private static StudioWorkspaceSession Session(string project, string sourceDigest,
        params (StudioGraphNode Node, string Digest, string Symbol)[] entries)
    {
        var nodes = entries.Select(x => x.Node).ToArray();
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, project,
            nodes.FirstOrDefault()?.Id ?? "none", project, nodes, Array.Empty<StudioGraphEdge>(),
            new StudioProvenance(sourceDigest, null, null, null, null, null),
            StudioDocumentTrust.StructuralOnly);
        var mappings = entries.Select(x => new StudioImportedSourceMapping(
            x.Node.Id, new StudioSourceLocation("repo", "commit", "src/cpu.cs", 1, 1, x.Symbol),
            "assembly", x.Digest, "module")).ToArray();
        var map = new StudioImportedSourceMap(StudioContractVersions.SourceMap, project,
            "complete", mappings);
        var manifest = new StudioProjectManifest(StudioContractVersions.Project, project,
            project, Array.Empty<StudioArtifactReference>());
        return new StudioWorkspaceSession("/immutable/" + project + ".json", manifest, graph,
            Array.Empty<StudioArtifactInspection>(), map, null, null, null, Array.Empty<string>());
    }

    private static void Main()
    {
        Check(ComparisonPair.Empty.Primary is null && ComparisonPair.Empty.Report is null,
            "NoProject never invents a comparison");

        var left = Session("L", SourceA, (Node("left-id", "same-name"), IdentityA, "sym"));
        var right = Session("R", SourceA, (Node("right-id", "same-name", "64"), IdentityA, "sym"));
        var exact = ComparisonProjection.Build(left, right);
        Check(exact.HasCompleteSharedSourceScope, "matching exact scope explicitly admitted");
        Check(exact.Entries.Count(e => e.Kind == "Node" && e.Status == "Changed") == 1,
            "changed width is a structural observation, not name guessing");
        var matching = exact.Entries.Single(e => e.Kind == "Node");
        Check(matching.PrimaryNodeId == "left-id" && matching.ComparisonNodeId == "right-id",
            "paired navigation uses one accepted source-map identity");

        // Regression: identical exact mapping keys with DIFFERENT source digests
        // previously produced a false paired "Changed" and paired navigation.
        var sameKeyDifferentSource = Session("same-key-different-source", SourceB,
            (Node("other-source-id", "same-name", "64"), IdentityA, "sym"));
        var mismatchedDigest = ComparisonProjection.Build(left, sameKeyDifferentSource);
        Check(!mismatchedDigest.HasCompleteSharedSourceScope &&
            mismatchedDigest.Entries.Where(e => e.Kind == "Node").All(e =>
                e.Status == "Unmapped" && (e.PrimaryNodeId is null || e.ComparisonNodeId is null)),
            "same mapping key with different source digest is unrelated, never paired");
        var unrelatedPair = ComparisonPair.Empty.PinPrimary(left).Attach(1,
            sameKeyDifferentSource, mismatchedDigest);
        Check(ReferenceEquals(unrelatedPair, unrelatedPair.Select(true, "left-id", true, 2)),
            "unrelated snapshots reject paired navigation");

        var missingGraphDigest = left with
        {
            Graph = left.Graph with { Provenance = null }
        };
        var withoutProvenance = ComparisonProjection.Build(missingGraphDigest, right);
        Check(withoutProvenance.Entries.All(e => e.Status == "Unmapped"),
            "missing source digest is not an accepted cross-snapshot identity");

        var wrongSourceMapId = right with
        {
            SourceMap = right.SourceMap! with { SnapshotId = "unrelated-id" }
        };
        Check(ComparisonProjection.Build(left, wrongSourceMapId).Entries
            .All(e => e.Status == "Unmapped"),
            "source map snapshot ID must be independently bound to its own publication");

        var noScopeRight = Session("other", SourceB,
            (Node("other-id", "same-name"), IdentityB, "another"));
        var unrelated = ComparisonProjection.Build(left, noScopeRight);
        Check(!unrelated.HasCompleteSharedSourceScope &&
            unrelated.Entries.All(e => e.Status == "Unmapped"),
            "same display name across unrelated snapshots is never matched or Removed");

        var duplicate = Session("duplicate", SourceA,
            (Node("one", "same"), IdentityA, "sym"),
            (Node("two", "same"), IdentityA, "sym"));
        var ambiguous = ComparisonProjection.Build(duplicate, right);
        Check(ambiguous.Entries.Any(e => e.Status == "Ambiguous") &&
            ambiguous.Entries.All(e => e.PrimaryNodeId is null ||
                e.Status != "Ambiguous" || e.ComparisonNodeId is null),
            "1:N identity is ambiguous and never accepts paired navigation");

        var malformed = Session("malformed", SourceA, (Node("broken", "same"), "bad-sha", "sym"));
        var broken = ComparisonProjection.Build(malformed, right);
        Check(broken.Entries.Any(e => e.Status == "Unmapped") &&
            broken.Entries.All(e => e.Status != "Changed"),
            "non-SHA source identity cannot produce a matched change");

        var positionedLeft = left with
        {
            Graph = left.Graph with
            {
                Nodes = [left.Graph.Nodes[0] with
                {
                    Source = new StudioSourceLocation("repo", "commit", "src/cpu.cs", 5, 1, "sym")
                }]
            }
        };
        var positionedRight = right with
        {
            Graph = right.Graph with
            {
                Nodes = [right.Graph.Nodes[0] with
                {
                    Source = new StudioSourceLocation("repo", "commit", "src/cpu.cs", 9, 1, "sym"),
                    Width = "32"
                }]
            }
        };
        Check(ComparisonProjection.Build(positionedLeft, positionedRight).Entries
            .Any(e => e.Kind == "Node" && e.Status == "Changed"),
            "changed captured source position is visibly a structural record change");

        var manifestLeft = Session("same-project", SourceA,
            (Node("L-rtl", "same"), IdentityA, "sym"));
        var manifestRight = Session("same-project", SourceA,
            (Node("R-rtl", "same"), IdentityA, "sym"));
        var artifactLeft = new StudioArtifactReference(
            "rtl-candidate", StudioArtifactKind.SystemVerilog, "old.sv",
            Sha256: SourceA, ByteLength: 12, MediaType: "text/plain");
        var artifactRight = artifactLeft with { RelativePath = "new.sv" };
        StudioWorkspaceSession WithArtifact(StudioWorkspaceSession session, StudioArtifactReference artifact) =>
            session with
            {
                Project = session.Project with { Artifacts = [artifact] },
                Artifacts = [new StudioArtifactInspection(artifact,
                    "/accepted/" + artifact.RelativePath, SourceA, true, 12)]
            };
        var artifactDiff = ComparisonProjection.Build(
            WithArtifact(manifestLeft, artifactLeft),
            WithArtifact(manifestRight, artifactRight));
        Check(artifactDiff.Entries.Count(e => e.Kind == "Artifact" && e.Status == "Changed") == 1,
            "byte-identical artifact with changed declared path is metadata Changed, not Unchanged");

        var badDeclared = artifactRight with { Sha256 = SourceB };
        var unqualifiedArtifactDiff = ComparisonProjection.Build(
            WithArtifact(manifestLeft, artifactLeft),
            WithArtifact(manifestRight, badDeclared));
        Check(unqualifiedArtifactDiff.Entries.Where(e => e.Kind == "Artifact")
                .All(e => e.Status == "Unmapped"),
            "mismatched declared-versus-observed digest cannot admit an artifact match");

        var codeLeft = left with
        {
            RtlPreviews = [new StudioRtlPreview("primary-rtl", "/immutable/primary.sv",
                SourceA, true, 8, "module a", null)]
        };
        var codeRight = right with
        {
            RtlPreviews = [new StudioRtlPreview("comparison-rtl", "/immutable/comparison.sv",
                SourceB, true, 8, "module b", null)]
        };
        var codePair = ComparisonPair.Empty.PinPrimary(codeLeft).Attach(1, codeRight,
                ComparisonProjection.Build(codeLeft, codeRight))
            .SelectCode(true, "primary-rtl", 2)
            .SelectCode(false, "comparison-rtl", 2);
        Check(codePair.PrimaryCodeArtifactId == "primary-rtl" &&
            codePair.ComparisonCodeArtifactId == "comparison-rtl",
            "RTL selection is independent for each captured publication");
        Check(ReferenceEquals(codePair, codePair.SelectCode(true, "unknown-artifact", 2)) &&
            ReferenceEquals(codePair, codePair.SelectCode(true, "primary-rtl", 1)),
            "code selection rejects unadmitted IDs and stale-revision actions");
        var swappedCode = codePair.Swap();
        Check(swappedCode.PrimaryCodeArtifactId == "comparison-rtl" &&
            swappedCode.ComparisonCodeArtifactId == "primary-rtl",
            "code preview selection follows source session during side swap");

        var pair = ComparisonPair.Empty.PinPrimary(left).Attach(1, right, exact);
        Check(pair.Report is not null && pair.Revision == 2, "second independently accepted session attached");
        var selected = pair.Select(true, "left-id", true, 2);
        Check(selected.PrimaryNodeId == "left-id" && selected.ComparisonNodeId == "right-id",
            "exact paired selection navigates both sides");
        Check(ReferenceEquals(selected, selected.Select(true, "left-id", true, 1)),
            "stale revision callback cannot change selection");
        var warned = selected.WarnFor(left, "STALE");
        Check(warned.PrimaryWarning == "STALE" && warned.ComparisonWarning is null &&
            warned.Revision == selected.Revision + 1,
            "watcher marks only affected publication stale and invalidates callbacks");
        Check(ReferenceEquals(warned, warned.Select(true, "left-id", true, warned.Revision)),
            "stale provenance blocks previously valid exact paired navigation");
        Check(ReferenceEquals(warned, warned.Attach(warned.Revision, right, exact)),
            "stale primary refuses second-side async attach");
        string staleSummary = exact.ExportSummary(left, right,
            warned.PrimaryWarning, warned.ComparisonWarning);
        Check(staleSummary.Contains("STALE / WARNING: STALE", StringComparison.Ordinal) &&
            staleSummary.Contains("NOT VERIFICATION", StringComparison.Ordinal),
            "explicit historical summary contains stale evidence warning");
        Check(ReferenceEquals(warned, warned.WarnFor(left, "changed again")),
            "duplicate watcher signals do not churn comparison revision");
        var swapped = warned.Swap();
        Check(ReferenceEquals(swapped.Primary, right) &&
            swapped.PrimaryNodeId == "right-id" &&
            swapped.ComparisonNodeId == "left-id" &&
            swapped.ComparisonWarning == "STALE",
            "swap preserves independent selection and stale provenance");
        Check(swapped.Clear().Report is null && ReferenceEquals(swapped.Clear().Primary, null),
            "reset frees both captured session references");
        Check(swapped.Report!.PrimaryModules == exact.ComparisonModules &&
            swapped.Report.ComparisonModules == exact.PrimaryModules,
            "swap correctly reverses independent module counts");
        Check(ReferenceEquals(swapped, swapped.Attach(1, left, exact)),
            "late completion from prior revision is ignored");

        var largeA = Enumerable.Range(0, 884)
            .Select(i => (Node("A" + i, "N" + i), IdentityA, "symbol" + i)).ToArray();
        var largeB = Enumerable.Range(0, 884)
            .Select(i => (Node("B" + i, "N" + i), IdentityA, "symbol" + i)).ToArray();
        var report884 = ComparisonProjection.Build(Session("P", SourceA, largeA),
            Session("Q", SourceA, largeB));
        Check(!report884.OverBudget && report884.Entries.Count == 884 &&
            report884.PrimaryModules == 884 && report884.ComparisonModules == 884 &&
            report884.Entries.All(e => e.Status == "Unchanged"),
            "884-node accepted mapping remains bounded without fuzzy matches");

        var huge = Enumerable.Range(0, ComparisonProjection.MaxItemsPerSide + 1)
            .Select(i => (Node("H" + i, "N" + i), IdentityA, "symbol" + i)).ToArray();
        var over = ComparisonProjection.Build(Session("Huge", SourceA, huge), right);
        Check(over.OverBudget && over.Entries.Count == 0,
            "over-budget snapshot disables detailed comparison without partial claims");

        Check(exact.PpaReason.Contains("NoComparableData", StringComparison.Ordinal),
            "PPA lacking target/PDK/corner/units never yields comparable delta");
        Check(exact.ExportSummary(left, right).Contains("NOT VERIFICATION", StringComparison.Ordinal),
            "export remains explicitly UI-derived, not independent evidence");

        // Integration regression: a loader must reject an actually mismatched
        // declared artifact SHA before any graph parser can see the bytes.
        string dir = Path.Combine(Path.GetTempPath(), "cw-ux15-integrity-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "graph.hwir.json"), "{\"not a graph\":true}");
            string impossibleSha = new('0', 64);
            File.WriteAllText(Path.Combine(dir, "studio.project.json"),
                $"""
                {
                  "schemaVersion":"cwstudio.project/v1",
                  "projectId":"ux15-wrong-sha",
                  "title":"UX15 integrity rejection fixture",
                  "defaultGraphArtifactId":"graph",
                  "artifacts":[
                    {
                      "id":"graph",
                      "kind":"hardwareIr",
                      "relativePath":"graph.hwir.json",
                      "sha256":"{{impossibleSha}}",
                      "mediaType":"application/json"
                    }
                  ]
                }
                """);
            var rejected = new StudioWorkspaceLoader().OpenAsync(
                Path.Combine(dir, "studio.project.json")).GetAwaiter().GetResult();
            Check(!rejected.Success && rejected.Value is null &&
                (rejected.Error?.Contains("SHA-256 mismatch", StringComparison.OrdinalIgnoreCase) == true),
                "real loader refuses wrong declared SHA before importing an artifact");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        Console.WriteLine("UX15 projection checks passed: " + passed);
    }
}
