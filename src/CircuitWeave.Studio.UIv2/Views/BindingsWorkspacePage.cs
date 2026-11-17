using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class BindingsWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        var artifacts = Props.Session?.Artifacts
            .Where(a => a.Artifact.Kind == StudioArtifactKind.HardwareBindings)
            .Take(50).ToArray() ?? [];
        return VStack(8,
            WorkspaceChrome.Header("Bindings & IP", "Hardware contracts and published lock artifacts", Props.Stale),
            artifacts.Length == 0
                ? WorkspaceChrome.Empty("No bindings artifact",
                    "Unqualified or missing bindings cannot authorize RTL acceptance.")
                : ScrollView(VStack(8,
                    ForEach(artifacts, artifact => VStack(4,
                        TextBlock(UiSafetyPolicy.Preview(artifact.Artifact.Id, 190)).Bold(),
                        TextBlock("Digest inspected · " +
                            (artifact.HasDeclaredDigest ? "declared" : "not declared")),
                        TextBlock("Accepted bytes ≠ qualified binding")
                    ).Padding(12).WithKey(artifact.Artifact.Id)),
                    WorkspaceChrome.Disclaimer()
                ).Padding(10))
        );
    }
}

