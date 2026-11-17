using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ObjectInspectorProps(StudioWorkspaceSession? Session, string? NodeId);

internal sealed class ObjectInspectorPanel : Component<ObjectInspectorProps>
{
    public override Element Render()
    {
        // Memoized for the accepted session and exact selected ID: no whole graph
        // scans on unrelated UI renders, no filesystem reads or guessed relations.
        var facts = UseMemo(() =>
        {
            var graph = Props.Session?.Graph;
            var matches = graph?.Nodes.Where(n => n.Id == Props.NodeId).Take(2).ToArray()
                ?? Array.Empty<StudioGraphNode>();
            StudioGraphNode? node = matches.Length == 1 ? matches[0] : null;
            var incident = node is null ? Array.Empty<StudioGraphEdge>()
                : graph!.Edges.Where(e => e.FromId == node.Id || e.ToId == node.Id)
                    .Take(17).ToArray();
            var mappings = node is null ? Array.Empty<StudioImportedSourceMapping>()
                : Props.Session?.SourceMap?.Mappings.Where(m => m.GraphNodeId == node.Id)
                    .Take(2).ToArray() ?? Array.Empty<StudioImportedSourceMapping>();
            return (Node: node, Ambiguous: matches.Length > 1,
                Edges: incident, Mappings: mappings);
        }, new object[] { Props.Session!, Props.NodeId! });

        var node = facts.Node;
        var map = facts.Mappings.Length == 1 ? facts.Mappings[0] : null;
        var graphSnapshot = Props.Session?.Graph;
        string selected = UiSafetyPolicy.Preview(Props.NodeId, 130);
        return VStack(8,
            TextBlock("INSPECTOR · HWIR").Bold().FontSize(13).Padding(10),
            facts.Ambiguous
                ? TextBlock("Blocked: duplicate published node ID; nothing is cross-probed.")
                    .Padding(10)
                : node is null
                    ? TextBlock("Select one uniquely identified published graph node.").Padding(10)
                    : ScrollView(VStack(7,
                        TextBlock(UiSafetyPolicy.Preview(node.DisplayName, 100)).Bold(),
                        TextBlock("Node ID: " + selected).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock("Kind: " + node.Kind + " · Width: " +
                            UiSafetyPolicy.Preview(node.Width, 60)),
                        TextBlock("Module ID: " + UiSafetyPolicy.Preview(node.ModuleId, 130)),
                        TextBlock("Graph snapshot: " + UiSafetyPolicy.Preview(graphSnapshot?.SnapshotId, 90)),
                        TextBlock("Trust: " + graphSnapshot?.Trust + " · independent proof: NotRun"),
                        TextBlock("Published graph provenance").Bold(),
                        TextBlock("HWIR domain digest: " +
                            UiSafetyPolicy.Preview(graphSnapshot?.Provenance?.HwirDigest, 90))
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock("Source metadata").Bold(),
                        TextBlock(node.Source is null
                            ? "Node source: not published"
                            : UiSafetyPolicy.Preview(node.Source.Repository, 90) + " / " +
                              UiSafetyPolicy.Preview(node.Source.Commit, 60) + " / " +
                              UiSafetyPolicy.Preview(node.Source.RelativePath, 110) + ":" +
                              node.Source.Line + ":" + node.Source.Column)
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock(map is null
                            ? facts.Mappings.Length > 1
                                ? "Source map: ambiguous; navigation blocked."
                                : "Source map: no exact node-ID mapping."
                            : "Source-map candidate (unqualified): " +
                              UiSafetyPolicy.Preview(map.Source.RelativePath, 130) + ":" +
                              map.Source.Line + " · " + UiSafetyPolicy.Preview(map.Role, 60))
                            .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        map is null ? Empty() : VStack(3,
                            TextBlock("Assembly: " + UiSafetyPolicy.Preview(map.Assembly, 90)),
                            TextBlock("Source identity digest: " +
                                UiSafetyPolicy.Preview(map.SourceIdentityDigest, 100))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)),
                        TextBlock("Cross-stage source/RTL navigation is blocked without a unique, exact accepted relation and target identity.")
                            .FontSize(11).Opacity(0.7).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                        TextBlock("Directed published edges (" +
                            (facts.Edges.Length > 16 ? "first 16+" : facts.Edges.Length.ToString()) + ")")
                            .Bold(),
                        ForEach(facts.Edges.Take(16), edge =>
                            TextBlock((edge.ToId == node.Id ? "IN ← " : "OUT → ") +
                                UiSafetyPolicy.Preview(edge.Id, 58) + " [" + edge.Kind + "] " +
                                UiSafetyPolicy.Preview(edge.FromId, 70) + " → " +
                                UiSafetyPolicy.Preview(edge.ToId, 70) +
                                (edge.Label is null ? "" : " (" +
                                    UiSafetyPolicy.Preview(edge.Label, 45) + ")"))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                                .WithKey("edge:" + edge.Id)),
                        TextBlock("Node properties (published, not proof)").Bold(),
                        ForEach((node.Properties ?? new Dictionary<string, string>())
                            .Take(24).ToArray(), prop =>
                            TextBlock(UiSafetyPolicy.Preview(prop.Key, 65) + ": " +
                                UiSafetyPolicy.Preview(prop.Value, 110))
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
                                .WithKey("property:" + prop.Key))
                    ).Padding(10))
        );
    }
}
