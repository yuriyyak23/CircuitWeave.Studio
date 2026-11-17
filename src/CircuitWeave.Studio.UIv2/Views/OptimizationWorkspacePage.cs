using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class OptimizationWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        var artifacts = Props.Session?.Artifacts
            .Where(a => a.Artifact.Kind == StudioArtifactKind.Mlir).Take(30).ToArray() ?? [];
        return VStack(6,
            WorkspaceChrome.Header("Optimization", "Compiler pass artifacts and MLIR previews", Props.Stale),
            artifacts.Length == 0 ? WorkspaceChrome.Empty("No pass observations",
                "No optimization history or independently qualified pass report was published.")
                : ScrollView(VStack(7,
                    ForEach(artifacts, artifact =>
                        HStack(12,
                            TextBlock(UiSafetyPolicy.Preview(artifact.Artifact.Id, 180)).Width(360),
                            TextBlock($"Inspected {artifact.ActualSize} bytes"),
                            TextBlock("UNQUALIFIED").Opacity(0.7))
                        .Padding(8).WithKey(artifact.Artifact.Id)),
                    WorkspaceChrome.Disclaimer()
                ).Padding(12))
        );
    }
}

