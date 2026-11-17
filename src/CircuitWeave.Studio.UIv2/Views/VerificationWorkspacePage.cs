using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed class VerificationWorkspacePage : Component<SessionPageProps>
{
    public override Element Render()
    {
        var reports = Props.Session?.Artifacts.Where(a =>
            a.Artifact.Kind == StudioArtifactKind.VerificationReport).Take(50).ToArray() ?? [];
        return VStack(8,
            WorkspaceChrome.Header("Verification", "Independent evidence is never inferred from tool receipts", Props.Stale),
            reports.Length == 0
                ? WorkspaceChrome.Empty("Verification · Not run",
                    "No independently qualified verification report has been admitted.")
                : ScrollView(VStack(8,
                    TextBlock("Published verification report artifacts · UNQUALIFIED").Bold(),
                    ForEach(reports, report =>
                        HStack(12,
                            TextBlock(UiSafetyPolicy.Preview(report.Artifact.Id, 180)).Width(340),
                            TextBlock("Inspected report bytes"),
                            TextBlock("NOT PROOF").Opacity(0.7)
                        ).Padding(10).WithKey(report.Artifact.Id)),
                    WorkspaceChrome.Disclaimer()
                ).Padding(16))
        );
    }
}

