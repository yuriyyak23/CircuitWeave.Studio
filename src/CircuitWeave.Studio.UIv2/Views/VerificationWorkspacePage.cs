using CircuitWeave.Studio.UIv2.Evidence;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>
/// Inert, bounded Evidence Matrix. A report/receipt is never a hardware verification verdict.
/// Selection stays local and is rechecked against the accepted publication on every render.
/// </summary>
internal sealed class VerificationWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        (string method, Action<string>? setMethod) = UseState("All");
        (string status, Action<string>? setStatus) = UseState("All");
        (string selected, Action<string>? setSelected) = UseState("");
        EvidenceMethod? methodFilter = method switch
        {
            "Formal" => EvidenceMethod.Formal,
            "Golden-vs-RTL" => EvidenceMethod.GoldenVsRtl,
            "Coverage" => EvidenceMethod.Coverage,
            "Equivalence" => EvidenceMethod.Equivalence,
            _ => null
        };
        EvidenceRowStatus? statusFilter = status switch
        {
            "NotRun" => EvidenceRowStatus.NotRun,
            "Blocked" => EvidenceRowStatus.Blocked,
            "Failed" => EvidenceRowStatus.Failed,
            "Unqualified" => EvidenceRowStatus.Unqualified,
            "Qualified" => EvidenceRowStatus.Qualified,
            _ => null
        };
        var matrix = EvidenceMatrixProjector.Build(Props.Session, Props.Revision, Props.Stale);
        var visible = matrix.Filter(methodFilter, statusFilter).Take(EvidenceMatrixProjector.MaxRows).ToArray();
        var current = visible.FirstOrDefault(r => r.Key == selected &&
            r.Identity?.IsCurrent(Props.Session, Props.Revision, Props.Stale) == true);

        Element FilterButton(string title, string active, Action<string>? setter) =>
            Button((active == title ? "● " : "") + title, () => setter?.Invoke(title))
                .AutomationName("Filter verification rows: " + title);

        Element Row(EvidenceMatrixRow row)
        {
            string id = UiSafetyPolicy.Preview(row.ArtifactIds, 90);
            bool selectedNow = current?.Key == row.Key;
            return Button(VStack(4,
                HStack(7,
                    TextBlock(UiSafetyPolicy.Preview(row.Claim, 96)).Width(195),
                    TextBlock(UiSafetyPolicy.Preview(row.Scope, 76)).Width(150),
                    TextBlock(row.Method.ToString()).Width(85),
                    TextBlock(row.Status.ToString()).Width(90).Bold()),
                HStack(7,
                    TextBlock("Producer: " + UiSafetyPolicy.Preview(row.ProducerReport, 60)).Width(156),
                    TextBlock("Independent: " + UiSafetyPolicy.Preview(row.IndependentEvidence, 68)).Width(180),
                    TextBlock(UiSafetyPolicy.Preview(row.FailReason, 105)).Width(220)),
                TextBlock((selectedNow ? "Selected · " : "") + "Artifacts: " + id)
                    .FontSize(11).Opacity(0.75)
            ).Padding(5),
            () => setSelected?.Invoke(row.Key))
                .AutomationName("Inspect " + UiSafetyPolicy.Preview(row.Claim, 88) +
                    ", " + row.Status + ", artifacts " + id)
                .WithKey(row.Key);
        }

        Element Detail(EvidenceMatrixRow? row) =>
            row is null
                ? VStack(8,
                    TextBlock("Evidence Inspector").Bold().FontSize(16),
                    TextBlock(Props.Stale ? "Stale · refresh refused; inspection disabled." :
                        "Select an exact report row to inspect its provenance and missing scope."),
                    TextBlock("First mismatch / waveform: Unmapped · no admitted sample relation.")
                        .FontSize(12).Opacity(0.7)).Padding(10)
                : ScrollView(VStack(5,
                    TextBlock("Evidence Inspector · read only").Bold().FontSize(16),
                    WorkspaceChrome.Line("Artifact state", row.ArtifactState.ToString()),
                    WorkspaceChrome.Line("Evidence", row.Status.ToString()),
                    WorkspaceChrome.Line("Claim", row.Claim),
                    WorkspaceChrome.Line("Scope", row.Scope),
                    WorkspaceChrome.Line("Method", row.Method.ToString()),
                    WorkspaceChrome.Line("Producer", row.ProducerReport),
                    WorkspaceChrome.Line("Independent", row.IndependentEvidence),
                    WorkspaceChrome.Line("Verifier ID", row.IndependentVerifier),
                    WorkspaceChrome.Line("Golden SHA", row.GoldenDigest),
                    WorkspaceChrome.Line("Source SHA", row.SourceDigest),
                    WorkspaceChrome.Line("HWIR SHA", row.HwirDigest),
                    WorkspaceChrome.Line("RTL SHA", row.RtlDigest),
                    WorkspaceChrome.Line("Target", row.Target),
                    WorkspaceChrome.Line("Tool", row.Tool),
                    WorkspaceChrome.Line("Toolchain SHA", row.ToolchainDigest),
                    WorkspaceChrome.Line("Lock SHA", row.LockDigest),
                    WorkspaceChrome.Line("Report SHA", row.ReportSha256),
                    WorkspaceChrome.Line("Bytes", row.Bytes?.ToString() ?? "Unknown"),
                    WorkspaceChrome.Line("Assumptions", row.Assumptions),
                    WorkspaceChrome.Line("Coverage / bound", row.Coverage),
                    WorkspaceChrome.Line("Witness", row.Counterexample),
                    WorkspaceChrome.Line("Artifact IDs", row.ArtifactIds),
                    TextBlock("First mismatch / cross-probe: " + row.MismatchLink)
                        .FontSize(12),
                    TextBlock("Reason: " + UiSafetyPolicy.Preview(row.FailReason, 380)),
                    TextBlock("No approval, proof promotion or EDA launch is available.")
                        .FontSize(11).Opacity(0.7)
                ).Padding(10));

        return VStack(6,
            WorkspaceChrome.Header("Verification · Evidence Matrix",
                "Producer reports are not independent claims · bounded read-only publication", Props.Stale),
            Props.Session is null
                ? WorkspaceChrome.Empty("No project",
                    "Open an accepted studio.project.json to inspect verification reports.")
                : VStack(6,
                    HStack(5,
                        FilterButton("All", method, setMethod),
                        FilterButton("Formal", method, setMethod),
                        FilterButton("Golden-vs-RTL", method, setMethod),
                        FilterButton("Coverage", method, setMethod),
                        FilterButton("Equivalence", method, setMethod)),
                    HStack(5,
                        FilterButton("All", status, setStatus),
                        FilterButton("NotRun", status, setStatus),
                        FilterButton("Blocked", status, setStatus),
                        FilterButton("Failed", status, setStatus),
                        FilterButton("Unqualified", status, setStatus),
                        FilterButton("Qualified", status, setStatus)),
                    TextBlock("Artifact: inspected/stale separately · Execution: Unknown/NotRun · " +
                        "Evidence: no independent gate · Tool: NotInspected. " +
                        "Rows " + visible.Length + "/" + matrix.TotalRows +
                        (matrix.Truncated ? " · INCOMPLETE bounded preview" : ""))
                        .FontSize(12).Opacity(0.75),
                    Grid(
                        columns: [GridSize.Star(), GridSize.Px(292)],
                        rows: [GridSize.Star()],
                        ScrollView(VStack(4,
                            HStack(7,
                                TextBlock("CLAIM / PROPERTY").Width(195).Bold(),
                                TextBlock("SCOPE").Width(150).Bold(),
                                TextBlock("METHOD").Width(85).Bold(),
                                TextBlock("STATUS").Width(90).Bold()),
                            visible.Length == 0
                                ? WorkspaceChrome.Empty("No matching claims",
                                    "No accepted report with this method/status. Filters do not imply execution.")
                                : Empty(),
                            ForEach(visible, Row),
                            WorkspaceChrome.Disclaimer()
                        ).Padding(6)).Grid(row: 0, column: 0),
                        VStack(Detail(current)).Grid(row: 0, column: 1)
                    ).Height(410))
        );
    }
}
