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
        _requestingStop = true;
        try { _stop.Cancel(); }
        catch (AggregateException failure)
        {
            CancellationCallbackFailure = failure;
            CancellationFailureScopes = _active.Select(lease => lease.Kind)
                .OrderBy(kind => kind, StringComparer.Ordinal).ToArray();
            ReportCleanupUnconfirmed();
        }
        finally { _requestingStop = false; }
        if (_active.Count == 0) _stop.Dispose();
    }

    public Task StopAsync()
    {
        RequestStop();
        return WhenIdle;
    }

    private void Leave(Lease lease)
    {
        if (!_active.Remove(lease) || _active.Count != 0) return;
        if (_stopping && !_requestingStop) _stop.Dispose();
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
