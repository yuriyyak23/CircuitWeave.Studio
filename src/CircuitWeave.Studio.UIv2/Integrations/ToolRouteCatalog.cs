namespace CircuitWeave.Studio.UIv2.Integrations;

/// <summary>Informational catalog only. It is not a registry of executable capabilities.</summary>
public sealed record ToolRouteDefinition(string Id, string Name, string Stages, string Policy);

public static class ToolRouteCatalog
{
    public static IReadOnlyList<ToolRouteDefinition> All { get; } =
    [
        new("roslyn", "Roslyn", "C# Sources", "Producer-owned"),
        new("hardwarebridge", "HardwareBridge", "C# Sources", "Source facts only"),
        new("graphviz", "Graphviz", "HWIR", "Pinned profile + explicit approval in existing Studio"),
        new("circt", "CIRCT / firtool", "HWIR / RTL", "Producer-owned; version probe does not prove behavior"),
        new("verible", "Verible", "RTL", "Native capability must be separately approved"),
        new("slang", "Slang", "RTL", "Source execution blocked pending isolation evidence"),
        new("yosys", "Yosys", "RTL", "Source execution blocked pending isolation evidence"),
        new("iverilog", "Icarus / vvp", "Simulation", "No automatic compile/simulation"),
        new("verilator", "Verilator", "Simulation", "No automatic execution"),
        new("gtkwave", "GTKWave", "Simulation", "Existing one-use viewer handoff"),
        new("surfer", "Surfer", "Simulation", "External viewer integration pending"),
        new("formal", "SBY / EQY / MCY", "Verification", "Report-only; no proof promotion"),
        new("openroad", "OpenROAD", "Physical", "Published report only"),
        new("opensta", "OpenSTA", "Physical", "Published report only")
    ];
}

