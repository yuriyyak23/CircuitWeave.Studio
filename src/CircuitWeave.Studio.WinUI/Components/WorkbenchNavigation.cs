namespace CircuitWeave.Studio.WinUI.Components;

/// <summary>
/// UI-only navigation state. The source is also compiled in a plain net11.0
/// smoke project, with no WinUI, Reactor, compiler or I/O dependencies.
/// </summary>
public sealed record WorkbenchNavigation(
    IReadOnlyList<string> Tabs,
    string ActiveTab,
    string? SelectedNodeId,
    string? WorkspaceIdentity,
    bool ExplorerVisible,
    bool InspectorVisible,
    long SnapshotRevision = 0)
{
    public static readonly IReadOnlyList<string> AvailablePanels = Array.AsReadOnly(
        new[] { "Architecture", "HWIR Graph", "Traceability", "Source Map", "SystemVerilog",
            "Waveforms", "Retire Traces", "CPU Inspector", "Verification", "Physical",
            "IP Providers", "Diagnostics", "Settings" });

    // UX17 is an opt-in view; the eleven legacy panels remain unchanged for existing smoke contracts.
    public const string AnalyticsPanel = "Engineering Analytics";

    public static WorkbenchNavigation Initial { get; } =
        new(Array.AsReadOnly(new[] { "Architecture" }), "Architecture",
            null, null, true, true);

    public WorkbenchNavigation Navigate(string name)
    {
        if (!AvailablePanels.Contains(name, StringComparer.Ordinal) &&
            !string.Equals(name, AnalyticsPanel, StringComparison.Ordinal))
            throw new ArgumentOutOfRangeException(nameof(name), "Unknown workspace panel.");
        if (Tabs.Contains(name, StringComparer.Ordinal))
            return this with { ActiveTab = name };
        return this with
        {
            Tabs = Array.AsReadOnly(Tabs.Append(name).ToArray()),
            ActiveTab = name
        };
    }

    public WorkbenchNavigation Close(string name)
    {
        int index = IndexOf(Tabs, name);
        if (index < 0) return this;
        string[] tabs = Tabs.Where(t => !string.Equals(t, name, StringComparison.Ordinal)).ToArray();
        if (tabs.Length == 0)
            tabs = ["Architecture"];
        return this with
        {
            Tabs = Array.AsReadOnly(tabs),
            ActiveTab = string.Equals(ActiveTab, name, StringComparison.Ordinal)
                ? tabs[Math.Min(index, tabs.Length - 1)] : ActiveTab
        };
    }

    /// <summary>
    /// Events from an old rendered snapshot are ignored even if a node ID has
    /// been reused in the newly accepted snapshot.
    /// </summary>
    public WorkbenchNavigation SelectNode(
        string? nodeId, IEnumerable<string> visibleIds, long expectedSnapshotRevision)
    {
        ArgumentNullException.ThrowIfNull(visibleIds);
        if (expectedSnapshotRevision != SnapshotRevision) return this;
        if (nodeId is null) return this with { SelectedNodeId = null };
        return visibleIds.Contains(nodeId, StringComparer.Ordinal)
            ? this with { SelectedNodeId = nodeId }
            : this;
    }

    public WorkbenchNavigation ReconcileSnapshot(
        string identity, IEnumerable<string> nodeIds, string? topNodeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        ArgumentNullException.ThrowIfNull(nodeIds);
        HashSet<string> ids = nodeIds.ToHashSet(StringComparer.Ordinal);
        bool keep = string.Equals(WorkspaceIdentity, identity, StringComparison.Ordinal) &&
                   SelectedNodeId is not null && ids.Contains(SelectedNodeId);
        string? next = keep ? SelectedNodeId :
            topNodeId is not null && ids.Contains(topNodeId) ? topNodeId :
            ids.OrderBy(id => id, StringComparer.Ordinal).FirstOrDefault();
        return this with
        {
            WorkspaceIdentity = identity,
            SelectedNodeId = next,
            SnapshotRevision = checked(SnapshotRevision + 1)
        };
    }

    public WorkbenchNavigation ShowExplorer(bool visible) =>
        this with { ExplorerVisible = visible };

    public WorkbenchNavigation ShowInspector(bool visible) =>
        this with { InspectorVisible = visible };

    private static int IndexOf(IReadOnlyList<string> tabs, string target)
    {
        for (int i = 0; i < tabs.Count; i++)
            if (string.Equals(tabs[i], target, StringComparison.Ordinal))
                return i;
        return -1;
    }
}

/// <summary>Bounds UI previews without altering imported evidence or bytes.</summary>
public static class WorkbenchPreview
{
    public static string Path(string? value, int limit = 512)
    {
        if (value is null) return "Artifact path unavailable";
        string safe = new string(value.Where(ch => char.GetUnicodeCategory(ch) is not
            (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format)).ToArray());
        return Text(safe, limit);
    }

    public static string Text(string? value, int limit = 16_384)
    {
        if (value is null) return "Artifact preview unavailable — NOT RUN";
        if (limit < 16) throw new ArgumentOutOfRangeException(nameof(limit));
        if (value.Length <= limit) return value;
        int end = limit;
        if (end > 0 && char.IsHighSurrogate(value[end - 1]) && char.IsLowSurrogate(value[end])) end--;
        return value[..end] + "\n[Preview truncated; file not modified. UNQUALIFIED]";
    }
}

public enum WorkbenchLoadOrigin { User, Watcher }

public sealed class WorkbenchLoadTicket
{
    internal WorkbenchLoadTicket(long id, WorkbenchLoadOrigin origin, CancellationTokenSource source)
    {
        Id = id;
        Origin = origin;
        Source = source;
        // Captured before any cancellation/disposal: getting CTS.Token after
        // Dispose throws ObjectDisposedException in the previous implementation.
        Token = source.Token;
    }

    public long Id { get; }
    public WorkbenchLoadOrigin Origin { get; }
    public CancellationToken Token { get; }
    internal CancellationTokenSource Source { get; }
}

/// <summary>
/// Fail-closed, latest-request-wins import ownership. Manual imports outrank
/// watcher reloads. Disposed windows never admit new work or stale results.
/// No I/O, work scheduling, Reactor or external tool invocation happens here.
/// </summary>
public sealed class WorkbenchLoadGate : IDisposable
{
    private readonly object _sync = new();
    private WorkbenchLoadTicket? _active;
    private bool _disposed;
    private long _generation;

    public bool IsAlive
    {
        get { lock (_sync) return !_disposed; }
    }

    /// <summary>Manual Open/Browse/Refresh always supersedes a pending import.</summary>
    public WorkbenchLoadTicket Begin()
    {
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return BeginCore(WorkbenchLoadOrigin.User);
        }
    }

    /// <summary>Do not let filesystem notifications preempt deliberate user actions.</summary>
    public WorkbenchLoadTicket? TryBeginAutomatic()
    {
        lock (_sync)
        {
            if (_disposed || _active?.Origin == WorkbenchLoadOrigin.User)
                return null;
            return BeginCore(WorkbenchLoadOrigin.Watcher);
        }
    }

    private WorkbenchLoadTicket BeginCore(WorkbenchLoadOrigin origin)
    {
        // Called while holding _sync.
        _active?.Source.Cancel();
        WorkbenchLoadTicket next = new WorkbenchLoadTicket(++_generation, origin,
            new CancellationTokenSource());
        _active = next;
        return next;
    }

    public bool IsCurrent(WorkbenchLoadTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        lock (_sync)
            return !_disposed && ReferenceEquals(_active, ticket) &&
                   !ticket.Token.IsCancellationRequested;
    }

    /// <returns>True only when an in-flight request was actually cancelled.</returns>
    public bool Cancel()
    {
        lock (_sync)
        {
            if (_disposed || _active is null) return false;
            WorkbenchLoadTicket prior = _active;
            _active = null;
            prior.Source.Cancel();
            return true;
        }
    }

    public void Complete(WorkbenchLoadTicket ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        lock (_sync)
        {
            if (ReferenceEquals(_active, ticket))
                _active = null;
            ticket.Source.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            if (_active is { } prior)
            {
                _active = null;
                prior.Source.Cancel();
                prior.Source.Dispose();
            }
        }
    }
}
