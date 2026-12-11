using System.Runtime.CompilerServices;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hooks;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.UIv2.Panels;

internal sealed record ArtifactExplorerProps(StudioWorkspaceSession Session, long Revision,
    bool Stale, UiLanguage Language, Action<StudioArtifactInspection> Open);

internal sealed class ArtifactExplorerPanel : Component<ArtifactExplorerProps>
{
    private sealed record Scope(object Session, long Revision);
    private sealed record Search(Scope? Scope, string Query, int Page, long Attempt);
    private sealed record Draft(Scope? Scope, string Query);
    private sealed record Request(StudioWorkspaceSession Session, Scope Scope, string Query,
        int Page, long Attempt);
    private sealed record Result(Request Request, ArtifactExplorerProjection.Page? Page, string? Error);
    private readonly ConditionalWeakTable<StudioWorkspaceSession, object> _scopes = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Request? _active;
    private long _attempt;

    public override Element Render()
    {
        StudioWorkspaceSession session = Props.Session;
        long revision = Props.Revision;
        Scope scope = new(_scopes.GetValue(session, static _ => new object()), revision);
        (Draft draft, Action<Draft> setDraft) = UseState(new Draft(null, ""));
        (Search search, Action<Search> setSearch) = UseState(new Search(null, "", 0, 0));
        (Result? result, Action<Result?> setResult) = UseState<Result?>(null);
        string query = search.Scope == scope ? search.Query : "";
        int pageIndex = search.Scope == scope ? search.Page : 0;
        long attempt = search.Scope == scope ? search.Attempt : 0;
        string text = draft.Scope == scope ? draft.Query : "";
        Request? request = UseMemo(() => Props.Stale ? null :
            new Request(session, scope, query, pageIndex, attempt),
            scope, Props.Stale, query, pageIndex, attempt);

        bool Current() => ReferenceEquals(session, Props.Session) && revision == Props.Revision && !Props.Stale;
        UseEffect(() =>
        {
            _active = request;
            setResult(null);
            if (request is null) return () => { };
            CancellationTokenSource stop = new();
            CancellationToken token = stop.Token;
            Task work = Task.Run(async () =>
            {
                ArtifactExplorerProjection.Page? page = null;
                string? error = null;
                try
                {
                    await _gate.WaitAsync(token);
                    try { page = ArtifactExplorerProjection.Read(session, revision, query, pageIndex, token); }
                    finally { _gate.Release(); }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception ex) { error = ex.GetType().Name; }
                if (token.IsCancellationRequested) return;
                // Rejected dispatcher: do not deliver on a worker. Explicit retry
                // remains enabled on the next usable UI interaction.
                ReactorApp.UIDispatcher?.TryEnqueue(() =>
                {
                    if (!token.IsCancellationRequested && ReferenceEquals(_active, request) && Current())
                        setResult(new Result(request, page, error));
                });
            });
            return () =>
            {
                if (ReferenceEquals(_active, request)) _active = null;
                stop.Cancel();
                _ = work.ContinueWith(t =>
                {
                    _ = t.Exception;
                    stop.Dispose();
                }, TaskScheduler.Default);
            };
        }, request);

        bool ResultCurrent() => request is not null && ReferenceEquals(result?.Request, request) &&
            ReferenceEquals(_active, request) && Current();
        void Submit(string value, int page)
        {
            if (!Current()) return;
            _active = null;
            string bounded = ProjectExplorerProjection.BoundQuery(value);
            setDraft(new Draft(scope, bounded));
            setSearch(new Search(scope, bounded.Trim(), page, ++_attempt));
        }
        string T(string en, string ru) => UiStrings.Label(en, ru, Props.Language);
        if (Props.Stale)
            return TextBlock(T("STALE · artifact navigation blocked until revalidation.",
                "УСТАРЕЛО · открытие артефактов заблокировано до повторной проверки."))
                .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap).Padding(5);

        ArtifactExplorerProjection.Page? visible = ResultCurrent() ? result?.Page : null;
        Element Rows()
        {
            if (!ResultCurrent())
                return TextBlock(T("Reading inventory… Find retries if delivery is interrupted.",
                    "Чтение списка… Поиск повторит запрос при сбое доставки."))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap);
            if (result?.Error is { } error)
                return TextBlock(T("Inventory unavailable: ", "Список недоступен: ") + error);
            if (visible is null || visible.OverBudget)
                return TextBlock(T("Inventory unavailable or exceeds presentation budget.",
                    "Список недоступен или превышает лимит отображения."))
                    .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap);
            return VStack(4,
                TextBlock(visible.Matches == 0 ? T("No matching declarations.", "Нет подходящих записей.") :
                    $"{visible.Matches} · {T("page", "страница")} {visible.Index + 1}/{visible.PageCount}"),
                visible.Excluded == 0 ? Empty() :
                    TextBlock($"{visible.Excluded} · {T("ambiguous/invalid declarations excluded", "неоднозначных/некорректных записей исключено")}")
                        .TextWrapping(Microsoft.UI.Xaml.TextWrapping.Wrap),
                HStack(4,
                    Button("‹", () => { if (ResultCurrent() && visible.Index > 0) Submit(query, visible.Index - 1); })
                        .IsEnabled(visible.Index > 0).AutomationName(UiStrings.PreviousPage(Props.Language)),
                    Button("›", () => { if (ResultCurrent() && visible.Index + 1 < visible.PageCount) Submit(query, visible.Index + 1); })
                        .IsEnabled(visible.Index + 1 < visible.PageCount).AutomationName(UiStrings.NextPage(Props.Language))),
                ForEach(visible.Rows.GroupBy(row => row.Declaration.Kind), group =>
                    VStack(3,
                        TextBlock(group.Key.ToString()).Bold().FontSize(11),
                        ForEach(group, row =>
                            Button(UiSafetyPolicy.Preview(row.Declaration.Id, 80), () =>
                            {
                                if (ResultCurrent() && row.Identity is { } key && row.Inspection is { } inspected &&
                                    key.IsAdmitted(Props.Session, Props.Revision))
                                    Props.Open(inspected);
                            }).IsEnabled(row.Identity is not null)
                                .AutomationName(T("Open exact artifact ", "Открыть точный артефакт ") +
                                    UiSafetyPolicy.Preview(row.Declaration.Id, 256))
                                .ToolTip(UiSafetyPolicy.Preview(row.Declaration.RelativePath, 240) + " · " +
                                    (row.Identity is null ? T("Not admitted / unavailable", "Не допущен / недоступен") :
                                        T("Read-only inspected artifact", "Проверенный артефакт, только чтение")))
                                .WithKey(row.Declaration.Id))).WithKey(group.Key.ToString())));
        }
        return VStack(4,
            TextBox(text, value =>
            {
                if (Current()) setDraft(new Draft(scope, ProjectExplorerProjection.BoundQuery(value)));
            }, placeholderText: T("Artifact ID / path / kind", "ID / путь / тип артефакта"))
                .AutomationName(T("Search artifact inventory", "Поиск артефактов")),
            HStack(4,
                Button(T("Find", "Поиск"), () => Submit(text, 0))
                    .AutomationName(T("Find or retry artifact inventory", "Найти артефакт или повторить запрос")),
                Button(T("Clear", "Сброс"), () => Submit("", 0))
                    .AutomationName(T("Clear artifact search", "Сбросить поиск артефактов"))),
            Rows()).Padding(5);
    }
}
