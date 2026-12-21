using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Candidate-only identity and structural data for a bounded RAM exploration.</summary>
public sealed record StudioRamVariantRowV1(
    string Selection,
    string ArchitectureCheckpointSha256,
    string HwirCheckpointSha256,
    string ConstraintsSha256,
    ImmutableArray<StudioRamVariantMetricV1> StructuralMetrics,
    string? TargetEvidenceId)
{
    public string? HwirSha256 { get; init; }
    public string? ScheduleSha256 { get; init; }
    public string? RtlSha256 { get; init; }
}

public sealed record StudioRamVariantMetricV1(string Name, string Unit, long Value);

public sealed record StudioRamVariantComparisonV1(
    string Schema,
    string Status,
    string RequestSha256,
    string SnapshotSha256,
    string BirSha256,
    ImmutableArray<StudioRamVariantRowV1> Rows,
    string TargetMeasurements);

public static class StudioRamVariantComparisonReaderV1
{
    public const string Schema = "circuitweave.ram-variant-comparison/v1";
    public static StudioRamVariantComparisonV1 ProjectPinnedPrefix(
        StudioRamStructuralReportV3 report, StudioRamIntent approvedIntent,
        IReadOnlyList<StudioRamPhysicalPins> verifiedPrefix, StudioRamStructuralCapabilitiesV3 capabilities)
    {
        ArgumentNullException.ThrowIfNull(verifiedPrefix);
        ArgumentNullException.ThrowIfNull(capabilities);
        string constraints = GetConstraintsPin(report, approvedIntent, capabilities.MaximumSelections);
        if (verifiedPrefix.Count > report.Variants.Length)
            throw new InvalidDataException("RAM prefix exceeds the approved inventory.");

        ImmutableArray<StudioRamVariantRowV1>.Builder rows = ImmutableArray.CreateBuilder<StudioRamVariantRowV1>(verifiedPrefix.Count);
        for (int i = 0; i < verifiedPrefix.Count; i++)
        {
            rows.Add(ProjectPinnedRow(report, i, verifiedPrefix[i], constraints));
        }
        StudioRamVariantComparisonV1 comparison = new StudioRamVariantComparisonV1(Schema,
            verifiedPrefix.Count == report.Variants.Length ? "CandidateOnly" : "Partial",
            report.RequestSha256, report.SnapshotSha256, report.BirSha256, rows.MoveToImmutable(), "EvidenceUnavailable");
        return Read(comparison, report.RequestSha256, report.SnapshotSha256, report.BirSha256, constraints, capabilities);
    }

    public static StudioRamVariantComparisonV1 ProjectPinnedSelection(
        StudioRamStructuralReportV3 report, StudioRamIntent approvedIntent, StudioRamPhysicalPins expected,
        StudioRamStructuralCapabilitiesV3 capabilities)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(capabilities);
        return ProjectPinnedSelection(report, approvedIntent, expected, capabilities.MaximumSelections);
    }

    private static StudioRamVariantComparisonV1 ProjectPinnedSelection(
        StudioRamStructuralReportV3 report, StudioRamIntent approvedIntent, StudioRamPhysicalPins expected,
        int maximumSelections)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(approvedIntent);
        ArgumentNullException.ThrowIfNull(expected);
        if (maximumSelections <= 0) throw new ArgumentOutOfRangeException(nameof(maximumSelections));
        string constraints = GetConstraintsPin(report, approvedIntent, maximumSelections);
        int ordinal = -1;
        for (int i = 0; i < report.Variants.Length; i++)
        {
            if (report.Variants[i]?.Selection != expected.Selection) continue;
            if (ordinal >= 0) throw new InvalidDataException("Ambiguous RAM selection.");
            ordinal = i;
        }
        if (ordinal < 0) throw new InvalidDataException("RAM selection is absent.");
        StudioRamVariantComparisonV1 comparison = new StudioRamVariantComparisonV1(Schema, "CandidateOnly", report.RequestSha256,
            report.SnapshotSha256, report.BirSha256, [ProjectPinnedRow(report, ordinal, expected, constraints)],
            "EvidenceUnavailable");
        return Read(comparison, report.RequestSha256, report.SnapshotSha256, report.BirSha256,
            constraints, maximumSelections);
    }

    internal static StudioRamVariantRowV1 ReprojectPinnedSelection(ReadOnlyMemory<byte> bytes, string format,
        StudioRamIntent approvedIntent, StudioRamPhysicalPins physical, string request, string snapshot,
        out StudioRamStructuralIdentityRow? structuralIdentity, out StudioRamPortMapping? portMapping)
    {
        structuralIdentity = null;
        portMapping = null;
        ArgumentNullException.ThrowIfNull(approvedIntent);
        ArgumentNullException.ThrowIfNull(physical);
        if (format is null) throw new ArgumentNullException(nameof(format));
        if (request is null) throw new ArgumentNullException(nameof(request));
        if (snapshot is null) throw new ArgumentNullException(nameof(snapshot));

        StudioRamStructuralReportV3 report;
        switch (format)
        {
            case "ram-structural-v3":
                report = StudioRamStructuralReportV3.Read(bytes, request, physical.BirCheckpointSha256,
                    approvedIntent, 0);
                break;
            case StudioRamPortLineage.Format:
            {
                    StudioRamPortLineage lineage = StudioRamPortLineage.Read(bytes, request, snapshot, physical.BirCheckpointSha256,
                    approvedIntent, 0);
                report = lineage.Report;
                portMapping = lineage.Mappings.SingleOrDefault(mapping => mapping.SelectionId == physical.Selection)
                    ?? throw new InvalidDataException("Selected RAM port mapping is absent.");
                break;
            }
            case StudioRamStructuralV5.Format:
            {
                    StudioRamStructuralV5 identityReport = StudioRamStructuralV5.Read(bytes, request, snapshot,
                    physical.BirCheckpointSha256, approvedIntent, 0);
                report = identityReport.Lineage.Report;
                portMapping = identityReport.Lineage.Mappings.SingleOrDefault(mapping =>
                    mapping.SelectionId == physical.Selection)
                    ?? throw new InvalidDataException("Selected RAM port mapping is absent.");
                structuralIdentity = identityReport.Rows.SingleOrDefault(row => row.Selection == physical.Selection)
                    ?? throw new InvalidDataException("Selected RAM structural identity is absent.");
                break;
            }
            case StudioRamFoldedSearchV1.Format:
            case StudioRamFoldedSearchV1.FormatV2:
            {
                    StudioRamFoldedSearchV1 folded = StudioRamFoldedSearchV1.Read(bytes, request, snapshot,
                    physical.BirCheckpointSha256, approvedIntent, 0, format == StudioRamFoldedSearchV1.FormatV2);
                if (folded.IsPartial) throw new InvalidDataException("A partial folded search cannot identify a retained selection.");
                report = folded.Baseline.Lineage.Report;
                structuralIdentity = folded.Baseline.Rows.SingleOrDefault(row => row.Selection == physical.Selection)
                    ?? throw new InvalidDataException("Selected RAM structural identity is absent.");
                portMapping = folded.Baseline.Lineage.Mappings.SingleOrDefault(mapping => mapping.SelectionId == physical.Selection)
                    ?? throw new InvalidDataException("Selected RAM port mapping is absent.");
                break;
            }
            default:
                throw new InvalidDataException("Unsupported RAM structural report format.");
        }

        MatchHash(report.RequestSha256, request, "request");
        MatchHash(report.SnapshotSha256, snapshot, "snapshot");
        MatchHash(report.BirCheckpointSha256, physical.BirCheckpointSha256, "BIR checkpoint");
        MatchHash(report.BirSha256, physical.BirSha256, "BIR");
        StudioRamVariantComparisonV1 comparison = ProjectPinnedSelection(report, approvedIntent, physical, 259);
        return ReadPinnedSelection(comparison, request, snapshot, physical.BirSha256,
            approvedIntent.IntentSha256());
    }

    private static string GetConstraintsPin(StudioRamStructuralReportV3 report, StudioRamIntent approvedIntent,
        int maximumSelections)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(approvedIntent);
        string constraints = approvedIntent.IntentSha256();
        if (report.Schema != "circuitweave.ram-structural-exploration/v3" ||
            report.ExecutionModel != "TransactionFsm" || report.TimingUnit != "enabledEdges" ||
            report.Budget != approvedIntent.Budget ||
            report.MaximumEnabledEdges != approvedIntent.MaximumEnabledEdges ||
            report.MaximumInitiationInterval != approvedIntent.MaximumInitiationInterval ||
            report.RequestedSelections.IsDefault || !report.RequestedSelections.SequenceEqual(approvedIntent.Policies) ||
            report.Variants.IsDefault || report.StructuralRows.IsDefault || report.Objectives.IsDefault ||
            report.Variants.Length != report.StructuralRows.Length || report.Variants.Length > maximumSelections)
            throw new InvalidDataException("RAM comparison differs from the approved parent intent.");
        return constraints;
    }

    private static StudioRamVariantRowV1 ProjectPinnedRow(StudioRamStructuralReportV3 report, int ordinal,
        StudioRamPhysicalPins expected, string constraints)
    {
        StudioRamStructuralReport.Variant? variant = report.Variants[ordinal];
        StudioRamStructuralReport.Row? row = report.StructuralRows[ordinal];
        if (expected is null || variant is null || row is null || variant.Selection != expected.Selection ||
            row.Selection != expected.Selection || row.Metrics != variant.Metrics)
            throw new InvalidDataException("RAM comparison pins differ from the ordered producer inventory.");
        MatchHash(variant.BirSha256, report.BirSha256, "BIR");
        MatchHash(variant.BirCheckpointSha256, report.BirCheckpointSha256, "BIR checkpoint");
        MatchHash(variant.BirSha256, expected.BirSha256, "selected BIR");
        MatchHash(variant.BirCheckpointSha256, expected.BirCheckpointSha256, "selected BIR checkpoint");
        MatchHash(variant.ArchitectureCheckpointSha256, expected.ArchitectureCheckpointSha256, "selected architecture");
        MatchHash(variant.HwirCheckpointSha256, expected.HwirCheckpointSha256, "selected HWIR checkpoint");
        MatchHash(variant.HwirSha256, expected.HwirSha256, "selected HWIR");
        ImmutableArray<StudioRamVariantMetricV1> metrics = ProjectMetrics(row, report.Objectives);
        return new(variant.Selection, variant.ArchitectureCheckpointSha256,
            variant.HwirCheckpointSha256, constraints, metrics, null) { HwirSha256 = variant.HwirSha256,
                RtlSha256 = variant.RtlSha256 };
    }

    internal static ImmutableArray<StudioRamVariantMetricV1> ProjectMetrics(
        StudioRamStructuralReport.Row row, IEnumerable<StudioRamStructuralReport.Metric> objectives) =>
        objectives.Select(objective => new StudioRamVariantMetricV1(objective.Name,
            objective.Unit, objective.Name switch
            {
                "hwirNodes" => row.HwirNodes,
                "operations" => row.Metrics.Operations,
                "registers" => row.Metrics.Registers,
                "muxes" => row.Muxes,
                "maximumEnabledEdges" => row.Timing.MaximumEnabledEdges,
                "declaredInitiationIntervalCeilingEnabledEdges" => row.DeclaredInitiationIntervalCeilingEnabledEdges,
                _ => throw new InvalidDataException("Unknown RAM structural objective.")
            })).ToImmutableArray();
    public static StudioRamVariantComparisonV1 Read(StudioRamVariantComparisonV1 value,
        string requestSha256, string snapshotSha256, string birSha256, string constraintsSha256,
        StudioRamStructuralCapabilitiesV3 capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);
        return Read(value, requestSha256, snapshotSha256, birSha256, constraintsSha256, capabilities.MaximumSelections);
    }

    public static StudioRamVariantRowV1 ReadPinnedSelection(StudioRamVariantComparisonV1 value,
        string requestSha256, string snapshotSha256, string birSha256, string constraintsSha256)
    {
        StudioRamVariantComparisonV1 comparison = Read(value, requestSha256, snapshotSha256, birSha256, constraintsSha256, 1);
        return comparison.Status == "CandidateOnly" && comparison.Rows is [var row]
            ? row : throw new InvalidDataException("Saved RAM comparison must identify exactly one candidate.");
    }

    internal static StudioRamVariantComparisonV1 Read(StudioRamVariantComparisonV1 value,
        string requestSha256, string snapshotSha256, string birSha256, string constraintsSha256, int maximumSelections)
    {
        ArgumentNullException.ThrowIfNull(value);
        MatchHash(value.RequestSha256, requestSha256, "request");
        MatchHash(value.SnapshotSha256, snapshotSha256, "snapshot");
        MatchHash(value.BirSha256, birSha256, "BIR");
        RequireHash(constraintsSha256, "constraints");
        if (value.Schema != Schema || value.Status is not ("CandidateOnly" or "Partial") ||
            value.Rows.IsDefault || value.Rows.Length > maximumSelections ||
            value.TargetMeasurements != "EvidenceUnavailable")
            throw new InvalidDataException("Invalid RAM variant comparison envelope.");

        HashSet<string> selections = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioRamVariantRowV1 row in value.Rows)
        {
            if (row is null || row.Selection is not { Length: > 0 and <= 256 } ||
                row.Selection.Any(char.IsWhiteSpace) || !selections.Add(row.Selection) ||
                row.TargetEvidenceId is not null || row.StructuralMetrics.IsDefaultOrEmpty ||
                row.StructuralMetrics.Length > 128 ||
                row.StructuralMetrics.Any(metric => metric is null || metric.Value < 0 ||
                    string.IsNullOrWhiteSpace(metric.Name) || string.IsNullOrWhiteSpace(metric.Unit) ||
                    metric.Name.Length > 256 || metric.Unit.Length > 256) ||
                row.StructuralMetrics.Select(metric => metric.Name).Distinct(StringComparer.Ordinal).Count() != row.StructuralMetrics.Length ||
                row.ArchitectureCheckpointSha256 == row.HwirCheckpointSha256)
                throw new InvalidDataException("Invalid or duplicate RAM variant row.");
            RequireHash(row.ArchitectureCheckpointSha256, "architecture checkpoint");
            RequireHash(row.HwirCheckpointSha256, "HWIR checkpoint");
            if (row.HwirSha256 is not null) RequireHash(row.HwirSha256, "HWIR");
            if (row.ScheduleSha256 is not null) RequireHash(row.ScheduleSha256, "schedule");
            if (row.RtlSha256 is not null) RequireHash(row.RtlSha256, "RTL");
            MatchHash(row.ConstraintsSha256, constraintsSha256, "constraints");
        }
        return value;
    }

    private static void MatchHash(string? actual, string expected, string name)
    {
        RequireHash(actual, name);
        if (!string.Equals(actual, expected, StringComparison.Ordinal))
            throw new InvalidDataException($"RAM variant {name} identity mismatch.");
    }

    private static void RequireHash(string? value, string name)
    {
        if (value is not { Length: 64 } || !value.All(char.IsAsciiHexDigitLower))
            throw new InvalidDataException($"Invalid RAM variant {name} digest.");
    }
}
