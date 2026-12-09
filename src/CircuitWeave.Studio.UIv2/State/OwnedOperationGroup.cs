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
        var lease = new Lease(this, kind, _stop.Token);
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
            var owner = _owner;
            _owner = null;
            owner?.Leave(this);
        }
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
