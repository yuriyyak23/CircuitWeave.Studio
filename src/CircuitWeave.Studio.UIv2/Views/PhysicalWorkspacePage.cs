using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Physical;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record PhysicalPageProps(StudioWorkspaceSession? Session, bool Stale,
    Action<WorkbenchView> Navigate);

internal enum PhysicalPane { Overview, Timing, Area, Power, Placement, Routing, DrcLvs, Reports }

/// <summary>Read-only prerequisites first. There is deliberately no STA/PnR parser or executor.</summary>
internal sealed class PhysicalWorkspacePage : Component<PhysicalPageProps>
{
    public override Element Render()
    {
        (PhysicalPane pane, Action<PhysicalPane>? setPane) = UseState(PhysicalPane.Overview);
        PhysicalWorkspaceData data = PhysicalWorkspaceProjection.Build(Props.Session, Props.Stale);

        Element Tab(PhysicalPane target, string label) =>
            Button((pane == target ? "● " : "") + label, () => setPane?.Invoke(target))
                .AutomationName("Physical view " + label);

        Element overview = VStack(8,
            TextBlock("Required inputs · accepted publication only").Bold().FontSize(16),
            ForEach(data.Prerequisites, prerequisite =>
                Border(VStack(4,
                    HStack(10,
                        TextBlock(prerequisite.Name).Bold().Width(185),
                        TextBlock(prerequisite.State.ToString()).Width(105),
                        TextBlock(UiSafetyPolicy.Preview(prerequisite.Detail, 260))
                            .FontSize(12)),
                    TextBlock("Next: " + UiSafetyPolicy.Preview(prerequisite.NextStep, 230))
                        .FontSize(11).Opacity(0.75)
                ).Padding(7)).Background(Theme.CardBackground)
                    .WithKey(prerequisite.Name)),
            HStack(10,
                Button("Inspect RTL stage", () => Props.Navigate(WorkbenchView.Rtl))
                    .AutomationName("Open RTL stage without running a tool"),
                Button("Tool Center catalog", () => Props.Navigate(WorkbenchView.Tools))
                    .AutomationName("Open informational Tool Center catalog"))
        );

        Element reports = VStack(8,
            TextBlock("Manifest physical-format candidates · NOT admitted reports")
                .Bold().FontSize(16),
            TextBlock("Accepted project ID: " + UiSafetyPolicy.Preview(data.ProjectId, 120))
                .FontSize(11).Opacity(0.7),
            TextBlock("NoAdapter: target, mode, corner, SDC, library, tool-run identity and units are not independently bound. No metric admission or signoff."),
            TextBlock("Observed " + data.TotalReportCandidates +
                " candidate(s)" + (data.InventoryIncomplete
                    ? " · inventory truncated at " + PhysicalWorkspaceProjection.MaxInspectedArtifacts
                    : "") + " · showing at most " + PhysicalWorkspaceProjection.MaxVisibleCandidates)
                .FontSize(12).Opacity(0.75),
            data.ReportCandidates.Count == 0
                ? WorkspaceChrome.Empty("No physical report candidates",
                    "Yosys netlists or generic verification reports are not substitutes for STA/PPA.")
                : ScrollView(VStack(6,
                    ForEach(data.ReportCandidates.Select((candidate, index) =>
                        (candidate, index)), item =>
                        Border(VStack(4,
                            TextBlock(UiSafetyPolicy.Preview(item.candidate.ArtifactId, 160))
                                .Bold(),
                            TextBlock("Format: " +
                                UiSafetyPolicy.Preview(item.candidate.Format, 100)),
                            TextBlock("Integrity: " + item.candidate.Inspection).FontSize(12),
                            TextBlock("Observed bytes: " + item.candidate.ObservedBytes),
                            TextBlock("Observed SHA-256: " +
                                UiSafetyPolicy.Preview(item.candidate.ObservedSha256, 64))
                                .FontSize(11).Opacity(0.75)
                        ).Padding(8)).Background(Theme.CardBackground)
                            .WithKey(item.index.ToString()))
                ))
        );

        Element unavailable = WorkspaceChrome.Empty(
            pane + " · no admitted physical data",
            pane switch
            {
                PhysicalPane.Timing =>
                    "Critical paths, WNS/TNS, delay and clock units require a typed, pinned STA report with exact SDC, target, corner and netlist linkage.",
                PhysicalPane.Area =>
                    "Cell/region area and utilization require a versioned, target-scoped report with defined area units.",
                PhysicalPane.Power =>
                    "Power requires a bound activity/method/voltage/corner report. Unknown is not 0 W.",
                PhysicalPane.Placement =>
                    "No admitted bounded placement geometry. A Yosys netlist is not floorplan or placement.",
                PhysicalPane.Routing =>
                    "No admitted routing, SPEF/parasitics or congestion geometry. No PnR engine is launched.",
                PhysicalPane.DrcLvs =>
                    "No admitted DRC/LVS scope or signoff evidence. Another stage's PASS cannot qualify this stage.",
                _ => "No compatible, manifest-bound physical report adapter exists in UIv2."
            });

        return VStack(7,
            WorkspaceChrome.Header("Physical Design",
                "Prerequisites first · no physical report adapter · no automatic EDA", Props.Stale),
            VStack(3,
                HStack(9,
                    TextBlock("Artifact: " + data.ArtifactState).FontSize(11),
                    TextBlock("Execution: " + data.ExecutionState).FontSize(11)),
                HStack(9,
                    TextBlock("Evidence: " + data.EvidenceState).FontSize(11),
                    TextBlock("Tool: " + data.ToolState).FontSize(11))
            ).Padding(6),
            HStack(6, Tab(PhysicalPane.Overview, "Overview"), Tab(PhysicalPane.Timing, "Timing"),
                Tab(PhysicalPane.Area, "Area"), Tab(PhysicalPane.Power, "Power")),
            HStack(6, Tab(PhysicalPane.Placement, "Placement"),
                Tab(PhysicalPane.Routing, "Routing"), Tab(PhysicalPane.DrcLvs, "DRC/LVS"),
                Tab(PhysicalPane.Reports, "Reports")),
            Props.Stale
                ? WorkspaceChrome.Empty("STALE · retained accepted snapshot",
                    "Re-open a fresh publication before considering any physical artifact; old selections and claims are disabled.")
                : data.HasProject
                    ? pane switch
                    {
                        PhysicalPane.Overview => ScrollView(overview),
                        PhysicalPane.Reports => reports,
                        _ => unavailable
                    }
                    : ScrollView(overview),
            WorkspaceChrome.Disclaimer()
        );
    }
}
