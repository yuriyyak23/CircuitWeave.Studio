using CircuitWeave.Studio.UIv2.Services;

namespace CircuitWeave.Studio.UIv2.State;

// Dispatcher-confined admission. Providers and their drain still belong to
// the corresponding operation lanes, not to these completion tickets.
internal sealed class WorkspaceOperationGates
{
    internal ProjectLoadGate Load { get; } = new();
    // A producer owns its place in the load order before the first approval.
    // A late publication must never create a fresh ticket over a newer open.
    internal OperationTicket? BeginAdmission(OperationTicket? producer = null)
    {
        try
        {
            OperationTicket ticket = producer ?? Load.Begin();
            return Load.IsCurrent(ticket) ? ticket : null;
        }
        catch (ObjectDisposedException) { return null; }
    }

    internal ProjectLoadGate BindingChoice { get; } = new();
    internal ProjectLoadGate Comparison { get; } = new();
    internal ProjectLoadGate Template { get; } = new();
    internal ProjectLoadGate ToolSettings { get; } = new();
    internal ProjectLoadGate SetupInspection { get; } = new();
    internal ProjectLoadGate SetupReadiness { get; } = new();
    internal ProjectLoadGate SetupPath { get; } = new();

    private (string Scope, ProjectLoadGate Gate)[] Owners =>
    [
        ("load", Load), ("binding choice", BindingChoice), ("comparison", Comparison),
        ("template", Template), ("tool settings", ToolSettings),
        ("setup inspection", SetupInspection), ("qualification readiness", SetupReadiness), ("setup path", SetupPath)
    ];

    internal IEnumerable<(string Scope, Func<Task> Stop)> ShutdownSteps() =>
        Owners.Select(owner => (owner.Scope, ShutdownDrain.Synchronous(owner.Gate.StopForShutdown)));

    internal void Retire(Action<Action> cleanup)
    {
        foreach ((string Scope, ProjectLoadGate Gate) owner in Owners) cleanup(owner.Gate.StopForShutdown);
    }
}
