namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>
/// A physical report is a separate producer-bound input, not a Yosys netlist or
/// an installed OpenROAD/OpenSTA binary. The initial UIv2 has no such adapter.
/// </summary>
public sealed record PhysicalReportState(
    string? ReportId, string? ReportDigest,
    bool HasValidatedUnits, bool HasValidatedCorner)
{
    public static PhysicalReportState NotAvailable { get; } =
        new(null, null, false, false);

    public bool CanDisplayPpa => ReportId is not null && ReportDigest is not null &&
        HasValidatedUnits && HasValidatedCorner;
}

