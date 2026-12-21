namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>In-process operation identity; never a publication or evidence identity.</summary>
internal readonly record struct OperationTicket(int Epoch, CancellationToken Token);
internal sealed record ProjectLoadCancellationFailure(int Epoch, string Scope, AggregateException Error);

/// <summary>
/// Latest-request-wins ownership for UI operations, confined to the owning UI thread.
/// Only the exact active ticket can apply a completion; cancellation is not a process-drain guarantee.
/// </summary>
internal sealed class ProjectLoadGate : IDisposable
{
    private CancellationTokenSource? _current;
    private readonly HashSet<CancellationTokenSource> _cancelling = new(ReferenceEqualityComparer.Instance);
    private int _epoch;
    private bool _disposed;

    /// <summary>Last observed cancellation callback failure; cancellation remains visible to callers.</summary>
    public ProjectLoadCancellationFailure? LastCancellationCallbackFailure { get; private set; }

    public OperationTicket Begin()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ProjectLoadGate));
        CancellationTokenSource? previous = _current;
        int previousEpoch = _epoch;
        CancellationTokenSource next = new CancellationTokenSource();
        _current = next;
        OperationTicket ticket = new(++_epoch, next.Token);
        // Publish the replacement before synchronous callbacks run. A callback may
        // re-enter Begin; the nested ticket then wins and this call never overwrites it.
        if (previous is not null)
        {
            CancelSource(previous, "superseded-by-begin", previousEpoch);
        }
        return ticket;
    }

    // Explicit cancellation revokes commit but retains ownership of the
    // latest preparation's terminal observation until superseded.
    public bool Owns(OperationTicket ticket) =>
        !_disposed && _current is not null && ticket.Epoch == _epoch &&
        ticket.Token == _current.Token;

    public bool IsCurrent(OperationTicket ticket) =>
        Owns(ticket) && !ticket.Token.IsCancellationRequested;

    // Admission-only explicit cancellation; Cancel() still retires a ticket.
    public void RequestCancellation()
    {
        if (_current is { } current) CancelSource(current, "explicit-cancel", _epoch);
    }

    /// <summary>Call on the owning UI thread at delivery, not when queueing a callback.</summary>
    public bool TryApply(OperationTicket ticket, Action apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        if (!IsCurrent(ticket)) return false;
        apply();
        return true;
    }

    public void Cancel()
    {
        CancellationTokenSource? current = _current;
        int revokedEpoch = _epoch;
        // Revoke commit eligibility before invoking user callbacks. Callbacks are
        // synchronous and may re-enter this gate or throw.
        _current = null;
        _epoch++;
        if (current is not null) CancelSource(current, "supersede", revokedEpoch);
    }

    private void CancelSource(CancellationTokenSource source, string scope, int epoch)
    {
        if (!_cancelling.Add(source)) return;
        try { source.Cancel(); }
        catch (AggregateException failure)
        {
            LastCancellationCallbackFailure = new(epoch, scope, failure);
        }
        finally
        {
            _cancelling.Remove(source);
            // A reentrant Begin or Dispose may retire this source while its
            // synchronous callbacks still run. Only the outer cancellation
            // owner may dispose it, after those callbacks have unwound.
            if (!ReferenceEquals(_current, source)) source.Dispose();
        }
    }

    /// <summary>Terminal owner stop for the existing bounded shutdown drain.
    /// Retires admission before cancellation callbacks run and reports any
    /// retained callback failure, including failures from an earlier ticket.
    /// A successful return is not a provider/process cleanup receipt.</summary>
    internal void StopForShutdown()
    {
        Dispose();
        if (LastCancellationCallbackFailure is { } failure)
            throw failure.Error;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancellationTokenSource? current = _current;
        int revokedEpoch = _epoch;
        _current = null;
        _epoch++;
        if (current is not null) CancelSource(current, "dispose", revokedEpoch);
    }
}

