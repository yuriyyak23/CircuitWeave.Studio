using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components.ExternalTools;

internal sealed record CsrAccessReceiptPanelProps(StudioWorkspaceSession? Workspace);

internal static class CsrAccessReceiptAutomationNames
{
    public static readonly IReadOnlyList<string> All =
    [
        "CSR candidate receipt panel title for no matching project",
        "CSR candidate receipt guidance for no matching project",
        "CSR candidate receipt panel title for unavailable receipt",
        "CSR candidate receipt parsing and artifact-link explanation",
        "CSR producer-reported candidate receipt summary",
        "CSR candidate qualification and trust boundary",
        "CSR candidate receipt SHA-256",
        "Producer-reported candidate status",
        "Producer-reported candidate trust label",
        "Separate producer run-HWIR structural candidate",
        "First bounded producer run-HWIR structural nodes",
        "First bounded producer run-HWIR structural edges"
    ];
}

/// <summary>Read-only presentation of an import-time, bounded CSR candidate receipt.</summary>
internal sealed class CsrAccessReceiptPanel : Component<CsrAccessReceiptPanelProps>
{
    internal sealed record RunHwirView(string ArtifactId, string Sha256, int NodeCount,
        int EdgeCount, string TopModuleId, bool TopModuleMatches, string[] Nodes, string[] Edges);

    internal static RunHwirView? ProjectRunHwir(StudioWorkspaceSession? workspace)
    {
        if (!CsrCandidateRunReceiptReader.IsSupportedProject(workspace?.Project.ProjectId) ||
            workspace?.CsrCandidateRunHwir is not { } run)
            return null;
        return new RunHwirView(run.ArtifactId, run.Sha256, run.Graph.Nodes.Count,
            run.Graph.Edges.Count, run.Graph.TopModuleId, run.TopModuleMatchesPublishedPreview,
            run.Graph.Nodes.Take(100).Select(node =>
                ToolCenterProjection.SafeToolOutput(node.DisplayName, 160) + " · " +
                ToolCenterProjection.SafeToolOutput(node.Kind.ToString(), 64) + " · id " +
                ToolCenterProjection.SafeToolOutput(node.Id, 160)).ToArray(),
            run.Graph.Edges.Take(100).Select(edge =>
                ToolCenterProjection.SafeToolOutput(edge.FromId, 120) + " → " +
                ToolCenterProjection.SafeToolOutput(edge.ToId, 120) + " · " +
                ToolCenterProjection.SafeToolOutput(edge.Kind.ToString(), 64) +
                (string.IsNullOrWhiteSpace(edge.Label) ? "" : " · " + ToolCenterProjection.SafeToolOutput(edge.Label, 120))).ToArray());
    }

    public override Element Render()
    {
        StudioWorkspaceSession? workspace = Props.Workspace;
        StudioCsrCandidateRunReceipt? receipt = workspace?.CsrCandidateRunReceipt;
        RunHwirView? runHwir = ProjectRunHwir(workspace);
        if (!CsrCandidateRunReceiptReader.IsSupportedProject(workspace?.Project.ProjectId))
            return ScrollView(VStack(10,
                TextBlock("CSR candidate receipt · no matching project loaded").Bold().FontSize(20)
                    .AutomationName(CsrAccessReceiptAutomationNames.All[0]),
                TextBlock("Load a supported published CSR project to view its captured receipt. No tool is launched.")
                    .AutomationName(CsrAccessReceiptAutomationNames.All[1]))
                .Padding(16));
        if (receipt is null)
        {
            IReadOnlyList<string> receiptDiagnostics = workspace?.Diagnostics
                .Where(d => d.StartsWith("CSR candidate run receipt view unavailable:", StringComparison.Ordinal) ||
                    d.StartsWith("CSR run receipt view unavailable:", StringComparison.Ordinal))
                .ToArray() ?? Array.Empty<string>();
            return ScrollView(VStack(10,
                TextBlock("CSR candidate receipt · unavailable").Bold().FontSize(20)
                    .AutomationName(CsrAccessReceiptAutomationNames.All[2]),
                TextBlock("The receipt was absent or failed bounded parsing and artifact-link checks during import.")
                    .AutomationName(CsrAccessReceiptAutomationNames.All[3]),
                TextBlock(string.Join("\n", receiptDiagnostics)),
                RunHwirSection(runHwir))
                .Padding(16));
        }

        return ScrollView(VStack(9,
            TextBlock(receipt.ProjectLabel + " run · producer-reported candidate").Bold().FontSize(20)
                .AutomationName(CsrAccessReceiptAutomationNames.All[4]),
            TextBlock("STRUCTURAL ONLY · Formal NotRun · no Golden equivalence · no RTL verification.")
                .AutomationName(CsrAccessReceiptAutomationNames.All[5]),
            TextBlock("Receipt SHA-256 · " + receipt.ReceiptSha256)
                .AutomationName(CsrAccessReceiptAutomationNames.All[6]),
            TextBlock("Candidate status · " + receipt.Status)
                .AutomationName(CsrAccessReceiptAutomationNames.All[7]),
            TextBlock("Trust label · " + receipt.Trust)
                .AutomationName(CsrAccessReceiptAutomationNames.All[8]),
            TextBlock("Producer-reported source hashes"),
            ForEach(receipt.Sources, source => Field(source.Name + " · SHA-256", source.Sha256)
                .WithKey(source.Name)),
            TextBlock($"Producer-reported vectors · source {receipt.SourceVectorCount} · simulated {receipt.SimulatedVectorCount}"),
            TextBlock("Producer-reported simulation result · " + receipt.SimulationResult),
            Field("Producer-reported CIRCT version", receipt.CirctVersion),
            Field("Producer-reported CIRCT executable SHA-256", receipt.CirctExecutableSha256),
            Field("Producer-reported CIRCT archive SHA-256", receipt.CirctArchiveSha256),
            Field("Producer-reported Icarus version", receipt.IverilogVersion),
            Field("Producer-reported Icarus executable SHA-256", receipt.IverilogExecutableSha256),
            Field("Producer run HWIR artifact SHA-256", receipt.RunHwirArtifactSha256),
            Field("Published Studio HWIR preview SHA-256", receipt.PublishedPreviewSha256),
            TextBlock(receipt.RunHwirArtifactMatchesReceipt
                ? "Receipt matches the separately published candidate run-HWIR bytes. The Studio preview is a separate serialization."
                : "Run-HWIR bytes were not separately published, so the receipt digest cannot be checked against them. The Studio preview is a separate serialization."),
            TextBlock("Linked published artifact identities · captured at project import"),
            ForEach(receipt.Artifacts, artifact => Field(artifact.Id + " · SHA-256", artifact.Sha256)
                .WithKey(artifact.Id)),
            TextBlock("Tool versions and executable digests above are producer metadata; Studio did not discover or run these binaries."),
            RunHwirSection(runHwir)
        ).Padding(16));
    }

    private static Element RunHwirSection(RunHwirView? run)
    {
        if (run is null)
            return VStack(4, TextBlock("Separate producer run-HWIR projection · unavailable").Bold(),
                TextBlock("No exact-project, receipt-bound run-HWIR snapshot was captured during import."));
        return VStack(5,
            TextBlock("Separate producer run-HWIR · structural candidate").Bold()
                .AutomationName(CsrAccessReceiptAutomationNames.All[9]),
            TextBlock("STRUCTURAL ONLY · Formal NotRun · this graph is separate from the default published Studio HWIR preview."),
            TextBlock("Artifact ID · " + ToolCenterProjection.SafeToolOutput(run.ArtifactId, 160)),
            TextBlock("Artifact SHA-256 · " + run.Sha256),
            TextBlock($"Nodes · {run.NodeCount} · edges · {run.EdgeCount} · Top module display-ID match · {run.TopModuleMatches}"),
            TextBlock("Top module ID · " + ToolCenterProjection.SafeToolOutput(run.TopModuleId, 160)),
            TextBlock("First 100 structural nodes").AutomationName(CsrAccessReceiptAutomationNames.All[10]),
            ForEach(run.Nodes.Select((value, index) => (value, index)), item =>
                TextBlock(item.value).WithKey("run-hwir-node-" + item.index)),
            run.NodeCount > run.Nodes.Length ? TextBlock("Additional nodes omitted.") : Empty(),
            TextBlock("First 100 structural edges").AutomationName(CsrAccessReceiptAutomationNames.All[11]),
            ForEach(run.Edges.Select((value, index) => (value, index)), item =>
                TextBlock(item.value).WithKey("run-hwir-edge-" + item.index)),
            run.EdgeCount > run.Edges.Length ? TextBlock("Additional edges omitted.") : Empty());
    }

    private static Element Field(string label, string value) =>
        VStack(2, TextBlock(label).Bold(), TextBlock(value));
}
