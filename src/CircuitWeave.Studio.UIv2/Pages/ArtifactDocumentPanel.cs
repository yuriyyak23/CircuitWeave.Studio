using System.Runtime.CompilerServices;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Rtl;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using Microsoft.UI.Reactor.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Pages;

internal sealed record ArtifactDocumentProps(
    ArtifactDocumentIdentity Identity, StudioWorkspaceSession? Session,
    long Revision, bool Stale, int? SelectedLine, Action<int> SelectLine);

internal sealed record ArtifactTextReadState(
    ArtifactDocumentViewRequest Request, ArtifactTextPreview? Preview, bool Loading);

/// <summary>Exact accepted artifact view. No inferred project-wide stage projection.</summary>
internal sealed class ArtifactDocumentPanel : Component<ArtifactDocumentProps>
{
    private readonly ConditionalWeakTable<StudioWorkspaceSession, object> _scopes = new();
    private readonly SemaphoreSlim _readGate = new(1, 1);
    private ArtifactDocumentViewRequest? _activeRead;
    private ArtifactDocumentViewRequest? _focusedRequest;
    private object? _focusTicket;
    private long _retrySequence;

    public override Element Render()
    {
        ElementRef<ScrollViewer> contentRef = this.UseElementRef<Microsoft.UI.Xaml.Controls.ScrollViewer>();
        bool isWindowActive = UseIsActive();
        ArtifactDocumentIdentity key = Props.Identity;
        StudioWorkspaceSession? session = Props.Session;
        long revision = Props.Revision;
        bool stale = Props.Stale;
        object? scope = session is null ? null : _scopes.GetValue(session, static _ => new object());
        ArtifactDocumentViewRequest? request = UseMemo(() =>
            session is not null && !stale && key.IsAdmitted(session, revision)
                ? new ArtifactDocumentViewRequest(session, revision, key) : null,
            scope, key, revision, stale);
        bool Current() => request is not null &&
            request.IsCurrent(Props.Session, Props.Revision, Props.Identity, Props.Stale);

        UseEffect(() =>
        {
            if (!isWindowActive || request is null || ReferenceEquals(_focusedRequest, request))
                return static () => { };
            object ticket = new();
            _focusTicket = ticket;
            Microsoft.UI.Xaml.Controls.ScrollViewer? pendingTarget = null;
            Microsoft.UI.Xaml.RoutedEventHandler? loadedHandler = null;

            bool CanFocus() => ReferenceEquals(_focusTicket, ticket) && Current();
            void FocusArtifactContent()
            {
                if (!CanFocus() || contentRef.Current is not { } target) return;
                if (!target.IsLoaded)
                {
                    if (pendingTarget is not null && loadedHandler is not null)
                        pendingTarget.Loaded -= loadedHandler;
                    pendingTarget = target;
                    loadedHandler = (_, _) =>
                    {
                        target.Loaded -= loadedHandler;
                        loadedHandler = null;
                        pendingTarget = null;
                        if (CanFocus() && ReferenceEquals(contentRef.Current, target))
                            TryFocus(target);
                    };
                    target.Loaded += loadedHandler;
                    return;
                }
                TryFocus(target);
            }
            void TryFocus(Microsoft.UI.Xaml.Controls.ScrollViewer target)
            {
                if (!CanFocus() || target.XamlRoot is null) return;
                try
                {
                    if (target.Focus(FocusState.Keyboard)) _focusedRequest = request;
                }
                catch (Exception ex) when (ex is InvalidOperationException or
                    System.Runtime.InteropServices.COMException) { }
            }
            ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                if (CanFocus()) ReactorApp.UIDispatcher?.TryEnqueue(FocusArtifactContent);
            });
            return () =>
            {
                if (ReferenceEquals(_focusTicket, ticket)) _focusTicket = null;
                if (pendingTarget is { } target && loadedHandler is not null)
                    target.Loaded -= loadedHandler;
            };
        }, request, isWindowActive);

        (long retry, Action<long> setRetry) = UseState(0L);
        (ArtifactTextReadState? textRead, Action<ArtifactTextReadState?> setTextRead) =
            UseState<ArtifactTextReadState?>(null);
        // Retrying creates a distinct request, even with the same artifact key.
        ArtifactDocumentViewRequest? readRequest = UseMemo(() => request is null ? null :
            new ArtifactDocumentViewRequest(request.Session, request.Revision, request.Identity),
            request, retry);
        UseEffect(() =>
        {
            _activeRead = readRequest;
            setTextRead(null);
            if (readRequest is null) return static () => { };
            StudioWorkspaceSession captured = readRequest.Session;
            StudioArtifactInspection[] matches = captured.Artifacts.Where(x =>
                string.Equals(x.Artifact.Id, key.ArtifactId, StringComparison.Ordinal)).Take(2).ToArray();
            if (matches.Length != 1 || !ArtifactTextPreviewProjection.Supports(matches[0].Artifact.Kind))
                return () => { if (ReferenceEquals(_activeRead, readRequest)) _activeRead = null; };

            StudioArtifactInspection inspection = matches[0];
            CancellationTokenSource cancellation = new();
            CancellationToken token = cancellation.Token;
            setTextRead(new(readRequest, null, Loading: true));
            Task work = Task.Run(async () =>
            {
                ArtifactTextPreview preview;
                try
                {
                    await _readGate.WaitAsync(token);
                    try
                    {
                        string? root = Path.GetDirectoryName(captured.ProjectPath);
                        preview = string.IsNullOrWhiteSpace(root)
                            ? new(false, null, "Workspace path is unavailable; no content opened.")
                            : await new VerifiedArtifactTextPreviewReader().ReadAsync(
                                captured, inspection, key, root, revision, token).ConfigureAwait(false);
                    }
                    finally { _readGate.Release(); }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex)
                {
                    preview = new(false, null,
                        "Secure text preview unavailable: " + ex.GetType().Name + ".");
                }

                if (token.IsCancellationRequested) return;
                // No worker-side UI fallback if dispatch fails. The visible
                // retry command can reissue the exact bounded read.
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested && ReferenceEquals(_activeRead, readRequest) &&
                        readRequest.IsCurrent(Props.Session, Props.Revision, Props.Identity, Props.Stale))
                        setTextRead(new(readRequest, preview, Loading: false));
                });
            });
            return () =>
            {
                if (ReferenceEquals(_activeRead, readRequest)) _activeRead = null;
                cancellation.Cancel();
                _ = work.ContinueWith(t =>
                {
                    _ = t.Exception;
                    cancellation.Dispose();
                }, TaskScheduler.Default);
            };
        }, readRequest);

        void RetryRead()
        {
            if (!Current()) return;
            _activeRead = null;
            setRetry(++_retrySequence);
        }

        if (request is null || !Current())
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
        ArtifactTextReadState? currentTextRead = readRequest is not null &&
            ReferenceEquals(textRead?.Request, readRequest) && ReferenceEquals(_activeRead, readRequest)
            ? textRead : null;
        int page = text is null ? 0 : Math.Clamp(((Props.SelectedLine ?? 1) - 1) / RtlTextProjection.LinesPerPage, 0, text.Pages - 1);
        void ChangePage(int target)
        {
            if (Current() && text is not null && target >= 0 && target < text.Pages &&
                key.IsAdmitted(Props.Session, Props.Revision))
                Props.SelectLine(target * RtlTextProjection.LinesPerPage + 1);
        }
        Element artifactContent = text is not null
            ? VStack(4,
                TextBlock("Bounded, read-only decoded RTL prefix; not proof or original-byte export.")
                    .FontSize(11),
                HStack(6,
                    Button("Previous", () => ChangePage(page - 1)).IsEnabled(page > 0),
                    TextBlock($"Page {page + 1} / {text.Pages}"),
                    Button("Next", () => ChangePage(page + 1)).IsEnabled(page + 1 < text.Pages)),
                ForEach(text.Page(page), line =>
                    Button((Props.SelectedLine == line.Number ? "● " : "") +
                        line.Number + "  " + line.Text,
                        () =>
                        {
                            if (Current() && key.IsAdmitted(Props.Session, Props.Revision))
                                Props.SelectLine(line.Number);
                        })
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
            ArtifactTextPreviewProjection.Supports(inspected.Artifact.Kind) && text is null
                ? Button("Retry verified preview", RetryRead)
                    .AutomationName("Retry verified read-only artifact preview") : Empty(),
            artifactContent
        ).Padding(12)).IsTabStop(true)
            .AutomationName("Exact artifact read-only content")
            .Ref(contentRef);
    }
}
