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
    public bool CanStart => !_disposed && !_stopping && State.CanStart;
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
        _idle = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ticket = new(++_epoch, _source.Token);
        State = new(OperationPhase.Starting, kind, artifactId, top, RunId: ticket.Epoch);
        return true;
    }

    private bool Owns(OperationTicket ticket) => !_disposed && _source is not null &&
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

    public Task StopAsync()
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
        _source!.Dispose();
        _source = null;
        _idle?.TrySetResult();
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

internal sealed class PhysicalOperationLane : OperationLane<PhysicalOperationKind> { }
