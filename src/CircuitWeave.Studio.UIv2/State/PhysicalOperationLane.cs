using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2.State;

internal enum PhysicalOperationKind { Yosys, Nextpnr, OpenRoad, Power, OpenSta }
internal enum PhysicalOperationPhase { Idle, Starting, Running, Cancelling, CleaningUp, Terminal }
internal enum PhysicalCancelReason { None, User, ContextChanged, Shutdown }

/// <summary>UI operation state; no process telemetry or qualification claim.</summary>
internal sealed record PhysicalOperationState(
    PhysicalOperationPhase Phase = PhysicalOperationPhase.Idle,
    PhysicalOperationKind? Kind = null, string? ArtifactId = null, string? Top = null,
    PhysicalCancelReason CancelReason = PhysicalCancelReason.None, ToolRunStatus? Outcome = null,
    int RunId = 0)
{
    public bool IsActive => Phase is PhysicalOperationPhase.Starting or PhysicalOperationPhase.Running
        or PhysicalOperationPhase.Cancelling or PhysicalOperationPhase.CleaningUp;
    public bool CanStart => !IsActive && Outcome != ToolRunStatus.CleanupUnconfirmed;
    public bool CanCancel => IsActive && CancelReason == PhysicalCancelReason.None;
    public bool IsRunning(PhysicalOperationKind kind) => IsActive && Kind == kind;
}

/// <summary>One UI-thread lane for the mutually exclusive physical experiments.
/// Cancellation retains ownership until the provider returns and UI finalizes.
/// CleanupUnconfirmed quarantines this lane for the lifetime of the owner.
/// No automatic rerun, provider launch, process registry or recovery authority.
/// </summary>
internal sealed class PhysicalOperationLane : IDisposable
{
    private CancellationTokenSource? _source;
    private int _epoch;
    private bool _disposed;
    public PhysicalOperationState State { get; private set; } = new();

    public bool TryBegin(PhysicalOperationKind kind, string artifactId, string top, out OperationTicket ticket)
    {
        ticket = default;
        if (_disposed || !State.CanStart || !Enum.IsDefined(kind)) return false;
        _source = new();
        ticket = new(++_epoch, _source.Token);
        State = new(PhysicalOperationPhase.Starting, kind, artifactId, top, RunId: ticket.Epoch);
        return true;
    }

    private bool Owns(OperationTicket ticket) => !_disposed && _source is not null &&
        ticket.Epoch == _epoch && ticket.Token == _source.Token && State.IsActive;

    public bool TryMarkRunning(OperationTicket ticket)
    {
        if (!Owns(ticket) || State.Phase != PhysicalOperationPhase.Starting) return false;
        State = State with { Phase = PhysicalOperationPhase.Running };
        return true;
    }

    public bool RequestCancel(PhysicalCancelReason reason, PhysicalOperationKind? kind = null)
    {
        if (_disposed || !State.IsActive || reason == PhysicalCancelReason.None ||
            (kind is not null && State.Kind != kind) || !Enum.IsDefined(reason) || (int)reason <= (int)State.CancelReason) return false;
        State = State with
        {
            CancelReason = reason,
            Phase = State.Phase == PhysicalOperationPhase.CleaningUp
                ? PhysicalOperationPhase.CleaningUp : PhysicalOperationPhase.Cancelling
        };
        _source!.Cancel();
        return true;
    }

    // Called after the provider Task returns, including its awaited finally;
    // this phase is UI finalization, not a claim that OS cleanup succeeded.
    public bool TryBeginCleanup(OperationTicket ticket)
    {
        if (!Owns(ticket) || State.Phase == PhysicalOperationPhase.CleaningUp) return false;
        State = State with { Phase = PhysicalOperationPhase.CleaningUp };
        return true;
    }

    public bool TryComplete(OperationTicket ticket, ToolRunStatus outcome)
    {
        if (!Owns(ticket) || State.Phase != PhysicalOperationPhase.CleaningUp || !Enum.IsDefined(outcome)) return false;
        if (outcome != ToolRunStatus.CleanupUnconfirmed && State.CancelReason != PhysicalCancelReason.None)
            outcome = ToolRunStatus.Cancelled;
        State = State with { Phase = PhysicalOperationPhase.Terminal, Outcome = outcome };
        _source!.Dispose();
        _source = null;
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        try { RequestCancel(PhysicalCancelReason.Shutdown); }
        finally
        {
            _disposed = true;
            _source?.Dispose();
            _source = null;
        }
    }
}
