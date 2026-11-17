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

        return checks;
    }
}
