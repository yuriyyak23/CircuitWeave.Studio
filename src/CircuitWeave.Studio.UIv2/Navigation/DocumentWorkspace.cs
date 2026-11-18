using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>
/// UI-only Stage/utility tabs. Recency and tab state reset on each newly
/// accepted publication; they are never hardware identity or evidence.
/// </summary>
/// <summary>Stage/utility tab key, never a digest-bound artifact document key.</summary>
public sealed record StageTabKey(string? ProjectId, long Revision, WorkbenchView View)
{
    public bool IsCurrent(string? projectId, long revision) =>
        Revision == revision && string.Equals(ProjectId, projectId, StringComparison.Ordinal);
}

public sealed record DocumentWorkspace(
    IReadOnlyList<WorkbenchView> Tabs,
    WorkbenchView Active,
    long Revision)
{
    public const int MaxTabs = 16;
    public const int MaxHistory = 32;

    public string? ProjectId { get; init; }
    public ArtifactTabState Artifacts { get; init; } = ArtifactTabState.Empty;
    public ArtifactDocumentIdentity? ActiveArtifact => Artifacts.Active;
    public IReadOnlyList<WorkbenchView> Mru => Recent;
    public IReadOnlyList<WorkbenchView> BackHistory { get; init; } = [];
    public IReadOnlyList<WorkbenchView> ForwardHistory { get; init; } = [];

    public StageTabKey? KeyFor(WorkbenchView view) =>
        Tabs.Contains(view) ? new StageTabKey(ProjectId, Revision, view) : null;

    /// <summary>Most recently activated first; contains only open tabs.</summary>
    public IReadOnlyList<WorkbenchView> Recent { get; init; } = [WorkbenchView.Overview];

    internal (WorkbenchView? Stage, ArtifactDocumentIdentity? Artifact) TabAt(int index)
    {
        if (index < 0) return default;
        if (index < Tabs.Count) return (Tabs[index], null);

        int artifactIndex = index - Tabs.Count;
        return artifactIndex < Artifacts.Tabs.Count
            ? (null, Artifacts.Tabs[artifactIndex].Key)
            : default;
    }

    internal int SelectedTabIndex
    {
        get
        {
            if (ActiveArtifact is { } key)
            {
                for (int i = 0; i < Artifacts.Tabs.Count; i++)
                    if (Artifacts.Tabs[i].Key == key) return Tabs.Count + i;
            }

            for (int i = 0; i < Tabs.Count; i++)
                if (Tabs[i] == Active) return i;
            return 0;
        }
    }

    public static DocumentWorkspace Initial { get; } =
        new([WorkbenchView.Overview], WorkbenchView.Overview, 0);

    public DocumentWorkspace Open(WorkbenchView view)
    {
        if (!Enum.IsDefined(view)) return this;
        if (Tabs.Contains(view)) return Activate(view);
        if (Tabs.Count >= MaxTabs) return this;
        return (this with { Tabs = [.. Tabs, view] }).Activate(view);
    }

    public DocumentWorkspace Activate(WorkbenchView view)
    {
        if (!Tabs.Contains(view)) return this;
        if (Active == view && ActiveArtifact is null) return this;
        return (this with
        {
            Artifacts = Artifacts.Deactivate(),
            Active = view,
            BackHistory = Push(BackHistory, Active),
            ForwardHistory = []
        }).Remember(view);
    }

    /// <summary>Explicit visual tab order. Native Ctrl+Tab uses CycleRecent, not this method.</summary>
    public DocumentWorkspace Cycle(bool reverse = false)
    {
        if (Tabs.Count < 2) return this;
        int current = -1;
        for (int i = 0; i < Tabs.Count; i++)
            if (Tabs[i] == Active) { current = i; break; }
        if (current < 0) return this;
        return Activate(Tabs[(current + (reverse ? Tabs.Count - 1 : 1)) % Tabs.Count]);
    }

    public DocumentWorkspace PreviousDocument() =>
        Activate(Recent.FirstOrDefault(view => view != Active && Tabs.Contains(view), Active));

    public DocumentWorkspace Back()
    {
        if (BackHistory.Count == 0 || !Tabs.Contains(BackHistory[0])) return this;
        WorkbenchView destination = BackHistory[0];
        return (this with
        {
            Active = destination,
            BackHistory = BackHistory.Skip(1).ToArray(),
            ForwardHistory = Push(ForwardHistory, Active)
        }).Remember(destination);
    }

    public DocumentWorkspace Forward()
    {
        if (ForwardHistory.Count == 0 || !Tabs.Contains(ForwardHistory[0])) return this;
        WorkbenchView destination = ForwardHistory[0];
        return (this with
        {
            Active = destination,
            ForwardHistory = ForwardHistory.Skip(1).ToArray(),
            BackHistory = Push(BackHistory, Active)
        }).Remember(destination);
    }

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
        return (this with
        {
            Tabs = rest, Active = active, Recent = remainingRecent,
            BackHistory = BackHistory.Where(rest.Contains).Take(MaxHistory).ToArray(),
            ForwardHistory = ForwardHistory.Where(rest.Contains).Take(MaxHistory).ToArray()
        }).Remember(active);
    }

    /// <summary>Only an exact inspection in the accepted session may open a separate tab.</summary>
    public DocumentWorkspace OpenArtifact(StudioWorkspaceSession? session, ArtifactDocumentIdentity key) =>
        this with { Artifacts = Artifacts.Open(session, Revision, key) };

    public DocumentWorkspace ActivateArtifact(StudioWorkspaceSession? session, ArtifactDocumentIdentity key) =>
        this with { Artifacts = Artifacts.Activate(session, Revision, key) };

    public DocumentWorkspace CloseArtifact(ArtifactDocumentIdentity key) =>
        this with { Artifacts = Artifacts.Close(key) };

    public DocumentWorkspace PinArtifact(ArtifactDocumentIdentity key) =>
        this with { Artifacts = Artifacts.Pin(key) };

    public DocumentWorkspace MoveArtifact(ArtifactDocumentIdentity key, int index) =>
        this with { Artifacts = Artifacts.Move(key, index) };

    /// <summary>Resolve an in-strip move against the tab model that began the drag.</summary>
    public (ArtifactDocumentIdentity Key, int Index)? ResolveArtifactDrop(
        DocumentWorkspace current, int sourceIndex, int destinationIndex, bool outside)
    {
        if (outside || !ReferenceEquals(this, current)) return null;
        int start = Tabs.Count;
        int end = start + Artifacts.Tabs.Count;
        if (sourceIndex < start || sourceIndex >= end ||
            destinationIndex < start || destinationIndex >= end ||
            sourceIndex == destinationIndex)
            return null;

        return (Artifacts.Tabs[sourceIndex - start].Key, destinationIndex - start);
    }

    public DocumentWorkspace ToggleArtifactSplit() =>
        this with { Artifacts = Artifacts.ToggleSplit() };

    public DocumentWorkspace ShowSecondaryArtifact(ArtifactDocumentIdentity key) =>
        this with { Artifacts = Artifacts.ShowSecondary(key) };

    public DocumentWorkspace SelectArtifactLine(ArtifactDocumentIdentity key, int line, int count) =>
        this with { Artifacts = Artifacts.SelectLine(key, line, count) };

    public DocumentWorkspace CycleDocumentRecent(StudioWorkspaceSession? session, bool reverse = false)
    {
        ArtifactDocumentIdentity[] others = Artifacts.Mru
            .Where(k => k != ActiveArtifact && Artifacts.Tabs.Any(t => t.Key == k) &&
                        k.IsAdmitted(session, Revision)).ToArray();
        if (others.Length > 0)
            return ActivateArtifact(session, reverse ? others[^1] : others[0]);
        if (ActiveArtifact is not null)
            return Activate(Active);
        return CycleRecent(reverse);
    }

    public DocumentWorkspace NewSnapshot(string? projectId = null) =>
        new([WorkbenchView.Overview], WorkbenchView.Overview, checked(Revision + 1))
        {
            ProjectId = projectId
        };

    private static IReadOnlyList<WorkbenchView> Push(
        IReadOnlyList<WorkbenchView> history, WorkbenchView view) =>
        new[] { view }.Concat(history).Take(MaxHistory).ToArray();

    private DocumentWorkspace Remember(WorkbenchView view) => this with
    {
        Recent = [view, .. Recent.Where(x => x != view && Tabs.Contains(x))
            .Distinct().Take(MaxTabs - 1)]
    };
}
