using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Bindings;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using CircuitWeave.Studio.UIv2.Source;
using CircuitWeave.Studio.UIv2.Views;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ObjectInspectorProps(
    StudioWorkspaceSession? Session, string? NodeId,
    SourceWorkspaceSelection? Source, long Revision, WorkbenchView Active,
    BindingMatrixSnapshot? Bindings, BindingRowSelection? SelectedBinding, bool Stale);

internal sealed class ObjectInspectorPanel : Component<ObjectInspectorProps>
{
    public override Element Render()
    {
        if (Props.Active == WorkbenchView.Bindings)
        {
            BindingMatrixRow? row = Props.Stale ? null :
                Props.SelectedBinding?.Resolve(Props.Bindings, Props.Revision);
            var entry = row?.Entry;
            return VStack(6,
                TextBlock("BINDING INSPECTOR").Bold().FontSize(13).Padding(12),
                row is null || entry is null
                    ? TextBlock(Props.Stale
                        ? "STALE · selection disabled until revalidation."
                        : "Select a Contract Matrix row for exact source and lock identity.").Padding(12)
                    : ScrollView(VStack(5,
                        TextBlock(UiSafetyPolicy.Preview(entry.BindingId, 160)).Bold(),
                        WorkspaceChrome.Line("Display state", row.Resolution.ToString()),
                        WorkspaceChrome.Line("Reason code", row.ReasonCode),
                        TextBlock("Reason: " + UiSafetyPolicy.Preview(row.Reason, 350)),
                        WorkspaceChrome.Line("Evidence", "UNQUALIFIED · independent verification NotRun"),
                        WorkspaceChrome.Line("Authoring status", entry.DeclaredManifestStatus),
                        WorkspaceChrome.Line("Lock comparison", entry.LockMatch.ToString()),
                        WorkspaceChrome.Line("Source symbol", entry.Source.ExactSymbol),
                        WorkspaceChrome.Line("Assembly", entry.Source.Assembly),
                        WorkspaceChrome.Line("Repository", entry.Source.Repository),
                        WorkspaceChrome.Line("Commit", entry.Source.Commit),
                        WorkspaceChrome.Line("Source path", entry.Source.RelativePath),
                        WorkspaceChrome.Line("Source digest", entry.Source.SourceDigest),
                        WorkspaceChrome.Line("Symbol digest", entry.Source.SymbolDigest),
                        WorkspaceChrome.Line("Module", entry.Hardware.ModuleName),
                        WorkspaceChrome.Line("Semantic ID", entry.Hardware.SemanticId),
                        WorkspaceChrome.Line("Width", entry.Hardware.ResultWidth?.ToString()),
                        WorkspaceChrome.Line("Clock / reset", entry.Hardware.Clock + " / " + entry.Hardware.Reset),
                        WorkspaceChrome.Line("Latency / II", entry.Hardware.LatencyCycles + " / " +
                            entry.Hardware.InitiationInterval),
                        WorkspaceChrome.Line("Provider", entry.Implementation.ProviderId),
                        WorkspaceChrome.Line("Provider version", entry.Implementation.ProviderVersion),
                        WorkspaceChrome.Line("Implementation", entry.Implementation.Kind +
                            " / " + entry.Implementation.ModuleTop),
                        WorkspaceChrome.Line("Policy target", entry.Policy.Target),
                        WorkspaceChrome.Line("Required ladder", string.Join(", ", entry.Policy.RequiredLadder)),
                        WorkspaceChrome.Line("Manifest artifact", row.ManifestArtifactId),
                        WorkspaceChrome.Line("Manifest SHA-256", row.ManifestSha256),
                        WorkspaceChrome.Line("Lock artifact", Props.Bindings?.LockArtifactId),
                        WorkspaceChrome.Line("Lock SHA-256", Props.Bindings?.LockSha256),
                        WorkspaceChrome.Line("Lock symbol", entry.Lock?.SourceSymbolDigest),
                        WorkspaceChrome.Line("Lock semantic", entry.Lock?.SemanticContractDigest),
                        WorkspaceChrome.Line("Lock implementation", entry.Lock?.ImplementationDigest),
                        TextBlock("Typed ports, protocol, provider license and independent IP qualification " +
                            "are not published by the v0.2 reader. Exact cross-probe unavailable.")
                            .FontSize(12),
                        TextBlock("No authoring evidence, matching digest or viewer action grants Verified.")
                            .FontSize(12)
                    ).Padding(10))
            );
        }

        var chosen = Props.Source;
        if (Props.Active == WorkbenchView.Sources)
        {
            if (Props.Session is null || chosen is null ||
                !chosen.IsCurrent(Props.Session, Props.Revision))
                return VStack(8,
                    TextBlock("SOURCE INSPECTOR").Bold().FontSize(13).Padding(12),
                    TextBlock("Choose a source entry and select Details. No source admission is inferred.")
                        .Padding(10));

            var item = chosen.Entry;
            string dependencyKey = item.Assembly + "|" + item.TypeSymbol + "|" + (item.MemberId ?? "");
            var dependencies = item.IsMember && Props.Session.SourceDependencies is not null &&
                Props.Session.SourceDependencies.TryGetValue(dependencyKey, out var observed)
                ? observed : null;
            return VStack(8,
                TextBlock("SOURCE INSPECTOR").Bold().FontSize(13).Padding(12),
                ScrollView(VStack(8,
                    TextBlock(UiSafetyPolicy.Preview(item.Label, 220)).Bold(),
                    WorkspaceLine("Assembly", item.Assembly),
                    WorkspaceLine("Type", item.TypeSymbol),
                    WorkspaceLine("Member ID", item.MemberId ?? "Type inventory only"),
                    WorkspaceLine("Kind", item.Kind),
                    WorkspaceLine("Text", item.TextState.ToString()),
                    TextBlock("Published location / integrity").Bold(),
                    WorkspaceLine("Path", item.File ?? "No exact member location"),
                    WorkspaceLine("Line / column", item.Line is null ? "Unknown" :
                        item.Line + ":" + item.Column),
                    WorkspaceLine("Captured file SHA-256", item.FileSha256 ?? "Not published"),
                    TextBlock("Observed producer facts · NOT Roslyn admission evidence").Bold(),
                    WorkspaceLine("HWIR status", item.HwirProducerStatus ?? "Unknown / not published"),
                    WorkspaceLine("Independent verification", item.VerificationProducerStatus ?? "NotRun / not published"),
                    WorkspaceLine("Blocking reason", item.BlockingReason ?? "No reason published"),
                    WorkspaceLine("Dependency count", item.ObservedDependencyCount?.ToString() ?? "Unknown"),
                    WorkspaceLine("Observed dependency rows", dependencies?.Count.ToString() ?? "Unavailable"),
                    ForEach((dependencies ?? []).Take(15), (d, i) =>
                        TextBlock(UiSafetyPolicy.Preview(d.Kind + " → " + d.Assembly +
                            " / " + d.Target + " @ " + d.File + ":" + d.Line, 235))
                            .FontSize(11).WithKey("dep-" + i)),
                    TextBlock("Publication-wide bridge facts (not symbol-specific)").Bold(),
                    WorkspaceLine("Base commit", Props.Session.BridgeProvenance?.BaseCommit ?? "Not published"),
                    WorkspaceLine("Bridge source kind", Props.Session.BridgeProvenance?.SourceKind ?? "Not published"),
                    WorkspaceLine("Repository", "Not published as an exact source-member property"),
                    WorkspaceLine("Semantic report SHA-256", Props.Session.SourceInventory?.SemanticReportSha256),
                    TextBlock("Source-map relation is not digest-bound to a Roslyn member ID. Cross-probe blocked.")
                        .FontSize(11).Opacity(0.7)
                ).Padding(10))
            );
        }

        var node = Props.Session?.Graph.Nodes.FirstOrDefault(n => n.Id == Props.NodeId);
        return VStack(8,
            TextBlock("INSPECTOR").Bold().FontSize(13).Padding(12),
            node is null
                ? TextBlock("Select a published graph node to inspect properties.").Padding(12)
                : ScrollView(VStack(8,
                    TextBlock(UiSafetyPolicy.Preview(node.DisplayName, 160)).Bold(),
                    TextBlock("Kind: " + node.Kind),
                    TextBlock("ID: " + UiSafetyPolicy.Preview(node.Id, 250)),
                    TextBlock("Module: " + UiSafetyPolicy.Preview(node.ModuleId, 250)),
                    TextBlock("Source: " + (node.Source is null ? "Unmapped" :
                        UiSafetyPolicy.Preview(node.Source.RelativePath, 200))),
                    TextBlock("Line: " + node.Source?.Line),
                    TextBlock("Properties (published, not proof)").Bold(),
                    ForEach((node.Properties ?? new Dictionary<string, string>())
                        .Take(30).ToArray(), prop =>
                        TextBlock(UiSafetyPolicy.Preview(prop.Key, 80) + ": " +
                            UiSafetyPolicy.Preview(prop.Value, 160)).WithKey(prop.Key))
                ).Padding(12))
        );
    }

    private static Element WorkspaceLine(string label, string? text) =>
        VStack(2, TextBlock(label).Bold().FontSize(11),
            TextBlock(UiSafetyPolicy.Preview(text, 200)).FontSize(11));
}
