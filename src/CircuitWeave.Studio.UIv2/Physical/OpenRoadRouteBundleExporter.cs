using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>Local export custody only; the existing exporter still verifies exact bytes.</summary>
internal sealed class PhysicalRouteExportGate
{
    internal sealed class Scope(StudioWorkspaceSession session, long revision, OpenRoadWslPhysicalResult result)
    {
        internal StudioWorkspaceSession Session { get; } = session;
        internal long Revision { get; } = revision;
        internal OpenRoadWslPhysicalResult Result { get; } = result;
    }

    private Scope? _scope;
    private object? _owner;
    internal bool Busy => _owner is not null;
    internal Scope? Resolve(StudioWorkspaceSession? session, long revision, bool stale,
        PhysicalRtlExperimentInput? input, string top, OpenRoadWslPhysicalResult? result)
    {
        if (stale || session is null || input is null || result is null ||
            result.Status != ToolRunStatus.CompletedUnqualified ||
            result.RoutingDefText is null || result.RoutingDefSha256 is null ||
            input.ArtifactId != result.ArtifactId || top != result.Top ||
            !string.Equals(input.Sha256, result.SourceSha256, StringComparison.OrdinalIgnoreCase))
            return _scope = null;
        if (_scope is null || !ReferenceEquals(_scope.Session, session) ||
            _scope.Revision != revision || !ReferenceEquals(_scope.Result, result))
            _scope = new Scope(session, revision, result);
        return _scope;
    }

    internal void Invalidate() => _scope = null;
    internal bool IsCurrent(Scope? captured, StudioWorkspaceSession? session, long revision,
        bool stale, OpenRoadWslPhysicalResult? result) =>
        captured is not null && ReferenceEquals(captured, _scope) && !stale &&
        ReferenceEquals(captured.Session, session) && captured.Revision == revision &&
        ReferenceEquals(captured.Result, result);
    internal object? TryBegin(Scope? captured) =>
        captured is not null && ReferenceEquals(captured, _scope) && _owner is null
            ? _owner = new object() : null;
    internal bool Owns(object? owner) => owner is not null && ReferenceEquals(owner, _owner);
    internal bool Finish(object owner)
    {
        if (!Owns(owner)) return false;
        _owner = null;
        return true;
    }
}

internal static class OpenRoadRouteBundleExporter
{
    private const int MaximumDefBytes = 512 * 1024;
    private const int MaximumReportBytes = 1024 * 1024;
    private const int MaximumReportPayloadBytes = 4 * 1024 * 1024;
    private const int MaximumReceiptBytes = 128 * 1024;
    private const long MaximumBundlePayloadBytes = MaximumReportPayloadBytes + MaximumReceiptBytes +
        3L * OpenRoadWslPhysicalRun.MaximumCollateralBytes + OpenRoadWslPhysicalRun.MaximumInputBytes +
        OpenRoadWslPhysicalRun.MaximumOutputArtifactBytes + 2 * OpenRoadWslPhysicalRun.MaximumExecutionRecipeInputBytes +
        OpenRoadExecutionRecipeV1.MaximumBytes;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static void WriteNew(string destinationPath, string projectPath, OpenRoadWslPhysicalResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Status != ToolRunStatus.CompletedUnqualified ||
            string.IsNullOrWhiteSpace(result.ArtifactId) || string.IsNullOrWhiteSpace(result.Top) ||
            result.RoutingDefText is null)
            throw new InvalidDataException("Only a completed OpenROAD result with exact route bytes can be exported.");
        if (!Path.IsPathFullyQualified(destinationPath) || !Path.IsPathFullyQualified(projectPath) ||
            !Path.GetExtension(destinationPath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose an absolute local .zip destination.");

        string fullPath = Path.GetFullPath(destinationPath);
        string projectRoot = Path.GetDirectoryName(Path.GetFullPath(projectPath)) ??
            throw new InvalidDataException("Accepted project directory is unavailable.");
        string relative = Path.GetRelativePath(projectRoot, fullPath);
        if (!Path.IsPathRooted(relative) && relative != ".." &&
            !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException("Choose an export destination outside the accepted publication.");
        if (new Uri(fullPath).IsUnc)
            throw new InvalidDataException("Choose a local export destination.");

        string? parent = Path.GetDirectoryName(fullPath);
        if (parent is null || !Directory.Exists(parent))
            throw new DirectoryNotFoundException("Export destination folder does not exist.");
        for (DirectoryInfo? directory = new(parent); directory is not null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Export destination directories cannot contain links or reparse points.");

        byte[] routeBytes = EncodeBounded(result.RoutingDefText, MaximumDefBytes, "routed DEF");
        RequireSha(result.RoutingDefSha256, SHA256.HashData(routeBytes), "routed DEF");
        RequireIdentity(result.SourceSha256, "source");
        RequireIdentity(result.NetlistSha256, "mapped netlist");
        RequireIdentity(result.YosysSha256, "Yosys executable");
        RequireIdentity(result.YosysRuntimeIdentitySha256, "Yosys runtime");
        RequireIdentity(result.OpenRoadSha256, "OpenROAD executable");
        RequireIdentity(result.OpenRoadRuntimeIdentitySha256, "OpenROAD runtime");
        RequireIdentity(result.LibertySha256, "Liberty");
        RequireIdentity(result.TechnologyLefSha256, "technology LEF");
        RequireIdentity(result.CellLefSha256, "cell LEF");
        RequireIdentity(result.MetricsSha256, "OpenROAD metrics");
        RequireIdentity(result.TimingConstraintsSha256, "SDC");
        RequireIdentity(result.PhysicalRecipeSha256, "OpenROAD script");

        List<BundleEntry> entries = [new("routed.def", routeBytes)];
        if (result.RamTargetObservation is not null && result.RamTargetEvidence is null)
            throw new InvalidDataException("RAM target observation requires candidate-bound run provenance.");
        if (result.RamTargetEvidence is not null &&
            (result.SourceRtlBytes.IsEmpty || result.MappedNetlistBytes.IsEmpty ||
             result.TimingConstraintsBytes.IsEmpty || result.OpenRoadRuntimeLockBytes.IsEmpty ||
             result.YosysRuntimeInventoryBytes.IsEmpty || result.LibertyBytes.IsEmpty ||
             result.TechnologyLefBytes.IsEmpty || result.CellLefBytes.IsEmpty))
            throw new InvalidDataException("RAM target diagnostics require captured source, netlist, constraints, runtime inventories and technology inputs.");
        if (!result.MappedNetlistBytes.IsEmpty || !result.TimingConstraintsBytes.IsEmpty)
        {
            AddCapturedInput(entries, "inputs/mapped.v", result.MappedNetlistBytes, result.NetlistSha256);
            AddCapturedInput(entries, "inputs/experimental.sdc", result.TimingConstraintsBytes, result.TimingConstraintsSha256);
        }
        if (!result.OpenRoadRuntimeLockBytes.IsEmpty || !result.YosysRuntimeInventoryBytes.IsEmpty)
        {
            if (result.RunProvenanceBytes.IsEmpty || result.RunProvenanceSha256 is null)
                throw new InvalidDataException("Captured runtime inventory requires the completed run provenance.");
            AddCapturedInput(entries, "runtime/openroad-lock.json", result.OpenRoadRuntimeLockBytes,
                result.OpenRoadLockSha256, OpenRoadWslRuntimeSnapshot.MaximumManifestBytes);
            AddCapturedInput(entries, "runtime/yosys-files.txt", result.YosysRuntimeInventoryBytes,
                result.YosysRuntimeIdentitySha256);
        }
        ReadOnlyMemory<byte> metricsBytes = AddReport(entries, "reports/yosys-metrics.json", result.MetricsJson, result.MetricsSha256);
        ReadOnlyMemory<byte> statisticsBytes = AddReport(entries, "reports/yosys-statistics.json", result.YosysStatisticsJson, result.YosysStatisticsSha256);
        byte[]? timingBytes = ReadReport("reports/opensta-timing.rpt", result.TimingReport, result.TimingReportSha256);
        if (!result.RunProvenanceBytes.IsEmpty || result.RunProvenanceSha256 is not null ||
            result.RamTargetEvidence is not null)
        {
            if (result.RunProvenanceBytes.IsEmpty || result.RunProvenanceSha256 is null)
                throw new InvalidDataException("Incomplete OpenROAD provenance.");
            if (result.RunProvenanceBytes.Length > OpenRoadRunProvenanceV1.MaximumBytes)
                throw new InvalidDataException("OpenROAD run provenance exceeds its byte limit.");
            byte[] provenanceBytes = result.RunProvenanceBytes.ToArray();
            OpenRoadRunProvenanceV1 provenance = OpenRoadRunProvenanceV1.Read(provenanceBytes, result.RunProvenanceSha256);
            void Match(string? actual, string? expected)
            {
                if (!string.Equals(actual, RequireIdentity(expected, "provenance input"), StringComparison.Ordinal))
                    throw new InvalidDataException("OpenROAD provenance differs from the result.");
            }
            if (provenance.ArtifactId != result.ArtifactId || provenance.Top != result.Top ||
                provenance.GuestDistributionSelector != result.GuestDistribution || provenance.RunStatus != result.Status.ToString())
                throw new InvalidDataException("OpenROAD provenance context differs from the result.");
            Match(provenance.SourceSha256, result.SourceSha256);
            Match(provenance.MappedNetlistSha256, result.NetlistSha256);
            Match(provenance.YosysExecutableSha256, result.YosysSha256);
            Match(provenance.YosysRuntimeIdentitySha256, result.YosysRuntimeIdentitySha256);
            Match(provenance.OpenRoadExecutableSha256, result.OpenRoadSha256);
            Match(provenance.OpenRoadRuntimeIdentitySha256, result.OpenRoadRuntimeIdentitySha256);
            Match(provenance.OpenRoadLockSha256, result.OpenRoadLockSha256);
            Match(provenance.LibertySha256, result.LibertySha256);
            Match(provenance.TechnologyLefSha256, result.TechnologyLefSha256);
            Match(provenance.CellLefSha256, result.CellLefSha256);
            Match(provenance.ExperimentalSdcSha256, result.TimingConstraintsSha256);
            Match(provenance.OpenRoadRecipeSha256, result.PhysicalRecipeSha256);
            Match(provenance.YosysStatisticsSha256, result.YosysStatisticsSha256);
            Match(provenance.OpenRoadMetricsSha256, result.MetricsSha256);
            Match(provenance.TimingReportSha256, result.TimingReportSha256);
            entries.Add(new BundleEntry("reports/openroad-run-provenance.json", provenanceBytes));
            if (result.RamTargetEvidence is { } evidence)
            {
                RamTargetEvidenceV1 rebound = RamTargetEvidenceV1.Bind(evidence.Subject, provenanceBytes, result.RunProvenanceSha256);
                if (rebound != evidence)
                    throw new InvalidDataException("RAM candidate evidence differs from the exported OpenROAD run.");
                entries.Add(new BundleEntry("reports/ram-target-evidence.json", rebound.Encode()));
                if (result.RamTargetObservation is not null)
                {
                    RamTargetObservationV1 exact = OpenRoadWslPhysicalRun.RebindRamTargetObservation(result, rebound,
                        statisticsBytes, metricsBytes, timingBytes ?? Array.Empty<byte>());
                    entries.Add(new BundleEntry("reports/ram-target-observation.json", exact.Encode()));
                }
            }
        }
        if (timingBytes is not null) entries.Add(new BundleEntry("reports/opensta-timing.rpt", timingBytes));
        AddReport(entries, "reports/openroad-routing.rpt", result.RoutingReport, result.RoutingReportSha256);
        AddReport(entries, "reports/openroad-router-drc-metric.txt", result.RoutingDrcMetricSummary,
            result.RoutingDrcMetricSummarySha256);
        AddReport(entries, "reports/openroad-guide-coverage.txt", result.RoutingGuideCoverage,
            result.RoutingGuideCoverageSha256);
        AddReport(entries, "reports/openroad-wirelength.rpt", result.RoutingWireLengthReport,
            result.RoutingWireLengthReportSha256);

        if (entries.Sum(entry => (long)entry.Bytes.Length) > MaximumReportPayloadBytes)
            throw new InvalidDataException("OpenROAD export reports and initial inputs exceed their bounded payload limit.");
        if (!result.ExecutionRecipeBytes.IsEmpty || result.ExecutionRecipeSha256 is not null ||
            !result.YosysScriptBytes.IsEmpty || !result.AbcWrapperBytes.IsEmpty)
        {
            if (result.ExecutionRecipeSha256 is null || result.RunProvenanceBytes.IsEmpty || result.RunProvenanceSha256 is null)
                throw new InvalidDataException("The mapping recipe requires the completed run provenance.");
            if (result.ExecutionRecipeBytes.Length is < 1 or > OpenRoadExecutionRecipeV1.MaximumBytes)
                throw new InvalidDataException("The mapping recipe exceeds its byte limit or is missing.");
            byte[] recipeBytes = result.ExecutionRecipeBytes.ToArray();
            OpenRoadExecutionRecipeV1 recipe = OpenRoadExecutionRecipeV1.Read(recipeBytes, result.ExecutionRecipeSha256);
            if (recipe.RunProvenanceSha256 != result.RunProvenanceSha256)
                throw new InvalidDataException("The mapping recipe belongs to a different OpenROAD run record.");
            AddCapturedInput(entries, "inputs/yosys-script.ys", result.YosysScriptBytes,
                recipe.YosysScriptSha256, OpenRoadWslPhysicalRun.MaximumExecutionRecipeInputBytes);
            AddCapturedInput(entries, "inputs/yosys-abc-wrapper", result.AbcWrapperBytes,
                recipe.AbcWrapperSha256, OpenRoadWslPhysicalRun.MaximumExecutionRecipeInputBytes);
            entries.Add(new("reports/openroad-execution-recipe.json", recipeBytes));
        }
        if (!result.SourceRtlBytes.IsEmpty || !result.OpenRoadRecipeBytes.IsEmpty)
        {
            if (result.RunProvenanceBytes.IsEmpty || result.RunProvenanceSha256 is null)
                throw new InvalidDataException("Captured RTL and Tcl require the completed run provenance.");
            AddCapturedInput(entries, "inputs/candidate.sv", result.SourceRtlBytes,
                result.SourceSha256, OpenRoadWslPhysicalRun.MaximumInputBytes);
            AddCapturedInput(entries, "inputs/place-probe.tcl", result.OpenRoadRecipeBytes,
                result.PhysicalRecipeSha256, OpenRoadWslPhysicalRun.MaximumOutputArtifactBytes);
        }
        if (!result.LibertyBytes.IsEmpty || !result.TechnologyLefBytes.IsEmpty || !result.CellLefBytes.IsEmpty)
        {
            if (result.RunProvenanceBytes.IsEmpty || result.RunProvenanceSha256 is null)
                throw new InvalidDataException("Captured technology files require the completed run provenance.");
            AddCapturedInput(entries, "inputs/sky130.lib", result.LibertyBytes,
                result.LibertySha256, OpenRoadWslPhysicalRun.MaximumCollateralBytes);
            AddCapturedInput(entries, "inputs/technology.lef", result.TechnologyLefBytes,
                result.TechnologyLefSha256, OpenRoadWslPhysicalRun.MaximumCollateralBytes);
            AddCapturedInput(entries, "inputs/cells.lef", result.CellLefBytes,
                result.CellLefSha256, OpenRoadWslPhysicalRun.MaximumCollateralBytes);
        }
        var receipt = new
        {
            schema = "circuitweave.studio.ui-physical-route-bundle/v1",
            status = result.Status.ToString(),
            qualification = "CompletedUnqualified; experiment only; project timing acceptance, independent DRC/LVS signoff, PEX and power signoff are not asserted",
            lineage = "Unmapped",
            producerPublication = (string?)null,
            artifactId = result.ArtifactId,
            top = result.Top,
            sourceSha256 = result.SourceSha256,
            mappedNetlistSha256 = result.NetlistSha256,
            tools = new
            {
                yosysVersion = "Pinned by the active tool profile",
                yosysExecutableSha256 = result.YosysSha256,
                yosysRuntimeIdentitySha256 = result.YosysRuntimeIdentitySha256,
                openRoadVersion = result.OpenRoadVersion,
                openRoadExecutableSha256 = result.OpenRoadSha256,
                openRoadRuntimeIdentitySha256 = result.OpenRoadRuntimeIdentitySha256
            },
            collateral = new
            {
                libertySha256 = result.LibertySha256,
                technologyLefSha256 = result.TechnologyLefSha256,
                cellLefSha256 = result.CellLefSha256,
                sdcSha256 = result.TimingConstraintsSha256
            },
            openRoadScriptSha256 = result.PhysicalRecipeSha256,
            routedDefSha256 = result.RoutingDefSha256,
            routedDefByteLength = routeBytes.Length,
            experimentalMetrics = new
            {
                cellAreaUm2 = result.CellAreaUm2,
                coreAreaUm2 = result.CoreAreaUm2,
                utilizationPercent = result.UtilizationPercent,
                mappedCellCount = result.CellCount,
                placedCellCount = result.PlacedCellCount,
                placementFailures = result.PlacementFailures,
                worstPathSlackNs = result.ExperimentalWorstPathSlackNs,
                startpoint = result.ExperimentalStartpoint,
                endpoint = result.ExperimentalEndpoint,
                tapCellCount = result.TapCellCount,
                tapCellMaster = result.TapCellMaster,
                wellContinuityFillerCellCount = result.WellContinuityFillerCellCount,
                wellContinuityFillerCellMasters = result.WellContinuityFillerCellMasters,
                pdnSpecialNetCount = result.PdnSpecialNetCount,
                pdnStripeSegmentCount = result.PdnStripeSegmentCount,
                tapCellPowerGroundConnectionCount = result.TapCellPowerGroundConnectionCount,
                tapCellSpecialNetDefWildcardMappingCount = result.TapCellSpecialNetDefWildcardMappingCount,
                routerDrcMetricSha256 = result.RoutingDrcMetricSummarySha256,
                independentDrc = "NotRun by this UI action"
            },
            reports = entries.Select(entry => new
            {
                path = entry.Path,
                byteLength = entry.Bytes.Length,
                sha256 = Convert.ToHexString(SHA256.HashData(entry.Bytes))
            }).ToArray(),
            exportedUtc = DateTimeOffset.UtcNow,
            runQualificationMessage = result.Message
        };
        byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(receipt,
            new JsonSerializerOptions { WriteIndented = true });
        if (receiptBytes.Length > MaximumReceiptBytes)
            throw new InvalidDataException("OpenROAD export receipt exceeds its size limit.");
        entries.Add(new BundleEntry("receipt.json", receiptBytes));
        long payloadBytes = entries.Sum(entry => (long)entry.Bytes.Length);
        if (payloadBytes > MaximumBundlePayloadBytes)
            throw new InvalidDataException("OpenROAD export bundle exceeds its bounded payload limit.");

        bool created = false;
        try
        {
            using FileStream stream = new(fullPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            created = true;
            using (ZipArchive archive = new(stream, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (BundleEntry entry in entries)
                {
                    ZipArchiveEntry zipEntry = archive.CreateEntry(entry.Path, CompressionLevel.Optimal);
                    using Stream target = zipEntry.Open();
                    target.Write(entry.Bytes);
                }
            }
            stream.Flush(flushToDisk: true);
        }
        catch
        {
            if (created)
            {
                try { File.Delete(fullPath); }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
    }

    private static void AddCapturedInput(List<BundleEntry> entries, string path,
        ReadOnlyMemory<byte> content, string? expectedSha256, int maximumBytes = OpenRoadRunProvenanceV1.MaximumBytes)
    {
        if (content.Length < 1 || content.Length > maximumBytes)
            throw new InvalidDataException("Captured OpenROAD input is missing or exceeds its byte limit: " + path);
        byte[] bytes = content.ToArray();
        RequireSha(expectedSha256, SHA256.HashData(bytes), path);
        entries.Add(new BundleEntry(path, bytes));
    }

    private static ReadOnlyMemory<byte> AddReport(List<BundleEntry> entries, string path, string? text, string? expectedSha)
    {
        byte[]? bytes = ReadReport(path, text, expectedSha);
        if (bytes is null) return ReadOnlyMemory<byte>.Empty;
        entries.Add(new BundleEntry(path, bytes));
        return bytes;
    }

    private static byte[]? ReadReport(string path, string? text, string? expectedSha)
    {
        if (text is null && expectedSha is null) return null;
        if (text is null || expectedSha is null)
            throw new InvalidDataException("OpenROAD report body/hash pair is incomplete: " + path);
        byte[] bytes = EncodeBounded(text, MaximumReportBytes, path, allowEmpty: true);
        RequireSha(expectedSha, SHA256.HashData(bytes), path);
        return bytes;
    }

    private static byte[] EncodeBounded(string value, int maximumBytes, string label, bool allowEmpty = false)
    {
        byte[] bytes;
        try { bytes = StrictUtf8.GetBytes(value); }
        catch (EncoderFallbackException ex) { throw new InvalidDataException(label + " is not valid Unicode.", ex); }
        if ((!allowEmpty && bytes.Length == 0) || bytes.Length > maximumBytes)
            throw new InvalidDataException(label + " is empty or exceeds its byte limit.");
        return bytes;
    }

    private static string RequireIdentity(string? value, string label)
    {
        if (value is null || value.Length != 64 || !value.All(Uri.IsHexDigit))
            throw new InvalidDataException("OpenROAD route result is missing a valid " + label + " SHA-256 identity.");
        return value.ToLowerInvariant();
    }

    private static void RequireSha(string? expected, byte[] actual, string label)
    {
        string observed = Convert.ToHexString(actual);
        if (!string.Equals(expected, observed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(label + " bytes do not match their reported SHA-256.");
    }

    private sealed record BundleEntry(string Path, byte[] Bytes);
}
