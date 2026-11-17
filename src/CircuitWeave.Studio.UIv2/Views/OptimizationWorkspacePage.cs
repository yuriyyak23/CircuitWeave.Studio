using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Optimization;
using CircuitWeave.Studio.UIv2.Pages;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Views;

internal sealed record OptimizationScopedSearch(OptimizationViewerKey Key, string Query);
internal sealed record OptimizationScopedPage(OptimizationViewerKey Key, int Page);

/// <summary>
/// MLIR artifact inspector. There is no accepted pass execution journal in
/// StudioWorkspaceSession: never manufacture a timeline from planner waves,
/// BuildState, candidate receipts, artifact names or preview ordering.
/// </summary>
internal sealed class OptimizationWorkspacePage : Component<SessionPageProps>
{
    private StudioWorkspaceSession? _cachedSession;
    private long _cachedRevision = -1;
    private IReadOnlyList<OptimizationPreviewDocument> _documents = [];

    public override Element Render()
    {
        var (selectedKey, setSelectedKey) = UseState<OptimizationViewerKey?>(null);
        var (scopedSearch, setScopedSearch) = UseState<OptimizationScopedSearch?>(null);
        var (scopedPage, setScopedPage) = UseState<OptimizationScopedPage?>(null);

        if (Props.Session is null)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "Read-only published MLIR", Props.Stale),
                WorkspaceChrome.Empty("No project", "Choose an accepted studio.project.json to inspect MLIR."));
        if (Props.Stale)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "Previous publication requires refresh", true),
                WorkspaceChrome.Empty("Stale capture",
                    "A project reload was refused. Reopen a validated publication before inspecting optimization artifacts."));

        RefreshProjection();
        if (_documents.Count == 0)
            return VStack(6,
                WorkspaceChrome.Header("Optimization", "Published MLIR artifact browser", false),
                WorkspaceChrome.Empty("No MLIR artifact",
                    "No inspected MLIR artifact was published in the accepted snapshot."),
                NoHistory());

        OptimizationPreviewDocument current = _documents.FirstOrDefault(d =>
                selectedKey is not null && d.Key == selectedKey)
            ?? _documents.FirstOrDefault(d => d.HasText)
            ?? _documents[0];

        string query = scopedSearch?.Key == current.Key ? scopedSearch.Query : "";
        int requestedPage = scopedPage?.Key == current.Key ? scopedPage.Page : 0;
        int page = Math.Clamp(requestedPage, 0, OptimizationPreviewProjector.PageCount(current) - 1);
        var visibleLines = OptimizationPreviewProjector.Page(current, page);
        var matches = OptimizationPreviewProjector.Search(current, query);

        void Choose(OptimizationPreviewDocument document)
        {
            setSelectedKey(document.Key);
            setScopedSearch(null);
            setScopedPage(null);
        }
        void Jump(int line) =>
            setScopedPage(new(current.Key, (Math.Max(1, line) - 1) /
                OptimizationPreviewProjector.PageLines));

        return VStack(6,
            WorkspaceChrome.Header("Optimization",
                "Accepted MLIR bytes · no inferred pass execution or hardware equivalence", false),
            NoHistory(),
            HStack(10,
                VStack(5,
                    TextBlock($"MLIR artifacts · {_documents.Count} shown").Bold().FontSize(13),
                    ScrollView(VStack(3,
                        ForEach(_documents, doc =>
                            Button(VStack(3,
                                TextBlock((doc.Key == current.Key ? "● " : "○ ") +
                                    UiSafetyPolicy.Preview(doc.Key.ArtifactId, 72)).Bold(),
                                TextBlock(doc.HasText ? "Inspected text" : "Unsupported preview")
                                    .FontSize(11).Opacity(0.7)),
                                () => Choose(doc))
                                .AutomationName("Inspect MLIR artifact " +
                                    UiSafetyPolicy.Preview(doc.Key.ArtifactId, 120))
                                .WithKey(doc.Key.ArtifactId + "/" + doc.Key.Sha256))
                    )).Height(435)
                ).Width(210),
                VStack(6,
                    HStack(7,
                        TextBox(query, value => setScopedSearch(new(current.Key,
                            value.Length > OptimizationPreviewProjector.MaxSearchLength
                                ? value[..OptimizationPreviewProjector.MaxSearchLength] : value)),
                            placeholderText: "Search accepted MLIR text")
                            .AutomationName("Search selected MLIR artifact").Width(310),
                        Button("Clear", () => setScopedSearch(new(current.Key, "")))
                            .AutomationName("Clear MLIR search")),
                    HStack(8,
                        TextBlock(current.HasText
                            ? $"{current.Lines.Count} displayed lines" +
                              (current.Truncated ? " · bounded preview" : "")
                            : "No decoded MLIR text").FontSize(12),
                        Button("Previous", () => setScopedPage(new(current.Key, page - 1)))
                            .IsEnabled(page > 0).AutomationName("Previous MLIR page"),
                        TextBlock($"{page + 1}/{OptimizationPreviewProjector.PageCount(current)}")
                            .FontSize(12),
                        Button("Next", () => setScopedPage(new(current.Key, page + 1)))
                            .IsEnabled(page + 1 < OptimizationPreviewProjector.PageCount(current))
                            .AutomationName("Next MLIR page")),
                    current.HasText
                        ? Border(ScrollView(VStack(2,
                            ForEach(visibleLines, line =>
                                TextBlock($"{line.Number,4}  " + UiSafetyPolicy.Preview(line.Text, 420))
                                    .FontFamily("Cascadia Mono").FontSize(12)
                                    .WithKey(line.Number.ToString()))
                        ).Padding(8))).Background(Theme.CardBackground).Height(360)
                        : WorkspaceChrome.Empty("Preview unsupported",
                            UiSafetyPolicy.Preview(current.Detail, 260)),
                    TextBlock(string.IsNullOrEmpty(query)
                        ? "Search is local to the bounded, decoded preview."
                        : $"{matches.Count} visible hits" +
                          (matches.Count == OptimizationPreviewProjector.MaxHits
                              ? " (hit cap)" : "")).FontSize(11).Opacity(0.7),
                    HStack(6,
                        ForEach(matches.Take(3), hit =>
                            Button($"Line {hit.Line}:{hit.Column}", () => Jump(hit.Line))
                                .AutomationName($"Go to MLIR match line {hit.Line} column {hit.Column}")
                                .WithKey(hit.Line + ":" + hit.Column)))
                ).Width(560),
                VStack(6,
                    TextBlock("ORIGIN / OUTLINE").Bold().FontSize(13),
                    TextBlock("Artifact: " + UiSafetyPolicy.Preview(current.Key.ArtifactId, 60))
                        .FontSize(11),
                    TextBlock("SHA-256: " + current.Key.Sha256).FontSize(11),
                    TextBlock("Size: " + current.InspectedSize + " bytes").FontSize(11),
                    TextBlock("Declared SHA: " +
                        (current.HasDeclaredDigest ? "Yes" : "No · inspection only")).FontSize(11),
                    TextBlock("Project: " + UiSafetyPolicy.Preview(current.Key.ProjectId, 60))
                        .FontSize(11),
                    TextBlock("Revision: " + current.Key.AcceptedRevision).FontSize(11),
                    TextBlock("Origin: " + UiSafetyPolicy.Preview(current.OriginPath, 140))
                        .FontSize(11),
                    TextBlock("Lexical markers · no semantic module mapping")
                        .FontSize(11).Opacity(0.75),
                    ScrollView(VStack(3,
                        ForEach(current.Markers.Take(24), marker =>
                            Button("L" + marker.Line + " · " +
                                UiSafetyPolicy.Preview(marker.Label, 60), () => Jump(marker.Line))
                                .AutomationName("Show lexical MLIR marker line " + marker.Line)
                                .WithKey(marker.Line.ToString()))
                    )).Height(150),
                    TextBlock("Execution: NotRun (no admitted journal)").FontSize(11),
                    TextBlock("Evidence: NotRun · no verifier observed").FontSize(11),
                    TextBlock("Tool: NotInspected").FontSize(11)
                ).Width(220)
            ),
            WorkspaceChrome.Disclaimer());
    }

    private static Element NoHistory() =>
        TextBlock("Pass history unavailable · no accepted pass-execution journal, " +
                  "before/after digest pair, worker timing, or executed-wave evidence. " +
                  "Planner waves are not execution results.")
            .FontSize(12).Padding(8).AutomationName("Pass history unavailable");

    private void RefreshProjection()
    {
        if (ReferenceEquals(_cachedSession, Props.Session) && _cachedRevision == Props.Revision)
            return;
        _cachedSession = Props.Session;
        _cachedRevision = Props.Revision;
        var session = Props.Session!;
        _documents = OptimizationPreviewProjector.Capture(session.Project.ProjectId, Props.Revision,
            session.Artifacts
                .Where(a => a.Artifact.Kind == StudioArtifactKind.Mlir)
                .Select(a => new OptimizationArtifactCapture(
                    a.Artifact.Id, a.AbsolutePath, a.ActualSha256, a.ActualSize,
                    a.HasDeclaredDigest, a.Artifact.Sha256, a.Artifact.ByteLength)),
            session.MlirPreviews?.Select(p => new OptimizationPreviewCapture(
                p.ArtifactId, p.AbsolutePath, p.Sha256, p.Size, p.HasDeclaredDigest,
                p.Text, p.UnavailableReason)));
    }
}
