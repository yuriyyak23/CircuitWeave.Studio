namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>
/// UI-only Stage/utility tabs. Recency and tab state reset on each newly
/// accepted publication; they are never hardware identity or evidence.
/// </summary>
public sealed record DocumentWorkspace(
    IReadOnlyList<WorkbenchView> Tabs,
    WorkbenchView Active,
    long Revision)
{
    public const int MaxTabs = 16;

    /// <summary>Most recently activated first; contains only open tabs.</summary>
    public IReadOnlyList<WorkbenchView> Recent { get; init; } = [WorkbenchView.Overview];

    public static DocumentWorkspace Initial { get; } =
        new([WorkbenchView.Overview], WorkbenchView.Overview, 0);

    public DocumentWorkspace Open(WorkbenchView view)
    {
        if (!Enum.IsDefined(view)) return this;
        if (Tabs.Contains(view)) return Activate(view);
        if (Tabs.Count >= MaxTabs) return this;
        return (this with { Tabs = [.. Tabs, view], Active = view }).Remember(view);
    }

    public DocumentWorkspace Activate(WorkbenchView view) =>
        Tabs.Contains(view) ? (this with { Active = view }).Remember(view) : this;

    /// <summary>
    /// Ctrl+Tab switches to the most recently used other tab; Shift+Ctrl+Tab
    /// chooses the least recent. No filesystem or artifact operations.
    /// </summary>
    public DocumentWorkspace CycleRecent(bool reverse = false)
    {
        WorkbenchView[] candidates = Recent.Where(x => x != Active && Tabs.Contains(x))
            .Distinct().ToArray();
        if (candidates.Length == 0) return this;
        return Activate(reverse ? candidates[^1] : candidates[0]);
    }

    public DocumentWorkspace Close(WorkbenchView view)
    {
        if (view == WorkbenchView.Overview || !Tabs.Contains(view)) return this;
        WorkbenchView[] rest = Tabs.Where(x => x != view).ToArray();
        WorkbenchView[] remainingRecent = Recent.Where(x => x != view && rest.Contains(x))
            .Distinct().ToArray();
        WorkbenchView active = Active != view ? Active :
            remainingRecent.Length > 0 ? remainingRecent[0] : WorkbenchView.Overview;
        // Remember(active) ensures the surviving selection heads the bounded MRU.
        return (this with { Tabs = rest, Active = active, Recent = remainingRecent })
            .Remember(active);
    }

    public DocumentWorkspace NewSnapshot() =>
        new([WorkbenchView.Overview], WorkbenchView.Overview, checked(Revision + 1));

    private DocumentWorkspace Remember(WorkbenchView view) => this with
    {
        Recent = [view, .. Recent.Where(x => x != view && Tabs.Contains(x))
            .Distinct().Take(MaxTabs - 1)]
    };
}
