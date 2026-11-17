using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record OutputProps(StudioWorkspaceSession? Session, string Message);

internal sealed class OutputPanel : Component<OutputProps>
{
    public override Element Render() => VStack(4,
        TextBlock("OUTPUT / DIAGNOSTICS").Bold().FontSize(12).Padding(6),
        ScrollView(VStack(3,
            TextBlock(UiSafetyPolicy.Preview(Props.Message, 250)),
            ForEach((Props.Session?.Diagnostics ?? []).Take(50), (d, i) =>
                TextBlock(UiSafetyPolicy.Preview(d, 350)).FontSize(12).WithKey("d-" + i))
        ).Padding(8))
    );
}

