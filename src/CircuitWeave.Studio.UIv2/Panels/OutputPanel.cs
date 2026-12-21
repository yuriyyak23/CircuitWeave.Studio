using System.Runtime.CompilerServices;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Localization;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

// Existing caller remains valid. SHELL owns live snapshots, cancellation,
// revision and freshness; unknown values are never inferred from diagnostics.
internal sealed record OutputProps(StudioWorkspaceSession? Session, string Message,
    UiLanguage Language = UiLanguage.English, OperationsView? Operations = null,
    Action<OperationDisplayRow>? RequestCancel = null, long? Revision = null, bool? Stale = null);

internal sealed class OutputPanel : Component<OutputProps>
{
    public override Element Render() => VStack(4,
        TextBlock(UiStrings.Label("OUTPUT / DIAGNOSTICS", "ВЫВОД / ДИАГНОСТИКИ", Props.Language))
            .Bold().FontSize(12).Padding(6),
        ScrollView(VStack(4,
            TextBlock(DiagnosticPresentation.Preview(Props.Message, 250))
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
            Props.Operations is { } operations
                ? Component<OperationsPanel, OperationsProps>(new(operations, Props.RequestCancel, Props.Language))
                : Empty(),
            Component<DiagnosticBrowser, DiagnosticBrowserProps>(
                new(Props.Session, Props.Language, Props.Revision, Props.Stale))).Padding(8)));
}

// Local reusable view for Output and a future Problems/Diagnostics consumer.
// It reads only admitted strings and never derives a source target or severity.
internal sealed record DiagnosticBrowserProps(StudioWorkspaceSession? Session,
    UiLanguage Language, long? Revision = null, bool? Stale = null);

internal sealed class DiagnosticBrowser : Component<DiagnosticBrowserProps>
{
    private sealed record Draft(object? Scope, string Query);
    private sealed record Filter(object? Scope, string Query, int Page, long Generation = 0,
        bool Paused = false, DiagnosticSearchIndex? Index = null);
    // Reference identity also distinguishes identical-query retry requests.
    private sealed class Request(StudioWorkspaceSession session, string query, int page,
        bool paused, DiagnosticSearchIndex? index)
    {
        internal StudioWorkspaceSession Session { get; } = session;
        internal string Query { get; } = query;
        internal int Page { get; } = page;
        internal bool Paused { get; } = paused;
        internal DiagnosticSearchIndex? Index { get; } = index;
    }
    private sealed record Result(Request Request, DiagnosticDisplayPage? Page,
        DiagnosticSearchIndex? Index, string? Error);
    private sealed record Detail(Request Request, int Ordinal, string Text);

    private readonly ConditionalWeakTable<StudioWorkspaceSession, object> _scopes = new();
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private Request? _activeRequest;

    public override Element Render()
    {
        StudioWorkspaceSession? session = Props.Session;
        long? revision = Props.Revision;
        bool? stale = Props.Stale;
        object? sessionKey = session is null ? null : _scopes.GetValue(session, static _ => new object());
        object? scope = UseMemo(() => sessionKey is null ? null : new object(), sessionKey, revision, stale);
        (Draft draft, Action<Draft> setDraft) = UseState(new Draft(null, ""));
        (Filter filter, Action<Filter> setFilter) = UseState(new Filter(null, "", 0));
        (Result? result, Action<Result?> setResult) = UseState<Result?>(null);
        (Request? ready, Action<Request?> setReady) = UseState<Request?>(null);
        (Detail? detail, Action<Detail?> setDetail) = UseState<Detail?>(null);
        string L(string en, string ru) => UiStrings.Label(en, ru, Props.Language);

        bool sameScope = ReferenceEquals(filter.Scope, scope);
        string query = sameScope ? filter.Query : "";
        int pageIndex = sameScope ? filter.Page : 0;
        long generation = sameScope ? filter.Generation : 0;
        bool paused = sameScope && filter.Paused;
        DiagnosticSearchIndex? reuse = sameScope ? filter.Index : null;
        string searchText = ReferenceEquals(draft.Scope, scope) ? draft.Query : "";
        Request? request = UseMemo(() => session is null ? null :
            new Request(session, query, pageIndex, paused, reuse),
            scope, query, pageIndex, generation, paused);

        bool ContextCurrent() => session is not null && ReferenceEquals(session, Props.Session) &&
            revision == Props.Revision && stale == Props.Stale;

        UseEffect(() =>
        {
            _activeRequest = request;
            // Publish a distinct request marker even when result/detail are
            // already null, so pending Cancel/Find become enabled.
            setReady(request);
            if (!sameScope && filter.Index is not null)
                setFilter(new Filter(scope, "", 0));
            setResult(null);
            setDetail(null);
            if (request is null || request.Paused) return () =>
            {
                if (ReferenceEquals(_activeRequest, request)) _activeRequest = null;
            };
            CancellationTokenSource stop = new();
            CancellationToken token = stop.Token;
            Task work = Task.Run(async () =>
            {
                DiagnosticDisplayPage? page = null;
                DiagnosticSearchIndex? index = null;
                string? error = null;
                try
                {
                    await _scanGate.WaitAsync(token).ConfigureAwait(false);
                    try
                    {
                        IReadOnlyList<string> diagnostics = request.Session.Diagnostics;
                        index = request.Index ?? DiagnosticPresentation.BuildIndex(diagnostics, request.Query, token);
                        page = DiagnosticPresentation.ReadPage(diagnostics, index, request.Page, token);
                    }
                    finally { _scanGate.Release(); }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { error = ex.GetType().Name; index = null; }
                if (token.IsCancellationRequested) return;

                // Rejected delivery is never a worker-thread UI update. The
                // still-pending UI can cancel or retry explicitly.
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested && ReferenceEquals(_activeRequest, request) &&
                        ContextCurrent())
                        setResult(new Result(request, page, index, error));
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

        bool RequestCurrent() => request is not null && ContextCurrent() &&
            ReferenceEquals(_activeRequest, request) && ReferenceEquals(ready, request);
        bool ResultCurrent() => RequestCurrent() && ReferenceEquals(result?.Request, request);
        bool Pending() => RequestCurrent() && !paused && !ResultCurrent();

        void Retire(Filter next)
        {
            _activeRequest = null; // Reject old delivery before any rerender.
            setDetail(null);
            setFilter(next);
        }
        void Search(string text)
        {
            if (!RequestCurrent()) return;
            string bounded = DiagnosticPresentation.BoundQuery(text);
            setDraft(new Draft(scope, bounded));
            Retire(new Filter(scope, bounded.Trim(), 0, generation + 1));
        }
        void CancelSearch()
        {
            if (!Pending()) return;
            Retire(new Filter(scope, query, pageIndex, generation + 1, Paused: true));
        }
        void Go(int index)
        {
            if (!ResultCurrent() || result?.Page is not { } page || result.Index is null ||
                index < 0 || index >= page.PageCount || index == page.PageIndex) return;
            Retire(new Filter(scope, query, index, generation + 1, Index: result.Index));
        }
        void Inspect(DiagnosticDisplayRow row)
        {
            if (!ResultCurrent() || request is null || result?.Page is not { } page ||
                !page.Rows.Any(candidate => ReferenceEquals(candidate, row))) return;
            IReadOnlyList<string> diagnostics = request.Session.Diagnostics;
            if (row.Index < 0 || row.Index >= diagnostics.Count) return;
            // Small bounded in-memory detail, no file access or inferred source link.
            setDetail(new Detail(request, row.Index,
                DiagnosticPresentation.Preview(diagnostics[row.Index], DiagnosticPresentation.EntryScanLimit)));
        }

        if (session is null)
            return TextBlock(UiStrings.NoPublication(Props.Language)).FontSize(12);

        DiagnosticDisplayPage? page = ResultCurrent() ? result?.Page : null;
        Detail? selected = ResultCurrent() && ReferenceEquals(detail?.Request, request) ? detail : null;
        Element rows = paused
            ? TextBlock(L("Search cancelled for this view; its result is discarded. Find starts a new search.",
                "Поиск для этого представления отменён; его результат не применяется. Нажмите «Найти» для нового поиска."))
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)
            : !ResultCurrent()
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
                                Button(TextBlock((row.Index + 1) + " · " + row.Preview).FontSize(12)
                                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap), () => Inspect(row))
                                    .AutomationName(L("Inspect diagnostic ", "Просмотреть диагностику ") + (row.Index + 1))
                                    .WithKey("d-" + row.Index)),
                            selected is null ? Empty() : VStack(3,
                                TextBlock(L("Diagnostic detail · #", "Подробности диагностики · №") +
                                    (selected.Ordinal + 1)).Bold(),
                                TextBlock(selected.Text).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                                TextBlock(L("Published text only; exact source target unavailable in this view.",
                                    "Текст публикации; точная ссылка на исходник недоступна в этом представлении."))
                                    .FontSize(11).TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap)));
        return VStack(3,
            stale == true ? TextBlock(L("Stale · retained snapshot diagnostics", "Устаревший снимок · сохранённые диагностики"))
                .Bold().TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap) : Empty(),
            revision is long rev ? TextBlock(UiStrings.SnapshotRevision(rev, Props.Language)).FontSize(11) : Empty(),
            TextBox(searchText, value =>
            {
                if (RequestCurrent()) setDraft(new Draft(scope, DiagnosticPresentation.BoundQuery(value)));
            }, placeholderText: L("Search diagnostic text", "Поиск по тексту диагностики"))
                .AutomationName(L("Search published diagnostics", "Поиск по диагностикам публикации")),
            HStack(4,
                Button(L("Find", "Найти"), () => Search(searchText)).IsEnabled(RequestCurrent()),
                Button(L("Clear", "Очистить"), () => Search("")).IsEnabled(RequestCurrent()),
                Button(L("Cancel search", "Отменить поиск"), CancelSearch).IsEnabled(Pending())
                    .AutomationName(L("Cancel diagnostic search", "Отменить поиск диагностик"))),
            rows);
    }
}
