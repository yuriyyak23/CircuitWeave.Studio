using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Comparison;
using CircuitWeave.Studio.UIv2.Services;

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

        static StudioWorkspaceSession Capture(string project, char shaChar, int extraArtifacts = 0)
        {
            string sha = new(shaChar, 64);
            var artifact = new StudioArtifactReference("graph", StudioArtifactKind.HardwareIr,
                "graph.json", sha, 120);
            StudioArtifactReference[] artifacts = [artifact, .. Enumerable.Range(0, extraArtifacts)
                .Select(i => new StudioArtifactReference("extra-" + i, StudioArtifactKind.HardwareIr,
                    "extra-" + i + ".json", sha, 120))];
            var manifest = new StudioProjectManifest(StudioContractVersions.Project,
                project, "TEST-ONLY synthetic", artifacts, "graph");
            // Repeated graph node ID and name deliberately do NOT establish identity.
            var graph = new StudioGraphSnapshot(StudioContractVersions.Graph,
                project, "same-id", "TEST-ONLY",
                [new StudioGraphNode("same-id", "same-name", StudioGraphNodeKind.Module)],
                [], Trust: StudioDocumentTrust.StructuralOnly);
            return new StudioWorkspaceSession(
                @"C:\private\pii\" + project + @"\studio.project.json",
                manifest, graph,
                artifacts.Select(reference => new StudioArtifactInspection(reference,
                    @"C:\private\pii\" + reference.Id + ".json",
                    reference.Id == "extra-23" ? new string('f', 64) : sha, true, 120)).ToArray(),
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

        // Same separate gate and admission guard as the native comparison picker.
        using (ProjectLoadGate gate = new())
        {
            var ticket = gate.Begin();
            gate.Cancel();
            ComparisonPair afterCanceledAdmission = gate.IsCurrent(ticket.Epoch, ticket.Token)
                ? pinned.AcceptSecondary(b, 1) : pinned;
            ComparisonPair afterCanceledReload = gate.IsCurrent(ticket.Epoch, ticket.Token)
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

        return count;
    }
}
