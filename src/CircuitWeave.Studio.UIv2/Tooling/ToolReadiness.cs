namespace CircuitWeave.Studio.UIv2.Tooling;

/// <summary>Informational only; readiness is not execution authority.</summary>
public enum ToolReadiness { NotInspected, NotInstalled, AvailableUnqualified, Blocked, Stale, NotFound, Configured, Inspected, HostAvailable }

public sealed record ToolReadinessInfo(string Id, ToolReadiness Readiness, string Detail)
{
    public bool AuthorizedToExecute => false;
}

