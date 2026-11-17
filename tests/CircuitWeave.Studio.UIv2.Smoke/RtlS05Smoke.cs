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
        Check(RtlWorkspaceProjection.From(null, 1).Count == 0, "NoProject");
        Check(RtlWorkspaceProjection.From(session, 0).Count == 0, "no accepted revision");
        Check(!RtlWorkspaceProjection.From(session with { RtlPreviews = null }, 2)[0].CanDisplay,
            "NoArtifact preview fallback");
        Check(!RtlWorkspaceProjection.From(Fixture(duplicatePreview: true), 2)[0].CanDisplay,
            "ambiguous preview fail closed");
        Check(!RtlWorkspaceProjection.From(Fixture(digest: DigestB, declared: DigestA), 2)[0]
            .CanDisplay, "wrong SHA blocked");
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
