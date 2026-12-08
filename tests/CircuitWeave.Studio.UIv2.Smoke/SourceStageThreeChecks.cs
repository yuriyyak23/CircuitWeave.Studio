using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Source;

internal static class SourceStageThreeChecks
{
    /// <summary>
    /// S01-III fixture-only model checks. No live paths, compiler, external processes
    /// or hardware evidence are used, even when a fixture contains an HWIR-looking ID.
    /// </summary>
    public static int Run()
    {
        int count = 0;
        void Check(bool condition, string caseName)
        {
            count++;
            if (!condition) throw new InvalidOperationException("S01-III smoke failed: " + caseName);
        }

        const string file = "source/Captured/Math.cs";
        const string asm = "Fixture.Assembly";
        const string type = "Fixture.Math";
        const string overloadA = "M:Fixture.Math.Sum(System.Int32)";
        const string overloadB = "M:Fixture.Math.Sum(System.Int64)";
        const string text = "class Math {\r\n  int Sum(int x) => x;\r\n  long Sum(long x) => x;\r\n}";
        const string hashA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string hashB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string hashC = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";

        StudioSourceInventorySymbol symbol = new(type, asm, "Class", 2,
            [new StudioSourceInventoryDeclaration(file, 1, 1, 2)],
            [
                new StudioSourceInventoryMember(overloadA, "Method", 1,
                    [new StudioSourceInventoryMemberLocation(file, 2, 3)],
                    BlockingReason: "Unsupported candidate syntax; producer-reported",
                    ProducerStageStatus: new StudioProducerStageStatus(
                        "Observed", "Unknown", "NotRun", "NotRun", "NotRun", "Unknown")),
                new StudioSourceInventoryMember(overloadB, "Method", 0,
                    [new StudioSourceInventoryMemberLocation(file, 3, 3)])
            ]);
        StudioSourceInventory inventory = new(
            "TEST-ONLY", "TEST-ONLY", hashA, [symbol],
            CapturedSourceFiles: [new StudioCapturedSourceFile(file, hashC, 66)]);
        var inventoryArt = new StudioArtifactReference("inventory",
            StudioArtifactKind.SourceInventory, "only-test.json", hashA, 90);
        var captureArt = new StudioArtifactReference("capture",
            StudioArtifactKind.CapturedSources, "captured-test.json", hashB, 900);
        var manifest = new StudioProjectManifest(StudioContractVersions.Project,
            "test-p", "TEST-ONLY no hardware", [inventoryArt, captureArt]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
            "test-p", "root", "TEST-ONLY", [], [],
            Trust: StudioDocumentTrust.StructuralOnly);
        StudioWorkspaceSession session = new("TEST-ONLY/studio.project.json",
            manifest, graph,
            [
                new StudioArtifactInspection(inventoryArt, "TEST-ONLY/only-test.json", hashA, true, 90),
                new StudioArtifactInspection(captureArt, "TEST-ONLY/captured-test.json", hashB, true, 900)
            ],
            null, null, null, null, [],
            SourceInventory: inventory,
            CapturedSourceTexts: new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { [file] = text },
            SourceDependencies: new Dictionary<string, IReadOnlyList<StudioObservedDependency>>
            {
                [asm + "|" + type + "|" + overloadA] =
                [
                    new StudioObservedDependency("reads", "Fixture.Foo", asm, file, 2, 12)
                ]
            });

        var index = SourceWorkspaceIndex.Create(session.SourceInventory, session.CapturedSourceTexts);
        var weakIndex = SourceWorkspaceIndex.ForAcceptedSession(session);
        Check(ReferenceEquals(weakIndex, SourceWorkspaceIndex.ForAcceptedSession(session)),
            "same accepted session reuses exact source index across stage remounts");
        Check(!ReferenceEquals(weakIndex, SourceWorkspaceIndex.ForAcceptedSession(session with { })),
            "new accepted session object cannot silently reuse previous source index");
        var entry = index.FindExact(asm, type, overloadA).Single();
        var otherOverload = index.FindExact(asm, type, overloadB).Single();
        Check(ReferenceEquals(index.OpenText(entry), index.OpenText(otherOverload)),
            "same accepted file shared across different overloads; avoid repeated heavy decoding");
        Check(index.OpenText(entry) is not null &&
            index.OpenText(entry)!.Sha256 == hashC,
            "cached file preserves original raw digest scope");
        SourceSymbolFacts facts = SourceSymbolFacts.Capture(session, 7, entry, stale: false);
        Check(facts.Availability == SourceFactsAvailability.Available &&
            facts.CanCopy && facts.Dependencies.Count == 1,
            "exact accepted inventory yields one source-only dependency");
        bool RefusedFacts(StudioWorkspaceSession candidate, SourceOutlineEntry selected, long revision = 7)
        {
            var refused = SourceSymbolFacts.Capture(candidate, revision, selected, false);
            return refused.Availability != SourceFactsAvailability.Available &&
                refused.EntryKey is null && !refused.CanCopy && refused.Properties.Count == 0 &&
                refused.Dependencies.Count == 0 && !refused.DependenciesPublished &&
                refused.CopyText() == "" && refused.FilterDependencies("Fixture").Count == 0;
        }

        Check(RefusedFacts(session, otherOverload with { Key = entry.Key }) &&
            RefusedFacts(session, entry with { Key = otherOverload.Key }) &&
            RefusedFacts(session, entry with { Key = "unknown" }) &&
            RefusedFacts(session, entry with { Kind = "foreign" }),
            "swapped and forged entries cannot expose or copy source-only observations");
        Check(RefusedFacts(session, entry, -1), "invalid accepted revision cannot expose facts");
        Check(RefusedFacts(session with
        {
            Project = manifest with { Artifacts = [captureArt] }
        }, entry), "orphan inventory inspection cannot expose facts");
        Check(RefusedFacts(session with
        {
            Project = manifest with { Artifacts = [inventoryArt with { RelativePath = "foreign.json" }, captureArt] }
        }, entry), "changed inventory reference cannot borrow inspection");
        var foreignRole = inventoryArt with { Kind = StudioArtifactKind.HardwareIr };
        Check(RefusedFacts(session with
        {
            Project = manifest with { Artifacts = [inventoryArt, captureArt, foreignRole] }
        }, entry) && RefusedFacts(session with
        {
            Artifacts = [.. session.Artifacts, session.Artifacts[0] with { Artifact = foreignRole }]
        }, entry), "cross-role manifest and inspected IDs refuse facts");
        Check(RefusedFacts(session with
        {
            Project = manifest with { Artifacts = [inventoryArt, captureArt, inventoryArt with { Id = "other-inventory" }] }
        }, entry), "multiple manifest inventory roles refuse facts");
        var inventoryOnly = session with
        {
            Project = manifest with { Artifacts = [inventoryArt] },
            Artifacts = [session.Artifacts[0]],
            CapturedSourceTexts = null
        };
        var inventoryEntry = SourceWorkspaceIndex.ForAcceptedSession(inventoryOnly)
            .FindExact(asm, type, overloadA).Single();
        var inventoryFacts = SourceSymbolFacts.Capture(inventoryOnly, 7, inventoryEntry, false);
        Check(inventoryFacts.Availability == SourceFactsAvailability.Available &&
            inventoryEntry.TextState == SourceTextState.InventoryOnly && inventoryFacts.CanCopy &&
            inventoryFacts.Dependencies.Count == 1,
            "exact inventory-only observations do not require captured text");
        Check(RefusedFacts(inventoryOnly, entry),
            "old captured-text entry cannot silently become an inventory-only selection");

        var manyDependencies = session with
        {
            SourceDependencies = new Dictionary<string, IReadOnlyList<StudioObservedDependency>>
            {
                [asm + "|" + type + "|" + overloadA] = Enumerable.Range(1, 40)
                    .Select(i => new StudioObservedDependency("reads", "Fixture.Foo", asm, file, i, 12))
                    .ToArray(),
                [asm + "|" + type + "|" + overloadB] = []
            }
        };
        var boundedFacts = SourceSymbolFacts.Capture(manyDependencies, 7, entry, false);
        Check(boundedFacts.DependenciesPartial && boundedFacts.DependencyPageCount == 4 &&
            boundedFacts.DependencyPage(0).Select(d => d.Line).SequenceEqual(Enumerable.Range(1, 8)) &&
            boundedFacts.DependencyPage(3).Select(d => d.Line).SequenceEqual(Enumerable.Range(25, 8)) &&
            boundedFacts.DependencyPage(4).Count == 0,
            "source dependencies paginate the bounded producer observations without inventing extra rows");
        Check(boundedFacts.FilterDependencies("  fixture.foo ").Count == 32 &&
            boundedFacts.FilterDependencies("READS").First().Line == 1 &&
            boundedFacts.FilterDependencies(file).Last().Line == 32 &&
            boundedFacts.FilterDependencies("not published").Count == 0,
            "dependency filtering is case-insensitive and stays inside the admitted bounded rows");
        Check(boundedFacts.FilterDependencies(new string('x', 129)).Count == 0 &&
            SourceSymbolFacts.Capture(manyDependencies, 7, entry, true)
                .FilterDependencies("Fixture").Count == 0,
            "oversize and stale dependency filters cannot surface observations");
        var emptyFacts = SourceSymbolFacts.Capture(manyDependencies, 7, otherOverload, false);
        var missingFacts = SourceSymbolFacts.Capture(session, 7, otherOverload, false);
        Check(emptyFacts.DependenciesPublished && emptyFacts.DependencyPageCount == 0 &&
            !missingFacts.DependenciesPublished && missingFacts.DependencyPageCount == 0,
            "published empty and absent dependency observations remain distinct");
        Check(facts.Properties.Any(p => p.Label == "Observed blocked reason" &&
            p.Value.StartsWith("Unsupported candidate syntax", StringComparison.Ordinal)),
            "producer blocking reason displayed without rewriting verdict");
        Check(facts.Properties.Any(p => p.Label.Contains("HWIR") &&
            p.Value.Contains("Unknown", StringComparison.Ordinal)),
            "producer HWIR status remains unqualified");
        Check(facts.CopyText().Contains("SOURCE-ONLY OBSERVATIONS / UNQUALIFIED") &&
            facts.CopyText().Contains("Roslyn member admission: Unknown") &&
            facts.CopyText().Contains("S01-C-MEMBER-RELATION-UNPUBLISHED"),
            "copy text cannot claim Roslyn admission or accepted HWIR mapping");
        Check(SourceSymbolFacts.Capture(session, 7, entry, true).Availability ==
            SourceFactsAvailability.Stale, "refused refresh blocks fresh facts");
        Check(SourceSymbolFacts.Capture(null, 7, entry, false).Availability ==
            SourceFactsAvailability.NoProject, "no project no facts");
        Check(SourceSymbolFacts.Capture(session with { SourceInventory = null }, 7, entry, false)
            .Availability == SourceFactsAvailability.NoInventory, "inventory absent");

        Check(SourceSymbolFacts.Capture(session with
        {
            Artifacts = [
                session.Artifacts[0] with { ActualSha256 = hashB },
                session.Artifacts[1]
            ]
        }, 7, entry, false).Availability == SourceFactsAvailability.Unsupported,
            "wrong inspected inventory SHA cannot authorize facts");
        Check(SourceSymbolFacts.Capture(session with
        {
            Artifacts = [session.Artifacts[1]]
        }, 7, entry, false).Availability == SourceFactsAvailability.Unsupported,
            "no individually inspected inventory no facts");

        StudioSourceInventory dupeMembers = inventory with
        {
            Symbols = [symbol with
            {
                Members = [symbol.Members![0], symbol.Members[0]]
            }]
        };
        Check(SourceSymbolFacts.Capture(session with { SourceInventory = dupeMembers },
            7, entry, false).Availability == SourceFactsAvailability.Ambiguous,
            "duplicate overload identity cannot show facts");

        StudioSourceInventory dupeSource = inventory with
        {
            CapturedSourceFiles = [inventory.CapturedSourceFiles![0],
                inventory.CapturedSourceFiles[0]]
        };
        Check(SourceSymbolFacts.Capture(session with { SourceInventory = dupeSource },
            7, entry, false).Availability == SourceFactsAvailability.Ambiguous,
            "ambiguous file source identity denied");
        var foreign = entry with { Assembly = "Other.Assembly" };
        Check(SourceSymbolFacts.Capture(session, 7, foreign, false).Availability ==
            SourceFactsAvailability.Ambiguous, "foreign assembly cannot borrow selected facts");
        Check(SourceSymbolFacts.Capture(session, 7,
            entry with { Line = 999 }, false).Availability == SourceFactsAvailability.Ambiguous,
            "unpublished coordinate cannot authorize facts");

        // Legacy SourceDependencies joined (assembly|type|member) strings. A
        // delimiter collision is not a valid exact source-only relation.
        StudioSourceInventorySymbol collision = new("Math", "Fixture.Assembly|Fixture",
            "Class", 1, [new StudioSourceInventoryDeclaration(file, 1, 1, 1)],
            [new StudioSourceInventoryMember(overloadA, "Method", 1,
                [new StudioSourceInventoryMemberLocation(file, 2, 3)])]);
        StudioSourceInventory conflicting = inventory with { Symbols = [symbol, collision] };
        // An exact key collision can be constructed using (A|B,C,D) versus (A,B|C,D).
        string member = "M";
        var t1 = new StudioSourceInventorySymbol("C", "A|B", "Class", 1,
            [new StudioSourceInventoryDeclaration(file, 1, 1, 1)],
            [new StudioSourceInventoryMember(member, "Method", 1,
                [new StudioSourceInventoryMemberLocation(file, 2, 3)])]);
        var t2 = new StudioSourceInventorySymbol("B|C", "A", "Class", 1,
            [new StudioSourceInventoryDeclaration(file, 1, 1, 1)],
            [new StudioSourceInventoryMember(member, "Method", 1,
                [new StudioSourceInventoryMemberLocation(file, 2, 3)])]);
        var collisionSession = session with { SourceInventory = conflicting with
            { Symbols = [t1, t2] } };
        var collisionEntry = SourceWorkspaceIndex.Create(collisionSession.SourceInventory,
            collisionSession.CapturedSourceTexts).FindExact("A|B", "C", member).Single();
        Check(SourceSymbolFacts.Capture(collisionSession, 7, collisionEntry, false)
            .Availability == SourceFactsAvailability.Ambiguous,
            "colliding legacy pipe dependency key blocks wrong-member observations");

        // Tab switching is a presentation transition, NOT a new accepted revision.
        SourceEditorUiState initial = SourceEditorUiState.Initial("test-p", 7);
        SourceEditorUiState edited = initial.Select(entry).ForQuery("Sum").GoTo(27, 4)
            with { OutlineVisible = false, FactsVisible = true, CompareOpen = true };
        Check(edited.IsCurrent("test-p", 7) &&
            edited.SelectedKey == entry.Key && edited.CodeQuery == "Sum" &&
            edited.ActiveLine == 27 && !edited.OutlineVisible &&
            edited.FactsVisible && edited.CompareOpen,
            "unmounted/recreated stage retains editor context in shell");
        Check(!edited.IsCurrent("test-p", 8) &&
            !edited.IsCurrent("other", 7), "old state cannot match new project/revision");
        SourceEditorUiState refreshed = edited.NewAcceptedRevision("test-p", 8);
        Check(refreshed.IsCurrent("test-p", 8) && refreshed.SelectedKey is null &&
            refreshed.CodeQuery == "" && refreshed.FirstLine == 1 &&
            !refreshed.FactsVisible && !refreshed.CompareOpen,
            "new accepted revision resets all mutable editor selection");
        Check(edited.ForQuery(new string('x', 250)).CodeQuery.Length == 128,
            "literal search text is bounded before storing UI state");

        // Cache has a four-document budget and is scoped to one accepted index;
        // evicted documents must be re-indexed only from the retained decoded capture.
        var fileNames = Enumerable.Range(0, 6)
            .Select(i => "captured/Synthetic" + i + ".cs").ToArray();
        var fileSymbols = fileNames.Select((path, i) =>
            new StudioSourceInventorySymbol("Fixture.Type" + i, asm, "Class", 0,
                [new StudioSourceInventoryDeclaration(path, 1, 1, 0)])).ToArray();
        var fileInventory = inventory with
        {
            Symbols = fileSymbols,
            CapturedSourceFiles = fileNames.Select(p =>
                new StudioCapturedSourceFile(p, hashC, 12)).ToArray()
        };
        var decodedFiles = fileNames.ToDictionary(p => p, p => "class X {}");
        var cachedIndex = SourceWorkspaceIndex.Create(fileInventory, decodedFiles);
        var exactFiles = cachedIndex.Entries.Where(e => !e.IsMember).ToArray();
        var firstDocument = cachedIndex.OpenText(exactFiles[0]);
        foreach (var fileEntry in exactFiles.Skip(1))
            Check(cachedIndex.OpenText(fileEntry) is not null,
                "all independently published captured files remain viewable");
        Check(!ReferenceEquals(firstDocument, cachedIndex.OpenText(exactFiles[0])),
            "cache evicts LRU after four distinct accepted files");

        // The index must remain bounded without fake omission of accepted content.
        StudioSourceInventorySymbol[] many = Enumerable.Range(0,
            SourceWorkspaceIndex.MaximumEntries + 5).Select(i =>
            new StudioSourceInventorySymbol("Demo.Type" + i.ToString("D5"),
                "TEST.Asm", "Class", 0,
                [new StudioSourceInventoryDeclaration(file, 1, 1, 0)])).ToArray();
        var dense = SourceWorkspaceIndex.Create(inventory with { Symbols = many }, null);
        Check(dense.Truncated && dense.Entries.Count == SourceWorkspaceIndex.MaximumEntries,
            "25,000-entry cap is explicitly surfaced, not treated as a complete inventory");
        return count + SourceStageFourChecks.Run();
    }
}
