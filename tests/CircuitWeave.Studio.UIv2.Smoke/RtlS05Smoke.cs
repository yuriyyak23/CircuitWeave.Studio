using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Rtl;

// Test-only synthetic fixtures; no hardware claim, native GUI or tool invocation.
internal static class RtlS05Smoke
{
    private static readonly string DigestA = new('a', 64);
    private static readonly string DigestB = new('b', 64);

    public static int Run()
    {
        int checks = 0;
        void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new InvalidOperationException("UIv2 S05 smoke failed: " + label);
        }

        StudioWorkspaceSession Fixture(
            string? text = "module demo;\n  logic a;\r\nendmodule\n",
            string projectId = "test-only",
            string digest = "",
            string? declared = null,
            long? declaredSize = null,
            long size = 35,
            bool declaredDigest = true,
            bool duplicatePreview = false,
            string? reason = null)
        {
            string sha = digest.Length == 0 ? DigestA : digest;
            string path = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "test-only.sv"));
            var reference = new StudioArtifactReference("rtl-candidate",
                StudioArtifactKind.SystemVerilog, "test-only.sv",
                declared ?? sha, declaredSize ?? size);
            var inspection = new StudioArtifactInspection(reference, path, sha, declaredDigest, size);
            var preview = new StudioRtlPreview(reference.Id, path, sha, declaredDigest,
                size, text, reason);
            return new StudioWorkspaceSession("test-only/studio.project.json",
                new StudioProjectManifest(StudioContractVersions.Project, projectId,
                    "Test-only RTL", [reference]),
                new StudioGraphSnapshot(StudioContractVersions.Graph, "test-snapshot",
                    "top", "Test only", [], []),
                [inspection], null, null, null, null, [],
                RtlPreviews: duplicatePreview ? [preview, preview] : [preview]);
        }

        var session = Fixture();
        var withProblems = session with
        {
            Diagnostics = Enumerable.Range(0, RtlProblems.MaxMessages + 1)
                .Select(i => i is < 11 or RtlProblems.MaxMessages ? $"Producer warning {i}" : "Note")
                .ToArray()
        };
        var problemPage = RtlProblems.Query(withProblems, false, "WARNING", int.MaxValue);
        Check(problemPage.Truncated && problemPage.Matches == 11 &&
              problemPage.Index == 1 && problemPage.Rows is [{ Index: 10 }],
            "diagnostics filter preserves order and clamps to the last bounded page");
        Check(RtlProblems.Query(withProblems, true, "warning", 0).Rows.Count == 0 &&
              RtlProblems.Query(withProblems, false, new string('a', RtlProblems.MaxQueryLength + 1), 0).Rows.Count == 0,
            "stale or oversized diagnostic searches expose no rows");
        var items = RtlWorkspaceProjection.From(session, 2);
        Check(items.Count == 1 && items[0].CanDisplay, "exact inspected preview");
        Check(items[0].Identity.ProjectId == "test-only" &&
              items[0].Identity.Revision == 2, "snapshot-bound document");
        Check(items[0].Identity.HasExactIdentity("test-only", 2,
              "rtl-candidate", DigestA, "Code"), "exact view identity");
        Check(!items[0].Identity.HasExactIdentity("another-project", 2,
              "rtl-candidate", DigestA, "Code"), "same name other project");
        Check(!items[0].Identity.HasExactIdentity("test-only", 3,
              "rtl-candidate", DigestA, "Code"), "stale revision");
        Check(!items[0].Identity.HasExactIdentity("test-only", 2,
              "rtl-candidate", DigestB, "Code"), "changed RTL sha");
        Check(!items[0].Identity.HasExactIdentity("test-only", 2,
              "rtl-candidate", DigestA, "Netlist"), "different view kind");
        // No published typed RTL→source span exists. A cross-stage jump may not
        // use the stage-entry default, name matching, or stale artifact state.
        Check(RtlArtifactSelection.Resolve(items, "test-only", 2, null, false) is null &&
              RtlArtifactSelection.Resolve(items, "test-only", 2,
                  items[0].Identity with { Sha256 = DigestB }, false) is null &&
              RtlArtifactSelection.Resolve(items, "test-only", 2,
                  items[0].Identity, true) is null &&
              RtlArtifactSelection.Resolve(items, "test-only", 2,
                  items[0].Identity, false)?.CanDisplay == true,
            "no exact mapping means no jump; exact current selection remains available");
        Check(RtlWorkspaceProjection.From(null, 1).Count == 0, "NoProject");
        Check(RtlWorkspaceProjection.From(session, 0).Count == 0, "no accepted revision");
        Check(!RtlWorkspaceProjection.From(session with { RtlPreviews = null }, 2)[0].CanDisplay,
            "NoArtifact preview fallback");
        Check(!RtlWorkspaceProjection.From(Fixture(duplicatePreview: true), 2)[0].CanDisplay,
            "ambiguous preview fail closed");
        Check(!RtlWorkspaceProjection.From(Fixture(digest: DigestB, declared: DigestA), 2)[0]
            .CanDisplay, "wrong SHA blocked");
        // S05-V: the view must never reselect another candidate to hide bad bytes.
        var badRtl = RtlWorkspaceProjection.From(Fixture(digest: DigestB, declared: DigestA), 2);
        Check(RtlArtifactSelection.Resolve(badRtl, "test-only", 2,
                  null, false, allowInitialSelection: true)?.CanDisplay != true,
            "bad RTL SHA disables initial code view");
        Check(!RtlWorkspaceProjection.From(Fixture(declaredSize: 100), 2)[0].CanDisplay,
            "wrong declared byte size blocked");
        Check(!RtlWorkspaceProjection.From(Fixture(size: 0), 2)[0].CanDisplay,
            "empty artifact blocked");
        Check(!RtlWorkspaceProjection.From(Fixture(declaredDigest: false), 2)[0].CanDisplay,
            "missing declared digest blocked");
        Check(!RtlWorkspaceProjection.From(Fixture(text: null, reason: "Invalid UTF-8"), 2)[0]
            .CanDisplay, "strict decoder refusal");
        Check(!RtlWorkspaceProjection.From(Fixture(text: "\uFFFD"), 2)[0].CanDisplay,
            "replacement decode refusal");

        var model = RtlTextProjection.Create(items[0].Text);
        Check(model.Lines.Count == 4 && model.Lines[1].Number == 2,
            "CRLF LF and terminal line coordinates");
        Check(model.Search("logic").Count == 1 &&
              model.Search("logic")[0].Line == 2, "bounded literal search");
        Check(model.TryLine("2", out int line) && line == 2, "goto line");
        Check(!model.TryLine("-1", out _) && !model.TryLine("99999", out _),
            "invalid goto refusal");
        Check(model.Search(new string('x', 129)).Count == 0 &&
              model.Search("module\n").Count == 0, "search input bounds");
        Check(model.CopyDisplayedPage(0).Contains("module demo", StringComparison.Ordinal),
            "copy only displayed lines");
        var oversized = RtlTextProjection.Create(new string('a', 200_000));
        Check(oversized.Partial && oversized.CapturedLength <= RtlTextProjection.MaxCharacters,
            "oversized text bounded");
        Check(oversized.Lines[0].Partial &&
              oversized.Lines[0].Text.Length <= RtlTextProjection.MaxLineCharacters,
            "oversized line bounded");
        Check(oversized.Search("missing").Count == 0, "no phantom match in hidden bytes");
        Check(RtlTextProjection.Create(null).Lines.Count == 0, "NoText");


        const string lexical = """
              module demo; // always stays a comment
              /* block starts here
              logic still_comment */ assign x = 4'hF;
              string s = "// preserved";
              """;
        var lexicalLines = RtlTextProjection.Create(lexical).Page(0);
        var commentRuns = RtlSyntaxColoring.Runs(lexicalLines[2]);
        Check(commentRuns[0] is { Kind: RtlSyntaxKind.Comment, Text: "logic still_comment */" } &&
              commentRuns.Any(run => run is { Kind: RtlSyntaxKind.Keyword, Text: "assign" }) &&
              commentRuns.Any(run => run is { Kind: RtlSyntaxKind.Number, Text: "4'hF" }) &&
              string.Concat(commentRuns.Select(run => run.Text)) == lexicalLines[2].Text,
            "display coloring preserves text and inherits multiline block comment context");
        Check(RtlSyntaxColoring.Runs(lexicalLines[3])
                .Any(run => run is { Kind: RtlSyntaxKind.String, Text: "\"// preserved\"" }) &&
              RtlSyntaxColoring.Runs(lexicalLines[0] with { Partial = true })
                is [{ Kind: RtlSyntaxKind.Plain }],
            "quoted comment markers stay strings; clipped lines use plain text");

        // S05 functional phase IV: indexed FULL accepted preview, test-only strings.
        // This is NOT an SV parser, RTL proof or authority to open original paths.
        var indexed = RtlIndexedTextProjection.Build(items[0]);
        var crossPageText = string.Concat(Enumerable.Repeat("wire x;\n", RtlIndexedTextProjection.LinesPerPage - 1)) +
            "/* open\ncontinued */ assign x = 4'hF;\n";
        var crossPage = RtlIndexedTextProjection.Build(items[0] with { Text = crossPageText });
        var crossPageLine = crossPage.Page(1).Lines[0];
        var crossPageRuns = RtlSyntaxColoring.Runs(crossPageLine);
        Check(crossPageRuns[0] is { Kind: RtlSyntaxKind.Comment, Text: "continued */" } &&
              crossPageRuns.Any(run => run is { Kind: RtlSyntaxKind.Keyword, Text: "assign" }) &&
              string.Concat(crossPageRuns.Select(run => run.Text)) == crossPageLine.Text,
            "indexed next page inherits block comment and preserves decoded text");
        Check(indexed.LineCount == 4 && indexed.Pages == 1 && !indexed.Partial &&
              indexed.Page(0).Lines[1].Number == 2,
              "full indexed accepted preview preserves CRLF/LF line coordinates");
        Check(indexed.Search("logic").Hits.Count == 1 &&
              indexed.Search("logic").Hits[0].Line == 2 &&
              indexed.TryLine("3", out int indexedLine) && indexedLine == 3,
              "full literal indexed search and exact goto line");
        Check(!indexed.TryLine("-2", out _) && !indexed.TryLine(" 2", out _) &&
              !indexed.TryLine("99999999", out _),
              "invalid indexed line coordinates are refused");
        Check(indexed.Page(0).VisibleText.Contains("module demo", StringComparison.Ordinal),
              "copy/visible window contains only decoded admitted preview text");

        var farText = "module first;\n" +
            string.Concat(Enumerable.Repeat("  wire signal;\n", 8000)) +
            "module last;\n";
        var farDocument = items[0] with { Text = farText };
        var far = RtlIndexedTextProjection.Build(farDocument);
        Check(far.CapturedCharacters > RtlTextProjection.MaxCharacters &&
              far.LineCount == 8003 && far.Pages > 200 &&
              far.Search("module last").Hits.Single().Line == 8002,
              "navigate indexed text beyond 65536-character prefix");
        Check(far.Markers.Count == 2 && far.Markers[1].Line == 8002,
              "bounded lexical markers cover the entire accepted preview");
        int farPage = (8002 - 1) / RtlIndexedTextProjection.LinesPerPage;
        Check(far.Page(farPage, 8002).VisibleText.Contains("module last", StringComparison.Ordinal) &&
              far.Page(farPage).Lines[0].Number ==
                  farPage * RtlIndexedTextProjection.LinesPerPage + 1,
              "far line paged deterministically without materializing full text");
        var sameNamedDifferentIdentity = farDocument with {
            Identity = farDocument.Identity with { Sha256 = DigestB }
        };
        var bound = new RtlIndexedTextCapture(session, 2, farDocument.Identity, far);
        Check(bound.IsCurrent(session, 2, farDocument.Identity, false),
              "full preview index bound to exact accepted session/revision/digest");
        Check(!bound.IsCurrent(session, 3, farDocument.Identity, false) &&
              !bound.IsCurrent(session, 2, sameNamedDifferentIdentity.Identity, false) &&
              !bound.IsCurrent(session, 2, farDocument.Identity, true) &&
              !bound.IsCurrent(Fixture(), 2, farDocument.Identity, false),
              "stale, wrong SHA, other session and revision invalidate indexed selection");

        var longText = new string('x', 1000) + "FAR_TOKEN\nendmodule\n";
        var longLineIndex = RtlIndexedTextProjection.Build(farDocument with { Text = longText });
        RtlIndexedSearchResult longHits = longLineIndex.Search("FAR_TOKEN");
        Check(longHits.Hits.Single().Line == 1 &&
              longHits.Hits.Single().Column == 1001,
              "full literal search covers columns beyond displayed 512-character window");
        var focus = longLineIndex.Page(0, 1, 1001);
        Check(focus.SelectedWindowStartColumn > 1 &&
              focus.VisibleText.Contains("FAR_TOKEN", StringComparison.Ordinal) &&
              focus.Lines[0].Partial && focus.Lines[0].Text.Length <=
                  RtlIndexedTextProjection.MaxDisplayLineCharacters,
              "long line search scrolls bounded horizontal context to exact match");
        Check(!longLineIndex.Page(0).VisibleText.Contains("FAR_TOKEN", StringComparison.Ordinal),
              "text outside a 512-character visible window never copied as displayed");

        var emojiIndex = RtlIndexedTextProjection.Build(farDocument with {
            Text = new string('x', 511) + "\U0001F600" + "Y\n"
        });
        Check(!char.IsHighSurrogate(emojiIndex.Page(0).Lines[0].Text.Last()) &&
              emojiIndex.Page(0, 1, 512).VisibleText.Contains("\U0001F600",
                  StringComparison.Ordinal),
              "UTF-16 surrogate pair not split by display clipping");
        var cappedSearch = RtlIndexedTextProjection.Build(farDocument with {
            Text = string.Concat(Enumerable.Repeat("token\n", 150))
        }).Search("token");
        Check(cappedSearch.Hits.Count == 80 && cappedSearch.HitLimitReached,
              "full indexed search caps at 80 hits with explicit limit state");
        Check(longLineIndex.Search(new string('q', 129)).Hits.Count == 0 &&
              longLineIndex.Search("FAR\nTOKEN").Hits.Count == 0 &&
              longLineIndex.Search("FAR\0TOKEN").Hits.Count == 0,
              "invalid search query cannot cross lines or embed controls");

        var excessiveChars = RtlIndexedTextProjection.Build(farDocument with {
            Text = new string('a', RtlIndexedTextProjection.MaxCapturedCharacters + 10)
        });
        Check(excessiveChars.Partial &&
              excessiveChars.CapturedCharacters <= RtlIndexedTextProjection.MaxCapturedCharacters &&
              excessiveChars.Page(0).Lines[0].Partial,
              "index refuses silent completeness beyond one-million character limit");
        var excessiveLines = RtlIndexedTextProjection.Build(farDocument with {
            Text = string.Concat(Enumerable.Repeat("x\n",
                RtlIndexedTextProjection.MaxIndexedLines + 20))
        });
        Check(excessiveLines.LineCount == RtlIndexedTextProjection.MaxIndexedLines &&
              excessiveLines.Partial, "line count budget is bounded and marked partial");
        var exactlyBudgetedLines = RtlIndexedTextProjection.Build(farDocument with {
            Text = string.Concat(Enumerable.Repeat("x\n",
                RtlIndexedTextProjection.MaxIndexedLines))
        });
        Check(exactlyBudgetedLines.LineCount == RtlIndexedTextProjection.MaxIndexedLines &&
              exactlyBudgetedLines.Partial,
              "terminal empty line omitted by max-line budget is explicitly PARTIAL");
        Check(RtlIndexedTextProjection.Build(farDocument with { Text = "a\r\n" })
              .LineCount == 2, "trailing CRLF retains terminal empty line");
        try
        {
            _ = RtlIndexedTextProjection.Build(farDocument with { Text = "\uFFFD" });
            Check(false, "replacement text refused by full index");
        }
        catch (InvalidDataException) { checks++; }
        try
        {
            _ = RtlIndexedTextProjection.Build(farDocument with {
                Identity = farDocument.Identity with { Sha256 = "not-a-digest" }
            });
            Check(false, "unqualified identity must not be indexed");
        }
        catch (InvalidDataException) { checks++; }
        using (var cancelledIndex = new CancellationTokenSource())
        {
            cancelledIndex.Cancel();
            try
            {
                _ = RtlIndexedTextProjection.Build(farDocument, cancelledIndex.Token);
                Check(false, "pre-cancelled index build refused");
            }
            catch (OperationCanceledException) { checks++; }
            try
            {
                _ = far.Search("signal", cancelledIndex.Token);
                Check(false, "pre-cancelled full search refused");
            }
            catch (OperationCanceledException) { checks++; }
        }

        // Text markers are explicitly lexical: never semantic SV symbols.
        var markerModel = RtlTextProjection.Create(
            "module alpha;\n// module fake;\n  module beta;\nendmodule\n");
        Check(markerModel.TextMarkers().Count == 2 &&
              markerModel.TextMarkers()[1].Line == 3,
              "bounded text markers only (no HDL parser)");
        Check(RtlTextProjection.Create(
            string.Join("\n", Enumerable.Repeat("module many;", 300)))
            .TextMarkers().Count == 64, "text marker cap");

        var left = items[0];
        var right = new RtlArtifactDocument(
            left.Identity with { ArtifactId = "rtl-other", Sha256 = DigestB },
            left.Size, "module demo;\n  logic b;\nendmodule\n", null);
        var diff = RtlDiffProjection.Compare(left, right);
        Check(diff.Left == left.Identity && diff.Right == right.Identity &&
              diff.Rows.Any(row => row.Kind != "Same text"),
              "two exact independently pinned diff identities, textual difference");
        Check(diff.Rows.Count <= RtlDiffProjection.MaxLinesPerSide * 2 &&
              diff.Pages > 0, "bounded diff rows");
        var sameArtifactNextRevision = right with
        {
            Identity = left.Identity with { Revision = 3, Sha256 = DigestB }
        };
        Check(RtlDiffProjection.Compare(left, sameArtifactNextRevision).Right ==
              sameArtifactNextRevision.Identity,
              "same artifact name in new revision retains independent digest and scope");
        var truncatedA = left with { Text = new string('z', 600) };
        var truncatedB = right with { Text = new string('z', 600) };
        Check(RtlDiffProjection.Compare(truncatedA, truncatedB).Rows
              .All(row => row.Kind != "Same text"),
              "two identically truncated lines do not falsely match as complete");
        var previousRevision = right with {
            Identity = right.Identity with { Revision = 1, ProjectId = "another-project" }
        };
        Check(RtlDiffProjection.Compare(left, previousRevision).Right ==
              previousRevision.Identity, "pure compare never joins names across revisions/projects");
        try
        {
            _ = RtlDiffProjection.Compare(left, left);
            Check(false, "identical document must be refused");
        }
        catch (InvalidDataException) { checks++; }
        var partialLeft = left with { Text = new string('x', 100_000) };
        Check(RtlDiffProjection.Compare(partialLeft, right).Partial,
              "partial RTL cannot be presented as complete diff");

        // Test-only minimal already-admitted Yosys JSON. Never execute Yosys.
        const string netlistJson =
            """{"modules":{"top":{"ports":{"A":{"direction":"input","bits":[2]},"Y":{"direction":"output","bits":[2]}},"cells":{},"netnames":{"alias":{"bits":[2]}}}}}""";
        byte[] jsonBytes = Encoding.UTF8.GetBytes(netlistJson);
        string netlistPath = Path.GetFullPath(Path.Combine(
            Path.GetTempPath(), "uiv2-s05-" + Guid.NewGuid().ToString("N") + ".json"));
        try
        {
            File.WriteAllBytes(netlistPath, jsonBytes);
            string digest = Convert.ToHexString(SHA256.HashData(jsonBytes));
            var netRef = new StudioArtifactReference("yosys-netlist",
                StudioArtifactKind.YosysNetlist, Path.GetFileName(netlistPath),
                digest, jsonBytes.Length);
            var withNetlist = session with
            {
                Project = session.Project with
                    { Artifacts = [.. session.Project.Artifacts, netRef] },
                Artifacts = [.. session.Artifacts,
                    new StudioArtifactInspection(netRef, netlistPath, digest, true, jsonBytes.Length)]
            };
            var candidates = RtlNetlistProjection.Enumerate(withNetlist, 2);
            Check(candidates.Count == 1 && candidates[0].IsAvailable,
                  "unique digest-bound already inspected netlist choice");
            var loaded = RtlNetlistProjection.InspectAsync(withNetlist, 2, candidates[0])
                .GetAwaiter().GetResult();
            Check(loaded.IsCurrent(withNetlist, 2, false) && loaded.Snapshot.TopModule == "top" &&
                  loaded.Snapshot.Modules.Single().Ports.Count == 2,
                  "positive bounded read-only netlist observation; no tools");
            var bitIndex = loaded.Connectivity?.Find(loaded.Snapshot.Modules.Single().Id);
            Check(bitIndex is not null && bitIndex.BitCount == 1 &&
                  bitIndex.Pages == 1 && bitIndex.Page(0).Count == 1,
                  "Yosys numeric bit index derived from exact accepted module");
            Check(bitIndex!.TryFind("2", out var row) && row is not null &&
                  row.Id == 2 && row.PortReferences == 2 &&
                  row.PinReferences == 0 && row.AliasReferences == 1,
                  "exact module-local numeric bit reference counts");
            Check(!bitIndex.TryFind("3", out _) && !bitIndex.TryFind("-2", out _) &&
                  !bitIndex.TryFind("2 ", out _) && !bitIndex.TryFind("0", out _),
                  "invalid/absent/ambiguous bit text must not navigate");
            Check(bitIndex.PageOf(2) == 0 && bitIndex.PageOf(3) == -1,
                  "exact bit lookup resolves its bounded page");
            var detail = bitIndex.Inspect(2);
            Check(detail.EndpointCount == 2 && detail.Endpoints.Count == 2 &&
                  detail.AliasCount == 1 && detail.Aliases.Count == 1 &&
                  detail.Aliases[0].Contains("alias", StringComparison.Ordinal),
                  "actual module port/net alias endpoints are visible without running Yosys");
            try
            {
                _ = bitIndex.Inspect(3);
                Check(false, "nonexistent bit inspection must refuse");
            }
            catch (InvalidDataException) { checks++; }
            using (var cancelledBit = new CancellationTokenSource())
            {
                cancelledBit.Cancel();
                try
                {
                    _ = bitIndex.Inspect(2, cancelledBit.Token);
                    Check(false, "cancelled bit lookup must refuse");
                }
                catch (OperationCanceledException) { checks++; }
            }

            var admittedModule = loaded.Snapshot.Modules.Single();
            var renamedModule = admittedModule with { Id = "module:other",
                Name = "other", IsTop = false };
            var separateModuleIndex = RtlNetlistConnectivityIndex.Build(
                loaded.Snapshot with { Modules = [admittedModule, renamedModule] });
            Check(separateModuleIndex.ModuleCount == 2 &&
                  separateModuleIndex.Find(admittedModule.Id)?.TryFind(2, out _) == true &&
                  separateModuleIndex.Find(renamedModule.Id)?.TryFind(2, out _) == true &&
                  separateModuleIndex.Find("module:unknown") is null,
                  "same numeric bit ID remains separate in two exact module scopes");
            try
            {
                _ = RtlNetlistConnectivityIndex.Build(
                    loaded.Snapshot with { Modules = [admittedModule, admittedModule] });
                Check(false, "duplicate module identities must refuse");
            }
            catch (InvalidDataException) { checks++; }
            var pagedNets = Enumerable.Range(2, 100)
                .Select(id => new CircuitWeave.Studio.Schematic.SchematicNet(
                    "net:" + id, false,
                    new CircuitWeave.Studio.Schematic.SchematicVector(
                        "net" + id, 0, false, false,
                        [new CircuitWeave.Studio.Schematic.SchematicBit("bit:" + id, id, null)])))
                .ToArray();
            var pagedModule = admittedModule with { Ports = [], Cells = [], Nets = pagedNets };
            var pagedIndex = RtlModuleBitIndex.Build(pagedModule);
            Check(pagedIndex.BitCount == 100 && pagedIndex.Pages == 4 &&
                  pagedIndex.Page(0).Count == 32 &&
                  pagedIndex.Page(3).Count == 4 &&
                  pagedIndex.PageOf(101) == 3 && pagedIndex.PageOf(1000) == -1,
                  "100 numeric bit entries paginate without missing or invented rows");
            using (var preCancelled = new CancellationTokenSource())
            {
                preCancelled.Cancel();
                try
                {
                    _ = RtlModuleBitIndex.Build(pagedModule, preCancelled.Token);
                    Check(false, "cancelled bit index build must stop");
                }
                catch (OperationCanceledException) { checks++; }
            }
            var emptyNumericModule = admittedModule with
            {
                Ports = [], Nets = [], Cells = []
            };
            Check(RtlModuleBitIndex.Build(emptyNumericModule).BitCount == 0,
                  "no numeric bits, no fabricated connections");

            // Direct test-only DTO: Yosys constants are distinct from numeric rails.
            var constantModule = admittedModule with
            {
                Ports = [
                    new CircuitWeave.Studio.Schematic.SchematicPort("const-p",
                        CircuitWeave.Studio.Schematic.SchematicDirection.Input,
                        new CircuitWeave.Studio.Schematic.SchematicVector(
                            "const", 0, false, false, [
                                new CircuitWeave.Studio.Schematic.SchematicBit("const-zero", null, "0"),
                                new CircuitWeave.Studio.Schematic.SchematicBit("num", 2, null)]))
                ],
                Nets = [], Cells = []
            };
            Check(RtlModuleBitIndex.Build(constantModule).BitCount == 1,
                  "constant 0 is not indexed as an invented Yosys net");
            var cellModule = admittedModule with
            {
                Cells = [new CircuitWeave.Studio.Schematic.SchematicCell(
                    "cell:0", "u0", "$pos", null,
                    [new CircuitWeave.Studio.Schematic.SchematicPin(
                        "cell:0/pin:A", "A",
                        CircuitWeave.Studio.Schematic.SchematicDirection.Input,
                        [new CircuitWeave.Studio.Schematic.SchematicBit("net-bit-2", 2, null)])],
                    new Dictionary<string, long>(), false)]
            };
            var cellIndex = RtlModuleBitIndex.Build(cellModule);
            Check(cellIndex.TryFind(2, out var pinRow) && pinRow is not null &&
                  pinRow.PortReferences == 2 && pinRow.PinReferences == 1 &&
                  pinRow.AliasReferences == 1,
                  "cell pin and port refs retain separate observed counts");
            Check(cellIndex.Inspect(2).Endpoints.Any(x =>
                  x.Contains("u0", StringComparison.Ordinal)),
                  "cell pin endpoint is visible from the existing schematic consumer");
            var manyAliases = Enumerable.Range(0, 25)
                .Select(i => new CircuitWeave.Studio.Schematic.SchematicNet(
                    "net:" + i, false,
                    new CircuitWeave.Studio.Schematic.SchematicVector(
                        "alias" + i, 0, false, false,
                        [new CircuitWeave.Studio.Schematic.SchematicBit("shared", 2, null)])))
                .ToArray();
            var aliasModule = admittedModule with { Nets = manyAliases };
            var aliasDetail = RtlModuleBitIndex.Build(aliasModule).Inspect(2);
            Check(aliasDetail.AliasCount == 25 &&
                  aliasDetail.Aliases.Count == 20 &&
                  aliasDetail.AliasPreviewPartial,
                  "bounded alias preview retains exact total and never invents connectivity");
            var manyPorts = Enumerable.Range(0, 45).Select(i =>
                new CircuitWeave.Studio.Schematic.SchematicPort(
                    "port:" + i, CircuitWeave.Studio.Schematic.SchematicDirection.Input,
                    new CircuitWeave.Studio.Schematic.SchematicVector(
                        "pin" + i, 0, false, false, [
                            new CircuitWeave.Studio.Schematic.SchematicBit("shared-bit", 2, null)])))
                .ToArray();
            var denseModule = admittedModule with { Ports = manyPorts, Cells = [], Nets = [] };
            var firstPorts = RtlNetlistProjection.PagePorts(denseModule, -1);
            var lastPorts = RtlNetlistProjection.PagePorts(denseModule, int.MaxValue);
            Check(firstPorts.Index == 0 && firstPorts.PageCount == 2 &&
                  firstPorts.Ports.Count == 40 && lastPorts.Index == 1 &&
                  lastPorts.Ports.SequenceEqual(manyPorts.Skip(40)),
                  "port paging reaches the exact published tail without creating a larger page");
            var emptyPorts = RtlNetlistProjection.PagePorts(denseModule with { Ports = [] }, 1);
            Check(emptyPorts.Index == 0 && emptyPorts.PageCount == 0 && emptyPorts.Ports.Count == 0,
                  "a module with no admitted ports has no phantom page");
            var denseIndex = RtlModuleBitIndex.Build(denseModule);
            Check(denseIndex.Inspect(2).EndpointCount == 45 &&
                  denseIndex.Inspect(2).Endpoints.Count == 40 &&
                  denseIndex.Inspect(2).EndpointPreviewPartial,
                  "truncated endpoint preview retains exact full count");
            Check(!loaded.IsCurrent(withNetlist, 3, false) &&
                  !loaded.IsCurrent(withNetlist, 2, true) &&
                  !loaded.IsCurrent(session, 2, false),
                  "netlist epoch, stale and accepted-session guards");
            Check(!RtlNetlistProjection.Enumerate(
                withNetlist with { Artifacts = [
                    .. session.Artifacts,
                    new StudioArtifactInspection(netRef, netlistPath, DigestB, true, jsonBytes.Length)] },
                2)[0].IsAvailable, "netlist declared/observed SHA mismatch");
            var duplicate = withNetlist with
            {
                Artifacts = [.. withNetlist.Artifacts,
                    new StudioArtifactInspection(netRef, netlistPath, digest, true, jsonBytes.Length)]
            };
            Check(RtlNetlistProjection.Enumerate(duplicate, 2)
                  .All(a => !a.IsAvailable), "ambiguous netlist artifact ID blocked");
            var oversizedNet = withNetlist with
            {
                Artifacts = [.. session.Artifacts,
                    new StudioArtifactInspection(netRef, netlistPath, digest, true, 4 * 1024 * 1024 + 1)]
            };
            Check(!RtlNetlistProjection.Enumerate(oversizedNet, 2)[0].IsAvailable,
                  "netlist oversized observed size blocked");

            // TOCTOU: a previously inspected manifest cannot admit mutated JSON bytes.
            File.WriteAllBytes(netlistPath, Encoding.UTF8.GetBytes(netlistJson + " "));
            try
            {
                _ = RtlNetlistProjection.InspectAsync(withNetlist, 2, candidates[0])
                    .GetAwaiter().GetResult();
                Check(false, "changed netlist content must refuse");
            }
            catch (InvalidDataException) { checks++; }
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                _ = RtlNetlistProjection.InspectAsync(withNetlist, 2,
                    candidates[0], cancelled.Token).GetAwaiter().GetResult();
                Check(false, "cancelled netlist operation must refuse");
            }
            catch (OperationCanceledException) { checks++; }
        }
        finally { if (File.Exists(netlistPath)) File.Delete(netlistPath); }

        return checks;
    }
}
