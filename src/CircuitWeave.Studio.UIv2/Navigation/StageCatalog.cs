namespace CircuitWeave.Studio.UIv2.Navigation;

public sealed record StageDefinition(
    StageId Id,
    WorkbenchView View,
    string Title,
    string Subtitle,
    string[] Tools);

/// <summary>Visual roadmap only: a tool name does not imply an installed/approved capability.</summary>
public static class StageCatalog
{
    public static IReadOnlyList<StageDefinition> All { get; } =
    [
        new(StageId.Sources, WorkbenchView.Sources, "C# Sources",
            "Roslyn · source identity", ["Roslyn", "HardwareBridge"]),
        new(StageId.Bindings, WorkbenchView.Bindings, "Bindings & IP",
            "Contracts · authorization", ["CircuitWeave Bindings", "IP / CSR"]),
        new(StageId.Hwir, WorkbenchView.Hwir, "HWIR",
            "Modules · graph · provenance", ["CircuitWeave HWIR", "Graphviz"]),
        new(StageId.Optimization, WorkbenchView.Optimization, "Optimization",
            "Deterministic pass observations", ["CircuitWeave Passes", "CIRCT / MLIR"]),
        new(StageId.Rtl, WorkbenchView.Rtl, "SystemVerilog",
            "RTL · netlist · diagnostics", ["CIRCT / firtool", "Verible", "Slang", "Yosys"]),
        new(StageId.Simulation, WorkbenchView.Simulation, "Simulation",
            "VCD · retire · probes", ["Icarus", "Verilator", "GTKWave / Surfer"]),
        new(StageId.Verification, WorkbenchView.Verification, "Verification",
            "Evidence · equivalence · formal", ["Golden", "SBY / EQY / MCY"]),
        new(StageId.Physical, WorkbenchView.Physical, "Physical Design",
            "Timing · PPA · placement reports", ["OpenROAD", "OpenSTA"])
    ];

    public static StageDefinition For(WorkbenchView view) =>
        All.First(x => x.View == view);

    public static bool IsStage(WorkbenchView view) => All.Any(x => x.View == view);

    public static string Label(WorkbenchView view) => view switch
    {
        WorkbenchView.Overview => "Project Overview",
        WorkbenchView.Tools => "Tool Center",
        WorkbenchView.Diagnostics => "Diagnostics",
        WorkbenchView.ImportTemplate => "Import C# Template · local authoring",
        WorkbenchView.Comparison => "Compare Publications",
        WorkbenchView.Settings => "Settings",
        _ => For(view).Title
    };
}

