// SPDX-License-Identifier: GPL-3.0-only
namespace CircuitWeave.Studio.Presentation.External.Physical;

/// <summary>Discoverable, inactive descriptors. Registration belongs to the WinUI host.</summary>
public sealed class PhysicalReportPanelDescriptors : IExternalToolPanelDescriptors
{
    private static readonly IReadOnlyList<ExternalToolPanelDescriptor> Panels =
        Array.AsReadOnly(new[]
        {
            new ExternalToolPanelDescriptor("ext13.physical.opensta", "physical.timing",
                "OpenSTA timing (read only)", "physical-timing", "opensta/wns-tns-text/v1"),
            new ExternalToolPanelDescriptor("ext13.physical.openroad", "physical.placement",
                "OpenROAD placement (read only)", "physical-placement", "openroad/placement-text/v1"),
            new ExternalToolPanelDescriptor("ext13.physical.nextpnr", "physical.fpga",
                "nextpnr FPGA (read only)", "physical-fpga", "nextpnr/fpga-text/v1")
        });

    public IReadOnlyList<ExternalToolPanelDescriptor> DescribePanels() => Panels;
}
