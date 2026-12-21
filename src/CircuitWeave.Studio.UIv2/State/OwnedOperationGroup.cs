namespace CircuitWeave.Studio.UIv2.State;

/// <summary>UI-thread scope for async handlers that already own their admission
/// and cancellation policy. Tracks their actual return (including awaited finally),
/// not just cancellation or window visibility. No process or publication authority.</summary>
internal sealed class OwnedOperationGroup
{
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<Lease> _active = [];
    private TaskCompletionSource? _idle;
    private bool _stopping;
    private bool _requestingStop;
    public bool CleanupUnconfirmed { get; private set; }
    public AggregateException? CancellationCallbackFailure { get; private set; }
    public IReadOnlyList<string> CancellationFailureScopes { get; private set; } = Array.Empty<string>();
    public bool IsStopping => _stopping;
    public bool IsActive(string kind) => _active.Any(x => x.Kind == kind);
    public Task WhenIdle => _idle?.Task ?? Task.CompletedTask;

    public Lease? TryEnter(string kind, bool exclusive = false)
    {
        if (_stopping || (exclusive && IsActive(kind))) return null;
        if (_active.Count == 0) _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Lease lease = new Lease(this, kind, _stop.Token);
        _active.Add(lease);
        return lease;
    }

    public void ReportCleanupUnconfirmed() => CleanupUnconfirmed = true;

    public void RequestStop()
    {
        if (_stopping) return;
        _stopping = true;
        // A stop is not drained until synchronous cancellation callbacks have
        // returned, even if they release every lease or no leases remain.
        if (_idle is null || _idle.Task.IsCompleted)
            _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string[] stoppingScopes = _active.Select(lease => lease.Kind)
            .OrderBy(kind => kind, StringComparer.Ordinal).ToArray();
        _requestingStop = true;
        try { _stop.Cancel(); }
        catch (AggregateException failure)
        {
            CancellationCallbackFailure = failure;
            // Reentrant callbacks may already have released their leases.
            CancellationFailureScopes = stoppingScopes;
            ReportCleanupUnconfirmed();
        }
        finally { _requestingStop = false; }
        if (_active.Count == 0)
        {
            _stop.Dispose();
            _idle.TrySetResult();
        }
    }

    public Task StopAsync()
    {
        RequestStop();
        return WhenIdle;
    }

    private void Leave(Lease lease)
    {
        if (!_active.Remove(lease) || _active.Count != 0) return;
        // RequestStop owns finalization while callbacks are running; an idle
        // signal here would allow reentrant shutdown to miss callback faults.
        if (_requestingStop) return;
        if (_stopping) _stop.Dispose();
        _idle?.TrySetResult();
    }

    internal sealed class Lease : IDisposable
    {
        private OwnedOperationGroup? _owner;
        internal Lease(OwnedOperationGroup owner, string kind, CancellationToken token)
        { _owner = owner; Kind = kind; Token = token; }
        public string Kind { get; }
        public CancellationToken Token { get; }
        public void Dispose()
        {
            OwnedOperationGroup? owner = _owner;
            _owner = null;
            owner?.Leave(this);
        }
    }
}

// Aggregates existing UI-owned stop calls without owning operations or processes.
internal sealed record ShutdownDrainResult(bool DeadlineExpired,
    IReadOnlyList<string> FailedScopes, IReadOnlyList<string> PendingScopes)
{
    internal bool AllReturned => !DeadlineExpired && FailedScopes.Count == 0 && PendingScopes.Count == 0;
}

internal static class ShutdownDrain
{
    internal static Func<Task> Synchronous(Action stop) => () =>
    {
        stop();
        return Task.CompletedTask;
    };

    // Invoke each stop on the calling owner thread, even if a previous stop throws.
    // The deadline bounds the asynchronous wait, not synchronous cancellation
    // callbacks; moving such callbacks to a worker would violate owner affinity.
    internal static async Task<ShutdownDrainResult> RunAsync(
        IReadOnlyList<(string Scope, Func<Task> Stop)> stops, TimeSpan timeout)
    {
        if (timeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
        List<(string Scope, Task<bool> Completion)> pending = new List<(string Scope, Task<bool> Completion)>(stops.Count);
        foreach ((string? scope, Func<Task>? stop) in stops)
            pending.Add((scope, ObserveAsync(stop)));

        bool expired = false;
        try
        {
            await Task.WhenAll(pending.Select(item => item.Completion))
                .WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException) { expired = true; }

        List<string> failed = new List<string>();
        List<string> outstanding = new List<string>();
        foreach ((string? scope, Task<bool>? completion) in pending)
        {
            if (!completion.IsCompletedSuccessfully) outstanding.Add(scope);
            else if (!completion.Result) failed.Add(scope);
        }
        // A late return cannot retroactively make this deadline successful.
        return new(expired, failed.AsReadOnly(), outstanding.AsReadOnly());
    }

    private static async Task<bool> ObserveAsync(Func<Task> stop)
    {
        // Observe late faults even after the aggregate wait expires. Do not
        // change UI state or release any operation from this continuation.
        try
        {
            await stop().ConfigureAwait(false);
            return true;
        }
        catch (Exception) { return false; }
    }
}

// The final window-close dispatch is not a drain or cleanup receipt.
// Rejection never falls back to calling the native window inline.
internal static class ShutdownCloseDelivery
{
    internal static bool TrySchedule(Func<Action, bool>? enqueue, Action? requestClose,
        Action<Exception> closeFailed, out Exception? enqueueFailure)
    {
        enqueueFailure = null;
        if (enqueue is null || requestClose is null) return false;
        try
        {
            return enqueue(() =>
            {
                try { requestClose(); }
                catch (Exception ex) { closeFailed(ex); }
            });
        }
        catch (Exception ex)
        {
            enqueueFailure = ex;
            return false;
        }
    }
}
