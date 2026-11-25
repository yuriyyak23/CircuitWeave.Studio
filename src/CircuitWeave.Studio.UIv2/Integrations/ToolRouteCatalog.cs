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
        new("verible", "Verible", "RTL", "Pinned explicit lint/format on admitted RTL"),
        new("slang", "Slang", "RTL", "Source execution blocked pending isolation evidence"),
        new("yosys", "Yosys", "RTL", "Source execution blocked pending isolation evidence"),
        new("iverilog", "Icarus / vvp", "Simulation", "Explicit pinned compile-only action; vvp not launched"),
        new("verilator", "Verilator", "Simulation", "Pinned version probe only; compile/simulation blocked"),
        new("gtkwave", "GTKWave", "Simulation", "Existing one-use viewer handoff"),
        new("surfer", "Surfer", "Simulation", "External viewer integration pending"),
        new("formal", "SBY / EQY / MCY", "Verification", "Report-only; no proof promotion"),
        new("openroad", "OpenROAD", "Physical", "Published report only"),
        new("opensta", "OpenSTA", "Physical", "Published report only"),
        new("nextpnr-ice40", "nextpnr-ice40", "Physical", "Pinned experimental boardless HX8K route after matching Yosys HX netlist; output unqualified"),
        new("magic", "Magic", "Physical", "Published report only"),
        new("netgen", "Netgen", "Physical", "Published report only"),
        new("klayout", "KLayout", "Physical", "Read-only artifact viewer; secure handoff pending")
    ];
}

