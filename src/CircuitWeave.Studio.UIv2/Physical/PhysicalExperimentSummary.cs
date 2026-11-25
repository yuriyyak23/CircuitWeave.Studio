using System.Globalization;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.ToolProviders.External;

namespace CircuitWeave.Studio.UIv2.Physical;

/// <summary>Shared user-visible summaries for explicit, unqualified physical experiments.</summary>
internal static class PhysicalExperimentSummary
{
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

    private static string Pin(string label, string? digest) =>
        string.IsNullOrWhiteSpace(digest) ? "" : " · " + label + "=" + digest;
}
