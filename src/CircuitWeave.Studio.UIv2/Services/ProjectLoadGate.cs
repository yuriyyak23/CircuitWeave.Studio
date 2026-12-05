namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>In-process operation identity; never a publication or evidence identity.</summary>
internal readonly record struct OperationTicket(int Epoch, CancellationToken Token);

/// <summary>
/// Latest-request-wins ownership for UI operations, confined to the owning UI thread.
/// Only the exact active ticket can apply a completion; cancellation is not a process-drain guarantee.
/// </summary>
internal sealed class ProjectLoadGate : IDisposable
{
    private CancellationTokenSource? _current;
    private int _epoch;
    private bool _disposed;

    public OperationTicket Begin()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ProjectLoadGate));
        _current?.Cancel();
        _current?.Dispose();
        _current = new CancellationTokenSource();
        return new OperationTicket(++_epoch, _current.Token);
    }

    public bool IsCurrent(OperationTicket ticket) =>
        !_disposed && _current is not null && ticket.Epoch == _epoch &&
        ticket.Token == _current.Token && !ticket.Token.IsCancellationRequested;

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
        _current?.Cancel();
        _epoch++;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Cancel();
        _current?.Dispose();
        _current = null;
    }
}

