using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Reads structural temporal observations from a pinned producer response.</summary>
public static class StudioTemporalReader
{
    public static string Describe(ReadOnlyMemory<byte> bytes, int exitCode, string request,
        string snapshot, string image, string source, string schedule, int bound)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException("Temporal report identity or contract mismatch.");
        }
        Require(bytes.Length is > 0 and <= 8 * 1024 * 1024 && bound is >= 4 and <= 18 &&
            Digest(request) && Digest(snapshot) && Digest(image) && Digest(source) && Digest(schedule));
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement root = doc.RootElement;
        StudioArchitectureCapabilities.Fields(root, "schema status requestSha256 snapshotSha256 producerImageSha256 " +
            "producerSourceSnapshotSha256 scheduleSha256 semanticId birId choices reason maximumEnabledEdges timingUnit " +
            "variants evidenceScope verification targetMeasurements publication policy");
        string? Field(string key) => root.GetProperty(key).GetString();
        bool Pin(string key, string expected) => string.Equals(Field(key), expected, StringComparison.OrdinalIgnoreCase);
        Require(Field("schema") == "circuitweave.temporal-structural/v1" &&
            Pin("requestSha256", request) && Pin("snapshotSha256", snapshot) &&
            Pin("producerImageSha256", image) && Pin("producerSourceSnapshotSha256", source) &&
            Pin("scheduleSha256", schedule) && root.GetProperty("maximumEnabledEdges").GetInt32() == bound &&
            Field("timingUnit") == "enabledEdges" && Field("evidenceScope") == "SingleOpcodeStructuralCandidates" &&
            Field("verification") == "NotRun" && Field("targetMeasurements") == "NotRun" &&
            Field("publication") == "NotRun" && Field("policy") == "NotEstablished");
        JsonElement variants = root.GetProperty("variants");
        JsonElement choices = root.GetProperty("choices");
        Require(variants.ValueKind == JsonValueKind.Array && variants.GetArrayLength() <= 16 &&
            choices.ValueKind == JsonValueKind.Array && choices.GetArrayLength() <= 16);
        Require(Digest(Field("semanticId")) && Digest(Field("birId")));
        List<string> eligible = new List<string>();
        Dictionary<string, int> issuesByOpcode = new Dictionary<string, int>(StringComparer.Ordinal);
        List<string> reasons = new List<string>();
        HashSet<string> all = new HashSet<string>(StringComparer.Ordinal);
        int previousIssues = 0;
        string previousOpcode = "";
        foreach (JsonElement choice in choices.EnumerateArray())
        {
            StudioArchitectureCapabilities.Fields(choice, "opcode issues refusal");
            string opcode = choice.GetProperty("opcode").GetString() ?? "";
            int issues = choice.GetProperty("issues").GetInt32();
            string? refusal = choice.GetProperty("refusal").GetString();
            Require(opcode is "add" or "sub" or "mul" or "and" or "or" or "xor" &&
                all.Add(opcode) && issues > 0 && (issues > previousIssues ||
                issues == previousIssues && StringComparer.Ordinal.Compare(opcode, previousOpcode) > 0));
            string? expected = issues < 2 ? "noSharingOpportunity" : issues > 16 ? "issueCapacityExceeded" :
                issues + 2 > bound ? "enabledEdgeBoundExceeded" : null;
            Require(refusal == expected);
            if (refusal is null) { eligible.Add(opcode); issuesByOpcode.Add(opcode, issues); }
            else reasons.Add($"{opcode} · {refusal}");
            previousIssues = issues;
            previousOpcode = opcode;
        }
        Require(variants.GetArrayLength() == eligible.Count);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        HashSet<Guid> invocations = new HashSet<Guid>();
        List<string> lines = new List<string>();
        bool feasible = false;
        foreach (JsonElement variant in variants.EnumerateArray())
        {
            StudioArchitectureCapabilities.Fields(variant,
                "opcode invocation status diagnostics hwirSha256 architecture slotReservation partialHwir");
            string opcode = variant.GetProperty("opcode").GetString() ?? "";
            Require(opcode == eligible[lines.Count] && seen.Add(opcode));
            Guid invocation = variant.GetProperty("invocation").GetGuid();
            Require(invocation != Guid.Empty && invocations.Add(invocation));
            string status = variant.GetProperty("status").GetString() ?? "";
            Require(status is "CandidateOnly" or "Refused" or "BackendFailed" or "NeedsContract");
            string? hwir = variant.GetProperty("hwirSha256").GetString();
            Require(hwir is null || Digest(hwir));
            string timing = "";
            if (status == "CandidateOnly")
            {
                Require(Digest(hwir) && variant.GetProperty("architecture").ValueKind == JsonValueKind.Object &&
                    variant.GetProperty("slotReservation").ValueKind == JsonValueKind.Object &&
                    variant.GetProperty("partialHwir").ValueKind == JsonValueKind.Null);
                JsonElement architecture = variant.GetProperty("architecture");
                JsonElement reservation = variant.GetProperty("slotReservation");
                string? design = architecture.GetProperty("sourceDesignDigest").GetString();
                Require(Digest(design) && reservation.GetProperty("feasible").GetBoolean() &&
                    reservation.GetProperty("reservedCycles").GetInt32() == 1);
                JsonElement bindings = architecture.GetProperty("bindings");
                int count = issuesByOpcode[opcode];
                int period = architecture.GetProperty("timing").GetProperty("latencyCycles").GetInt32();
                Require(architecture.GetProperty("opcode").GetString() == opcode &&
                    bindings.GetArrayLength() == count && period == count + 2 && period <= bound &&
                    architecture.GetProperty("timing").GetProperty("initiationInterval").GetInt32() == period &&
                    reservation.GetProperty("resourceId").GetString() == "cw_shared_fu" &&
                    reservation.GetProperty("instance").GetInt32() == 0 &&
                    new[] { "capacity", "resultLatency", "occupancy", "issueInterval", "minimumLaunchGap" }
                        .All(key => reservation.GetProperty(key).GetInt32() == 1));
                HashSet<string> operations = new HashSet<string>(StringComparer.Ordinal);
                int phase = 0;
                foreach (JsonElement binding in bindings.EnumerateArray())
                {
                    phase++;
                    Require(binding.GetProperty("issuePhase").GetInt32() == phase &&
                        binding.GetProperty("slotRegister").GetString() == $"cw_slot_{phase}" &&
                        binding.GetProperty("functionalUnitId").GetString() == "cw_shared_fu" &&
                        binding.GetProperty("physicalOperationId").GetString() == "cw_shared_fu" &&
                        binding.GetProperty("logicalOperationId").GetString() is { Length: > 0 } id && operations.Add(id));
                }
                timing = $" · {count} issues on cw_shared_fu · latency and II {period} enabled edges" +
                    $"\nSource design {design}";
                feasible = true;
            }
            string? partial = variant.GetProperty("partialHwir").GetString();
            Require(partial is null || Digest(partial) && (hwir is null || partial == hwir));
            if (status != "CandidateOnly")
            {
                Require(variant.GetProperty("architecture").ValueKind == JsonValueKind.Null &&
                    variant.GetProperty("slotReservation").ValueKind == JsonValueKind.Null);
                timing = $" · partial HWIR {partial ?? "unavailable"}";
            }
            JsonElement diagnostics = variant.GetProperty("diagnostics");
            Require(diagnostics.ValueKind == JsonValueKind.Array && diagnostics.GetArrayLength() <= 256);
            List<string> codes = [];
            bool truncated = false;
            foreach (JsonElement diagnostic in diagnostics.EnumerateArray())
            {
                string? code = diagnostic.GetProperty("code").GetString();
                Require(code is { Length: > 0 and <= 128 } && !code.Any(char.IsControl));
                if (code == "CWHLS2018") truncated = true;
                if (codes.Count < 6 && !codes.Contains(code!)) codes.Add(code!);
            }
            string detail = codes.Count == 0 ? "" : $" · {diagnostics.GetArrayLength()} diagnostics ({string.Join(", ", codes)})";
            if (truncated) detail += " · additional diagnostics omitted by Core";
            lines.Add($"{opcode} · {status}{timing} · HWIR {hwir ?? "unavailable"}{detail}\nInvocation {invocation:D}");
        }
        Require(Field("status") == (feasible ? "CandidateOnly" : "Refused") && exitCode == (feasible ? 0 : 2) &&
            Field("reason") == (feasible ? null : eligible.Count > 0 ? "physicalLoweringRefused" : "noEligibleOpcode"));
        return $"Temporal HWIR · {Field("status")} · ≤ {bound} enabled edges · single shared unit\n" +
            $"Interface schedule only · no overlapping pipeline or measured timing established\n" +
            $"Snapshot {snapshot}\nSemantic {Field("semanticId")}\nBIR {Field("birId")}\nSchedule {schedule}\n{Field("reason")}" +
            (feasible ? "" : "\n") +
            string.Join("\n", lines.Concat(reasons)) + "\nPublication, verification and target measurements · NotRun";
    }
}
