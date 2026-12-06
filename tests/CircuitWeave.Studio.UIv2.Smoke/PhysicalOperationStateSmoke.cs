using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.UIv2.Services;
using CircuitWeave.Studio.UIv2.State;

internal static class PhysicalOperationStateSmoke
{
    public static async Task<int> RunAsync()
    {
        int checks = 0;
        void Check(bool condition, string name)
        {
            checks++;
            if (!condition) throw new InvalidOperationException("Physical lifecycle smoke: " + name);
        }
        using var lane = new PhysicalOperationLane();
        using var foreign = new PhysicalOperationLane();
        Check(lane.State.Phase == OperationPhase.Idle && lane.State.CanStart && !lane.State.CanCancel, "initial idle");
        Check(!lane.TryBegin((PhysicalOperationKind)99, "a", "top", out _), "unknown kind refused");
        Check(lane.TryBegin(PhysicalOperationKind.Yosys, "a", "top", out var first), "start");
        Check(lane.State.Phase == OperationPhase.Starting && !lane.State.CanStart && lane.State.CanCancel &&
            lane.State.ArtifactId == "a" && lane.State.Top == "top" && lane.State.RunId == first.Epoch, "captured starting context");
        Check(foreign.TryBegin(PhysicalOperationKind.Yosys, "a", "top", out var other) &&
            first.Epoch == other.Epoch && !lane.TryMarkRunning(other), "foreign exact token refused");
        Check(!lane.TryComplete(first, ToolRunStatus.CompletedUnqualified), "cannot complete before finalization");
        Check(lane.TryMarkRunning(first) && lane.State.IsRunning(PhysicalOperationKind.Yosys), "running");
        Check(!lane.TryMarkRunning(first) && !lane.TryBegin(PhysicalOperationKind.OpenSta, "b", "top", out _), "duplicate and cross-kind start refused");
        Check(!lane.RequestCancel(OperationCancelReason.User, PhysicalOperationKind.OpenSta), "wrong kind cancel refused");
        Check(lane.RequestCancel(OperationCancelReason.User, PhysicalOperationKind.Yosys) && first.Token.IsCancellationRequested &&
            lane.State.Phase == OperationPhase.Cancelling && !lane.State.CanStart && !lane.State.CanCancel, "cancel retains ownership");
        Check(!lane.RequestCancel(OperationCancelReason.User) && !lane.TryBegin(PhysicalOperationKind.Power, "b", "top", out _),
            "idempotent cancel and no overlap while provider pending");
        Check(lane.RequestCancel(OperationCancelReason.ContextChanged) && lane.State.CancelReason == OperationCancelReason.ContextChanged,
            "context invalidation supersedes user cancellation reason");
        Check(!lane.TryBeginCleanup(other) && lane.TryBeginCleanup(first) && lane.State.Phase == OperationPhase.CleaningUp,
            "only exact owner enters finalization even after cancellation");
        Check(!lane.TryBegin(PhysicalOperationKind.Nextpnr, "b", "top", out _) && !lane.TryBeginCleanup(first), "finalization remains exclusive");
        Check(lane.TryComplete(first, ToolRunStatus.CompletedUnqualified) && lane.State.Outcome == ToolRunStatus.Cancelled &&
            lane.State.Phase == OperationPhase.Terminal && lane.State.CanStart, "cancelled run cannot publish success");
        Check(lane.TryBegin(PhysicalOperationKind.OpenSta, "b", "second", out var second) &&
            second.Epoch != first.Epoch && lane.State.RunId != first.Epoch, "explicit restart after terminal");
        Check(!lane.TryBeginCleanup(first) && !lane.TryComplete(first, ToolRunStatus.CleanupUnconfirmed), "stale completion cannot mutate replacement");
        Check(lane.TryMarkRunning(second) && lane.TryBeginCleanup(second) &&
            lane.TryComplete(second, ToolRunStatus.CompletedUnqualified) && lane.State.Outcome == ToolRunStatus.CompletedUnqualified,
            "normal terminal is scoped unqualified completion");
        Check(lane.TryBegin(PhysicalOperationKind.Nextpnr, "c", "third", out var third) &&
            lane.TryMarkRunning(third) && lane.TryBeginCleanup(third) &&
            lane.TryComplete(third, ToolRunStatus.TimedOut) && lane.State.Outcome == ToolRunStatus.TimedOut,
            "typed timeout preserved");
        Check(lane.TryBegin(PhysicalOperationKind.OpenRoad, "d", "fourth", out var fourth) &&
            lane.TryMarkRunning(fourth) && lane.TryBeginCleanup(fourth) &&
            lane.TryComplete(fourth, ToolRunStatus.Blocked) && lane.State.Outcome == ToolRunStatus.Blocked,
            "typed refusal preserved");
        Check(lane.TryBegin(PhysicalOperationKind.Power, "e", "fifth", out var fifth) &&
            lane.TryMarkRunning(fifth) && lane.RequestCancel(OperationCancelReason.User) &&
            lane.TryBeginCleanup(fifth) && lane.TryComplete(fifth, ToolRunStatus.CleanupUnconfirmed),
            "cleanup refusal survives cancellation");
        Check(lane.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !lane.State.IsActive && !lane.State.CanStart &&
            !lane.RequestCancel(OperationCancelReason.User), "quarantine terminal visible and cannot be cancelled away");
        foreach (PhysicalOperationKind kind in Enum.GetValues<PhysicalOperationKind>())
            Check(!lane.TryBegin(kind, "f", "blocked", out _), "quarantine blocks " + kind);
        foreign.Dispose();
        Check(other.Token.IsCancellationRequested && !foreign.TryBeginCleanup(other) &&
            !foreign.TryComplete(other, ToolRunStatus.Cancelled) && !foreign.TryBegin(PhysicalOperationKind.Yosys, "a", "top", out _),
            "shutdown cancels and rejects callback/restart");
        using var delayedLane = new PhysicalOperationLane();
        Check(delayedLane.TryBegin(PhysicalOperationKind.OpenRoad, "delayed", "top", out var pending) &&
            delayedLane.TryMarkRunning(pending), "async fixture starts");
        var providerReturn = new TaskCompletionSource<ToolRunStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<ToolRunStatus> providerTask = providerReturn.Task;
        Check(delayedLane.RequestCancel(OperationCancelReason.User) && !providerTask.IsCompleted &&
            !delayedLane.TryBegin(PhysicalOperationKind.OpenSta, "next", "top", out _),
            "provider task still pending after cancel; lane remains owned");
        providerReturn.SetResult(ToolRunStatus.CleanupUnconfirmed);
        ToolRunStatus returned = await providerTask;
        Check(delayedLane.TryBeginCleanup(pending) && delayedLane.TryComplete(pending, returned) &&
            delayedLane.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !delayedLane.State.CanStart,
            "non-cooperative provider return with cleanup refusal quarantines lane");
        using var stopping = new PhysicalOperationLane();
        Check(stopping.TryBegin(PhysicalOperationKind.Yosys, "close", "top", out var closing) &&
            stopping.TryMarkRunning(closing), "physical shutdown fixture");
        Task physicalDrain = stopping.StopAsync();
        Check(!physicalDrain.IsCompleted && !stopping.CanStart && closing.Token.IsCancellationRequested,
            "physical shutdown waits for active task");
        Check(stopping.TryBeginCleanup(closing) && stopping.TryComplete(closing, ToolRunStatus.Cancelled) &&
            physicalDrain.IsCompleted && !stopping.TryBegin(PhysicalOperationKind.OpenSta, "next", "top", out _),
            "physical shutdown terminal releases drain but not new starts");
        using var throwingCallbacks = new PhysicalOperationLane();
        Check(throwingCallbacks.TryBegin(PhysicalOperationKind.Yosys, "throwing", "top", out var throwingTicket) &&
            throwingCallbacks.TryMarkRunning(throwingTicket), "throwing callback lane starts");
        bool laterCallbackRan = false;
        bool reentrantFinalizationBlocked = false;
        using var throwRegistration = throwingTicket.Token.Register(() =>
        {
            if (!throwingCallbacks.RequestCancel(OperationCancelReason.Shutdown))
                throw new InvalidOperationException("TEST-ONLY reentrant escalation refused");
            reentrantFinalizationBlocked = !throwingCallbacks.TryBeginCleanup(throwingTicket);
            throw new InvalidOperationException("TEST-ONLY cancellation callback failure");
        });
        using var laterRegistration = throwingTicket.Token.Register(() => laterCallbackRan = true);
        Check(throwingCallbacks.RequestCancel(OperationCancelReason.User) && laterCallbackRan &&
            throwingCallbacks.State.CancelReason == OperationCancelReason.Shutdown &&
            throwingCallbacks.CancellationCallbackFailure is { RunId: var runId,
                Scope: "Yosys:throwing:top", Error: AggregateException } && runId == throwingTicket.Epoch &&
            reentrantFinalizationBlocked && throwingCallbacks.State.Phase == OperationPhase.Cancelling &&
            !throwingCallbacks.CanStart && throwingCallbacks.CancellationCallbacksComplete.IsCompleted,
            "throwing reentrant callback records lane/run scope, escalates reason and retains ownership");
        Check(throwingCallbacks.TryBeginCleanup(throwingTicket) &&
            throwingCallbacks.TryComplete(throwingTicket, ToolRunStatus.CompletedUnqualified) &&
            throwingCallbacks.State.Outcome == ToolRunStatus.CleanupUnconfirmed && !throwingCallbacks.CanStart,
            "callback failure terminally quarantines lane after provider return");
        return checks;
    }
}
