using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record ArtifactDocumentProps(
    ArtifactDocumentIdentity Identity, StudioWorkspaceSession? Session,
    long Revision, bool Stale, int? SelectedLine, Action<int> SelectLine);

internal sealed record ArtifactTextReadState(
    ArtifactDocumentIdentity Identity, ArtifactTextPreview? Preview, bool Loading);

/// <summary>Exact accepted artifact view. No inferred project-wide stage projection.</summary>
internal sealed class ArtifactDocumentPanel : Component<ArtifactDocumentProps>
{
    private static readonly object NoSessionDependency = new();

    public override Element Render()
    {
        (ArtifactTextReadState? textRead, Action<ArtifactTextReadState?> setTextRead) =
            UseState<ArtifactTextReadState?>(null);
        ArtifactDocumentIdentity key = Props.Identity;
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        bool stale = Props.Stale;
        UseEffect(() =>
        {
            CancellationTokenSource cancellation = new();
            setTextRead(null);
            if (!stale && session is not null && key.IsAdmitted(session, revision))
            {
                StudioArtifactInspection[] matches = session.Artifacts.Where(x =>
                    string.Equals(x.Artifact.Id, key.ArtifactId, StringComparison.Ordinal)).Take(2).ToArray();
                if (matches.Length == 1 && ArtifactTextPreviewProjection.Supports(matches[0].Artifact.Kind))
                {
                    StudioArtifactInspection inspection = matches[0];
                    setTextRead(new(key, null, Loading: true));
                    _ = Task.Run(async () =>
                    {
                        ArtifactTextPreview preview;
                        try
                        {
                            string? root = Path.GetDirectoryName(session.ProjectPath);
                            preview = string.IsNullOrWhiteSpace(root)
                                ? new(false, null, "Workspace path is unavailable; no content opened.")
                                : await new VerifiedArtifactTextPreviewReader().ReadAsync(
                                    session, inspection, key, root, revision, cancellation.Token)
                                    .ConfigureAwait(false);
                        }
                        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                        {
                            return;
                        }
                        catch (Exception ex)
                        {
                            preview = new(false, null,
                                "Secure text preview unavailable: " + ex.GetType().Name + ".");
                        }

                        if (cancellation.IsCancellationRequested) return;
                        ReactorApp.UIDispatcher?.TryEnqueue(() =>
                        {
                            if (!cancellation.IsCancellationRequested &&
                                ReferenceEquals(Props.Session, session) && Props.Revision == revision &&
                                Props.Identity == key && !Props.Stale)
                                setTextRead(new(key, preview, Loading: false));
                        });
                    }, cancellation.Token);
                }
            }
            return () => cancellation.Cancel();
        }, key, session ?? NoSessionDependency, revision, stale);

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
        ArtifactTextReadState? currentTextRead = textRead?.Identity == key ? textRead : null;
        Element artifactContent = text is not null
            ? VStack(4,
                TextBlock("Bounded, read-only decoded RTL prefix; not proof or original-byte export.")
                    .FontSize(11),
                ForEach(text.Page(0), line =>
                    Button((Props.SelectedLine == line.Number ? "● " : "") +
                        line.Number + "  " + line.Text,
                        () => Props.SelectLine(line.Number))
                        .AutomationName("Select exact artifact line " + line.Number)
                        .WithKey(line.Number.ToString())))
            : currentTextRead?.Preview is { } preview
                ? preview.CanDisplay
                    ? VStack(5,
                        TextBlock(preview.Reason).FontSize(11),
                        TextBlock(preview.Text ?? "").FontFamily(
                            new Microsoft.UI.Xaml.Media.FontFamily("Cascadia Mono")))
                    : TextBlock(preview.Reason)
                : currentTextRead?.Loading == true
                    ? TextBlock("Reading bounded text through the verified artifact reader…")
                    : TextBlock(rtl?.UnavailableReason ??
                        (ArtifactTextPreviewProjection.Supports(inspected.Artifact.Kind)
                            ? "Verified text preview is not available yet."
                            : "Artifact-specific decoded content unavailable (NoData). " +
                              "Project-wide stage content is never substituted."));
        return ScrollView(VStack(8,
            TextBlock("INSPECTED ARTIFACT · StructuralOnly · NOT VERIFIED")
                .Bold().FontSize(14),
            TextBlock("Kind: " + key.ViewKind),
            TextBlock("Artifact ID: " + key.ArtifactId),
            TextBlock("SHA-256: " + key.Sha256).FontSize(11),
            TextBlock("Inspected bytes: " + inspected.ActualSize),
            artifactContent
        ).Padding(12));
    }
}
