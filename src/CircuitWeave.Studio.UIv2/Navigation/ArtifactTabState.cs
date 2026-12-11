using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.State;

namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>
/// Bounded UI-only artifact documents beside (not instead of) existing stage tabs.
/// The caller supplies the single accepted session on every admission/activation.
/// </summary>
public sealed record ArtifactTabState(
    IReadOnlyList<ArtifactDocumentTab> Tabs,
    ArtifactDocumentIdentity? Active,
    IReadOnlyList<ArtifactDocumentIdentity> Mru,
    IReadOnlyList<ArtifactDocumentIdentity> ClosedMru,
    ArtifactDocumentIdentity? Secondary,
    IReadOnlyDictionary<ArtifactDocumentIdentity, int> SelectedLines)
{
    public const int MaxTabs = 16;
    public const int MaxClosed = 24;
    public static ArtifactTabState Empty { get; } =
        new([], null, [], [], null, new Dictionary<ArtifactDocumentIdentity, int>());

    public bool Split => Secondary is not null;
    public int? LineFor(ArtifactDocumentIdentity key) =>
        SelectedLines.TryGetValue(key, out int line) ? line : null;

    public ArtifactTabState Open(StudioWorkspaceSession? session, long revision,
        ArtifactDocumentIdentity key)
    {
        if (!key.IsAdmitted(session, revision)) return this;
        key = key with { Sha256 = key.Sha256.ToLowerInvariant() };
        if (Tabs.Any(t => t.Key == key)) return Activate(session, revision, key);
        if (Tabs.Count >= MaxTabs) return this;
        return (this with
        {
            Tabs = [.. Tabs, new ArtifactDocumentTab(key)],
            ClosedMru = ClosedMru.Where(x => x != key).ToArray()
        }).Activate(session, revision, key);
    }

    public ArtifactTabState Activate(StudioWorkspaceSession? session, long revision,
        ArtifactDocumentIdentity key)
    {
        if (!key.IsAdmitted(session, revision)) return this;
        key = key with { Sha256 = key.Sha256.ToLowerInvariant() };
        if (!Tabs.Any(t => t.Key == key)) return this;
        return (this with
        {
            Active = key,
            Mru = [key, .. Mru.Where(x => x != key && Tabs.Any(t => t.Key == x))]
        }).EnsureSplit();
    }

    public ArtifactTabState Deactivate() => Active is null ? this : this with { Active = null };

    public ArtifactTabState Close(ArtifactDocumentIdentity key)
    {
        ArtifactDocumentTab? target = Tabs.FirstOrDefault(t => t.Key == key);
        if (target is null || target.Pinned) return this;
        ArtifactDocumentTab[] remaining = Tabs.Where(t => t.Key != key).ToArray();
        ArtifactDocumentIdentity? next = Active == key
            ? Mru.FirstOrDefault(k => k != key && remaining.Any(t => t.Key == k))
            : Active;
        Dictionary<ArtifactDocumentIdentity, int> lines = SelectedLines.Where(x => x.Key != key)
            .ToDictionary(x => x.Key, x => x.Value);
        return (this with
        {
            Tabs = remaining, Active = next,
            Mru = Mru.Where(k => k != key).ToArray(),
            ClosedMru = [key, .. ClosedMru.Where(k => k != key).Take(MaxClosed - 1)],
            SelectedLines = lines,
            Secondary = Secondary == key
                ? remaining.Select(t => t.Key).FirstOrDefault(k => k != next)
                : Secondary
        }).EnsureSplit();
    }

    public ArtifactTabState Pin(ArtifactDocumentIdentity key) =>
        !Tabs.Any(t => t.Key == key) ? this :
        this with { Tabs = Tabs.Select(t => t.Key == key
            ? t with { Pinned = !t.Pinned } : t).ToArray() };

    public ArtifactTabState Move(ArtifactDocumentIdentity key, int index)
    {
        int old = Tabs.ToList().FindIndex(t => t.Key == key);
        if (old < 0 || index < 0 || index >= Tabs.Count || old == index) return this;
        List<ArtifactDocumentTab> ordered = Tabs.ToList();
        ArtifactDocumentTab item = ordered[old];
        ordered.RemoveAt(old);
        ordered.Insert(index, item);
        return this with { Tabs = ordered.ToArray() };
    }

    public ArtifactTabState ToggleSplit()
    {
        if (Secondary is not null) return this with { Secondary = null };
        ArtifactDocumentIdentity? other = Tabs.Select(t => t.Key)
            .FirstOrDefault(k => k != Active);
        return other is null ? this : this with { Secondary = other };
    }

    public ArtifactTabState ShowSecondary(ArtifactDocumentIdentity key) =>
        Tabs.Any(t => t.Key == key) && key != Active && key != Secondary
            ? this with { Secondary = key } : this;

    public ArtifactTabState SelectLine(ArtifactDocumentIdentity key,
        int line, int lineCount)
    {
        if ((key != Active && key != Secondary) || !Tabs.Any(t => t.Key == key) ||
            line < 1 || line > lineCount || LineFor(key) == line)
            return this;
        Dictionary<ArtifactDocumentIdentity, int> lines = SelectedLines.ToDictionary(x => x.Key, x => x.Value);
        lines[key] = line;
        return this with { SelectedLines = lines };
    }

    private ArtifactTabState EnsureSplit()
    {
        if (Secondary is null) return this;
        if (Secondary != Active && Tabs.Any(t => t.Key == Secondary)) return this;
        return this with
        {
            Secondary = Tabs.Select(t => t.Key).FirstOrDefault(k => k != Active)
        };
    }
}

public sealed record ArtifactDocumentTab(ArtifactDocumentIdentity Key, bool Pinned = false);
