// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>UX10 read-only physical workspace. Never opens a file or starts a GUI.</summary>
internal sealed record PhysicalDashboardProps(
    StudioWorkspaceSession? Workspace, long SnapshotRevision, string? SnapshotWarning,
    IReadOnlyList<PhysicalReportBinding>? BoundReports = null);

internal sealed class PhysicalDashboard : Component<PhysicalDashboardProps>
{
    public override Element Render()
    {
        (string search, Action<string>? setSearch) = UseState("");
        (int artifactPage, Action<int>? setArtifactPage) = UseState(0);
        (int metricPage, Action<int>? setMetricPage) = UseState(0);

        PhysicalDashboardData data = PhysicalDashboardModel.Build(
            Props.Workspace, Props.SnapshotRevision, Props.SnapshotWarning, Props.BoundReports);
        PhysicalArtifactSearchResult found = PhysicalDashboardModel.SearchArtifacts(Props.Workspace, search);
        int lastArtifactPage = Math.Max(0, (found.Rows.Count - 1) / PhysicalDashboardModel.PageSize);
        int currentArtifactPage = Math.Clamp(artifactPage, 0, lastArtifactPage);
        int lastMetricPage = Math.Max(0, (data.Metrics.Count - 1) / PhysicalDashboardModel.PageSize);
        int currentMetricPage = Math.Clamp(metricPage, 0, lastMetricPage);

        return ScrollView(VStack(12,
            Title("Physical · Timing / PPA"),
            Body("READ ONLY · UNQUALIFIED · never signoff or independent RTL verification."),
            Props.SnapshotWarning is null ? VStack() :
                Card(VStack(4, Subtitle("STALE snapshot"),
                    Body(WorkbenchPreview.Text(Props.SnapshotWarning, 512)),
                    Body("Numeric report claims and physical cross-probe suppressed until fresh import."))),
            Card(VStack(6,
                Subtitle("Physical Overview"),
                Body(data.ReportAvailability),
                Body("Project: " + WorkbenchPreview.Text(Props.Workspace?.Project.ProjectId ?? "NotRun", 128)),
                Body("Accepted workspace revision: " + Props.SnapshotRevision.ToString(CultureInfo.InvariantCulture)),
                Body("Physical format candidates: " + data.PhysicalCandidateCount + " of " +
                     data.TotalArtifactCount + " inspected manifest entries (not signoff evidence)."),
                Body("Target / PDK / SDC / Liberty / run / corner: NotAvailable unless a trusted producer supplies a separately pinned physical context."),
                Body("Different corner, constraints, PDK, tool version, target and units are NOT comparable by default."))),
            Card(VStack(8,
                Subtitle("Published physical metrics (per exact report)"),
                Body("WNS/TNS and area/utilization come only from admitted PhysicalReportProjection.Metrics. " +
                    "An OpenSTA time unit is tool-configured, not presumed to be ns."),
                data.Metrics.Count == 0 ?
                    Body("NotAvailable / NotRun: no host-bound, independently selected OpenSTA/OpenROAD report in this workspace.") :
                    VStack(8,
                        Body("Rows " + (currentMetricPage * PhysicalDashboardModel.PageSize + 1) +
                             "–" + Math.Min(data.Metrics.Count, (currentMetricPage + 1) * PhysicalDashboardModel.PageSize) +
                             " of " + data.Metrics.Count + " (32 per page)"),
                        HStack(8,
                            Button("Previous metrics", () => setMetricPage(Math.Max(0, currentMetricPage - 1)))
                                .IsEnabled(currentMetricPage > 0).AutomationName("Previous physical metrics page"),
                            Button("Next metrics", () => setMetricPage(Math.Min(lastMetricPage, currentMetricPage + 1)))
                                .IsEnabled(currentMetricPage < lastMetricPage).AutomationName("Next physical metrics page")),
                        ForEach(data.Metrics.Skip(currentMetricPage * PhysicalDashboardModel.PageSize)
                            .Take(PhysicalDashboardModel.PageSize).Select((metric, index) => (metric, index)), item =>
                            Card(VStack(3,
                                BodyStrong(item.metric.Tool + " · " + item.metric.Name + " = " +
                                    item.metric.Value.ToString("G17", CultureInfo.InvariantCulture) + " " + item.metric.Unit),
                                Body("Target: " + WorkbenchPreview.Text(item.metric.Target, 128) +
                                     " · Tool version: " + WorkbenchPreview.Text(item.metric.ToolVersion, 128)),
                                Body("Manifest report ID: " + WorkbenchPreview.Text(item.metric.ReportId, 128)),
                                Body("Report SHA-256: " + item.metric.Digest),
                                Body("Snapshot SHA-256: " + item.metric.SnapshotSha256),
                                Body("Constraints SHA-256: " + item.metric.ConstraintsSha256),
                                Body("Liberty SHA-256: " + (item.metric.LibertySha256 ?? "NotAvailable")),
                                Body("Technology SHA-256: " + (item.metric.TechnologySha256 ?? "NotAvailable")),
                                Body("FPGA device SHA-256: " + (item.metric.DeviceSha256 ?? "NotAvailable")),
                                Body("Produced UTC: " + item.metric.ProducedUtc),
                                Body("Corner: Unspecified · no cross-run comparison or inferred slack/delay unit.")
                            )).WithKey(item.metric.Digest + "|" + item.metric.Name + "|" +
                                       (currentMetricPage * PhysicalDashboardModel.PageSize + item.index).ToString(
                                           CultureInfo.InvariantCulture)))))),
            Card(VStack(6,
                Subtitle("Timing paths · Critical Paths Explorer"),
                Body("NotAvailable: the current OpenSTA contract publishes only WNS/TNS numeric values. " +
                    "It does not publish timing path rows, startpoints, endpoints, delay, path slack, clock/corner IDs or path-to-cell/net relations."),
                Body("Endpoint exact search, sorting by slack/delay and critical-path cross-probe are blocked until " +
                    "a trusted producer supplies typed paths, units, corner and exact identity relations. No paths are inferred from WNS/TNS."))),
            Card(VStack(8,
                Subtitle("Physical artifact browser · accepted manifest and observed SHA-256"),
                TextBox(search, value => { setSearch(value); setArtifactPage(0); },
                    placeholderText: "Exact case-sensitive artifact ID or media type")
                    .AutomationName("Filter physical artifact manifest by exact identifier text"),
                Body("Observed digests establish byte integrity only, not report qualification. " +
                    "VerificationReport + known physical media type is a candidate, not a parsed report."),
                Body(found.QueryTooLong ? "Filter exceeds 128 characters: no results shown." :
                    found.TotalMatches == 0 ? "No matching published artifacts." :
                    "Rows " + (currentArtifactPage * PhysicalDashboardModel.PageSize + 1) +
                    "–" + Math.Min(found.Rows.Count, (currentArtifactPage + 1) * PhysicalDashboardModel.PageSize) +
                    " of " + found.Rows.Count + " projected; " + found.TotalMatches +
                    " matching accepted manifest entries"),
                HStack(8,
                    Button("Previous artifacts", () => setArtifactPage(Math.Max(0, currentArtifactPage - 1)))
                        .IsEnabled(currentArtifactPage > 0).AutomationName("Previous physical artifacts page"),
                    Button("Next artifacts", () => setArtifactPage(Math.Min(lastArtifactPage, currentArtifactPage + 1)))
                        .IsEnabled(currentArtifactPage < lastArtifactPage).AutomationName("Next physical artifacts page")),
                ForEach(found.Rows.Skip(currentArtifactPage * PhysicalDashboardModel.PageSize)
                    .Take(PhysicalDashboardModel.PageSize), artifact =>
                    Card(VStack(3,
                        BodyStrong(WorkbenchPreview.Text(artifact.Id, 256) + " · " +
                                   (artifact.PhysicalCandidate ? "Physical candidate" : artifact.Kind)),
                        Body("Declared format: " + WorkbenchPreview.Text(artifact.MediaType, 256)),
                        Body("Manifest relative path (display only): " + WorkbenchPreview.Text(artifact.RelativePath, 256)),
                        Body("Manifest byte length: " + (artifact.DeclaredBytes?.ToString(CultureInfo.InvariantCulture) ?? "not declared")),
                        Body("Manifest SHA-256: " + WorkbenchPreview.Text(artifact.DeclaredDigest, 128)),
                        Body("Observed SHA-256: " + WorkbenchPreview.Text(artifact.ObservedDigest, 128)),
                        Body("Observed bytes: " + artifact.ObservedBytes.ToString(CultureInfo.InvariantCulture)),
                        Body(artifact.Integrity)
                    )).WithKey(artifact.Id)),
                found.Truncated
                    ? Body("UI projection truncated to first " +
                        PhysicalDashboardModel.MaximumDisplayRows +
                        " matching entries; refine the exact ID/media search to inspect later entries.")
                    : VStack())),
            Card(VStack(6,
                Subtitle("Spatial observations · placed objects / IR / thermal / RC"),
                Body(data.SpatialAvailability),
                Body("IR-drop heatmap: NotAvailable — no measured coordinate grid and units."),
                Body("Thermal overlay: NotAvailable — no geometry, temperature field or corner."),
                Body("RC parasitic overlay: NotAvailable — no exact nets/segments and units."),
                Body("Physical Inspector: Unmapped — no producer-validated exact HWIR/RTL-to-cell/net relation. " +
                    "Matching text names and unrelated net IDs never enable cross-probe."))),
            Card(VStack(6,
                Subtitle("Physical GUI handoff — BLOCKED"),
                Body("KLayout: Blocked · OpenROAD GUI: Blocked. No native file-handle-pinned broker, " +
                    "qualified GUI lifecycle or approved input exists in the current PhysicalGuiHandoff."),
                Body("Opening this view never calls PhysicalGuiHandoff, ApprovedToolBridge, Process.Start, " +
                    "Tcl/Python or external viewers. Layout navigation requires a separately qualified broker.")))
        ).Padding(16));
    }
}
