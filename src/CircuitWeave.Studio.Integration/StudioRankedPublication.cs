using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

// Keep the outer stdout pinned by the host receipt. Only the nested result goes
// through the existing RAM v2, transition and physical inventory readers.
public sealed class StudioRankedPublication
{
    public const string Format = "ram-ranked-publication-v1";
    public const string Schema = "circuitweave.ram-ranked-publication/v1";
    public const string PointerCasCapabilityFormat = "ram-ranked-publication-cas-v1";
    public const string RequireMissingManifestFlag = "--require-missing-manifest";
    private const string Lineage = "circuitweave.ram-ranking-lineage/v1";
    private const int ReportLimit = 8 * 1024 * 1024;
    private static readonly JsonDocumentOptions Options = new() { AllowDuplicateProperties = false, MaxDepth = 32 };
    private readonly JsonElement envelope;
    private readonly JsonElement report;
    private readonly (string Summary, string ParentIntentSha256, StudioRamStructuralReport.Variant Selected,
        ImmutableArray<StudioRamVariantMetricV1> Metrics) inventory;
    public byte[] Compilation { get; }

    public static void ValidateCapability(ReadOnlyMemory<byte> bytes)
    {
        Require(bytes.Length is > 0 and <= 16384);
        using JsonDocument document = JsonDocument.Parse(bytes, Options);
        var expected = new
        {
            schema = "circuitweave.ram-ranked-publication-capabilities/v1",
            resultFormat = Format, resultSchema = Schema, inputSchema = "circuitweave.ram-ranked/v1",
            report = "--ranked-report", reportPin = "--ranked-report-sha256", maximumBytes = ReportLimit,
            scope = "StagedFsm", resume = "Hwir", clockedRtl = "CandidateOnly",
            compilationSchema = CSharpHlsTransitionResultReader.RamCompilationSchemaV2,
            lineage = Lineage, verification = "NotRun", policy = "NotEstablished"
        };
        Require(JsonElement.DeepEquals(document.RootElement, JsonSerializer.SerializeToElement(expected)));
    }

    public static bool ReadPointerCasCapability(ReadOnlyMemory<byte> bytes, int exitCode)
    {
        Require(bytes.Length is > 0 and <= 16384);
        using JsonDocument document = JsonDocument.Parse(bytes, Options);
        JsonElement root = document.RootElement;
        if (exitCode == 0)
        {
            var expected = new
            {
                schema = "circuitweave.ram-ranked-publication-cas-capabilities/v1",
                resultFormat = Format, expectedManifestPin = "--expected-manifest-sha256",
                missingManifestFlag = RequireMissingManifestFlag, missingManifestValue = "true",
                mismatch = "RefusedBeforePointerMove"
            };
            Require(JsonElement.DeepEquals(root, JsonSerializer.SerializeToElement(expected)));
            return true;
        }

        static bool Match(JsonElement value, string name, string expected) =>
            value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out JsonElement field) &&
            field.ValueKind == JsonValueKind.String && field.ValueEquals(expected);
        Require(Match(root, "command", "csharp-hls architecture-capabilities") &&
            root.TryGetProperty("diagnostic", out JsonElement diagnostic) &&
            (exitCode == 3 && Match(root, "schema", "cwcli.stage-report/v1") && Match(root, "status", "Blocked") &&
                Match(diagnostic, "code", "CWINT0201") ||
             exitCode == 2 && Match(root, "schemaVersion", "cwcli.stage-report/v1") && Match(root, "status", "refused") &&
                Match(diagnostic, "code", "HWC1400")));
        return false;
    }

    public StudioRankedPublication(JsonElement response, ReadOnlyMemory<byte> approvedReport)
    {
        StudioArchitectureCapabilities.Fields(response, "schema status reportSha256 searchInvocation replayInvocation rankingLineageSha256 manifestSha256 compilation");
        Require(response.GetProperty("schema").ValueEquals(Schema) && response.GetProperty("status").ValueEquals("CandidateOnly"));
        Guid search = response.GetProperty("searchInvocation").GetGuid();
        Guid replay = response.GetProperty("replayInvocation").GetGuid();
        Require(search != Guid.Empty && replay != Guid.Empty && search != replay);
        foreach (string? key in new[] { "reportSha256", "rankingLineageSha256", "manifestSha256" })
            Require(response.GetProperty(key).GetString() is { Length: 64 } pin && pin.All(char.IsAsciiHexDigit));
        JsonElement inner = response.GetProperty("compilation");
        Require(inner.GetProperty("schema").ValueEquals(CSharpHlsTransitionResultReader.RamCompilationSchemaV2));
        Same(response, inner, "manifestSha256");
        Require(approvedReport.Length is > 0 and <= ReportLimit && response.GetProperty("reportSha256")
            .ValueEquals(Convert.ToHexStringLower(SHA256.HashData(approvedReport.Span))));
        report = JsonElement.Parse(approvedReport.Span, Options);
        StudioRankedRamReader.RequireFields(report);
        Require(report.GetProperty("schema").ValueEquals("circuitweave.ram-ranked/v1") &&
            report.GetProperty("status").ValueEquals("CandidateOnly") && report.GetProperty("searchStatus").ValueEquals("Feasible") &&
            report.GetProperty("invocation").GetGuid() == search && report.GetProperty("reason").ValueEquals("candidateFound") &&
            report.GetProperty("executionModel").ValueEquals("TransactionFsm") && report.GetProperty("timingUnit").ValueEquals("enabledEdges") &&
            report.GetProperty("evidenceScope").ValueEquals("EnumeratedStructuralCandidates") &&
            report.GetProperty("publication").ValueEquals("NotRun") && report.GetProperty("partialHwir").ValueKind == JsonValueKind.Null &&
            report.GetProperty("selected").GetProperty("rtlSha256").ValueKind == JsonValueKind.Null);
        Require(report.GetProperty("verification").ValueEquals("NotRun") &&
            report.GetProperty("targetMeasurements").ValueEquals("NotRun") &&
            report.GetProperty("policy").ValueEquals("NotEstablished"));
        Same(report, inner, "requestSha256", "snapshotSha256", "producerImageSha256", "producerSourceSnapshotSha256");
        inventory = StudioRankedRamReader.ValidatePublishedInventory(report);
        Same(report, inner.GetProperty("physical"), "birSha256", "birCheckpointSha256", "hwirSha256", "rtlSha256");
        Require(inner.GetProperty("physical").GetProperty("rtlSha256").GetString() is { Length: 64 } rtl &&
            rtl.All(char.IsAsciiHexDigitLower));
        Same(report.GetProperty("selected"), inner.GetProperty("physical"), "selection", "birSha256",
            "birCheckpointSha256", "architectureCheckpointSha256", "hwirCheckpointSha256", "hwirSha256");
        envelope = response.Clone();
        Compilation = Encoding.UTF8.GetBytes(inner.GetRawText());
    }

    /// <summary>Project the selected candidate after its published lineage has been inspected.</summary>
    public StudioRamVariantComparisonV1 ProjectPinnedSelection(StudioRamPhysicalPins expected,
        string? scheduleSha256, string inspectedLineageSha256)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Require(envelope.GetProperty("rankingLineageSha256").ValueEquals(inspectedLineageSha256.ToLowerInvariant()));
        JsonElement physical = envelope.GetProperty("compilation").GetProperty("physical");
        StudioRamStructuralReport.Variant selected = inventory.Selected;
        Require(selected.Selection == expected.Selection && selected.BirSha256 == expected.BirSha256 &&
            selected.BirCheckpointSha256 == expected.BirCheckpointSha256 &&
            selected.ArchitectureCheckpointSha256 == expected.ArchitectureCheckpointSha256 &&
            selected.HwirCheckpointSha256 == expected.HwirCheckpointSha256 && selected.HwirSha256 == expected.HwirSha256);
        string constraints = inventory.ParentIntentSha256;
        string? rtl = physical.GetProperty("rtlSha256").GetString();
        StudioRamVariantRowV1 projected = new StudioRamVariantRowV1(selected.Selection, selected.ArchitectureCheckpointSha256,
            selected.HwirCheckpointSha256, constraints, inventory.Metrics, null)
            { HwirSha256 = selected.HwirSha256, ScheduleSha256 = scheduleSha256, RtlSha256 = rtl };
        StudioRamVariantComparisonV1 result = new StudioRamVariantComparisonV1(StudioRamVariantComparisonReaderV1.Schema, "CandidateOnly",
            report.GetProperty("requestSha256").GetString()!, report.GetProperty("snapshotSha256").GetString()!,
            selected.BirSha256, [projected], "EvidenceUnavailable");
        return StudioRamVariantComparisonReaderV1.Read(result, result.RequestSha256, result.SnapshotSha256,
            result.BirSha256, constraints, 1);
    }

    public string DescribeRanking()
    {
        static string List(JsonElement items)
        {
            IEnumerable<string?> names = items.EnumerateArray().Take(12).Select(x => x.GetString());
            return string.Join(", ", names) + (items.GetArrayLength() > 12 ? $" … ({items.GetArrayLength()} total)" : "");
        }
        string Limit(string name) => report.GetProperty(name) is { ValueKind: JsonValueKind.Null } ? "unbounded" :
            report.GetProperty(name).GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture);
        JsonElement budget = report.GetProperty("operatorBudget");
        string operators = budget.ValueKind == JsonValueKind.Null ? "unbounded" :
            $"add {budget.GetProperty("add")} · mul {budget.GetProperty("mul")}";
        StringBuilder summary = new StringBuilder()
            .AppendLine($"Core selected {report.GetProperty("selected").GetProperty("selection")} · {report.GetProperty("reason")}")
            .AppendLine($"Priorities {List(report.GetProperty("priorities"))} · operator budget {operators}")
            .AppendLine($"Maximum enabled edges {Limit("maximumEnabledEdges")} · declared II ceiling (enabled edges) {Limit("maximumInitiationInterval")}")
            .AppendLine($"Pareto {List(report.GetProperty("pareto").GetProperty("selections"))}");
        summary.AppendLine($"Search {envelope.GetProperty("searchInvocation")} · replay {envelope.GetProperty("replayInvocation")}")
            .AppendLine($"Winner HWIR {report.GetProperty("hwirSha256")} · RTL {report.GetProperty("rtlSha256")}")
            .Append(inventory.Summary);
        foreach (IGrouping<string?, JsonElement> group in report.GetProperty("rejected").EnumerateArray().GroupBy(r => r.GetProperty("reasonCode").GetString()))
        {
            string reason = group.Key switch
            {
                "searchExhausted" => "SearchExhausted · feasibility unresolved",
                "plannedMinimumExceeded" or "hwirBudgetExceeded" => $"Budget refusal · {group.Key}",
                "declaredTimingExceeded" => "Timing refusal · declared bound exceeded",
                _ => $"Refused · {group.Key}"
            };
            foreach (JsonElement row in group)
            {
                string detail = row.GetProperty("reason").GetString()!;
                if (detail.Length > 512) detail = detail[..512] + "…";
                summary.AppendLine($"{row.GetProperty("selection")} · {reason} · {detail.ReplaceLineEndings(" ")}");
            }
        }
        return summary.Append("Structural candidates only · verification and target measurements NotRun").ToString();
    }

    public void ValidateLineage(JsonElement lineage, string inspectedSha256)
    {
        StudioArchitectureCapabilities.Fields(lineage, "schema reportSha256 searchInvocation replayInvocation requestSha256 snapshotSha256 producerImageSha256 producerSourceSnapshotSha256 selected rtlSha256 priorities objectives constraints verification targetMeasurements policy");
        Require(lineage.GetProperty("schema").ValueEquals(Lineage) &&
            envelope.GetProperty("rankingLineageSha256").ValueEquals(inspectedSha256.ToLowerInvariant()) &&
            lineage.GetProperty("verification").ValueEquals("NotRun") &&
            lineage.GetProperty("targetMeasurements").ValueEquals("NotRun") &&
            lineage.GetProperty("policy").ValueEquals("NotEstablished"));
        Same(envelope, lineage, "reportSha256", "searchInvocation", "replayInvocation");
        JsonElement result = envelope.GetProperty("compilation");
        Same(result, lineage, "requestSha256", "snapshotSha256", "producerImageSha256", "producerSourceSnapshotSha256");
        JsonElement physical = result.GetProperty("physical");
        Same(physical, lineage, "rtlSha256");
        Same(physical, lineage.GetProperty("selected"), "selection", "birSha256", "birCheckpointSha256",
            "architectureCheckpointSha256", "hwirCheckpointSha256", "hwirSha256");
        Same(report, lineage, "selected", "priorities", "objectives", "requestSha256",
            "snapshotSha256", "producerImageSha256", "producerSourceSnapshotSha256",
            "verification", "targetMeasurements", "policy");
        JsonElement constraints = lineage.GetProperty("constraints");
        StudioArchitectureCapabilities.Fields(constraints, "requestedSelections operatorBudget maximumEnabledEdges maximumInitiationInterval");
        Same(report, constraints, "requestedSelections", "operatorBudget", "maximumEnabledEdges", "maximumInitiationInterval");
    }

    private static void Same(JsonElement a, JsonElement b, params string[] names)
    {
        foreach (string name in names) Require(JsonElement.DeepEquals(a.GetProperty(name), b.GetProperty(name)));
    }

    private static void Require(bool valid)
    {
        if (!valid) throw new InvalidDataException("Ranked publication capability, approval or lineage mismatch.");
    }
}
