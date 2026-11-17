namespace CircuitWeave.Studio.WinUI.DesignSystem;

/// <summary>
/// UI-only allowlist of existing explicitly entered tool/configuration views.
/// It never enables or launches a provider and cannot grant execution consent.
/// </summary>
internal static class StudioToolPanelPolicy
{
    internal static bool HasNativeToolBoundary(string? panel) => panel is
        "inventory" or "diagnostics" or "definitions" or "yosys" or "formal" or
        "waveviewer" or "ipbinding" or "csrreceipt" or "python" or "fusesoc" or
        "systemrdl" or "peakrdl";

    internal static string DescribeSurface(string? panel) => panel switch
    {
        "inventory" => "Tool inventory and configuration",
        "diagnostics" => "HDL diagnostic observation",
        "definitions" => "HDL definition observation",
        "yosys" => "Yosys netlist observation",
        "formal" => "Native formal candidate report",
        "waveviewer" => "Waveform viewer handoff",
        "ipbinding" => "Candidate IP binding",
        "csrreceipt" => "CSR candidate receipt",
        "python" => "Python runtime configuration",
        "fusesoc" => "FuseSoC candidate configuration",
        "systemrdl" => "SystemRDL candidate source",
        "peakrdl" => "PeakRDL candidate dump",
        _ => "Read-only tool inspection"
    };
}
