namespace CircuitWeave.Studio.UIv2.Services;

/// <summary>
/// Latest-request-wins ownership for manual open/refresh; no watcher in this scaffold.
/// A cancelled or obsolete completion may never replace a validated session.
/// </summary>
internal sealed class ProjectLoadGate : IDisposable
{
    private CancellationTokenSource? _current;
    private int _epoch;
    private bool _disposed;

    public (int Epoch, CancellationToken Token) Begin()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(ProjectLoadGate));
        _current?.Cancel();
        _current?.Dispose();
        _current = new CancellationTokenSource();
        return (++_epoch, _current.Token);
    }

    public bool IsCurrent(int epoch, CancellationToken token) =>
        !_disposed && epoch == _epoch && !token.IsCancellationRequested;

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

