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
    /// <summary>Optional second stage document in the UI-only split.</summary>
    public WorkbenchView? StageSecondary { get; init; }
    public ArtifactDocumentIdentity? ActiveArtifact => Artifacts.Active;
    public IReadOnlyList<WorkbenchView> Mru => Recent;
    /// <summary>Most-recent-first history across stage and exact artifact tabs.</summary>
    public IReadOnlyList<DocumentTabMruEntry> DocumentMru { get; init; } =
        [DocumentTabMruEntry.ForStage(new StageTabKey(null, 0, WorkbenchView.Overview))];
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
            StageSecondary = StageSecondary == view ? null : StageSecondary,
            Active = view,
            BackHistory = Active == view ? BackHistory : Push(BackHistory, Active),
            ForwardHistory = Active == view ? ForwardHistory : []
        }).Remember(view).RememberDocument(DocumentTabMruEntry.ForStage(
            new StageTabKey(ProjectId, Revision, view)));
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

    public DocumentWorkspace ToggleStageSplit()
    {
        if (StageSecondary is not null) return this with { StageSecondary = null };
        WorkbenchView? secondary = Tabs.Where(view => view != Active)
            .Cast<WorkbenchView?>().FirstOrDefault();
        return secondary is null ? this : this with
        {
            StageSecondary = secondary,
            Artifacts = Artifacts with { Secondary = null }
        };
    }

    public DocumentWorkspace Back()
    {
        if (BackHistory.Count == 0 || !Tabs.Contains(BackHistory[0])) return this;
        WorkbenchView destination = BackHistory[0];
        return (this with
        {
            Artifacts = Artifacts.Deactivate(),
            Active = destination,
            StageSecondary = StageSecondary == destination ? null : StageSecondary,
            BackHistory = BackHistory.Skip(1).ToArray(),
            ForwardHistory = Push(ForwardHistory, Active)
        }).Remember(destination).RememberDocument(DocumentTabMruEntry.ForStage(
            new StageTabKey(ProjectId, Revision, destination)));
    }

    public DocumentWorkspace Forward()
    {
        if (ForwardHistory.Count == 0 || !Tabs.Contains(ForwardHistory[0])) return this;
        WorkbenchView destination = ForwardHistory[0];
        return (this with
        {
            Artifacts = Artifacts.Deactivate(),
            Active = destination,
            StageSecondary = StageSecondary == destination ? null : StageSecondary,
            ForwardHistory = ForwardHistory.Skip(1).ToArray(),
            BackHistory = Push(BackHistory, Active)
        }).Remember(destination).RememberDocument(DocumentTabMruEntry.ForStage(
            new StageTabKey(ProjectId, Revision, destination)));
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
        DocumentWorkspace result = (this with
        {
            Tabs = rest, Active = active, Recent = remainingRecent,
            StageSecondary = StageSecondary == view || StageSecondary == active ? null : StageSecondary,
            DocumentMru = DocumentMru.Where(x => x.Stage?.View != view).ToArray(),
            BackHistory = BackHistory.Where(rest.Contains).Take(MaxHistory).ToArray(),
            ForwardHistory = ForwardHistory.Where(rest.Contains).Take(MaxHistory).ToArray()
        }).Remember(active);
        return result.RememberDocument(result.ActiveArtifact is { } selected
            ? DocumentTabMruEntry.ForArtifact(selected)
            : DocumentTabMruEntry.ForStage(new StageTabKey(ProjectId, Revision, active)));
    }

    /// <summary>Only an exact inspection in the accepted session may open a separate tab.</summary>
    public DocumentWorkspace OpenArtifact(StudioWorkspaceSession? session, ArtifactDocumentIdentity key)
    {
        if (!IsScopedArtifact(key)) return this;
        ArtifactTabState next = Artifacts.Open(session, Revision, key);
        if (ReferenceEquals(next, Artifacts) || next.Active is not { } active) return this;
        return (this with { Artifacts = next }).RememberDocument(DocumentTabMruEntry.ForArtifact(active));
    }

    public DocumentWorkspace ActivateArtifact(StudioWorkspaceSession? session, ArtifactDocumentIdentity key)
    {
        if (!IsScopedArtifact(key)) return this;
        ArtifactTabState next = Artifacts.Activate(session, Revision, key);
        if (ReferenceEquals(next, Artifacts) || next.Active is not { } active) return this;
        return (this with { Artifacts = next }).RememberDocument(DocumentTabMruEntry.ForArtifact(active));
    }

    public DocumentWorkspace CloseArtifact(ArtifactDocumentIdentity key)
    {
        if (!IsScopedArtifact(key) || !Artifacts.Tabs.Any(t => t.Key == key)) return this;
        ArtifactTabState closed = Artifacts.Close(key);
        if (closed.Tabs.Any(t => t.Key == key)) return this;
        DocumentWorkspace next = this with
        {
            Artifacts = closed,
            DocumentMru = DocumentMru.Where(x => x.Artifact != key).ToArray()
        };
        DocumentTabMruEntry current = closed.Active is { } active
            ? DocumentTabMruEntry.ForArtifact(active)
            : DocumentTabMruEntry.ForStage(new StageTabKey(ProjectId, Revision, Active));
        return next.RememberDocument(current);
    }

    public DocumentWorkspace PinArtifact(ArtifactDocumentIdentity key) =>
        IsScopedArtifact(key) ? WithArtifacts(Artifacts.Pin(key)) : this;

    public DocumentWorkspace MoveArtifact(ArtifactDocumentIdentity key, int index) =>
        IsScopedArtifact(key) ? WithArtifacts(Artifacts.Move(key, index)) : this;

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

    public DocumentWorkspace ToggleArtifactSplit()
    {
        ArtifactTabState next = Artifacts.ToggleSplit();
        return ReferenceEquals(next, Artifacts) ? this : this with
        {
            Artifacts = next,
            StageSecondary = next.Secondary is not null ? null : StageSecondary
        };
    }

    public DocumentWorkspace ShowSecondaryArtifact(ArtifactDocumentIdentity key)
    {
        if (!IsScopedArtifact(key)) return this;
        ArtifactTabState next = Artifacts.ShowSecondary(key);
        return next.Secondary != key ? this :
            ReferenceEquals(next, Artifacts) && StageSecondary is null ? this :
            this with { Artifacts = next, StageSecondary = null };
    }

    private bool IsScopedArtifact(ArtifactDocumentIdentity key) =>
        ProjectId is not null && key.Revision == Revision &&
        string.Equals(ProjectId, key.ProjectId, StringComparison.Ordinal);

    private DocumentWorkspace WithArtifacts(ArtifactTabState next) =>
        ReferenceEquals(Artifacts, next) ? this : this with { Artifacts = next };

    public DocumentWorkspace SelectArtifactLine(ArtifactDocumentIdentity key, int line, int count) =>
        IsScopedArtifact(key) ? WithArtifacts(Artifacts.SelectLine(key, line, count)) : this;

    public DocumentWorkspace CycleDocumentRecent(StudioWorkspaceSession? session, bool reverse = false)
    {
        DocumentTabMruEntry? current = ActiveArtifact is { } artifact
            ? DocumentTabMruEntry.ForArtifact(artifact)
            : DocumentTabMruEntry.ForStage(new StageTabKey(ProjectId, Revision, Active));
        DocumentTabMruEntry[] candidates = DocumentMru.Where(entry =>
            entry != current && IsOpenAndCurrent(entry, session)).Distinct().ToArray();
        if (candidates.Length == 0) return this;

        DocumentTabMruEntry next = reverse ? candidates[^1] : candidates[0];
        return next.Artifact is { } artifactKey
            ? ActivateArtifact(session, artifactKey)
            : Activate(next.Stage!.View);
    }

    // A root changes the selected graph in the same accepted publication.
    // Keep stage keys and source navigation, retire the previous root's artifact keys.
    internal DocumentWorkspace ChangeRoot() => this with
    {
        Artifacts = ArtifactTabState.Empty,
        DocumentMru = DocumentMru.Where(entry => entry.Stage is { } stage &&
            stage.IsCurrent(ProjectId, Revision) && Tabs.Contains(stage.View)).ToArray()
    };

    public DocumentWorkspace NewSnapshot(string? projectId = null) =>
        new([WorkbenchView.Overview], WorkbenchView.Overview, checked(Revision + 1))
        {
            ProjectId = projectId,
            DocumentMru = [DocumentTabMruEntry.ForStage(
                new StageTabKey(projectId, checked(Revision + 1), WorkbenchView.Overview))]
        };

    private static IReadOnlyList<WorkbenchView> Push(
        IReadOnlyList<WorkbenchView> history, WorkbenchView view) =>
        new[] { view }.Concat(history).Take(MaxHistory).ToArray();

    private DocumentWorkspace Remember(WorkbenchView view) => this with
    {
        Recent = [view, .. Recent.Where(x => x != view && Tabs.Contains(x))
            .Distinct().Take(MaxTabs - 1)]
    };

    private bool IsOpenAndCurrent(DocumentTabMruEntry entry, StudioWorkspaceSession? session) =>
        IsOpen(entry) && (entry.Artifact is not { } artifact ||
            artifact.IsAdmitted(session, Revision));

    private bool IsOpen(DocumentTabMruEntry entry) => entry.Stage is { } stage
        ? stage.IsCurrent(ProjectId, Revision) && Tabs.Contains(stage.View)
        : entry.Artifact is { } artifact && artifact.Revision == Revision &&
          string.Equals(artifact.ProjectId, ProjectId, StringComparison.Ordinal) &&
          Artifacts.Tabs.Any(t => t.Key == artifact);

    private DocumentWorkspace RememberDocument(DocumentTabMruEntry entry) => this with
    {
        DocumentMru = [entry, .. DocumentMru.Where(x => x != entry && IsOpen(x))
            .Distinct().Take(MaxTabs * 2 - 1)]
    };
}

/// <summary>Discriminated identity for the combined document-tab MRU.</summary>
public sealed record DocumentTabMruEntry(StageTabKey? Stage, ArtifactDocumentIdentity? Artifact)
{
    public static DocumentTabMruEntry ForStage(StageTabKey key) => new(key, null);
    public static DocumentTabMruEntry ForArtifact(ArtifactDocumentIdentity key) => new(null, key);
}
