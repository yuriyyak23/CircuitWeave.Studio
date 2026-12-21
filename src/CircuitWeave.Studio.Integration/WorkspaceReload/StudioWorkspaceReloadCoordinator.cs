using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

public enum StudioWorkspaceReloadPhase { Loading, Published, Rejected, WatcherFault }

/// <summary>
/// Immutable status for a future UI dispatcher. Subscribers must ignore older Generation
/// numbers; no property on this event can elevate candidate data to VerifiedEvidence.
/// </summary>
public sealed class StudioWorkspaceReloadEventArgs : EventArgs
{
    public long Generation { get; }
    public StudioWorkspaceReloadPhase Phase { get; }
    public StudioWorkspaceSession? CurrentSession { get; }
    public string? Diagnostic { get; }

    public StudioWorkspaceReloadEventArgs(long generation, StudioWorkspaceReloadPhase phase,
        StudioWorkspaceSession? currentSession, string? diagnostic)
    {
        Generation = generation;
        Phase = phase;
        CurrentSession = currentSession;
        Diagnostic = diagnostic;
    }
}

/// <summary>
/// Owns one watcher, cancels superseded imports and publishes only the latest complete
/// read-only session. On any rejection, the last valid session remains visible.
/// </summary>
public sealed class StudioWorkspaceReloadCoordinator : IDisposable
{
    private readonly object _gate = new();
    private readonly string _projectPath;
    private readonly Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> _load;
    private readonly StudioProjectWatcher _watcher;
    private CancellationTokenSource? _activeCancellation;
    private StudioWorkspaceSession? _current;
    private long _generation;
    private bool _disposed;
    private readonly Queue<StudioWorkspaceReloadEventArgs> _notifications = new();
    private bool _dispatching;

    public event EventHandler<StudioWorkspaceReloadEventArgs>? StateChanged;

    public StudioWorkspaceReloadCoordinator(string projectPath)
        : this(projectPath, new StudioWorkspaceLoader().OpenAsync, TimeSpan.FromMilliseconds(150)) { }

    /// <summary>
    /// Injecting an application-owned loader supports deterministic cancellation tests.
    /// The delegate is never sourced from project metadata, artifacts or plugins.
    /// </summary>
    public StudioWorkspaceReloadCoordinator(
        string projectPath,
        Func<string, CancellationToken, Task<StudioLoadResult<StudioWorkspaceSession>>> load,
        TimeSpan debounce)
    {
        _projectPath = Path.GetFullPath(projectPath);
        _load = load ?? throw new ArgumentNullException(nameof(load));
        _watcher = new StudioProjectWatcher(_projectPath, debounce);
        _watcher.ArtifactsChanged += ManifestChanged;
        _watcher.Faulted += WatcherFaulted;
    }

    public StudioWorkspaceSession? CurrentSession
    {
        get { lock (_gate) return _current; }
    }

    public long Generation
    {
        get { lock (_gate) return _generation; }
    }

    /// <summary>Manual initial open or explicit reload; watchers call the same operation.</summary>
    public Task ReloadAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? previous;
        CancellationTokenSource next;
        long generation;
        StudioWorkspaceSession? current;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            generation = ++_generation;
            previous = _activeCancellation;
            next = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _activeCancellation = next;
            current = _current;
            _notifications.Enqueue(new(generation, StudioWorkspaceReloadPhase.Loading, current, null));
        }
        try { previous?.Cancel(); }
        catch (ObjectDisposedException) { /* already completed */ }
        catch (AggregateException error)
        {
            // Callback failures cannot strand the replacement's linked source
            // or prevent the latest generation from reaching a terminal state.
            lock (_gate)
            {
                if (!_disposed && generation == _generation)
                    _notifications.Enqueue(new(generation, StudioWorkspaceReloadPhase.WatcherFault, _current,
                        $"Prior reload cancellation failed in {error.InnerExceptions.Count} callback(s)."));
            }
        }
        DrainNotifications();
        return ExecuteAsync(generation, next);
    }

    private async Task ExecuteAsync(long generation, CancellationTokenSource source)
    {
        try
        {
            source.Token.ThrowIfCancellationRequested();
            StudioLoadResult<StudioWorkspaceSession> result = await _load(_projectPath, source.Token).ConfigureAwait(false);
            source.Token.ThrowIfCancellationRequested();
            StudioWorkspaceSession? candidate = result.Success ? result.Value : null;
            if (candidate is not null && !string.Equals(Path.GetFullPath(candidate.ProjectPath), _projectPath,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Reload returned a different publication path.");
            StudioWorkspaceReloadEventArgs? report = null;
            using (StudioPublicationFiles? files = candidate is null ? null :
                await StudioPublicationFiles.HoldAsync(candidate, source.Token).ConfigureAwait(false))
            lock (_gate)
            {
                if (_disposed || source.IsCancellationRequested || generation != _generation)
                    return;
                if (result.Success && result.Value is not null)
                {
                    if (_current is not null && _current.Project.ProjectId != result.Value.Project.ProjectId)
                        throw new InvalidDataException("Reload changed the accepted project identity.");
                    _current = result.Value;
                    report = new(generation, StudioWorkspaceReloadPhase.Published, _current,
                        "Loaded immutable read-only snapshot; RTL verification NOT RUN.");
                }
                else
                {
                    report = new(generation, StudioWorkspaceReloadPhase.Rejected, _current,
                        result.Error ?? "Snapshot import rejected.");
                }
                if (report is not null) _notifications.Enqueue(report);
            }
            // Never keep a publisher locked while invoking arbitrary subscribers.
            if (report is not null) DrainNotifications();
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            // Old generation is deliberately silent; never report it as current.
        }
        catch (Exception ex)
        {
            StudioWorkspaceReloadEventArgs? report = null;
            lock (_gate)
            {
                if (!_disposed && !source.IsCancellationRequested && generation == _generation)
                    report = new(generation, StudioWorkspaceReloadPhase.Rejected, _current,
                        "Snapshot read refused: " + ex.Message);
                if (report is not null) _notifications.Enqueue(report);
            }
            if (report is not null) DrainNotifications();
        }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_activeCancellation, source))
                    _activeCancellation = null;
            }
            source.Dispose();
        }
    }

    private void ManifestChanged(object? sender, EventArgs e)
    {
        try { _ = ReloadAsync(); }
        catch (ObjectDisposedException) { }
    }

    private void WatcherFaulted(object? sender, StudioWatcherFaultEventArgs e)
    {
        StudioWorkspaceReloadEventArgs? report;
        lock (_gate)
        {
            report = _disposed ? null :
                new(_generation, StudioWorkspaceReloadPhase.WatcherFault, _current, e.Diagnostic);
            if (report is not null) _notifications.Enqueue(report);
        }
        if (report is not null) DrainNotifications();
    }

    // Enqueue under the generation/session lock; emit outside it in FIFO order.
    private void DrainNotifications()
    {
        lock (_gate)
        {
            if (_dispatching || _disposed) return;
            _dispatching = true;
        }
        try
        {
            while (true)
            {
                StudioWorkspaceReloadEventArgs notification;
                lock (_gate)
                {
                    if (_disposed || _notifications.Count == 0) return;
                    notification = _notifications.Dequeue();
                    if (notification.Generation != _generation) continue;
                }
                if (StateChanged is not { } subscribers) continue;
                foreach (EventHandler<StudioWorkspaceReloadEventArgs> observer
                         in subscribers.GetInvocationList())
                {
                    lock (_gate)
                    {
                        if (_disposed || notification.Generation != _generation) break;
                    }
                    try { observer(this, notification); }
                    catch (Exception) { /* observer failure cannot undo a committed session */ }
                }
            }
        }
        finally
        {
            bool again;
            lock (_gate)
            {
                _dispatching = false;
                again = !_disposed && _notifications.Count > 0;
            }
            if (again) DrainNotifications();
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? active;
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            ++_generation; // invalidate all in-flight results, including non-cooperative loads
            _notifications.Clear();
            active = _activeCancellation;
            _activeCancellation = null;
        }
        _watcher.ArtifactsChanged -= ManifestChanged;
        _watcher.Faulted -= WatcherFaulted;
        try { _watcher.Dispose(); }
        finally
        {
            try { active?.Cancel(); }
            catch (ObjectDisposedException) { }
        }
    }
}
