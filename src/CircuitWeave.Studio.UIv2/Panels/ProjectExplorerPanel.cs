using System.Runtime.CompilerServices;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Navigation;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ProjectExplorerProps(StudioWorkspaceSession? Session,
    Action<WorkbenchView> Open, Action<string> SelectNode, string? SelectedNode,
    bool ShowGraphNodes, Action Hide);

internal sealed class ProjectExplorerPanel : Component<ProjectExplorerProps>
{
    // Only ephemeral presentation state: accepted selection still belongs to StudioRoot.
    private sealed record Filter(object? Scope, string Query, int Page);
    private sealed record Draft(object? Scope, string Query);
    private sealed record Request(StudioWorkspaceSession Session, object Scope, string Query, int Page);
    private sealed record Result(Request Request, ProjectExplorerProjection.Page? Page, string? Error);

    // Session is a record; use reference identity, not its structural equality, for effects.
    private readonly ConditionalWeakTable<StudioWorkspaceSession, object> _scopes = new();
    // At most one scan per mounted panel. No WaitHandle is allocated; pending waits cancel.
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private Request? _activeRequest;

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        object? scope = session is null ? null : _scopes.GetValue(session, static _ => new object());
        (bool stagesExpanded, Action<bool> setStagesExpanded) = UseState(true);
        (bool graphExpanded, Action<bool> setGraphExpanded) = UseState(true);
        (Draft draft, Action<Draft> setDraft) = UseState(new Draft(null, ""));
        (Filter filter, Action<Filter> setFilter) = UseState(new Filter(null, "", 0));
        (Result? result, Action<Result?> setResult) = UseState<Result?>(null);

        string query = ReferenceEquals(filter.Scope, scope) ? filter.Query : "";
        int pageIndex = ReferenceEquals(filter.Scope, scope) ? filter.Page : 0;
        string searchText = ReferenceEquals(draft.Scope, scope) ? draft.Query : "";
        bool visible = session is not null && stagesExpanded && graphExpanded && Props.ShowGraphNodes;
        Request? request = UseMemo(() => visible && session is not null && scope is not null
            ? new Request(session, scope, query, pageIndex) : null,
            scope, visible, query, pageIndex);

        UseEffect(() =>
        {
            _activeRequest = request;
            setResult(null);
            if (request is null) return () => { };
            CancellationTokenSource stop = new();
            CancellationToken token = stop.Token;
            Task work = Task.Run(async () =>
            {
                ProjectExplorerProjection.Page? page = null;
                string? error = null;
                try
                {
                    await _scanGate.WaitAsync(token);
                    try
                    {
                        page = ProjectExplorerProjection.Read(
                            request.Session.Graph.Nodes, request.Query, request.Page, token);
                    }
                    finally { _scanGate.Release(); }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }

                if (token.IsCancellationRequested) return;
                // Never deliver on the worker if the dispatcher is unavailable.
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested && Props.ShowGraphNodes &&
                        ReferenceEquals(_activeRequest, request) &&
                        ReferenceEquals(request.Session, Props.Session))
                        setResult(new Result(request, page, error));
                });
            });
            return () =>
            {
                if (ReferenceEquals(_activeRequest, request)) _activeRequest = null;
                stop.Cancel();
                // Dispose only after the worker leaves its cancellable wait/scan.
                _ = work.ContinueWith(completed =>
                {
                    _ = completed.Exception; // Observe any dispatcher shutdown fault.
                    stop.Dispose();
                }, TaskScheduler.Default);
            };
        }, request);

        bool Current() => session is not null && ReferenceEquals(session, Props.Session);
        bool GraphCurrent() => Current() && Props.ShowGraphNodes;
        bool ResultCurrent() => request is not null && ReferenceEquals(result?.Request, request);
        bool CanUseResult() => GraphCurrent() && ResultCurrent() &&
            ReferenceEquals(_activeRequest, request);

        void Search(string text)
        {
            if (!GraphCurrent() || scope is null || !ReferenceEquals(_activeRequest, request)) return;
            string bounded = ProjectExplorerProjection.BoundQuery(text);
            setDraft(new Draft(scope, bounded));
            string nextQuery = bounded.Trim();
            if (nextQuery != query || pageIndex != 0) _activeRequest = null;
            setFilter(new Filter(scope, nextQuery, 0));
        }

        Element GraphRows()
        {
            if (!graphExpanded) return Empty();
            ProjectExplorerProjection.Page? page = ResultCurrent() ? result?.Page : null;
            bool pending = !ResultCurrent();
            Element rows = pending
                ? TextBlock("Reading published node inventory…").Padding(4)
                : result?.Error is { } error
                    ? TextBlock("Node inventory unavailable: " + error).Padding(4)
                    : page is null
                        ? TextBlock("Node inventory unavailable.").Padding(4)
                        : page.OverBudget
                            ? TextBlock("Explorer node budget exceeded. Use the HWIR workspace.")
                                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Padding(4)
                            : VStack(4,
                                TextBlock(page.TotalMatches == 0
                                    ? "No unique published nodes match."
                                    : $"{page.TotalMatches} matches · page {page.Index + 1}/{page.PageCount}")
                                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                                page.ExcludedIdentities == 0 ? Empty() :
                                    TextBlock($"{page.ExcludedIdentities} ambiguous or invalid nodes excluded.")
                                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                                HStack(4,
                                    Button("‹", () =>
                                    {
                                        if (CanUseResult() && page.Index > 0)
                                        {
                                            _activeRequest = null;
                                            setFilter(new Filter(scope, query, page.Index - 1));
                                        }
                                    }).IsEnabled(page.Index > 0)
                                        .AutomationName("Previous Explorer node page"),
                                    Button("›", () =>
                                    {
                                        if (CanUseResult() && page.Index + 1 < page.PageCount)
                                        {
                                            _activeRequest = null;
                                            setFilter(new Filter(scope, query, page.Index + 1));
                                        }
                                    }).IsEnabled(page.Index + 1 < page.PageCount)
                                        .AutomationName("Next Explorer node page")),
                                ForEach(page.Nodes, node =>
                                    Button((Props.SelectedNode == node.Id ? "● " : "  ") +
                                        UiSafetyPolicy.Preview(node.DisplayName, 68), () =>
                                        {
                                            if (CanUseResult())
                                                Props.SelectNode(node.Id);
                                        })
                                        .ToolTip(UiSafetyPolicy.Preview(node.DisplayName, 512) +
                                            " · " + UiSafetyPolicy.Preview(node.Id, 512))
                                        .AutomationName("Select published node " +
                                            UiSafetyPolicy.Preview(node.Id, 256))
                                        .WithKey(node.Id)));
            return VStack(4,
                TextBox(searchText, value =>
                {
                    if (GraphCurrent())
                        setDraft(new Draft(scope, ProjectExplorerProjection.BoundQuery(value)));
                }, placeholderText: "Node ID / name / module / kind")
                    .AutomationName("Search published graph nodes"),
                HStack(4,
                    Button("Find", () => Search(searchText)).IsEnabled(!pending)
                        .AutomationName("Apply Explorer node search"),
                    Button("Clear", () => Search("")).IsEnabled(!pending)
                        .AutomationName("Clear Explorer node search")),
                rows).Padding(6);
        }

        return VStack(6,
            HStack(5, TextBlock("PROJECT EXPLORER").Bold().FontSize(13).Padding(8),
                Button("×", Props.Hide).AutomationName("Hide Project Explorer")
                    .ToolTip("Hide Project Explorer. Reopen it from View.")),
            session is null
                ? TextBlock("Open a publication to browse artifacts.").Padding(12)
                : ScrollView(VStack(5,
                    Button(stagesExpanded ? "▾ Stages" : "▸ Stages",
                        () => setStagesExpanded(!stagesExpanded))
                        .AutomationName(stagesExpanded ? "Collapse project stages" : "Expand project stages"),
                    stagesExpanded ? VStack(4,
                        ForEach(StageCatalog.All, stage => VStack(3,
                            Button($"{(int)stage.Id:00}  {stage.Title}", () =>
                            {
                                if (Current()) Props.Open(stage.View);
                            }),
                            stage.View == WorkbenchView.Hwir && Props.ShowGraphNodes
                                ? VStack(3,
                                    Button(graphExpanded ? "▾ Published graph nodes" : "▸ Published graph nodes",
                                        () => setGraphExpanded(!graphExpanded))
                                        .AutomationName(graphExpanded ? "Collapse published graph nodes" :
                                            "Expand published graph nodes"),
                                    GraphRows())
                                : Empty()).WithKey(stage.Id.ToString()))) : Empty()
                ).Padding(8)));
    }
}
