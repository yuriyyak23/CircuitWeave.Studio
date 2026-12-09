using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Source;

internal static class SourceStageFourChecks
{
    /// <summary>
    /// S01-IV TEST ONLY: synthetic source container and UI-state transitions.
    /// This is neither a producer capture nor compiler/EDA verification.
    /// </summary>
    public static int Run()
    {
        int checks = 0;
        void Check(bool pass, string name)
        {
            checks++;
            if (!pass) throw new InvalidOperationException("S01-IV smoke failed: " + name);
        }

        const string inventorySha = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string captureSha = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        const string fileSha = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
        const string file = "Capture/Symbol.cs";
        const string memberA = "M:Example.Symbol.Sum(System.Int32)";
        const string memberB = "M:Example.Symbol.Sum(System.Int64)";

        var symbol = new StudioSourceInventorySymbol("Example.Symbol", "Fixture.Assembly", "Class", 2,
            [new StudioSourceInventoryDeclaration(file, 1, 1, 2)],
            [
                new StudioSourceInventoryMember(memberA, "Method", 1,
                    [new StudioSourceInventoryMemberLocation(file, 2, 3)]),
                new StudioSourceInventoryMember(memberB, "Method", 1,
                    [new StudioSourceInventoryMemberLocation(file, 3, 3)])
            ]);
        var inventory = new StudioSourceInventory("TEST-ONLY", "TEST-ONLY", inventorySha,
            [symbol], CapturedSourceFiles: [new StudioCapturedSourceFile(file, fileSha, 100)]);
        var noAdmission = SourceAdmissionProjection.Build(null, stale: false);
        Check(noAdmission.Any(row => row.Label == "Roslyn/Csc admission" && row.Value == "Not established") &&
            noAdmission.Any(row => row.Label == "Inventory disposition" && row.Value == "Not published") &&
            SourceAdmissionProjection.Build(null, stale: true).First().Value == "Stale accepted snapshot",
            "missing or stale source inventory cannot project Roslyn admission or producer status");
        var producerOnlyInventory = inventory with
        {
            ProducerAdmissionDisposition = "incomplete-unqualified",
            ProducerCheckedFiles = 2,
            ProducerRootProjectStatus = "matched",
            ProducerCheckedImports = 1,
            ProducerCheckedImportProjects = 1,
            ProducerImportFileOccurrences = 2,
            GeneratedSourceFiles = [new StudioGeneratedSourceFile("generated/Only.cs", fileSha, 20, "FixtureGenerator", "Only.cs")],
            GeneratedSourceProvenance = new StudioGeneratedSourceProvenance("generator.json", fileSha, captureSha, "opt-in-unqualified"),
            Symbols = [symbol with
            {
                BlockingReason = "source-only unresolved mapping",
                ProducerStageStatus = new("present", "unmapped", "unmapped", "not-run", "not-run", "not-assessed")
            }]
        };
        IReadOnlyList<SourceAdmissionRow> admission = SourceAdmissionProjection.Build(producerOnlyInventory, stale: false);
        Check(admission.Any(row => row.Label == "Inventory disposition" && row.Value == "incomplete-unqualified") &&
            admission.Any(row => row.Label == "Listed input capture" && row.Value.Contains("producer-reported match, unqualified", StringComparison.Ordinal)) &&
            admission.Any(row => row.Label == "Producer-declared type-stage rows" && row.Value.Contains("unqualified", StringComparison.Ordinal)) &&
            admission.Any(row => row.Label == "Generated source provenance" && row.Value.Contains("opt-in-unqualified", StringComparison.Ordinal)) &&
            admission.Any(row => row.Label == "Roslyn/Csc admission" && row.Value == "Not established") &&
            admission.Any(row => row.Label == "Source reachability" && row.Value == "Not established"),
            "bounded source summary separates producer claims from missing Roslyn/reachability admission");
        Check(SourceAdmissionProjection.Build(producerOnlyInventory, stale: true)
                .First().Value == "Stale accepted snapshot" &&
            SourceAdmissionProjection.Build(producerOnlyInventory with { ProducerAdmissionDisposition = "verified" }, false)
                .Single(row => row.Label == "Inventory disposition").Value == "Unknown / unsupported",
            "stale source admission remains stale and unexpected disposition cannot become qualified");
        var invArtifact = new StudioArtifactReference(
            "inventory", StudioArtifactKind.SourceInventory, "fixture-inventory.json", inventorySha, 90);
        var capArtifact = new StudioArtifactReference(
            "captured", StudioArtifactKind.CapturedSources, "fixture-captured.json", captureSha, 200);
        var project = new StudioProjectManifest(StudioContractVersions.Project,
            "fixture-project", "TEST ONLY", [invArtifact, capArtifact]);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "fixture-project",
            "root", "TEST ONLY", [], [], Trust: StudioDocumentTrust.StructuralOnly);
        var session = new StudioWorkspaceSession("TEST-ONLY/studio.project.json",
            project, graph,
            [
                new StudioArtifactInspection(invArtifact, "TEST-ONLY/fixture-inventory.json",
                    inventorySha, true, 90),
                new StudioArtifactInspection(capArtifact, "TEST-ONLY/fixture-captured.json",
                    captureSha, true, 200)
            ], null, null, null, null, [],
            SourceInventory: inventory,
            CapturedSourceTexts: new Dictionary<string, string> { [file] = "class Symbol {}" });

        var hwirArtifact = new StudioArtifactReference(
            "fixture-hwir", StudioArtifactKind.HardwareIr, "fixture-hwir.json", captureSha, 300);
        var bridge = new StudioBridgeProvenance(captureSha, fileSha, inventorySha,
            captureSha, "Capture/Symbol.cs");
        StudioWorkspaceSession bridgeSession = session with
        {
            Project = session.Project with { Artifacts = [.. session.Project.Artifacts, hwirArtifact] },
            Artifacts = [.. session.Artifacts,
                new StudioArtifactInspection(hwirArtifact, "TEST-ONLY/fixture-hwir.json", captureSha, true, 300)],
            BridgeProvenance = bridge
        };
        BridgeHwirDigestComparison bridgeMatch = BridgeHwirDigestProjection.Build(bridgeSession, stale: false);
        Check(bridgeMatch.State == BridgeHwirDigestState.DigestMatch &&
            bridgeMatch.ArtifactId == hwirArtifact.Id &&
            bridgeMatch.Detail.Contains("byte digest only", StringComparison.Ordinal) &&
            !bridgeMatch.Detail.Contains("lineage is established", StringComparison.Ordinal),
            "HardwareBridge digest match is exact to one manifest HWIR artifact and does not claim lineage");
        Check(BridgeHwirDigestProjection.Build(
                bridgeSession with { BridgeProvenance = bridge with { HwirSha256 = inventorySha } }, false).State ==
                BridgeHwirDigestState.DigestMismatch,
            "mismatched HardwareBridge HWIR digest is surfaced against the exact manifest artifact");
        Check(BridgeHwirDigestProjection.Build(bridgeSession with { Artifacts = session.Artifacts }, false).State ==
                BridgeHwirDigestState.Unmapped &&
            BridgeHwirDigestProjection.Build(bridgeSession with { BridgeProvenance = null }, false).State ==
                BridgeHwirDigestState.NotPublished &&
            BridgeHwirDigestProjection.Build(bridgeSession, stale: true).State == BridgeHwirDigestState.Stale,
            "missing HWIR, missing Bridge provenance, and stale accepted session remain distinct");
        StudioArtifactReference secondHwir = hwirArtifact with { Id = "fixture-hwir-2", RelativePath = "other.json" };
        Check(BridgeHwirDigestProjection.Build(bridgeSession with
        {
            Project = bridgeSession.Project with { Artifacts = [.. bridgeSession.Project.Artifacts, secondHwir] },
            Artifacts = [.. bridgeSession.Artifacts,
                new StudioArtifactInspection(secondHwir, "TEST-ONLY/other.json", captureSha, true, 300)]
        }, false).State == BridgeHwirDigestState.Ambiguous,
            "multiple HWIR artifacts do not receive an arbitrary Bridge digest association");
        Check(BridgeHwirDigestProjection.Build(bridgeSession with
        {
            Artifacts = [.. bridgeSession.Artifacts,
                new StudioArtifactInspection(hwirArtifact, "TEST-ONLY/fixture-hwir.json", inventorySha, true, 300)]
        }, false).State == BridgeHwirDigestState.Ambiguous,
            "duplicate manifest HWIR identity fails closed as ambiguous");
        Check(BridgeHwirDigestProjection.Build(bridgeSession with
        {
            Artifacts = [.. bridgeSession.Artifacts,
                new StudioArtifactInspection(hwirArtifact with
                { Kind = StudioArtifactKind.VerificationReport, RelativePath = "fake-report.json" },
                    "TEST-ONLY/fake-report.json", captureSha, true, 300)]
        }, false).State == BridgeHwirDigestState.Ambiguous,
            "same-ID inspection under another kind is surfaced as ambiguous before Bridge comparison");
        Check(BridgeHwirDigestProjection.Build(bridgeSession with
        {
            Artifacts = [.. bridgeSession.Artifacts.Take(2),
                new StudioArtifactInspection(hwirArtifact, "TEST-ONLY/fixture-hwir.json", inventorySha, true, 300)]
        }, false).State == BridgeHwirDigestState.InvalidArtifact,
            "HWIR declared-versus-observed digest mismatch cannot produce a Bridge match");
        Check(BridgeHwirDigestProjection.Build(bridgeSession with
        {
            Project = bridgeSession.Project with
            { Artifacts = bridgeSession.Project.Artifacts.Where(a => a.Id != hwirArtifact.Id).ToArray() }
        }, false).State == BridgeHwirDigestState.InvalidArtifact &&
            BridgeHwirDigestProjection.Build(bridgeSession with
            {
                Project = bridgeSession.Project with
                { Artifacts = [.. bridgeSession.Project.Artifacts,
                    hwirArtifact with { Sha256 = inventorySha }] }
            }, false).State == BridgeHwirDigestState.InvalidArtifact &&
            BridgeHwirDigestProjection.Build(bridgeSession with
            {
                Project = bridgeSession.Project with
                { Artifacts = [.. bridgeSession.Project.Artifacts, hwirArtifact] }
            }, false).State == BridgeHwirDigestState.InvalidArtifact &&
            BridgeHwirDigestProjection.Build(bridgeSession with
            {
                Project = bridgeSession.Project with
                {
                Artifacts = bridgeSession.Project.Artifacts.Select(a => a.Id == hwirArtifact.Id
                    ? hwirArtifact with { Sha256 = new string('e', 64), ByteLength = 0 }
                    : a).ToArray()
                },
                Artifacts = [.. bridgeSession.Artifacts.Take(2),
                    new StudioArtifactInspection(hwirArtifact with
                    { Sha256 = new string('e', 64), ByteLength = 0 },
                        "TEST-ONLY/empty-hwir.json", new string('e', 64), true, 0)]
            }, false).State == BridgeHwirDigestState.InvalidArtifact,
            "Bridge-to-HWIR comparison requires one exact non-empty manifest member, not an orphan or altered entry");

        SourceWorkspaceIndex index = SourceWorkspaceIndex.Create(
            session.SourceInventory, session.CapturedSourceTexts);
        SourceOutlineEntry a = index.FindExact("Fixture.Assembly", "Example.Symbol", memberA).Single();
        SourceOutlineEntry b = index.FindExact("Fixture.Assembly", "Example.Symbol", memberB).Single();
        Check(index.FindUniqueByKey(a.Key) == a &&
            index.FindUniqueByKey("missing-id") is null,
            "O(1) source-key lookup accepts unique exact member only");
        var duplicated = inventory with { Symbols = [symbol, symbol] };
        var duplicateIndex = SourceWorkspaceIndex.Create(
            duplicated, session.CapturedSourceTexts);
        Check(duplicateIndex.FindUniqueByKey(a.Key) is null,
            "duplicate exact source key is never resolved to first matching row");
        SourceDocumentIdentity? ida = SourceDocumentIdentity.Capture(session, 8, a);
        SourceDocumentIdentity? idb = SourceDocumentIdentity.Capture(session, 8, b);
        Check(ida is not null && idb is not null && ida.MemberId != idb.MemberId,
            "exact accepted overloaded source identities available");

        var state = SourceEditorUiState.Initial("fixture-project", 8);
        var opened = state.OpenDocument(ida!, a);
        Check(opened.Documents.Count == 1 &&
            opened.ActiveDocumentKey == SourceOpenDocument.KeyFor(ida!) &&
            opened.SelectedKey == a.Key, "first source opens one typed file tab");
        Check(opened.Documents[0].IsCurrent(session, 8, index),
            "tab revalidates accepted captured source identity");
        Check(!opened.Documents[0].IsCurrent(session, 9, index) &&
            !opened.Documents[0].IsCurrent(session with { SourceInventory = null }, 8, index),
            "tab rejects new revision and missing admitted source inventory");
        Check(opened.OpenDocument(ida! with { Assembly = "Wrong.Assembly" }, a)
            .Documents.Count == 1 &&
            opened.OpenDocument(ida! with { Assembly = "Wrong.Assembly" }, a)
                .ActiveDocumentKey == opened.ActiveDocumentKey,
            "forged assembly-to-member identity cannot open a new tab");
        Check(opened.OpenDocument(ida!, a with { FileSha256 = inventorySha })
            .Notice.Contains("refused", StringComparison.OrdinalIgnoreCase),
            "mismatched producer raw-file digest is refused by pure tab state");
        Check(opened.OpenDocument(ida!, a with { MemberId = memberB })
            .Notice.Contains("refused", StringComparison.OrdinalIgnoreCase),
            "same display file with different full member ID is not a silent join");
        var sameFile = opened.OpenDocument(idb!, b);
        Check(sameFile.Documents.Count == 1 && sameFile.SelectedKey == b.Key &&
            sameFile.Documents[0].Identity.MemberId == memberB,
            "same file, different exact overload reanchors one document, not duplicate tab");
        Check(SourceOpenDocument.KeyFor(ida!) == SourceOpenDocument.KeyFor(idb!),
            "file tab key excludes member display name and includes captured identity");
        Check(SourceOpenDocument.KeyFor(ida! with { Assembly = "Other.Assembly" }) !=
            SourceOpenDocument.KeyFor(ida!) &&
            SourceOpenDocument.KeyFor(ida! with { RawCapturedFileSha256 = inventorySha }) !=
            SourceOpenDocument.KeyFor(ida!) &&
            SourceOpenDocument.KeyFor(ida! with { Revision = 9 }) !=
            SourceOpenDocument.KeyFor(ida!),
            "assembly, raw bytes and revision are all tab-key domains");

        var preserved = sameFile.ForQuery("needle").GoTo(37, 4).RememberActiveDocument();
        var fileTwo = ida! with
        {
            FilePath = "Capture/Other.cs", RawCapturedFileSha256 = inventorySha,
            EntryKey = "other-entry"
        };
        SourceOutlineEntry entryTwo = a with
        {
            Key = "other-entry", File = fileTwo.FilePath, Line = 12,
            FileSha256 = fileTwo.RawCapturedFileSha256
        };
        var two = preserved.OpenDocument(fileTwo, entryTwo);
        Check(two.Documents.Count == 2 && two.CodeQuery == "" && two.ActiveLine == 12,
            "new captured file has independent source search and line");
        var back = two.ActivateDocument(SourceOpenDocument.KeyFor(ida!));
        Check(back.CodeQuery == "needle" && back.ActiveLine == 37 && back.ActiveColumn == 4 &&
            back.SelectedKey == b.Key, "restores previous file-local exact member and cursor");
        Check(back.CycleDocument(false).SelectedKey == entryTwo.Key &&
            back.CycleDocument(false).CycleDocument(true).SelectedKey == b.Key,
            "Ctrl+PageDown and Ctrl+PageUp file tab cycle has reversible order");

        var fileThree = ida! with { FilePath = "Capture/Third.cs", EntryKey = "third" };
        var fileFour = ida! with { FilePath = "Capture/Fourth.cs", EntryKey = "fourth" };
        var full = two.OpenDocument(fileThree, a with
            { Key = "third", File = fileThree.FilePath })
            .OpenDocument(fileFour, a with
            { Key = "fourth", File = fileFour.FilePath });
        Check(full.Documents.Count == SourceOpenDocument.MaximumOpenDocuments,
            "four-file cap");
        var fileFive = ida! with { FilePath = "Capture/Fifth.cs", EntryKey = "fifth" };
        var refused = full.OpenDocument(fileFive, a with
            { Key = "fifth", File = fileFive.FilePath });
        Check(refused.Documents.Count == 4 &&
            refused.ActiveDocumentKey == full.ActiveDocumentKey &&
            refused.Notice.Contains("Close a file", StringComparison.Ordinal),
            "fifth file is refused without silent document eviction");
        var closedInactive = full.CloseDocument(SourceOpenDocument.KeyFor(fileTwo));
        Check(closedInactive.Documents.Count == 3 &&
            closedInactive.ActiveDocumentKey == full.ActiveDocumentKey,
            "closing background tab preserves current file");
        var openedFifth = closedInactive.OpenDocument(fileFive, a with
            { Key = "fifth", File = fileFive.FilePath });
        Check(openedFifth.Documents.Count == 4 &&
            openedFifth.SelectedKey == "fifth", "closed slot can accept next file");
        var closeActive = openedFifth.CloseDocument(openedFifth.ActiveDocumentKey!);
        Check(closeActive.Documents.Count == 3 && closeActive.SelectedKey != "fifth",
            "closing active tab restores another open document");
        var cleared = closeActive;
        foreach (var doc in closeActive.Documents.ToArray())
            cleared = cleared.CloseDocument(doc.Key);
        Check(cleared.Documents.Count == 0 && cleared.ActiveDocumentKey is null &&
            cleared.SelectedKey is null && cleared.CodeQuery == "",
            "closing all tabs clears selected context, leaves metadata preview available");
        Check(two.OpenDocument(ida! with { Revision = 9 }, a).Documents.Count == 2 &&
            two.OpenDocument(ida! with { Revision = 9 }, a).ActiveDocumentKey ==
                two.ActiveDocumentKey,
            "stale revision cannot create a file tab");
        Check(two.NewAcceptedRevision("fixture-project", 9).Documents.Count == 0,
            "accepted new revision drops every source tab");
        Check(two.NewAcceptedRevision("other-project", 9).ActiveDocumentKey is null,
            "cross-project change cannot inherit source tabs");
        const string secondFile = "Capture/Symbol.Partial.cs";
        var secondDeclaration = new StudioSourceInventoryDeclaration(secondFile, 2, 1, 2);
        var partial = symbol with { Declarations = [symbol.Declarations[0], secondDeclaration] };
        var partialSession = session with
        {
            SourceInventory = inventory with
            {
                Symbols = [partial],
                CapturedSourceFiles = [inventory.CapturedSourceFiles![0], new(secondFile, inventorySha, 100)]
            },
            CapturedSourceTexts = new Dictionary<string, string>
            {
                [file] = "partial class Symbol {}",
                [secondFile] = "\npartial class Symbol {}"
            }
        };
        var partialIndex = SourceWorkspaceIndex.ForAcceptedSession(partialSession);
        var leaves = partialIndex.VisibleTree(null, new HashSet<string>())
            .Where(row => row.Level == SourceTreeLevel.Declaration).ToArray();
        var selectedLeaf = leaves.Single(row => row.Entry?.File == secondFile).Entry!;
        var partialIdentity = SourceDocumentIdentity.Capture(partialSession, 8, selectedLeaf);
        Check(leaves.Length == 2 && leaves.Select(row => row.Key).Distinct().Count() == 2 &&
            partialIdentity?.FilePath == secondFile && partialIdentity.RawCapturedFileSha256 == inventorySha &&
            !partialIdentity.IsCurrent(partialSession, 9, selectedLeaf) &&
            SourceDocumentIdentity.Capture(partialSession, 8,
                selectedLeaf with { FileSha256 = fileSha }) is null,
            "partial declaration leaf opens its exact captured path and SHA in the active revision");
        var duplicatePart = partialSession with
        {
            SourceInventory = partialSession.SourceInventory! with
            {
                Symbols = [partial with { Declarations = [..partial.Declarations, secondDeclaration] }]
            }
        };
        var duplicatePartIndex = SourceWorkspaceIndex.ForAcceptedSession(duplicatePart);
        Check(duplicatePartIndex.VisibleTree(secondFile, new HashSet<string>())
                .Count(row => row.Level == SourceTreeLevel.Declaration) == 1 &&
            duplicatePartIndex.FindUniqueByKey(selectedLeaf.Key) is null &&
            SourceDocumentIdentity.Capture(duplicatePart, 8, selectedLeaf) is null,
            "duplicate published declaration coordinate appears once and cannot open a document");
        // Local declared preview fixtures only: never invoke MSBuild or inspect
        // live project directories. Keep the evaluated graph explicitly unknown.
        var previewDirectory = Directory.CreateTempSubdirectory("cw-s01-declared-");
        try
        {
            string solutionPath = Path.Combine(previewDirectory.FullName, "Preview.slnx");
            string projectPath = Path.Combine(previewDirectory.FullName, "Core.csproj");
            File.WriteAllText(projectPath,
                """<Project><ItemGroup Condition="'$(Configuration)' == 'Debug'"><PackageReference Include="Conditional"/></ItemGroup></Project>""");
            var declaredProject = SolutionOutline.Read(projectPath, CancellationToken.None);
            Check(declaredProject.Kind == SolutionNodeKind.Project &&
                declaredProject.Children[0].Label == "Declared dependencies" &&
                declaredProject.Children[0].Children.Single().Label == "Conditional" &&
                declaredProject.Children[1].Label == "C# files on disk" &&
                declaredProject.Children.Any(n => n.Kind == SolutionNodeKind.Notice &&
                    n.Label.Contains("MSBuild not evaluated", StringComparison.Ordinal)),
                "local declared dependency and disk preview never claims evaluated inputs");

            string[] declarations = Enumerable.Range(0, 48)
                .Select(i => i == 0 ? """<Project Path="Core.csproj"/>""" :
                    $"""<Project Path="Missing{i}.csproj"/>""").ToArray();
            File.WriteAllText(solutionPath, "<Solution>" + string.Concat(declarations) + "</Solution>");
            var atLimit = SolutionOutline.Read(solutionPath, CancellationToken.None);
            Check(atLimit.Children.Length == 48 && atLimit.Children[0].Kind == SolutionNodeKind.Project &&
                !atLimit.Children.Any(n => n.Label == "Preview limit reached"),
                "exactly 48 declarations do not imply an omitted tail");

            File.WriteAllText(solutionPath, "<Solution>" + string.Concat(declarations) +
                """<Project Path="./Core.csproj"/></Solution>""");
            var overLimit = SolutionOutline.Read(solutionPath, CancellationToken.None);
            Check(overLimit.Children.Length == 1 && overLimit.Children[0].Kind == SolutionNodeKind.Notice &&
                overLimit.Children[0].Label == "Preview limit reached",
                "duplicate beyond the declaration budget cannot authorize a project prefix");

            File.WriteAllText(solutionPath, """<Other><Project Path="Core.csproj"/></Other>""");
            Check(SolutionOutline.Read(solutionPath, CancellationToken.None).Kind == SolutionNodeKind.Notice,
                "wrong solution XML root cannot produce declared projects");
            File.WriteAllText(projectPath,
                """<Other><ItemGroup><PackageReference Include="Wrong"/></ItemGroup></Other>""");
            Check(SolutionOutline.Read(projectPath, CancellationToken.None).Kind == SolutionNodeKind.Notice,
                "wrong project XML root cannot produce a project preview");
            string unsupported = Path.Combine(previewDirectory.FullName, "Preview.txt");
            File.WriteAllText(unsupported, """Project("{id}") = "Core", "Core.csproj", "{id}" """);
            Check(SolutionOutline.Read(unsupported, CancellationToken.None).Kind == SolutionNodeKind.Notice,
                "unsupported extension cannot be silently interpreted as a solution");
            using var cancelledPreview = new CancellationTokenSource();
            cancelledPreview.Cancel();
            bool cancelledBeforeRead = false;
            try { _ = SolutionOutline.Read(solutionPath, cancelledPreview.Token); }
            catch (OperationCanceledException) { cancelledBeforeRead = true; }
            Check(cancelledBeforeRead, "cancelled declared preview stops before reading");
        }
        finally
        {
            previewDirectory.Delete(recursive: true);
        }
        return checks;
    }
}
