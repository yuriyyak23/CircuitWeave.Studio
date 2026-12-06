namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Provider-owned supervision of the existing GTKWave job monitor.
/// Studio requests stop and awaits a receipt; it never receives process handles.
/// A returned true means tracked monitors observed quiescence and removed staging,
/// not that all processes on the host are gone. One owner per Studio session.</summary>
public sealed class GtkWaveJobLifetime
{
    private readonly object _sync = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<Task> _active = [];
    private bool _stopping;
    private bool _uncertain;
    public bool CleanupUnconfirmed { get { lock (_sync) return _uncertain; } }

    internal bool TryTrack(Func<CancellationToken, Task<bool>> monitor)
    {
        lock (_sync)
        {
            if (_stopping || _uncertain) return false;
            Task task = Task.Run(async () =>
            {
                bool cleaned = false;
                try { cleaned = await monitor(_stop.Token).ConfigureAwait(false); }
                catch (Exception) { }
                lock (_sync) { if (!cleaned) _uncertain = true; }
            });
            _active.Add(task);
            _ = task.ContinueWith(completed =>
            {
                lock (_sync) _active.Remove(completed);
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return true;
        }
    }

    public void RequestStop()
    {
        lock (_sync)
        {
            if (_stopping) return;
            _stopping = true;
        }
        try { _stop.Cancel(); }
        catch (AggregateException) { lock (_sync) _uncertain = true; }
    }

    public async Task<bool> StopAsync()
    {
        RequestStop();
        Task[] pending;
        lock (_sync) pending = _active.ToArray();
        await Task.WhenAll(pending).ConfigureAwait(false);
        return !CleanupUnconfirmed;
    }
}
