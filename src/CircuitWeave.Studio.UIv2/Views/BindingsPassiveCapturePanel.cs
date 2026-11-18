using CircuitWeave.Studio.Contracts;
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
        bool admitted = session is not null && receipt is not null &&
            CsrCandidateRunReceiptReader.IsSupportedProject(session.Project.ProjectId) &&
            string.Equals(receipt.ProjectId, session.Project.ProjectId, StringComparison.Ordinal) &&
            // The loader's public CSR reader has already cross-checked this exact
            // receipt and its linked artifacts; refuse a mismatched in-memory snapshot.
            receipt.Artifacts.All(item => ExactlyPinned(session, item.Id, item.Sha256)) &&
            session.Artifacts.Count(item =>
                item.Artifact.Kind == StudioArtifactKind.CandidateRunProvenance &&
                string.Equals(item.ActualSha256, receipt.ReceiptSha256,
                    StringComparison.OrdinalIgnoreCase) &&
                ExactlyPinned(session, item.Artifact.Id, receipt.ReceiptSha256)) == 1;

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

    private static bool ExactlyPinned(StudioWorkspaceSession session, string id, string sha)
    {
        StudioArtifactInspection[] matches = session.Artifacts.Where(item =>
            string.Equals(item.Artifact.Id, id, StringComparison.Ordinal)).Take(2).ToArray();
        return matches.Length == 1 &&
            session.Project.Artifacts.Contains(matches[0].Artifact) &&
            matches[0].HasDeclaredDigest && matches[0].ActualSize > 0 &&
            matches[0].ActualSize == matches[0].Artifact.ByteLength &&
            sha is { Length: 64 } &&
            string.Equals(matches[0].Artifact.Sha256, matches[0].ActualSha256,
                StringComparison.Ordinal) &&
            string.Equals(matches[0].ActualSha256, sha, StringComparison.OrdinalIgnoreCase);
    }
}
