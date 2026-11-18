using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

/// <summary>
/// Passive projection of importer-admitted CSR receipt bytes only. No local file
/// picker, RDL/YAML evaluation, IP resolver, EDA hook or implicit trust promotion.
/// </summary>
internal sealed class BindingsPassiveCapturePanel : Component<SessionPageProps>
{
    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        StudioCsrCandidateRunReceipt? receipt = session?.CsrCandidateRunReceipt;
        bool admitted = CsrCaptureProjection.IsAdmitted(session, Props.Revision, Props.Stale);
        StudioCsrCandidateRunHwir? runGraph = admitted && session is not null
            ? CsrCaptureProjection.ResolveRunGraph(session, Props.Revision, Props.Stale)
            : null;

        Element Field(string label, string? value) =>
            VStack(2, TextBlock(label).Bold().FontSize(11),
                TextBlock(UiSafetyPolicy.Preview(value, 180))
                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap));

        if (Props.Stale)
            return TextBlock("STALE · passive capture inspection disabled until revalidation.");

        return VStack(8,
            TextBlock("Passive CSR / IP source captures").Bold().FontSize(15),
            TextBlock("Only importer-admitted, SHA-256/size-pinned data. No generator, linter, file picker or resolver is invoked.")
                .FontSize(11),
            receipt is null
                ? TextBlock("CSR candidate receipt: NotAvailable · no supported importer-admitted receipt in this publication.")
                : !admitted
                    ? TextBlock("CSR candidate receipt: Blocked · project/linked artifact SHA or byte length is not admitted.")
                    : Border(ScrollView(VStack(6,
                        TextBlock("CSR candidate receipt · producer-reported").Bold(),
                        Field("Project", receipt.ProjectLabel),
                        Field("Receipt SHA-256", receipt.ReceiptSha256),
                        Field("Producer candidate status", receipt.Status),
                        Field("Producer trust", receipt.Trust),
                        Field("Simulation observation", receipt.SimulationResult),
                        Field("Vectors (source / simulated)", receipt.SourceVectorCount + " / " +
                            receipt.SimulatedVectorCount),
                        Field("CIRCT / Icarus versions (declared)", receipt.CirctVersion +
                            " / " + receipt.IverilogVersion),
                        TextBlock("Producer provenance").Bold().FontSize(11),
                        ForEach(receipt.Sources.Take(12), source =>
                            Field(source.Name + " · source SHA-256", source.Sha256)
                                .WithKey("csr-source:" + source.Name)),
                        Field("CIRCT archive SHA-256 (declared)", receipt.CirctArchiveSha256),
                        Field("CIRCT executable SHA-256 (declared)", receipt.CirctExecutableSha256),
                        Field("Icarus executable SHA-256 (declared)", receipt.IverilogExecutableSha256),
                        Field("Published preview SHA-256", receipt.PublishedPreviewSha256),
                        Field("Producer run HWIR SHA-256 (declared)", receipt.RunHwirArtifactSha256),
                        runGraph is null
                            ? TextBlock("Separate run HWIR graph: NotAvailable · admission or digest binding missing.").FontSize(11)
                            : VStack(2,
                                Field("Separate run HWIR graph", runGraph.ArtifactId),
                                Field("Structural scope", $"{runGraph.Graph.Nodes.Count} nodes / {runGraph.Graph.Edges.Count} edges"),
                                Field("Top module", runGraph.Graph.TopModuleId),
                                Field("Top module ID matches preview",
                                    runGraph.TopModuleMatchesPublishedPreview ? "Yes" : "No")),
                        TextBlock("Exact receipt-linked output artifacts (SHA-256, independent execution evidence NotRun)")
                            .Bold().FontSize(11),
                        ForEach(receipt.Artifacts.Take(12), artifact =>
                            VStack(2,
                                TextBlock(UiSafetyPolicy.Preview(artifact.Id, 110)).FontSize(11),
                                TextBlock(UiSafetyPolicy.Preview(artifact.Sha256, 75)).FontSize(11))
                                .WithKey("csr:" + artifact.Id)),
                        TextBlock("Candidate observations only · Golden equivalence, binding resolution and independent IP qualification: NotRun / Unqualified.")
                            .FontSize(11)
                    ).Padding(9)).Height(310)),
            TextBlock("SystemRDL source · NotAvailable: no typed importer-admitted raw RDL preview in StudioWorkspaceSession.")
                .FontSize(12),
            TextBlock("PeakRDL dump · NotAvailable: no importer-admitted dump/CSR access map; no address or register inference.")
                .FontSize(12),
            TextBlock("FuseSoC core · NotAvailable: no typed importer-admitted CAPI=2 capture; hooks and dependencies not evaluated.")
                .FontSize(12),
            TextBlock("IP binding example · NotAvailable: local candidate JSON is not an accepted binding/provider qualification.")
                .FontSize(12)
        );
    }
}
