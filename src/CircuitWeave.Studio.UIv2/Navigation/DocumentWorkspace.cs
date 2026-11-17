namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>
/// UI-only stage/utility tab identity. Artifact documents have a separate SHA-bound
/// identity and are not opened by this stage-only host.
/// </summary>
public sealed record StageTabKey(string? ProjectId, long Revision, WorkbenchView View)
{
    public bool IsCurrent(string? projectId, long revision) =>
        Revision == revision &&
        string.Equals(ProjectId, projectId, StringComparison.Ordinal);
}

/// <summary>
/// Bounded in-memory navigation over stage/utility tabs. All state is discarded
/// on an accepted new publication; no file is read and no EDA tool is launched.
/// </summary>
public sealed record DocumentWorkspace(
    IReadOnlyList<WorkbenchView> Tabs,
    WorkbenchView Active,
    long Revision)
{
    public const int MaxTabs = 16;
    public const int MaxHistory = 32;

    public string? ProjectId { get; init; }
    /// <summary>Most recently active first; only open tabs.</summary>
    public IReadOnlyList<WorkbenchView> Mru { get; init; } = [WorkbenchView.Overview];
    /// <summary>Latest history entry first. No cross-revision persistence.</summary>
    public IReadOnlyList<WorkbenchView> BackHistory { get; init; } = [];
    public IReadOnlyList<WorkbenchView> ForwardHistory { get; init; } = [];

    public static DocumentWorkspace Initial { get; } =
        new([WorkbenchView.Overview], WorkbenchView.Overview, 0);

    public StageTabKey? KeyFor(WorkbenchView view) =>
        Tabs.Contains(view) ? new StageTabKey(ProjectId, Revision, view) : null;

    public DocumentWorkspace Open(WorkbenchView view)
    {
        if (!Enum.IsDefined(view)) return this;
        if (Tabs.Contains(view)) return Activate(view);
        if (Tabs.Count >= MaxTabs) return this;
        return (this with { Tabs = [.. Tabs, view] }).Activate(view);
    }

    public DocumentWorkspace Activate(WorkbenchView view)
    {
        if (!Tabs.Contains(view) || view == Active) return this;
        return this with
        {
            Active = view,
            Mru = Touch(Mru, Tabs, view),
            BackHistory = Push(BackHistory, Active),
            ForwardHistory = []
        };
    }

    /// <summary>Deterministic native-tab-order cycling, including permanent Overview.</summary>
    public DocumentWorkspace Cycle(bool reverse = false)
    {
        if (Tabs.Count < 2) return this;
        int index = Tabs.IndexOfView(Active);
        if (index < 0) return this;
        int next = (index + (reverse ? Tabs.Count - 1 : 1)) % Tabs.Count;
        return Activate(Tabs[next]);
    }

    /// <summary>Return to the most recently visited *other* tab.</summary>
    public DocumentWorkspace PreviousDocument() =>
        Activate(Mru.FirstOrDefault(view => view != Active && Tabs.Contains(view),
            Active));

    public DocumentWorkspace Back()
    {
        if (BackHistory.Count == 0) return this;
        WorkbenchView destination = BackHistory[0];
        if (!Tabs.Contains(destination)) return this;
        return this with
        {
            Active = destination,
            Mru = Touch(Mru, Tabs, destination),
            BackHistory = BackHistory.Skip(1).ToArray(),
            ForwardHistory = Push(ForwardHistory, Active)
        };
    }

    public DocumentWorkspace Forward()
    {
        if (ForwardHistory.Count == 0) return this;
        WorkbenchView destination = ForwardHistory[0];
        if (!Tabs.Contains(destination)) return this;
        return this with
        {
            Active = destination,
            Mru = Touch(Mru, Tabs, destination),
            ForwardHistory = ForwardHistory.Skip(1).ToArray(),
            BackHistory = Push(BackHistory, Active)
        };
    }

    public DocumentWorkspace Close(WorkbenchView view)
    {
        if (view == WorkbenchView.Overview || !Tabs.Contains(view)) return this;
        WorkbenchView[] remaining = Tabs.Where(x => x != view).ToArray();
        WorkbenchView[] survivingMru = Mru.Where(remaining.Contains).Distinct().ToArray();
        WorkbenchView nextActive = Active == view
            ? (survivingMru.Length > 0 ? survivingMru[0] : WorkbenchView.Overview)
            : Active;
        return this with
        {
            Tabs = remaining,
            Active = nextActive,
            Mru = Touch(survivingMru, remaining, nextActive),
            BackHistory = BackHistory.Where(remaining.Contains).Take(MaxHistory).ToArray(),
            ForwardHistory = ForwardHistory.Where(remaining.Contains).Take(MaxHistory).ToArray()
        };
    }

    /// <summary>Only call after StudioWorkspaceLoader accepted a new immutable session.</summary>
    public DocumentWorkspace NewSnapshot(string? projectId = null) =>
        new([WorkbenchView.Overview], WorkbenchView.Overview, checked(Revision + 1))
        {
            ProjectId = projectId,
            Mru = [WorkbenchView.Overview],
            BackHistory = [],
            ForwardHistory = []
        };

    private static IReadOnlyList<WorkbenchView> Touch(
        IReadOnlyList<WorkbenchView> recent,
        IReadOnlyList<WorkbenchView> open, WorkbenchView view) =>
        new[] { view }.Concat(recent.Where(x => x != view && open.Contains(x)))
            .Distinct().Take(MaxTabs).ToArray();

    private static IReadOnlyList<WorkbenchView> Push(
        IReadOnlyList<WorkbenchView> history, WorkbenchView view) =>
        new[] { view }.Concat(history).Take(MaxHistory).ToArray();
}

internal static class DocumentTabIndex
{
    public static int IndexOfView(this IReadOnlyList<WorkbenchView> views, WorkbenchView view)
    {
        for (int i = 0; i < views.Count; i++)
            if (views[i] == view) return i;
        return -1;
    }
}
