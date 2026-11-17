// SPDX-License-Identifier: GPL-3.0-only
// Headless UX10 contract smoke. Synthetic fixtures; never an EDA qualification.
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Presentation.External.Physical;
using CircuitWeave.Studio.WinUI.Components;

static class Program
{
    private static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException("UX10 FAIL: " + description);
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string Hash(string text) => Hash(Encoding.ASCII.GetBytes(text));

    public static int Main()
    {
        var reportBytes = Encoding.ASCII.GetBytes("wns -0.125\ntns -2.5\n");
        string reportHash = Hash(reportBytes);
        string snapshotHash = Hash("snapshot");
        string constraintsHash = Hash("constraints");
        string toolHash = Hash("binary");
        string libertyHash = Hash("liberty");
        var produced = new DateTimeOffset(2026, 11, 15, 0, 0, 0, TimeSpan.Zero);
        var identity = new PhysicalReportIdentity(
            PhysicalTool.OpenSta, "opensta/wns-tns-text/v1", "chip-1",
            snapshotHash, constraintsHash, "1.0", toolHash, reportHash,
            reportBytes.Length, produced, LibertySha256: libertyHash);
        var selected = new PhysicalCurrentTarget(
            PhysicalTool.OpenSta, "chip-1", snapshotHash, constraintsHash,
            "1.0", toolHash, reportHash, reportBytes.Length, produced,
            LibertySha256: libertyHash);
        var view = PhysicalReportProjection.Read(reportBytes, identity, selected);
        Check(!view.IsVerifiedEvidence, "physical observations must not claim proof");
        Check(view.Metrics.Count == 2, "upstream OpenSTA must publish two metrics");

        var artifact = new StudioArtifactReference("timing-1", StudioArtifactKind.VerificationReport,
            "timing.txt", reportHash, reportBytes.Length, "opensta/wns-tns-text/v1");
        var inspection = new StudioArtifactInspection(artifact, "fixture/timing.txt", reportHash,
            true, reportBytes.Length);
        var graph = new StudioGraphSnapshot(StudioContractVersions.Graph, "snapshot-1", "top",
            "fixture", [], [], Trust: StudioDocumentTrust.StructuralOnly);
        var manifest = new StudioProjectManifest(StudioContractVersions.Project, "snapshot-1",
            "fixture", [artifact]);
        var workspace = new StudioWorkspaceSession("fixture/project.json", manifest, graph,
            [inspection], null, null, null, null, []);
        var binding = new PhysicalReportBinding(view, workspace.ProjectPath, workspace.Project.ProjectId, 7);

        var noReports = PhysicalDashboardModel.Build(workspace, 7, null);
        Check(noReports.Metrics.Count == 0 && noReports.PhysicalCandidateCount == 1,
            "manifest-only physical candidates must not mint WNS/TNS");
        Check(PhysicalDashboardModel.SearchArtifacts(workspace, "").Rows.Single().Integrity.StartsWith(
            "Digest and length matched", StringComparison.Ordinal),
            "manifest and observed hash comparison");
        var bound = PhysicalDashboardModel.Build(workspace, 7, null, [binding]);
        Check(bound.Metrics.Count == 2 && bound.Metrics.All(x =>
            x.Digest == reportHash && x.ReportId == "timing-1"),
            "exact accepted report produces only its own real metrics");
        Check(bound.Metrics.Any(x => x.Name == "wns" && x.Value == -0.125 &&
            x.Unit == "tool-configured time unit"), "time unit must not be invented");
        Check(bound.Metrics.Any(x => x.Name == "tns" && x.Value == -2.5),
            "upstream TNS extraction");
        Check(bound.SpatialAvailability.Contains("NotAvailable", StringComparison.Ordinal),
            "no spatial heatmap is inferred from text PPA");

        Check(PhysicalDashboardModel.Build(workspace, 8, null, [binding]).Metrics.Count == 0,
            "old snapshot revision must not drive current metrics");
        Check(PhysicalDashboardModel.Build(workspace, 7, "stale", [binding]).Metrics.Count == 0,
            "stale retained snapshot suppresses numeric claims");
        Check(PhysicalDashboardModel.Build(workspace, 7, null,
            [binding with { ProjectId = "unrelated" }]).Metrics.Count == 0,
            "other project must not cross-probe");
        Check(PhysicalDashboardModel.Build(null, 7, null, [binding]).Metrics.Count == 0,
            "no project suppresses physical metrics");

        var altered = inspection with { Artifact = artifact with { Sha256 = Hash("forged") } };
        var forgedWorkspace = workspace with { Artifacts = [altered] };
        Check(PhysicalDashboardModel.Build(forgedWorkspace, 7, null, [binding]).Metrics.Count == 0,
            "observed SHA cannot substitute mismatched declared manifest SHA");
        var noDeclaredHash = inspection with
        {
            HasDeclaredDigest = false,
            Artifact = artifact with { Sha256 = null }
        };
        Check(PhysicalDashboardModel.Build(workspace with { Artifacts = [noDeclaredHash] },
            7, null, [binding]).Metrics.Count == 0,
            "observed-only hash is not an admitted published physical binding");
        var wrongKind = inspection with { Artifact = artifact with { Kind = StudioArtifactKind.SourceMap } };
        Check(PhysicalDashboardModel.Build(workspace with { Artifacts = [wrongKind] },
            7, null, [binding]).Metrics.Count == 0,
            "unrelated artifact kinds must not become physical reports");
        var sizeMismatch = inspection with
        {
            Artifact = artifact with { ByteLength = reportBytes.Length + 1 }
        };
        var mismatchWorkspace = workspace with { Artifacts = [sizeMismatch] };
        Check(PhysicalDashboardModel.SearchArtifacts(mismatchWorkspace, "").Rows.Single()
            .Integrity.Contains("BLOCKED: manifest byte-length mismatch", StringComparison.Ordinal),
            "wrong declared byte length is blocked, never mislabeled observed-only");
        Check(PhysicalDashboardModel.Build(mismatchWorkspace, 7, null, [binding])
            .Metrics.Count == 0, "unmatched declared byte length cannot admit report metrics");

        Check(PhysicalDashboardModel.SearchArtifacts(forgedWorkspace, "").Rows.Single()
            .Integrity.Contains("BLOCKED: manifest SHA-256 mismatch", StringComparison.Ordinal),
            "wrong manifest hash is an explicit BLOCKED state");
        Check(PhysicalDashboardModel.SearchArtifacts(workspace with { Artifacts = [noDeclaredHash] },
            "").Rows.Single().Integrity.Contains("UNQUALIFIED", StringComparison.Ordinal),
            "observed-only file metadata remains unqualified");

        var collision = inspection with { Artifact = artifact with { Id = "second-report-id" } };
        var ambiguousWorkspace = workspace with { Artifacts = [inspection, collision] };
        Check(PhysicalDashboardModel.Build(ambiguousWorkspace, 7, null, [binding])
            .Metrics.Count == 0,
            "duplicate physical report identity across manifest entries is ambiguous");
        Check(PhysicalDashboardModel.Build(workspace, 7, null, [binding, binding])
            .Metrics.Count == 2, "duplicate host binding cannot duplicate a metric");

        var declaredNoLength = inspection with { Artifact = artifact with { ByteLength = null } };
        Check(PhysicalDashboardModel.SearchArtifacts(workspace with { Artifacts = [declaredNoLength] },
            "").Rows.Single().Integrity.Contains("length unpinned", StringComparison.Ordinal),
            "matching SHA does not invent an absent byte-length pin");
        Check(PhysicalDashboardModel.Build(workspace with { Artifacts = [declaredNoLength] },
            7, null, [binding]).Metrics.Count == 0,
            "physical metric binding requires exact published length");
        Check(PhysicalDashboardModel.SearchArtifacts(workspace, new string('x', 129))
            .QueryTooLong, "long untrusted filter rejected without file access");

        // Real upstream projector extraction: OpenROAD area/utilization is a
        // separate report/tool scope, not a derived sum with OpenSTA timing.
        var areaBytes = Encoding.ASCII.GetBytes("Design area 123.5 um^2 12.5% utilization.\n");
        var areaHash = Hash(areaBytes);
        var techHash = Hash("lef-technology");
        var areaIdentity = new PhysicalReportIdentity(
            PhysicalTool.OpenRoad, "openroad/placement-text/v1", "chip-1",
            snapshotHash, constraintsHash, "1.0", toolHash, areaHash, areaBytes.Length,
            produced, LibertySha256: libertyHash, TechnologySha256: techHash);
        var selectedArea = new PhysicalCurrentTarget(
            PhysicalTool.OpenRoad, "chip-1", snapshotHash, constraintsHash, "1.0",
            toolHash, areaHash, areaBytes.Length, produced,
            LibertySha256: libertyHash, TechnologySha256: techHash);
        var areaView = PhysicalReportProjection.Read(areaBytes, areaIdentity, selectedArea);
        var areaArtifact = new StudioArtifactReference("area-1",
            StudioArtifactKind.VerificationReport, "area.txt", areaHash,
            areaBytes.Length, "openroad/placement-text/v1");
        var areaInspection = new StudioArtifactInspection(areaArtifact, "fixture/area.txt",
            areaHash, true, areaBytes.Length);
        var areaWorkspace = workspace with { Artifacts = [inspection, areaInspection] };
        var areaBinding = new PhysicalReportBinding(areaView,
            workspace.ProjectPath, workspace.Project.ProjectId, 7);
        var sideBySide = PhysicalDashboardModel.Build(areaWorkspace, 7, null, [binding, areaBinding]);
        Check(sideBySide.Metrics.Count == 4 &&
            sideBySide.Metrics.Count(x => x.Tool == "OpenSta") == 2 &&
            sideBySide.Metrics.Count(x => x.Tool == "OpenRoad") == 2,
            "unrelated timing and area metrics remain scoped to individual tool reports");
        Check(sideBySide.Metrics.Any(x => x.Name == "design-area" && x.Value == 123.5 &&
            x.Unit == "um^2"), "typed OpenROAD area and units from existing projector");
        Check(sideBySide.Metrics.Any(x => x.Name == "utilization" && x.Value == 12.5 &&
            x.Unit == "%"), "typed OpenROAD utilization and units");
        Check(!sideBySide.Metrics.Any(x => x.Name == "power"),
            "no power metrics may be derived from text area");

        Check(PhysicalDashboardModel.SearchArtifacts(workspace, "timing-1").Rows.Count == 1 &&
            PhysicalDashboardModel.SearchArtifacts(workspace, "Timing-1").Rows.Count == 0,
            "identifier filter is case-sensitive and exact substring");
        Check(!PhysicalDashboardModel.IsPhysicalFormat("application/json") &&
            !PhysicalDashboardModel.IsPhysicalFormat("opensta/path-text/v2"),
            "unknown physical formats are not recognized");

        var many = Enumerable.Range(0, 5000)
            .Select(i => inspection with { Artifact = artifact with { Id = "timing-" + i } })
            .ToArray();
        var largeWorkspace = workspace with { Artifacts = many };
        var large = PhysicalDashboardModel.Build(largeWorkspace, 7, null);
        var allMatches = PhysicalDashboardModel.SearchArtifacts(largeWorkspace, "");
        Check(large.TotalArtifactCount == 5000 &&
            allMatches.TotalMatches == 5000 && allMatches.Truncated &&
            allMatches.Rows.Count == PhysicalDashboardModel.MaximumDisplayRows,
            "large accepted manifest is counted completely but projected within a fixed bound");
        var lastMatch = PhysicalDashboardModel.SearchArtifacts(largeWorkspace, "timing-4999");
        Check(lastMatch.TotalMatches == 1 && lastMatch.Rows.Single().Id == "timing-4999",
            "search must find matching artifact beyond the first 4096 manifest entries");
        Console.WriteLine("UX10 headless physical model smoke PASS (synthetic data; no Windows GUI or EDA)");
        return 0;
    }
}
