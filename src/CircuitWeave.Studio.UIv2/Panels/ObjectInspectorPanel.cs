using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ObjectInspectorProps(StudioWorkspaceSession? Session, string? NodeId);

internal sealed class ObjectInspectorPanel : Component<ObjectInspectorProps>
{
    public override Element Render()
    {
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
                            UiSafetyPolicy.Preview(prop.Value, 160))
                            .WithKey(prop.Key))
                ).Padding(12))
        );
    }
}

