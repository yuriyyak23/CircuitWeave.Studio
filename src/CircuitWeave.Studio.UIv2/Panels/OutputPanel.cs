using System.Runtime.CompilerServices;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

// The existing two-argument caller remains valid. The shell can supply the
// optional live operation observation and owner-guarded cancellation seam.
internal sealed record OutputProps(StudioWorkspaceSession? Session, string Message,
    UiLanguage Language = UiLanguage.English, OperationsView? Operations = null,
    Action<OperationDisplayRow>? RequestCancel = null);

internal sealed class OutputPanel : Component<OutputProps>
{
    private sealed record Draft(object? Scope, string Query);
    private sealed record Filter(object? Scope, string Query, int Page, long Generation = 0);
    private sealed record Request(StudioWorkspaceSession Session, string Query, int Page);
    private sealed record Result(Request Request, DiagnosticDisplayPage? Page, string? Error);

    private readonly ConditionalWeakTable<StudioWorkspaceSession, object> _scopes = new();
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private Request? _activeRequest;

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        object? scope = session is null ? null : _scopes.GetValue(session, static _ => new object());
        (Draft draft, Action<Draft> setDraft) = UseState(new Draft(null, ""));
        (Filter filter, Action<Filter> setFilter) = UseState(new Filter(null, "", 0));
        (Result? result, Action<Result?> setResult) = UseState<Result?>(null);
        string L(string en, string ru) => UiStrings.Label(en, ru, Props.Language);

        string query = ReferenceEquals(filter.Scope, scope) ? filter.Query : "";
        int pageIndex = ReferenceEquals(filter.Scope, scope) ? filter.Page : 0;
        long generation = ReferenceEquals(filter.Scope, scope) ? filter.Generation : 0;
        string searchText = ReferenceEquals(draft.Scope, scope) ? draft.Query : "";
        Request? request = UseMemo(() => session is null ? null : new Request(session, query, pageIndex),
            scope, query, pageIndex, generation);

        UseEffect(() =>
        {
            _activeRequest = request;
            setResult(null);
            if (request is null) return () => { };
            CancellationTokenSource stop = new();
            CancellationToken token = stop.Token;
            Task work = Task.Run(async () =>
            {
                DiagnosticDisplayPage? page = null;
                string? error = null;
                try
                {
                    await _scanGate.WaitAsync(token).ConfigureAwait(false);
                    try
                    {
                        page = DiagnosticPresentation.Read(request.Session.Diagnostics,
                            request.Query, request.Page, token);
                    }
                    finally { _scanGate.Release(); }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }
                if (token.IsCancellationRequested) return;

                // No worker-thread UI fallback. A retired request cannot deliver
                // even if its callback was already queued before cancellation.
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested && ReferenceEquals(_activeRequest, request) &&
                        ReferenceEquals(request.Session, Props.Session))
                        setResult(new Result(request, page, error));
                });
            });
            return () =>
            {
                if (ReferenceEquals(_activeRequest, request)) _activeRequest = null;
                stop.Cancel();
                _ = work.ContinueWith(completed =>
                {
                    _ = completed.Exception;
                    stop.Dispose();
                }, TaskScheduler.Default);
            };
        }, request);

        bool SessionCurrent() => session is not null && ReferenceEquals(session, Props.Session);
        bool RequestCurrent() => SessionCurrent() && ReferenceEquals(_activeRequest, request);
        bool ResultCurrent() => request is not null && ReferenceEquals(result?.Request, request) && RequestCurrent();
        void Search(string text)
        {
            if (!RequestCurrent()) return;
            string bounded = DiagnosticPresentation.BoundQuery(text);
            setDraft(new Draft(scope, bounded));
            string next = bounded.Trim();
            // A same-query Find is also an explicit retry after an unavailable
            // or rejected delivery. Retire the prior request before rerender.
            _activeRequest = null;
            setFilter(new Filter(scope, next, 0, generation + 1));
        }
        void Go(int index)
        {
            if (!ResultCurrent() || result?.Page is not { } page || index < 0 ||
                index >= page.PageCount || index == pageIndex) return;
            _activeRequest = null;
            setFilter(new Filter(scope, query, index, generation + 1));
        }

        Element Diagnostics()
        {
            if (session is null)
                return TextBlock(UiStrings.NoPublication(Props.Language)).FontSize(12);
            DiagnosticDisplayPage? page = ResultCurrent() ? result?.Page : null;
            Element rows = !ResultCurrent()
                ? TextBlock(L("Reading diagnostics…", "Чтение диагностик…"))
                : result?.Error is { } error
                    ? TextBlock(L("Diagnostics unavailable: ", "Диагностики недоступны: ") + error)
                    : page is null
                        ? TextBlock(L("Diagnostics unavailable.", "Диагностики недоступны."))
                        : VStack(3,
                            TextBlock(query.Length == 0
                                ? L("Published snapshot diagnostics: ", "Диагностики снимка: ") + page.Total
                                : L("Matches in scanned text: ", "Совпадения в просмотренном тексте: ") + page.Matches +
                                    " · " + L("Scanned ", "Просмотрено ") + page.Scanned + "/" + page.Total)
                                .FontSize(12).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                            !page.SearchComplete ? TextBlock(L("Search incomplete: row/character budget or long entries.",
                                "Поиск неполный: лимит записей/символов или длинные записи."))
                                .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
                            page.Rows.Count == 0 ? TextBlock(L("No rows in this page.", "Нет записей на странице.")) : Empty(),
                            HStack(4,
                                Button("‹", () => Go(page.PageIndex - 1)).IsEnabled(page.HasPrevious)
                                    .AutomationName(UiStrings.PreviousPage(Props.Language)),
                                TextBlock(page.PageCount == 0 ? "0/0" : (page.PageIndex + 1) + "/" + page.PageCount).FontSize(12),
                                Button("›", () => Go(page.PageIndex + 1)).IsEnabled(page.HasNext)
                                    .AutomationName(UiStrings.NextPage(Props.Language))),
                            ForEach(page.Rows, row =>
                                TextBlock((row.Index + 1) + " · " + row.Preview).FontSize(12)
                                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).WithKey("d-" + row.Index)));
            return VStack(3,
                TextBox(searchText, value =>
                {
                    if (RequestCurrent()) setDraft(new Draft(scope, DiagnosticPresentation.BoundQuery(value)));
                }, placeholderText: L("Search diagnostic text", "Поиск по тексту диагностики"))
                    .AutomationName(L("Search published diagnostics", "Поиск по диагностикам публикации")),
                HStack(4,
                    Button(L("Find", "Найти"), () => Search(searchText)).IsEnabled(RequestCurrent()),
                    Button(L("Clear", "Очистить"), () => Search("")).IsEnabled(RequestCurrent())),
                rows);
        }

        return VStack(4,
            TextBlock(L("OUTPUT / DIAGNOSTICS", "ВЫВОД / ДИАГНОСТИКИ")).Bold().FontSize(12).Padding(6),
            ScrollView(VStack(4,
                TextBlock(DiagnosticPresentation.Preview(Props.Message, 250))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                Props.Operations is { } operations
                    ? Component<OperationsPanel, OperationsProps>(new(operations, Props.RequestCancel, Props.Language))
                    : Empty(),
                Diagnostics()).Padding(8)));
    }
}
