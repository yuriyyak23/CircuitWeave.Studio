using System.Globalization;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>Shared user-visible summaries for explicit, unqualified physical experiments.</summary>
internal static class PhysicalExperimentSummary
{
    // Display-only rows from already returned, bounded experiment receipts, not arbitrary manifest candidates.
    internal sealed record ResourceRow(string Name, int Used, int Available);

    internal static IReadOnlyList<ResourceRow> NextpnrResources(NextpnrWslPhysicalResult result)
    {
        if (result.Status != ToolRunStatus.CompletedUnqualified || result.ReportJson is not { Length: > 0 and <= 1048576 } json)
            return [];
        try
        {
            using JsonDocument report = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement utilization = report.RootElement.GetProperty("utilization");
            List<ResourceRow> rows = [];
            foreach (string name in new[] { "ICESTORM_LC", "SB_IO", "ICESTORM_RAM", "ICESTORM_PLL" })
            {
                if (!utilization.TryGetProperty(name, out JsonElement row)) continue;
                if (!row.TryGetProperty("used", out JsonElement u) || u.ValueKind != JsonValueKind.Number ||
                    !u.TryGetInt32(out int used) || !row.TryGetProperty("available", out JsonElement a) ||
                    a.ValueKind != JsonValueKind.Number || !a.TryGetInt32(out int available) ||
                    used < 0 || available < 0 || used > available) return [];
                rows.Add(new(name, used, available));
            }
            return rows.AsReadOnly();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { return []; }
    }

    internal static IReadOnlyList<KeyValuePair<string, int>> YosysCells(YosysWslStructuralResult result)
    {
        if (result.Status != ToolRunStatus.CompletedUnqualified || result.Json is null ||
            result.Json.Length > 1048576 || string.IsNullOrEmpty(result.Top) ||
            result.AnalysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation) return [];
        try
        {
            using JsonDocument json = JsonDocument.Parse(result.Json, new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement cells = json.RootElement.GetProperty("modules").GetProperty(result.Top).GetProperty("cells");
            Dictionary<string, int> counts = new(StringComparer.Ordinal);
            foreach (JsonProperty cell in cells.EnumerateObject())
            {
                string? type = cell.Value.GetProperty("type").GetString();
                if (string.IsNullOrEmpty(type) || type.Length > 128) return [];
                counts[type] = counts.GetValueOrDefault(type) + 1;
                if (counts.Count > 128) return [];
            }
            return counts.OrderBy(m => m.Key, StringComparer.Ordinal).ToArray();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { return []; }
    }

    internal static string OpenSta(OpenStaWslTimingResult result) =>
        result.Status + " · " + result.Message +
        Pin("source SHA-256", result.SourceSha256) + Pin("mapped netlist SHA-256", result.NetlistSha256) +
        Pin("Liberty SHA-256", result.LibertySha256) + Pin("SDC SHA-256", result.SdcSha256) +
        Pin("OpenSTA executable SHA-256", result.ToolSha256) + Pin("OpenSTA runtime identity SHA-256", result.RuntimeIdentitySha256) +
        Pin("timing report SHA-256", result.TimingReportSha256) +
        (result.WorstSlackNs is { } slack ? " · virtual-clock worst slack=" + slack.ToString("0.######", CultureInfo.InvariantCulture) + " ns" : "") +
        " · mapped-netlist STA only; placement parasitics/SPEF NotRun; lineage Unmapped";

    internal static string Yosys(YosysWslStructuralResult result)
    {
        string details = result.Status + " · " + result.Message +
            Pin("source SHA-256", result.SourceSha256) + Pin("Yosys SHA-256", result.ToolSha256) +
            Pin("WSL runtime SHA-256", result.RuntimeIdentitySha256) +
            Pin("SKY130 HD Liberty SHA-256", result.TechnologyLibrarySha256) + Pin("JSON SHA-256", result.JsonSha256);
        if (result.Json is null) return details;

        if (result.AnalysisMode == YosysWslAnalysisMode.Sky130HdAreaEstimation)
            return result.CellArea is { } area && result.CellAreaUnit is { Length: > 0 } unit
                ? details + " · SKY130 HD TT 0.25 °C / 1.80 V mapped standard-cell area=" +
                    area.ToString("0.####", CultureInfo.InvariantCulture) + " " + unit +
                    " · pre-placement estimate · constraints/timing/power/P&R/signoff NotRun · lineage Unmapped"
                : details + " · Liberty area unavailable";

        try
        {
            using JsonDocument json = JsonDocument.Parse(result.Json,
                new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement module = json.RootElement.GetProperty("modules").GetProperty(result.Top!);
            Dictionary<string, int> counts = module.GetProperty("cells").EnumerateObject()
                .GroupBy(cell => cell.Value.GetProperty("type").GetString() ?? "unknown",
                    StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
            if (result.AnalysisMode == YosysWslAnalysisMode.Ice40HxSynthesis)
            {
                string mapped = string.Join(", ", counts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                    .Select(pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture)));
                int registers = counts.Where(pair => pair.Key.StartsWith("SB_DFF", StringComparison.Ordinal))
                    .Sum(pair => pair.Value);
                return details + " · iCE40 HX-family mapped cells: " + mapped +
                    " · registers=" + registers.ToString(CultureInfo.InvariantCulture) +
                    " · package/PCF/placement/routing/timing/power NotRun";
            }

            return details + " · " + counts.Values.Sum().ToString(CultureInfo.InvariantCulture) +
                " generic logic cells · StructuralOnly · no physical area/power";
        }
        catch (JsonException) { return details + " · structural JSON unavailable"; }
        catch (InvalidOperationException) { return details + " · selected top summary unavailable"; }
        catch (KeyNotFoundException) { return details + " · selected top summary unavailable"; }
    }

    internal static string Nextpnr(NextpnrWslPhysicalResult result)
    {
        string detail = result.Status + " · " + result.Message +
            Pin("source SHA-256", result.SourceSha256) + Pin("netlist SHA-256", result.NetlistSha256) +
            Pin("nextpnr SHA-256", result.ToolSha256) + Pin("runtime SHA-256", result.RuntimeIdentitySha256) +
            Pin("PCF SHA-256", result.PcfSha256) + Pin("ASC SHA-256", result.AscSha256) +
            Pin("report SHA-256", result.ReportSha256);
        if (result.ReportJson is null) return detail;

        try
        {
            using JsonDocument report = JsonDocument.Parse(result.ReportJson,
                new JsonDocumentOptions { MaxDepth = 32 });
            JsonElement utilization = report.RootElement.GetProperty("utilization");
            string[] names = ["ICESTORM_LC", "SB_IO", "ICESTORM_RAM", "ICESTORM_PLL"];
            string metrics = string.Join(", ", names.Where(name => utilization.TryGetProperty(name, out _))
                .Select(name => name + "=" + utilization.GetProperty(name).GetProperty("used").GetInt32() + "/" +
                    utilization.GetProperty(name).GetProperty("available").GetInt32()));
            return detail + " · candidate utilization: " + metrics +
                " · board/timing/power/signoff NotRun · lineage Unmapped";
        }
        catch (JsonException) { return detail + " · report unavailable"; }
        catch (InvalidOperationException) { return detail + " · utilization unavailable"; }
        catch (KeyNotFoundException) { return detail + " · utilization unavailable"; }
    }

    internal static string OpenRoad(OpenRoadWslPhysicalResult result)
    {
        string detail = result.Status + " · " + result.Message +
            Pin("source SHA-256", result.SourceSha256) + Pin("mapped netlist SHA-256", result.NetlistSha256) +
            Pin("Yosys SHA-256", result.YosysSha256) + Pin("Yosys runtime SHA-256", result.YosysRuntimeIdentitySha256) +
            Pin("OpenROAD SHA-256", result.OpenRoadSha256) + Pin("OpenROAD runtime SHA-256", result.OpenRoadRuntimeIdentitySha256) +
            Pin("Guest distribution selector", result.GuestDistribution) + Pin("OpenROAD runtime lock SHA-256", result.OpenRoadLockSha256) +
            Pin("Liberty SHA-256", result.LibertySha256) + Pin("technology LEF SHA-256", result.TechnologyLefSha256) +
            Pin("cell LEF SHA-256", result.CellLefSha256) + Pin("OpenROAD metrics SHA-256", result.MetricsSha256) +
            Pin("Yosys statistics SHA-256", result.YosysStatisticsSha256) +
            Pin("run provenance SHA-256", result.RunProvenanceSha256) +
            Pin("execution recipe SHA-256", result.ExecutionRecipeSha256) +
            " · inserted tapcells=" + (result.TapCellCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
            " master=" + (result.TapCellMaster ?? "unavailable") +
            " spacing=" + (result.TapCellDistanceMicrons?.ToString("0.##", CultureInfo.InvariantCulture) ?? "unavailable") +
            " µm · OpenROAD DB VDD/VSS-connected tapcells=" +
            (result.TapCellPowerGroundConnectionCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") + "/" +
            (result.TapCellCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
            " · row gap filler cells (NWELL continuity experiment)=" +
            (result.WellContinuityFillerCellCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
            " masters=" + (result.WellContinuityFillerCellMasters ?? "unavailable") +
            "; DEF wildcard VPWR/VGND mappings=" +
            (result.TapCellSpecialNetDefWildcardMappingCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
            "; explicit tap PG refs in DEF SPECIALNETS=" +
            (result.TapCellSpecialNetDefReferenceCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
            " · experimental internal VDD/VSS PDN grid=" +
            (result.PdnSpecialNetCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") + " special nets / " +
            (result.PdnStripeSegmentCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
            " stripe segments; no package/board connection · OpenROAD script SHA-256=" +
            (result.PhysicalRecipeSha256 ?? "unavailable");
        return result.CellAreaUm2 is { } area && result.CoreAreaUm2 is { } core &&
            result.UtilizationPercent is { } utilization && result.CellCount is { } count &&
            result.PlacedCellCount is { } placed && result.PlacementFailures is { } failures
            ? detail + " · mapped cell area=" + area.ToString("0.####", CultureInfo.InvariantCulture) +
                " µm² · test core=" + core.ToString("0.####", CultureInfo.InvariantCulture) +
                " µm² · placement utilization=" + utilization.ToString("0.####", CultureInfo.InvariantCulture) +
                "% · mapped/placed cells=" + count.ToString(CultureInfo.InvariantCulture) + "/" +
                placed.ToString(CultureInfo.InvariantCulture) + " · placement failures=" +
                failures.ToString(CultureInfo.InvariantCulture) +
                " · sample-only virtual-clock STA smoke: " +
                (result.ExperimentalStartpoint ?? "?") + " → " + (result.ExperimentalEndpoint ?? "?") +
                " worst path slack=" +
                (result.ExperimentalWorstPathSlackNs?.ToString("0.######", CultureInfo.InvariantCulture) ?? "unavailable") +
                " ns · SDC assumptions SHA-256=" + (result.TimingConstraintsSha256 ?? "unavailable") +
                " · timing report SHA-256=" + (result.TimingReportSha256 ?? "unavailable") +
                " · routing metrics: " + (result.RoutingWireLengthReport ?? "unavailable") +
                " · OpenROAD router self-reported DRC metric (independent DRC NotRun): " +
                (result.RoutingDrcMetricSummary ?? "unavailable") +
                " · DRC metric SHA=" + (result.RoutingDrcMetricSummarySha256 ?? "unavailable") +
                " · guide coverage SHA=" + (result.RoutingGuideCoverageSha256 ?? "unavailable") +
                " · detailed wirelength report SHA=" + (result.RoutingWireLengthReportSha256 ?? "unavailable") +
                " · no target timing acceptance/PEX/signoff · lineage Unmapped"
            : detail;
    }

    internal static string? SyntheticPowerTotal(OpenRoadWslPhysicalResult result)
    {
        if (result.Status != ToolRunStatus.CompletedUnqualified) return null;
        string? total = null;
        if (result.PowerReport is { } report)
        {
            string? line = report.Split('\n').Select(value => value.Trim())
                .FirstOrDefault(value => value.StartsWith("Total ", StringComparison.Ordinal));
            string[] fields = line?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (fields.Length >= 5 && double.TryParse(fields[4], NumberStyles.Float,
                CultureInfo.InvariantCulture, out double watts) && double.IsFinite(watts) && watts >= 0)
                total = (watts * 1000).ToString("0.#######", CultureInfo.InvariantCulture) + " mW";
        }
        return total;
    }

    internal static string Power(OpenRoadWslPhysicalResult result)
    {
        string? total = SyntheticPowerTotal(result);
        return result.Status + " · " + result.Message + (total is null ? "" : " · synthetic vector activity estimate total=" + total) +
        Pin("source SHA-256", result.SourceSha256) +
        Pin("activity VCD SHA-256", result.ActivityVcdSha256) + Pin("activity receipt SHA-256", result.ActivityReceiptSha256) +
        Pin("mapped netlist SHA-256", result.NetlistSha256) + Pin("Liberty SHA-256", result.LibertySha256) +
        Pin("OpenROAD SHA-256", result.OpenRoadSha256) + Pin("runtime identity SHA-256", result.OpenRoadRuntimeIdentitySha256) +
        Pin("Guest distribution selector", result.GuestDistribution) + Pin("OpenROAD runtime lock SHA-256", result.OpenRoadLockSha256) +
        Pin("OpenROAD script SHA-256", result.PhysicalRecipeSha256) +
        " · inserted tapcells=" + (result.TapCellCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        " master=" + (result.TapCellMaster ?? "unavailable") +
        " spacing=" + (result.TapCellDistanceMicrons?.ToString("0.##", CultureInfo.InvariantCulture) ?? "unavailable") + " µm" +
        " · OpenROAD DB VDD/VSS-connected tapcells=" +
        (result.TapCellPowerGroundConnectionCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") + "/" +
        (result.TapCellCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        " · row gap filler cells (NWELL continuity experiment)=" +
        (result.WellContinuityFillerCellCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        " masters=" + (result.WellContinuityFillerCellMasters ?? "unavailable") +
        "; DEF wildcard VPWR/VGND mappings=" +
        (result.TapCellSpecialNetDefWildcardMappingCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        "; explicit tap PG refs in DEF SPECIALNETS=" +
        (result.TapCellSpecialNetDefReferenceCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        " · experimental internal VDD/VSS PDN grid=" +
        (result.PdnSpecialNetCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") + " special nets / " +
        (result.PdnStripeSegmentCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        " stripe segments; no package/board connection" +
        " · synthetic vector activity estimate only; direct annotation=" +
        (result.DirectVcdAnnotatedPinCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        "/192 top-level bits; unannotated standard-cell pins=" +
        (result.UnannotatedCellPinCount?.ToString(CultureInfo.InvariantCulture) ?? "unavailable") +
        " · project workload, target timing, extracted parasitics, signoff and lineage Unmapped";
    }

    private static string Pin(string label, string? digest) =>
        string.IsNullOrWhiteSpace(digest) ? "" : " · " + label + "=" + digest;
}
