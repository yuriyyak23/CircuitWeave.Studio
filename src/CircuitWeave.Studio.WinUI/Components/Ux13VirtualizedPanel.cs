using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Controls;
using Microsoft.UI.Reactor.Core;
using static Microsoft.UI.Reactor.Factories;

namespace CircuitWeave.Studio.WinUI.Components;

internal sealed record Ux13VirtualizedPanelProps(
    string ActiveTab, StudioGraphSnapshot Graph, StudioWorkspaceSession Workspace,
    long SnapshotRevision, string? SelectedNodeId, Action<string> Select,
    Ux13ViewStateStore Preferences, string? SnapshotWarning);

/// <summary>
/// Opt-in large-data surface: one active projection, no unbounded ScrollView,
/// and an index-driven virtualized WinUI ItemsRepeater (via Reactor VirtualList).
/// The original WorkbenchContent remains available from Settings.
/// </summary>
internal sealed class Ux13VirtualizedPanel : Component<Ux13VirtualizedPanelProps>
{
    private readonly Ux13RevisionGate _indexGate = new();
    private readonly Ux13RevisionGate _searchGate = new();
    private VirtualListRef? _list;
    // Do not let the initial virtualization callback overwrite restored scroll state.
    private string? _viewportRestoredFor;

    public static bool Supports(string panel) => panel is
        "Architecture" or "CPU Inspector" or "Source Map" or
        "Waveforms" or "Retire Traces" or "Diagnostics";

    public override Element Render()
    {
        long revision = Props.SnapshotRevision;
        string tab = Props.ActiveTab;
        Ux13TabPreference saved = Props.Preferences.Read(revision, tab);

        // Component instances may be reused when only ActiveTab changes.
        // Revision-only state silently leaked search/order/partition across tabs.
        ((long Revision, string Tab, string Value) draft,
            Action<(long Revision, string Tab, string Value)> setDraft) =
            UseState((revision, tab, saved.Filter));
        ((long Revision, string Tab, bool Value) ordering,
            Action<(long Revision, string Tab, bool Value)> setOrdering) =
            UseState((revision, tab, saved.Reverse));
        ((long Revision, string Tab, int Value) partitionState,
            Action<(long Revision, string Tab, int Value)> setPartition) =
            UseState((revision, tab, saved.Partition));
        (Ux13Projection? indexed, Action<Ux13Projection?> setIndexed) = UseState<Ux13Projection?>(null);
        (Ux13Matches? matched, Action<Ux13Matches?> setMatched) = UseState<Ux13Matches?>(null);
        ((long Revision, string Tab, int Partition, string Query, bool Reverse,
            int First, int Last) visible,
            Action<(long Revision, string Tab, int Partition, string Query, bool Reverse,
                int First, int Last)> setVisible) =
            UseState((revision, tab, saved.Partition, saved.Filter, saved.Reverse, 0, -1));
        (string? problem, Action<string?> setProblem) = UseState<string?>(null);
        (string? measurements, Action<string?> setMeasurements) = UseState<string?>(null);
        (string? focusNotice, Action<string?> setFocusNotice) = UseState<string?>(null);

        // Dispose background cancellation sources when this active view is unmounted,
        // e.g. tab/project switch or legacy fallback. This is separate from WorkbenchLoadGate.
        UseEffect(() => () =>
        {
            _indexGate.Dispose();
            _searchGate.Dispose();
            _list = null;
        }, Array.Empty<object>());

        string query = draft.Revision == revision && draft.Tab == tab ? draft.Value : saved.Filter;
        bool reverse = ordering.Revision == revision && ordering.Tab == tab
            ? ordering.Value : saved.Reverse;
        int partition = partitionState.Revision == revision && partitionState.Tab == tab
            ? partitionState.Value : saved.Partition;

        Ux13Projection? current = indexed is not null &&
            indexed.Revision == revision && indexed.Tab == tab && indexed.Partition == partition
            ? indexed : null;

        void Remember(Func<Ux13TabPreference, Ux13TabPreference> update)
        {
            if (Props.SnapshotRevision != revision || Props.ActiveTab != tab) return;
            Props.Preferences.Save(update(Props.Preferences.Read(revision, tab)));
        }

        void ChangeQuery(string text)
        {
            string bounded = text.Length <= 128 ? text : text[..128];
            Remember(old => old with { Filter = bounded, FirstVisibleIndex = 0, ScrollOffset = 0 });
            setDraft((revision, tab, bounded));
        }

        void ChangeSort()
        {
            Remember(old => old with { Reverse = !reverse, FirstVisibleIndex = 0, ScrollOffset = 0 });
            setOrdering((revision, tab, !reverse));
        }

        void ChangePartition(int next)
        {
            Remember(old => old with { Partition = next, Filter = "", FirstVisibleIndex = 0, ScrollOffset = 0 });
            setPartition((revision, tab, next));
            setDraft((revision, tab, ""));
        }

        // Snapshot-index construction happens only after the view mounts.
        // A project switch, tab switch, or unmount cancels its old ticket.
        UseEffect(() =>
        {
            Ux13Ticket ticket = _indexGate.Begin(revision);
            _ = BuildIndexAsync(ticket, tab, partition, Props.Graph, Props.Workspace, setIndexed, setProblem);
            return () => _indexGate.Cancel(ticket);
        }, Props.Graph, Props.Workspace, revision, tab, partition);

        // Filtering/sorting is independent UI-only work. A delayed old result
        // cannot override a newer query or accepted snapshot.
        UseEffect(() =>
        {
            if (current is null || (query.Length == 0 && !reverse))
                return () => { };
            Ux13Ticket ticket = _searchGate.Begin(revision);
            _ = SearchAsync(ticket, current, query, reverse, setMatched, setProblem);
            return () => _searchGate.Cancel(ticket);
        }, current, query, reverse, revision);

        // A completed projection is required before any row template is mounted.
        // Existing source identity is never inferred from a display name.
        IReadOnlyList<Ux13Row> rows = current is null ? Array.Empty<Ux13Row>() :
            query.Length == 0 && !reverse ? current.Rows :
            matched is not null && matched.Revision == revision &&
                matched.Tab == tab && matched.Partition == partition &&
                matched.Query == query && matched.Reverse == reverse &&
                string.Equals(matched.RelationDigest, current.RelationDigest, StringComparison.Ordinal)
                ? matched.Rows : Array.Empty<Ux13Row>();

        bool searching = current is not null && (query.Length > 0 || reverse) &&
            !(matched is not null && matched.Revision == revision &&
              matched.Tab == tab && matched.Partition == partition &&
              matched.Query == query && matched.Reverse == reverse &&
              string.Equals(matched.RelationDigest, current.RelationDigest, StringComparison.Ordinal));
        bool rangeCurrent = visible.Revision == revision &&
            visible.Tab == tab && visible.Partition == partition &&
            visible.Query == query && visible.Reverse == reverse &&
            rows.Count > 0 && visible.First >= 0 && visible.Last >= visible.First;
        int first = rangeCurrent ? visible.First : -1;
        int last = rangeCurrent ? Math.Min(rows.Count - 1, visible.Last) : -1;
        int viewportRows = last >= first && first >= 0 ? last - first + 1 : 0;
        // Unique to the admitted revision, active tab/partition and relation provenance.
        // This is UI state only, not a new publication identity.
        string viewportKey = revision + "|" + tab + "|" + partition + "|" + query + "|" +
            reverse + "|" + (current?.RelationDigest ?? "no-pinned-map");

        // Restores the scroll index after unmount/remount of an inactive tab.
        // Actual native keyboard focus and pixel-perfect restoration require Windows QA.
        UseEffect(() =>
        {
            // The first onVisibleRangeChanged can run before the imperative ref is
            // restored. Ignore it until ScrollToIndex has been requested.
            _viewportRestoredFor = null;
            if (rows.Count > 0 && _list is not null)
            {
                Ux13TabPreference remember = Props.Preferences.Read(revision, tab);
                int target = Math.Clamp(remember.FirstVisibleIndex, 0, rows.Count - 1);
                if (double.IsFinite(remember.ScrollOffset) && remember.ScrollOffset > 0)
                    _list.RestoreScrollOffset(remember.ScrollOffset);
                else
                    _list.ScrollToIndex(target);
                _viewportRestoredFor = viewportKey;
            }
            return () =>
            {
                if (_viewportRestoredFor == viewportKey) _viewportRestoredFor = null;
            };
        }, current, matched, query, reverse, revision);

        return VStack(10,
            TextBlock(tab + " · virtualized UI preview").Bold().FontSize(18),
            TextBlock("Read-only snapshot projection · NOT VERIFIED · no external tools started")
                .Opacity(0.75),
            Props.SnapshotWarning is null ? Empty() :
                TextBlock("STALE: previous accepted capture retained; " +
                    WorkbenchPreview.Text(Props.SnapshotWarning, 240)).Bold()
                    .AutomationName("Stale published snapshot warning"),
            tab == "Architecture"
                ? HStack(8,
                    Button((partition == 0 ? "● " : "") + "Modules and instances",
                        () => ChangePartition(0)).AutomationName("Architecture modules and instances"),
                    Button((partition == 1 ? "● " : "") + "All graph nodes",
                        () => ChangePartition(1)).AutomationName("Architecture all admitted graph nodes"))
                : Empty(),
            tab == "Waveforms"
                ? HStack(8,
                    Button((partition == 0 ? "● " : "") + "Signals",
                        () => ChangePartition(0)).AutomationName("View VCD signal declarations"),
                    Button((partition == 1 ? "● " : "") + "Transitions",
                        () => ChangePartition(1)).AutomationName("View VCD transitions"))
                : Empty(),
            HStack(8,
                TextBox(query, ChangeQuery, placeholderText: "Search admitted snapshot rows")
                    .AutomationName("Filter " + tab + " rows · bounded UI index").Width(360),
                Button(reverse ? "Original order" : "Reverse order", ChangeSort)
                    .AutomationName("Reverse local UI row order")),
            TextBlock(current is null
                ? "Indexing active snapshot · previous snapshot results hidden"
                : "Scope: " + current.Scope + " · total " + current.Total +
                    " · admitted " + current.Rows.Count +
                    " · filtered " + (searching ? "PENDING (not zero)" : rows.Count.ToString()) +
                    " · viewport indices " + (rangeCurrent ? viewportRows.ToString() : "NotMeasured") +
                    " · native realized controls: NotMeasured until probe" +
                    " · viewport " + (!rangeCurrent ? "unknown" : (first + 1) + "–" + (last + 1)))
                .AutomationName("Total admitted filtered and visible row counts"),
            current?.Truncated == true
                ? TextBlock("TRUNCATED / PARTIAL COVERAGE: display index holds at most " +
                    Ux13Projection.MaxRows + " rows from the admitted data. Hidden rows are NOT absent findings. " +
                    "Search covers admitted preview only; no full-traceability claim.")
                    .Bold()
                : Empty(),
            current is null ? TextBlock(problem ?? "Preparing UI-only index…") :
                searching ? TextBlock(problem ?? "Searching admitted snapshot rows… results pending; NOT VERIFIED") :
                rows.Count == 0 ? TextBlock(problem ??
                    (query.Length > 0 || reverse ? "No matching rows within the admitted UI index. Partial coverage may apply." :
                        "No rows published in this scope. NOT RUN does not mean Verified.")) :
                VirtualList(
                    itemCount: rows.Count,
                    renderItem: i =>
                    {
                        Ux13Row row = rows[i];
                        bool selectable = row.ExactGraphNodeId is not null;
                        return selectable
                            ? Button((row.ExactGraphNodeId == Props.SelectedNodeId ? "● " : "") +
                                row.Title + " · " + row.Detail,
                                () =>
                                {
                                    if (Props.SnapshotRevision != revision) return;
                                    Remember(old => old with { FocusedKey = row.Key });
                                    Props.Select(row.ExactGraphNodeId!);
                                })
                                .AutomationName("Select exact snapshot node " + row.Title + " · " + row.Key)
                                .Height(46)
                            : TextBlock(row.Title + " · " + row.Detail +
                                " · unqualified, no exact selectable graph identity")
                                .AutomationName("Read-only snapshot row " + row.Key).Height(46);
                    },
                    getItemKey: i => rows[i].Key,
                    itemHeight: 48,
                    onVisibleRangeChanged: (start, end) =>
                    {
                        if (Props.SnapshotRevision != revision || Props.ActiveTab != tab) return;
                        if (start < 0 || end < start) return;
                        if (_viewportRestoredFor != viewportKey) return;
                        double offset = _list?.ScrollOffset ?? 0;
                        Remember(old => old with
                        {
                            FirstVisibleIndex = start,
                            ScrollOffset = double.IsFinite(offset) ? Math.Max(0, offset) : 0
                        });
                        if (!rangeCurrent || visible.First != start || visible.Last != end)
                            setVisible((revision, tab, partition, query, reverse, start, end));
                    },
                    @ref: r => _list = r)
                    .Height(460)
                    .AutomationName("Virtualized " + tab + " read-only rows"),
            current is not null && rows.Count > 0
                ? HStack(8,
                    Button("Restore selected row focus", () =>
                    {
                        string? key = Props.Preferences.Read(revision, tab).FocusedKey;
                        int target = -1;
                        for (int i = 0; i < rows.Count; ++i)
                            if (rows[i].Key == key) { target = i; break; }
                        if (target < 0 || _list is null)
                        {
                            setFocusNotice("No previously selected row exists in this admitted view. Search/partition may have changed.");
                            return;
                        }
                        _list.ScrollToIndex(target);
                        int expected = target;
                        ReactorApp.UIDispatcher?.TryEnqueue(() =>
                        {
                            if (Props.SnapshotRevision != revision || Props.ActiveTab != tab)
                                return;
                            Ux13TabPreference now = Props.Preferences.Read(revision, tab);
                            if (now.Partition != partition || now.Filter != query ||
                                now.Reverse != reverse) return; // stale filter/partition focus
                            bool restored = Ux13ViewportProbe.TryFocusRealized(_list?.Repeater, expected);
                            setFocusNotice(restored ? "Native row focus restored." :
                                "Row not yet realized; use Tab/arrow navigation after scrolling.");
                        });
                    }).AutomationName("Restore keyboard focus to last selected exact row"),
                    Button("Measure native viewport", () => setMeasurements(
                        "Revision " + revision + " · " + tab + " · " + partition + " · " +
                        Ux13ViewportProbe.Capture(_list?.Repeater, current.Rows.Count, rows.Count)))
                        .AutomationName("Measure actual WinUI viewport and process memory"),
                    Button("Sample dispatcher p50/p95 proxy", () =>
                        _ = SampleDispatcherAsync(revision, tab, partition, setMeasurements))
                        .AutomationName("Measure Windows dispatcher queue responsiveness"))
                : Empty(),
            focusNotice is null ? Empty() : TextBlock(focusNotice)
                .AutomationName("Selected row keyboard focus restoration result"),
            measurements is null ? Empty() : TextBlock(measurements)
                .AutomationName("Measured UX13 viewport and memory metrics"),
            current is not null && rows.Count > 0
                ? TextBlock("Keyboard: Tab to enter list; navigation remains native. " +
                    "Selecting an exact node updates the existing Inspector; observations are not proof.")
                    .Opacity(0.7)
                : Empty()
        ).Padding(12);
    }

    private async Task SampleDispatcherAsync(long revision, string tab, int partition,
        Action<string?> publish)
    {
        try
        {
            string result = await Ux13ViewportProbe.MeasureDispatchAsync();
            if (Props.SnapshotRevision == revision && Props.ActiveTab == tab &&
                Props.Preferences.Read(revision, tab).Partition == partition) publish(result);
        }
        catch (Exception ex)
        {
            if (Props.SnapshotRevision == revision && Props.ActiveTab == tab)
                publish("NotRun: Windows dispatcher sample failed: " + WorkbenchPreview.Text(ex.Message, 160));
        }
    }

    private async Task BuildIndexAsync(Ux13Ticket ticket, string tab, int partition,
        StudioGraphSnapshot graph, StudioWorkspaceSession workspace,
        Action<Ux13Projection?> publish, Action<string?> failure)
    {
        try
        {
            Ux13Projection index = await Task.Run(
                () => Ux13Projection.Build(ticket.Revision, tab, partition, graph,
                    workspace, ticket.Token), ticket.Token);
            ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                if (!_indexGate.IsCurrent(ticket) || Props.SnapshotRevision != ticket.Revision ||
                    Props.ActiveTab != tab) return;
                publish(index);
                failure(null);
            });
        }
        catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                if (_indexGate.IsCurrent(ticket) && Props.SnapshotRevision == ticket.Revision)
                    failure("UI projection unavailable, no data modified: " + WorkbenchPreview.Text(ex.Message, 160));
            });
        }
    }

    private async Task SearchAsync(Ux13Ticket ticket, Ux13Projection index,
        string query, bool reverse, Action<Ux13Matches?> publish, Action<string?> failure)
    {
        try
        {
            await Task.Delay(180, ticket.Token);
            IReadOnlyList<Ux13Row> filtered = await Task.Run(
                () => Ux13Projection.Filter(index, query, reverse, ticket.Token), ticket.Token);
            ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                if (!_searchGate.IsCurrent(ticket) || Props.SnapshotRevision != ticket.Revision ||
                    Props.ActiveTab != index.Tab) return;
                publish(new Ux13Matches(ticket.Revision, index.Tab, index.Partition,
                    query, reverse, filtered, index.RelationDigest));
                failure(null);
            });
        }
        catch (OperationCanceledException) when (ticket.Token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            ReactorApp.UIDispatcher?.TryEnqueue(() =>
            {
                if (_searchGate.IsCurrent(ticket) && Props.SnapshotRevision == ticket.Revision)
                    failure("Local search unavailable: " + WorkbenchPreview.Text(ex.Message, 160));
            });
        }
    }
}
