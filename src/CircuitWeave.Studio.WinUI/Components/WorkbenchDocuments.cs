using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// UI-only identity. Never a pathname, URI, command or proof authority. ArtifactId
/// and ArtifactSha256 are admitted from an inspected StudioWorkspaceSession only.
/// </summary>
public sealed record WorkbenchDocumentKey(
    string ViewKind, string? WorkspaceIdentity, long SnapshotRevision,
    string? ArtifactId = null, string? ArtifactSha256 = null, string? SelectionId = null)
{
    public string UiKey => string.Join("|", new[] { ViewKind, WorkspaceIdentity ?? "",
        SnapshotRevision.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ArtifactId ?? "", ArtifactSha256 ?? "", SelectionId ?? "" }
        .Select(s => s.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + s));

    public bool IsValid => WorkbenchNavigation.AvailablePanels.Contains(ViewKind, StringComparer.Ordinal) &&
        SnapshotRevision >= 0 && (WorkspaceIdentity is null || WorkspaceIdentity.Length is > 0 and <= 128) &&
        (SelectionId is null || SelectionId.Length is > 0 and <= 512) &&
        ((ArtifactId is null && ArtifactSha256 is null) ||
         (ArtifactId is { Length: > 0 and <= 256 } && ArtifactSha256 is { Length: 64 } &&
          ArtifactSha256.All(c => char.IsAsciiHexDigit(c))));

    public bool IsCurrent(string? workspace, long revision) =>
        IsValid && SnapshotRevision == revision &&
        string.Equals(WorkspaceIdentity, workspace, StringComparison.Ordinal);
}

public sealed record WorkbenchDocument(WorkbenchDocumentKey Key, bool Pinned = false);

/// <summary>
/// Bounded document projection synchronized against WorkbenchNavigation's accepted
/// workspace/revision. Tab selection (MRU) is intentionally distinct from route
/// history (Back/Forward); no method performs I/O or opens external applications.
/// </summary>
public sealed record WorkbenchDocuments(
    string? WorkspaceIdentity, long SnapshotRevision,
    IReadOnlyList<WorkbenchDocument> Tabs, WorkbenchDocumentKey Active,
    WorkbenchDocumentKey? Secondary, bool IsSplit,
    IReadOnlyList<WorkbenchDocumentKey> Back, IReadOnlyList<WorkbenchDocumentKey> Forward,
    IReadOnlyList<WorkbenchDocumentKey> Mru, IReadOnlyList<WorkbenchDocumentKey> Recent,
    IReadOnlyList<WorkbenchDocumentKey> Favorites,
    string? SecondarySelectionId = null)
{
    public const int MaxTabs = 24;
    public const int MaxHistory = 48;
    public const int MaxFavorites = 32;

    public static WorkbenchDocuments Initial { get; } = Empty(null, 0);

    public static WorkbenchDocuments Empty(string? workspace, long revision)
    {
        WorkbenchDocumentKey key = new WorkbenchDocumentKey("Architecture", workspace, revision);
        return new(workspace, revision, [new(key)], key, null, false,
            [], [], [key], [], []);
    }

    public WorkbenchDocuments Reconcile(string? workspace, long revision)
    {
        if (SnapshotRevision == revision &&
            string.Equals(WorkspaceIdentity, workspace, StringComparison.Ordinal))
            return this;
        // Never carry artifact, selection, history or favorites into a new
        // snapshot. Even a watcher refresh of the same project is a new epoch.
        // A view-only tab can be safely re-opened for an identical stamp.
        if (!string.Equals(WorkspaceIdentity, workspace, StringComparison.Ordinal))
            return Empty(workspace, revision);
        WorkbenchDocument[] safe = Tabs.Where(t => t.Key.ArtifactId is null)
            .Select(t => new WorkbenchDocument(
                new(t.Key.ViewKind, workspace, revision), t.Pinned))
            .GroupBy(t => t.Key.ViewKind, StringComparer.Ordinal)
            .Select(g => g.First()).Take(MaxTabs).ToArray();
        if (safe.Length == 0) return Empty(workspace, revision);
        string preferred = Active.ArtifactId is null ? Active.ViewKind : "Architecture";
        WorkbenchDocumentKey selected = safe.FirstOrDefault(t => t.Key.ViewKind == preferred)?.Key ?? safe[0].Key;
        return new(workspace, revision, safe, selected, null, false,
            [], [], [selected], [], []);
    }

    public WorkbenchDocumentKey View(string name) =>
        new(name, WorkspaceIdentity, SnapshotRevision);

    public bool CanOpen(WorkbenchDocumentKey key) => key.IsCurrent(WorkspaceIdentity, SnapshotRevision);

    public WorkbenchDocuments Navigate(WorkbenchDocumentKey key) => ActivateCore(key, true);
    public WorkbenchDocuments Activate(WorkbenchDocumentKey key) => ActivateCore(key, false);

    private WorkbenchDocuments ActivateCore(WorkbenchDocumentKey key, bool route)
    {
        if (!CanOpen(key)) return this;
        bool exists = Tabs.Any(t => t.Key == key);
        if (!exists && Tabs.Count >= MaxTabs) return this;
        IReadOnlyList<WorkbenchDocument> tabs = exists ? Tabs : Tabs.Append(new WorkbenchDocument(key)).ToArray();
        if (Active == key) return this with { Tabs = tabs };
        return (this with
        {
            Tabs = tabs,
            Active = key,
            Back = route ? Back.Append(Active).TakeLast(MaxHistory).ToArray() : Back,
            Forward = route ? [] : Forward,
            Mru = Tail(new[] { key }.Concat(Mru.Where(k => k != key)), MaxHistory),
            Recent = Tail(new[] { key }.Concat(Recent.Where(k => k != key)), MaxHistory)
        }).EnsureValidSplit();
    }

    public WorkbenchDocuments Close(WorkbenchDocumentKey key)
    {
        WorkbenchDocument? target = Tabs.FirstOrDefault(t => t.Key == key);
        if (target is null || target.Pinned) return this;
        int index = Tabs.ToList().FindIndex(t => t.Key == key);
        WorkbenchDocument[] tabs = Tabs.Where(t => t.Key != key).ToArray();
        if (tabs.Length == 0) tabs = [new(View("Architecture"))];
        WorkbenchDocumentKey active = Active == key ? tabs[Math.Min(index, tabs.Length - 1)].Key : Active;
        return (this with
        {
            Tabs = tabs,
            Active = active,
            Back = Back.Where(k => k != key).ToArray(),
            Forward = Forward.Where(k => k != key).ToArray(),
            Mru = Tail(new[] { active }.Concat(Mru.Where(k => k != key && k != active)), MaxHistory),
            Recent = Recent.Where(k => k != key).ToArray()
        }).EnsureValidSplit();
    }

    public WorkbenchDocuments Pin(WorkbenchDocumentKey key) => this with
    {
        Tabs = Tabs.Select(t => t.Key == key ? t with { Pinned = !t.Pinned } : t).ToArray()
    };

    public WorkbenchDocuments Move(WorkbenchDocumentKey key, int delta)
    {
        int i = Tabs.ToList().FindIndex(t => t.Key == key);
        if (i < 0 || delta is not (-1 or 1)) return this;
        return MoveToIndex(key, i + delta);
    }

    /// <summary>Pointer drag and keyboard reorder commit the same stable key.</summary>
    public WorkbenchDocuments MoveToIndex(WorkbenchDocumentKey key, int index)
    {
        int start = Tabs.ToList().FindIndex(t => t.Key == key);
        if (start < 0 || index < 0 || index >= Tabs.Count || start == index) return this;
        List<WorkbenchDocument> tabs = Tabs.ToList();
        WorkbenchDocument item = tabs[start];
        tabs.RemoveAt(start);
        tabs.Insert(index, item);
        return this with { Tabs = tabs.ToArray() };
    }

    public WorkbenchDocuments ToggleSplit()
    {
        if (IsSplit) return this with
            { IsSplit = false, Secondary = null, SecondarySelectionId = null };
        WorkbenchDocument? other = Tabs.FirstOrDefault(t => t.Key != Active);
        return other is null ? this : this with
            { Secondary = other.Key, IsSplit = true, SecondarySelectionId = null };
    }

    public WorkbenchDocuments ShowSecondary(WorkbenchDocumentKey key) =>
        CanOpen(key) && Tabs.Any(t => t.Key == key) && key != Active
            ? this with { Secondary = key, IsSplit = true, SecondarySelectionId = null } : this;

    /// <summary>The right pane never changes WorkbenchNavigation's primary selection.</summary>
    public WorkbenchDocuments SelectSecondary(
        string? nodeId, IEnumerable<string> visibleIds, long expectedRevision)
    {
        ArgumentNullException.ThrowIfNull(visibleIds);
        if (!IsSplit || Secondary is null || expectedRevision != SnapshotRevision ||
            !CanOpen(Secondary)) return this;
        if (nodeId is null) return this with { SecondarySelectionId = null };
        return visibleIds.Contains(nodeId, StringComparer.Ordinal)
            ? this with { SecondarySelectionId = nodeId } : this;
    }

    private WorkbenchDocuments EnsureValidSplit()
    {
        if (!IsSplit) return this;
        if (Secondary is { } right && right != Active &&
            Tabs.Any(t => t.Key == right)) return this;
        WorkbenchDocument? replacement = Tabs.FirstOrDefault(t => t.Key != Active);
        return replacement is null
            ? this with { IsSplit = false, Secondary = null, SecondarySelectionId = null }
            : this with { Secondary = replacement.Key, SecondarySelectionId = null };
    }

    public WorkbenchDocuments CycleMru(bool reverse = false)
    {
        WorkbenchDocumentKey[] keys = Mru.Where(k => Tabs.Any(t => t.Key == k)).Distinct().ToArray();
        if (keys.Length < 2) return this;
        int pos = Array.IndexOf(keys, Active);
        int next = reverse ? (pos - 1 + keys.Length) % keys.Length : (pos + 1) % keys.Length;
        return Activate(keys[next]);
    }

    public WorkbenchDocuments GoBack()
    {
        // Switching an existing tab is NOT a navigation transition; skip a
        // historical route that has become active through independent tab UX.
        WorkbenchDocumentKey[] available = Back.Where(k => k != Active && CanOpen(k) &&
            Tabs.Any(t => t.Key == k)).ToArray();
        if (available.Length == 0) return this with { Back = [] };
        WorkbenchDocumentKey key = available[^1];
        return Activate(key) with
        {
            Back = available.Take(available.Length - 1).ToArray(),
            Forward = Forward.Append(Active).TakeLast(MaxHistory).ToArray()
        };
    }

    public WorkbenchDocuments GoForward()
    {
        WorkbenchDocumentKey[] available = Forward.Where(k => k != Active && CanOpen(k) &&
            Tabs.Any(t => t.Key == k)).ToArray();
        if (available.Length == 0) return this with { Forward = [] };
        WorkbenchDocumentKey key = available[^1];
        return Activate(key) with
        {
            Forward = available.Take(available.Length - 1).ToArray(),
            Back = Back.Append(Active).TakeLast(MaxHistory).ToArray()
        };
    }

    public WorkbenchDocuments ToggleFavorite(WorkbenchDocumentKey key)
    {
        if (!CanOpen(key)) return this;
        return this with
        {
            Favorites = Favorites.Contains(key)
                ? Favorites.Where(k => k != key).ToArray()
                : Tail(new[] { key }.Concat(Favorites), MaxFavorites)
        };
    }

    private static T[] Tail<T>(IEnumerable<T> sequence, int max) => sequence.Take(max).ToArray();
}

/// <summary>
/// Closed, UI-only mapping for already-inspected publication artifact kinds.
/// A digest-only match cannot assign a waveform artifact to an RTL view.
/// No execution, parsing or verification happens here.
/// </summary>
internal static class WorkbenchArtifactViews
{
    internal static string? ForKind(StudioArtifactKind kind) => kind switch
    {
        StudioArtifactKind.HardwareIr => "HWIR Graph",
        StudioArtifactKind.SourceMap => "Source Map",
        StudioArtifactKind.SystemVerilog => "SystemVerilog",
        StudioArtifactKind.VcdWaveform or StudioArtifactKind.FstWaveform => "Waveforms",
        StudioArtifactKind.RetireTrace => "Retire Traces",
        StudioArtifactKind.VerificationReport => "Verification",
        _ => null
    };

    internal static bool IsCompatible(string viewKind, StudioArtifactKind kind) =>
        string.Equals(viewKind, ForKind(kind), StringComparison.Ordinal);
}
