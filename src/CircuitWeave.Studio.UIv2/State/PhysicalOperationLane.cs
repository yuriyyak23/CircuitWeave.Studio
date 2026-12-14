using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2.State;

internal enum PhysicalOperationKind { Yosys, Nextpnr, OpenRoad, Power, OpenSta }
internal enum OperationPhase { Idle, Starting, Running, Cancelling, CleaningUp, Terminal }
internal enum OperationCancelReason { None, User, ContextChanged, Shutdown }
internal sealed record OperationCancellationFailure(int RunId, string Scope, AggregateException Error);

/// <summary>UI operation state; no process telemetry or qualification claim.</summary>
internal sealed record OperationState<TKind>(
    OperationPhase Phase = OperationPhase.Idle,
    TKind? Kind = null, string? ArtifactId = null, string? Top = null,
    OperationCancelReason CancelReason = OperationCancelReason.None, ToolRunStatus? Outcome = null,
    int RunId = 0, bool HandedOff = false) where TKind : struct, Enum
{
    public bool IsActive => Phase is OperationPhase.Starting or OperationPhase.Running
        or OperationPhase.Cancelling or OperationPhase.CleaningUp;
    public bool CanStart => !IsActive && Outcome != ToolRunStatus.CleanupUnconfirmed;
    public bool CanCancel => IsActive && CancelReason == OperationCancelReason.None;
    public bool IsRunning(TKind kind) => IsActive && Kind is TKind value && EqualityComparer<TKind>.Default.Equals(value, kind);
}

/// <summary>One UI-thread lane for operations sharing a concurrency boundary.
/// Cancellation retains ownership until the provider returns and UI finalizes.
/// CleanupUnconfirmed quarantines this lane for the lifetime of the owner.
/// No automatic rerun, provider launch, process registry or recovery authority.
/// </summary>
internal class OperationLane<TKind> : IDisposable where TKind : struct, Enum
{
    private CancellationTokenSource? _source;
    private int _epoch;
    private bool _disposed;
    private bool _stopping;
    private bool _cancellationInProgress;
    private TaskCompletionSource? _cancellationCallbacksDone;
    private TaskCompletionSource? _idle;
    private OperationTicket? _completedTicket;
    public virtual bool CanStart => !_disposed && !_stopping && State.CanStart;
    public Task WhenIdle => _idle?.Task ?? Task.CompletedTask;
    public OperationState<TKind> State { get; private set; } = new();
    public OperationCancellationFailure? CancellationCallbackFailure { get; private set; }
    public Task CancellationCallbacksComplete =>
        _cancellationCallbacksDone?.Task ?? Task.CompletedTask;

    public bool TryBegin(TKind kind, string artifactId, string top, out OperationTicket ticket)
    {
        ticket = default;
        if (!CanStart || !Enum.IsDefined(kind)) return false;
        _source = new();
        _completedTicket = null;
        _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ticket = new(++_epoch, _source.Token);
        State = new(OperationPhase.Starting, kind, artifactId, top, RunId: ticket.Epoch);
        return true;
    }

    protected bool Owns(OperationTicket ticket) => !_disposed && _source is not null &&
        ticket.Epoch == _epoch && ticket.Token == _source.Token && State.IsActive;

    public bool TryMarkRunning(OperationTicket ticket)
    {
        if (!Owns(ticket) || State.Phase != OperationPhase.Starting) return false;
        State = State with { Phase = OperationPhase.Running };
        return true;
    }

    public bool RequestCancel(OperationCancelReason reason, TKind? kind = null)
    {
        if (_disposed || !State.IsActive || reason == OperationCancelReason.None ||
            (kind is TKind expected && !State.IsRunning(expected)) || !Enum.IsDefined(reason) || (int)reason <= (int)State.CancelReason) return false;
        State = State with
        {
            CancelReason = reason,
            Phase = State.Phase == OperationPhase.CleaningUp
                ? OperationPhase.CleaningUp : OperationPhase.Cancelling
        };
        // Cancellation callbacks run synchronously. A callback may request a
        // higher-priority cancellation on this lane; update the reason above,
        // but do not recursively enter CancellationTokenSource.Cancel().
        if (_cancellationInProgress) return true;
        _cancellationInProgress = true;
        _cancellationCallbacksDone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try { _source!.Cancel(); }
        catch (AggregateException failure)
        {
            CancellationCallbackFailure = new(State.RunId,
                $"{State.Kind}:{State.ArtifactId ?? "(no-artifact)"}:{State.Top ?? "(no-top)"}", failure);
        }
        finally
        {
            _cancellationInProgress = false;
            _cancellationCallbacksDone?.TrySetResult();
        }
        return true;
    }

    public bool RequestCancel(OperationTicket ticket, OperationCancelReason reason) =>
        Owns(ticket) && RequestCancel(reason);

    public virtual Task StopAsync()
    {
        _stopping = true;
        RequestCancel(OperationCancelReason.Shutdown);
        return WhenIdle;
    }

    // Called after the provider Task returns, including its awaited finally;
    // this phase is UI finalization, not a claim that OS cleanup succeeded.
    public bool TryBeginCleanup(OperationTicket ticket)
    {
        if (_cancellationInProgress || !Owns(ticket) || State.Phase == OperationPhase.CleaningUp) return false;
        State = State with { Phase = OperationPhase.CleaningUp };
        return true;
    }

    public bool TryComplete(OperationTicket ticket, ToolRunStatus outcome, bool handedOff = false)
    {
        if (_cancellationInProgress || !Owns(ticket) || State.Phase != OperationPhase.CleaningUp ||
            !Enum.IsDefined(outcome)) return false;
        if (CancellationCallbackFailure is not null) outcome = ToolRunStatus.CleanupUnconfirmed;
        handedOff = handedOff && outcome == ToolRunStatus.CompletedUnqualified;
        if (!handedOff && outcome != ToolRunStatus.CleanupUnconfirmed && State.CancelReason != OperationCancelReason.None)
            outcome = ToolRunStatus.Cancelled;
        State = State with { Phase = OperationPhase.Terminal, Outcome = outcome, HandedOff = handedOff };
        _completedTicket = ticket;
        _source!.Dispose();
        _source = null;
        _idle?.TrySetResult();
        return true;
    }

    // A terminal presentation can fail after TryComplete. Only the exact
    // retained ticket may quarantine that terminal state; never a replacement.
    protected bool TryQuarantineCompletedRun(OperationTicket ticket)
    {
        if (_disposed || _completedTicket != ticket || State.Phase != OperationPhase.Terminal ||
            State.Outcome == ToolRunStatus.CleanupUnconfirmed) return false;
        State = State with { Outcome = ToolRunStatus.CleanupUnconfirmed, HandedOff = false };
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        try { RequestCancel(OperationCancelReason.Shutdown); }
        finally
        {
            _disposed = true;
            _source?.Dispose();
            _source = null;
        }
    }
}

// Worker-side delivery receipt: no UI state, provider custody or process authority.
// A queued callback can claim delivery once; rejection/expiry revokes that claim.
internal enum PhysicalTerminalDeliveryOutcome
{
    Delivered, DispatcherUnavailable, DispatcherRejected, DispatcherFailed,
    QueueDeadlineExpired, CallbackRefused, CallbackFailed, WrongOwnerThread
}

internal sealed class PhysicalTerminalDelivery
{
    private readonly int _ownerThread = Environment.CurrentManagedThreadId;
    private readonly TaskCompletionSource<PhysicalTerminalDeliveryOutcome> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _dispatchStarted;
    private int _claim; // 0 pending, 1 owner callback claimed, 2 finished/revoked
    internal PhysicalTerminalDelivery(OperationTicket ticket) => Ticket = ticket;
    internal OperationTicket Ticket { get; }
    internal bool IsOwnerThread => Environment.CurrentManagedThreadId == _ownerThread;
    internal Task<PhysicalTerminalDeliveryOutcome> Completion => _completion.Task;
    internal PhysicalTerminalDeliveryOutcome? Outcome => Completion.IsCompletedSuccessfully
        ? Completion.Result : null;

    // Call only after provider return (including awaited finally). The timeout
    // bounds a queued but unclaimed callback, not code already running on UI.
    internal async Task<PhysicalTerminalDeliveryOutcome> DispatchAsync(
        Func<Action, bool>? enqueue, Func<bool> finalize, TimeSpan queueTimeout)
    {
        if (queueTimeout < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(queueTimeout));
        if (Interlocked.Exchange(ref _dispatchStarted, 1) != 0)
            return await Completion.ConfigureAwait(false);
        void Refuse(PhysicalTerminalDeliveryOutcome outcome)
        {
            if (Interlocked.CompareExchange(ref _claim, 2, 0) == 0)
                _completion.TrySetResult(outcome);
        }

        if (enqueue is null) Refuse(PhysicalTerminalDeliveryOutcome.DispatcherUnavailable);
        else
        {
            try
            {
                if (!enqueue(() =>
                {
                    if (Interlocked.CompareExchange(ref _claim, 1, 0) != 0) return;
                    PhysicalTerminalDeliveryOutcome outcome;
                    try
                    {
                        outcome = !IsOwnerThread ? PhysicalTerminalDeliveryOutcome.WrongOwnerThread
                            : finalize() ? PhysicalTerminalDeliveryOutcome.Delivered
                            : PhysicalTerminalDeliveryOutcome.CallbackRefused;
                    }
                    catch (Exception) { outcome = PhysicalTerminalDeliveryOutcome.CallbackFailed; }
                    Interlocked.Exchange(ref _claim, 2);
                    _completion.TrySetResult(outcome);
                })) Refuse(PhysicalTerminalDeliveryOutcome.DispatcherRejected);
            }
            catch (Exception) { Refuse(PhysicalTerminalDeliveryOutcome.DispatcherFailed); }
        }

        try { return await Completion.WaitAsync(queueTimeout).ConfigureAwait(false); }
        catch (TimeoutException)
        {
            Refuse(PhysicalTerminalDeliveryOutcome.QueueDeadlineExpired);
            return await Completion.ConfigureAwait(false);
        }
    }
}

internal sealed class PhysicalOperationLane : OperationLane<PhysicalOperationKind>
{
    private PhysicalTerminalDelivery? _delivery;

    // Even after the lane's terminal commit, a pending/failed presentation
    // receipt must not admit a reentrant or replacement physical action.
    public override bool CanStart => base.CanStart &&
        (_delivery is null || _delivery.Outcome == PhysicalTerminalDeliveryOutcome.Delivered);

    internal PhysicalTerminalDeliveryOutcome? TerminalDeliveryOutcome => _delivery?.Outcome;
    internal bool HasTerminalDeliveryFailure => TerminalDeliveryOutcome is
        { } outcome && outcome != PhysicalTerminalDeliveryOutcome.Delivered;

    // Called on the owner thread immediately after TryBegin, before provider
    // execution. Existing callers without a receipt retain their old contract.
    internal PhysicalTerminalDelivery? TryCreateTerminalDelivery(OperationTicket ticket)
    {
        if (!Owns(ticket) || _delivery?.Ticket == ticket) return null;
        return _delivery = new(ticket);
    }

    // Only the owner may mutate lane state. Worker failure merely completes
    // the receipt. Reconcile from owner continuation/render/stop; never retry
    // the original result callback or claim process cleanup.
    internal bool ReconcileTerminalDelivery()
    {
        if (_delivery is not { IsOwnerThread: true } delivery || !HasTerminalDeliveryFailure)
            return false;
        if (Owns(delivery.Ticket))
        {
            if (State.Phase != OperationPhase.CleaningUp && !TryBeginCleanup(delivery.Ticket))
                return false;
            return TryComplete(delivery.Ticket, ToolRunStatus.CleanupUnconfirmed);
        }
        return TryQuarantineCompletedRun(delivery.Ticket);
    }

    public override async Task StopAsync()
    {
        Task idle = base.StopAsync();
        if (_delivery is { } delivery)
        {
            await delivery.Completion;
            // Captured UI continuation may be unavailable on retirement.
            // Never mutate lane state from a non-owner continuation; the outer
            // shutdown deadline remains fail-closed in that case.
            ReconcileTerminalDelivery();
        }
        await idle;
    }
}
