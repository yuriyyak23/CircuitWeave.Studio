using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2.State;

internal enum ToolOperationKind
{
    Graphviz, GtkWavePreview, GtkWaveOpen, VeribleLint, VeribleFormat, Iverilog, InspectPin, InspectVersion
}

internal sealed record ToolOperationSnapshot(
    OperationState<ToolOperationKind> Graphviz, OperationState<ToolOperationKind> GtkWave,
    OperationState<ToolOperationKind> Verible, OperationState<ToolOperationKind> Iverilog,
    OperationState<ToolOperationKind> Inspection)
{
    public bool HasUnconfirmedCleanup => new[] { Graphviz, GtkWave, Verible, Iverilog, Inspection }
        .Any(x => x.Outcome == ToolRunStatus.CleanupUnconfirmed);
}

internal sealed record ToolOperationDelivery<TResult>(ToolRunStatus Outcome,
    TResult? Result = null, bool Current = false, bool HandedOff = false, Exception? Error = null)
    where TResult : class;

/// <summary>UI-thread ownership of existing tool requests, not another host/runner.
/// Each lane excludes only operations sharing its resource; actual isolation and
/// external viewer job lifetime remain provider responsibilities.
/// </summary>
internal sealed class ToolOperationCoordinator : IDisposable
{
    private readonly OperationLane<ToolOperationKind> _graphviz = new();
    private readonly OperationLane<ToolOperationKind> _gtkWave = new();
    private readonly OperationLane<ToolOperationKind> _verible = new();
    private readonly OperationLane<ToolOperationKind> _iverilog = new();
    private readonly OperationLane<ToolOperationKind> _inspection = new();
    private bool _stopping;
    private bool _disposed;

    private OperationLane<ToolOperationKind>[] Lanes => [_graphviz, _gtkWave, _verible, _iverilog, _inspection];
    public ToolOperationSnapshot Snapshot => new(_graphviz.State, _gtkWave.State,
        _verible.State, _iverilog.State, _inspection.State);

    private OperationLane<ToolOperationKind> Lane(ToolOperationKind kind) => kind switch
    {
        ToolOperationKind.Graphviz => _graphviz,
        ToolOperationKind.GtkWavePreview or ToolOperationKind.GtkWaveOpen => _gtkWave,
        ToolOperationKind.VeribleLint or ToolOperationKind.VeribleFormat => _verible,
        ToolOperationKind.Iverilog => _iverilog,
        ToolOperationKind.InspectPin or ToolOperationKind.InspectVersion => _inspection,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static bool IsVerible(ToolOperationKind kind) =>
        kind is ToolOperationKind.VeribleLint or ToolOperationKind.VeribleFormat;

    public bool CanStart(ToolOperationKind kind) => !_stopping && !_disposed && Lane(kind).CanStart &&
        // Preserve the RTL page's existing single diagnostic action policy even
        // across replacement views; unrelated Graphviz/viewer/physical lanes are independent.
        (!IsVerible(kind) || (!_iverilog.State.IsActive && !_inspection.State.IsActive)) &&
        (kind != ToolOperationKind.Iverilog || (!_verible.State.IsActive && !_inspection.State.IsActive));

    public bool MatchesRenderedRun(ToolOperationKind kind, ToolOperationSnapshot rendered)
    {
        OperationState<ToolOperationKind> before = kind switch
        {
            ToolOperationKind.Graphviz => rendered.Graphviz,
            ToolOperationKind.GtkWavePreview or ToolOperationKind.GtkWaveOpen => rendered.GtkWave,
            ToolOperationKind.VeribleLint or ToolOperationKind.VeribleFormat => rendered.Verible,
            ToolOperationKind.Iverilog => rendered.Iverilog,
            ToolOperationKind.InspectPin or ToolOperationKind.InspectVersion => rendered.Inspection,
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return before.CanStart && before.RunId == Lane(kind).State.RunId;
    }

    // Cancel the lane, regardless of which of its shared actions currently owns it.
    public void Cancel(ToolOperationKind kind, OperationCancelReason reason) => Lane(kind).RequestCancel(reason);
    public void CancelPublication()
    {
        foreach (OperationLane<ToolOperationKind>? lane in new[] { _graphviz, _gtkWave, _verible, _iverilog })
            lane.RequestCancel(OperationCancelReason.ContextChanged);
    }
    public void CancelAll(OperationCancelReason reason)
    {
        foreach (OperationLane<ToolOperationKind> lane in Lanes) lane.RequestCancel(reason);
    }

    /// <summary>Caller and continuations own UI thread. The dispatch seam only
    /// marshals external token cancellation to that thread; exact tickets reject
    /// callbacks queued before a replacement. No token callback publishes results.
    /// </summary>
    public async Task<ToolOperationDelivery<TResult>> RunAsync<TResult>(
        ToolOperationKind kind, string subject, Func<CancellationToken, Task<TResult>> run,
        Func<TResult, ToolRunStatus> status, Func<bool> isCurrent, Action changed,
        Func<Action, bool> dispatch, CancellationToken external = default,
        Func<TResult, bool>? handedOff = null) where TResult : class
    {
        if (external.IsCancellationRequested) return new(ToolRunStatus.Cancelled);
        if (!CanStart(kind) || !isCurrent()) return new(ToolRunStatus.Blocked);
        OperationLane<ToolOperationKind> lane = Lane(kind);
        if (!lane.TryBegin(kind, subject, "", out OperationTicket ticket)) return new(ToolRunStatus.Blocked);
        Exception? dispatchFailure = null;
        // A rejected or unavailable dispatcher is recorded without mutating
        // the UI lane on the external token thread. The owner classifies it
        // after provider return and external registration drain.
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(ticket.Token, external);
        CancellationTokenRegistration registration = external.Register(() =>
        {
            try
            {
                if (!dispatch(() =>
                {
                    if (lane.RequestCancel(ticket, OperationCancelReason.User) && !_disposed) changed();
                }))
                    throw new InvalidOperationException("External cancellation dispatcher rejected enqueue.");
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref dispatchFailure, ex, null);
            }
        });
        TResult? result = null;
        Exception? error = null;
        ToolRunStatus outcome = ToolRunStatus.ProcessFailed;
        bool transferred = false;
        try
        {
            changed();
            if (lane.TryMarkRunning(ticket)) changed();
            linked.Token.ThrowIfCancellationRequested();
            result = await run(linked.Token);
            outcome = status(result);
            if (!Enum.IsDefined(outcome)) outcome = ToolRunStatus.ProcessFailed;
            transferred = kind == ToolOperationKind.GtkWaveOpen && outcome == ToolRunStatus.CompletedUnqualified &&
                handedOff?.Invoke(result) == true;
        }
        catch (Exception ex) when (ex is ToolCleanupUnconfirmedException or CircuitWeave.Studio.ToolProviders.External.WslCleanupUnconfirmedException)
        { outcome = ToolRunStatus.CleanupUnconfirmed; error = ex; }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { outcome = ToolRunStatus.Cancelled; }
        catch (Exception ex) { outcome = ToolRunStatus.ProcessFailed; error = ex; }
        finally
        {
            // Stop the external registration before classifying terminal state.
            // DisposeAsync waits for a callback already in flight but does not
            // block the UI continuation; once it completes, dispatchFailure is
            // stable and no later callback can race the lane's own cancellation.
            await registration.DisposeAsync();
            // External cancellation may arrive after provider return but before
            // its posted callback. Classify it here while the exact owner is held.
            if (external.IsCancellationRequested) lane.RequestCancel(ticket, OperationCancelReason.User);
        }

        // A provider can complete from inside a synchronous cancellation
        // callback. Do not release the lane until all callbacks have returned
        // and any thrown callback failure has been recorded.
        await lane.CancellationCallbacksComplete;
        // A context change or shutdown may have cancelled the lane before the
        // external dispatch was rejected. Classify the stable failure directly;
        // do not rely on a cancellation callback firing a second time.
        Exception? rejectedDispatch = Volatile.Read(ref dispatchFailure);
        if (rejectedDispatch is not null)
        {
            outcome = ToolRunStatus.CleanupUnconfirmed;
            error = ReportedError(error, new AggregateException(
                "External cancellation could not be dispatched.", rejectedDispatch));
        }
        if (!lane.TryBeginCleanup(ticket))
            return new(outcome == ToolRunStatus.CleanupUnconfirmed ? outcome : ToolRunStatus.Cancelled,
                transferred ? result : null, HandedOff: transferred,
                Error: ReportedError(error, lane.CancellationCallbackFailure?.Error));
        bool presentationFailed = false;
        // Presentation callbacks are not cleanup evidence. Keep ownership through
        // the cleaning notification and preserve the provider outcome on failure.
        try { changed(); }
        catch (Exception ex)
        {
            presentationFailed = true;
            error = ReportedError(error, ex);
        }

        // Snapshot the exact ticket's terminal outcome and callback failure before
        // notifying observers: a terminal notification can synchronously start a
        // replacement run on this same lane.
        AggregateException? cancellationFailure = lane.CancellationCallbackFailure?.Error;
        if (!lane.TryComplete(ticket, outcome, transferred))
            return new(outcome == ToolRunStatus.CleanupUnconfirmed || cancellationFailure is not null
                ? ToolRunStatus.CleanupUnconfirmed : ToolRunStatus.Cancelled,
                transferred ? result : null, HandedOff: transferred,
                Error: ReportedError(error, cancellationFailure));
        OperationState<ToolOperationKind> committed = lane.State;
        ToolRunStatus terminal = committed.Outcome!.Value;
        error = ReportedError(error, cancellationFailure);

        bool current = false;
        try
        {
            changed();
            current = !presentationFailed && !_disposed && !_stopping &&
                lane.State.RunId == ticket.Epoch &&
                committed.CancelReason is not (OperationCancelReason.ContextChanged or OperationCancelReason.Shutdown) &&
                isCurrent() && !_disposed && !_stopping && lane.State.RunId == ticket.Epoch;
        }
        catch (Exception ex) { error = ReportedError(error, ex); }
        // A dispatcher fault changes the terminal disposition, not the
        // provider payload's provenance. Actual viewer custody is separate
        // and must not be erased, even when notification fails or is stale.
        bool deliver = transferred || (rejectedDispatch is null && current && terminal == outcome);
        return new(terminal, deliver ? result : null, current, transferred, error);
    }

    private static Exception? ReportedError(Exception? providerError, Exception? cancellationError) =>
        providerError is null ? cancellationError : cancellationError is null ? providerError :
            new AggregateException("Provider and cancellation callbacks both failed.", providerError, cancellationError);

    public Task StopAsync()
    {
        _stopping = true;
        return Task.WhenAll(Lanes.Select(lane => lane.StopAsync()));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stopping = true;
        foreach (OperationLane<ToolOperationKind> lane in Lanes) lane.Dispose();
    }
}
