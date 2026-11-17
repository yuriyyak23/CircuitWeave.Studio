using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record ArtifactDocumentProps(
    ArtifactDocumentIdentity Identity, StudioWorkspaceSession? Session,
    long Revision, bool Stale, int? SelectedLine, Action<int> SelectLine);

/// <summary>Exact accepted artifact view. No inferred project-wide stage projection.</summary>
internal sealed class ArtifactDocumentPanel : Component<ArtifactDocumentProps>
{
    public override Element Render()
    {
        ArtifactDocumentIdentity key = Props.Identity;
        if (Props.Stale || !key.IsAdmitted(Props.Session, Props.Revision))
            return VStack(7,
                TextBlock("NotAvailable / Blocked").Bold(),
                TextBlock("Stale, ambiguous, missing or mismatched artifact. No content opened."))
                .Padding(14);

        StudioArtifactInspection inspected = Props.Session!.Artifacts.Single(x =>
            string.Equals(x.Artifact.Id, key.ArtifactId, StringComparison.Ordinal));
        RtlArtifactDocument? rtl = key.ViewKind == "SystemVerilog"
            ? RtlWorkspaceProjection.From(Props.Session, Props.Revision).SingleOrDefault(d =>
                d.Identity.HasExactIdentity(key.ProjectId, key.Revision,
                    key.ArtifactId, key.Sha256, "Code"))
            : null;
        RtlTextProjection? text = rtl?.CanDisplay == true
            ? RtlTextProjection.Create(rtl.Text) : null;
        return ScrollView(VStack(8,
            TextBlock("INSPECTED ARTIFACT · StructuralOnly · NOT VERIFIED")
                .Bold().FontSize(14),
            TextBlock("Kind: " + key.ViewKind),
            TextBlock("Artifact ID: " + key.ArtifactId),
            TextBlock("SHA-256: " + key.Sha256).FontSize(11),
            TextBlock("Inspected bytes: " + inspected.ActualSize),
            text is null
                ? TextBlock(rtl?.UnavailableReason ??
                    "Artifact-specific decoded content unavailable (NoData). " +
                    "Project-wide stage content is never substituted.")
                : VStack(4,
                    TextBlock("Bounded, read-only decoded RTL prefix; not proof or original-byte export.")
                        .FontSize(11),
                    ForEach(text.Page(0), line =>
                        Button((Props.SelectedLine == line.Number ? "● " : "") +
                            line.Number + "  " + line.Text,
                            () => Props.SelectLine(line.Number))
                            .AutomationName("Select exact artifact line " + line.Number)
                            .WithKey(line.Number.ToString()))
                )
        ).Padding(12));
    }
}
