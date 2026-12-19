using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Reads the bounded Core ranked response for display. This grants no publication authority.</summary>
public static class StudioRankedRamReader
{
    public static string Describe(ReadOnlyMemory<byte> bytes, int exitCode, string request, string snapshot,
        string image, string source, string checkpoint, StudioRamIntent intent, string priorities, StudioRamStructuralReportV3 baseline)
    {
        intent.Validate();
        if (bytes.Length is < 1 or > 8 * 1024 * 1024)
            throw new InvalidDataException("Ranked report exceeds its byte bound.");
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 32, AllowDuplicateProperties = false });
        var root = doc.RootElement;
        static string? Text(JsonElement e, string key) =>
            e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static bool Digest(string? s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigit);
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Ranked RAM report identity or contract mismatch.");
        }
        Require(root.ValueKind == JsonValueKind.Object &&
            Text(root, "schema") == "circuitweave.ram-ranked/v1" &&
            Digest(request) && Digest(snapshot) && Digest(image) && Digest(source) && Digest(checkpoint) &&
            Text(root, "requestSha256") == request && Text(root, "snapshotSha256") == snapshot &&
            Text(root, "producerImageSha256") == image && Text(root, "producerSourceSnapshotSha256") == source &&
            Text(root, "birCheckpointSha256") == checkpoint &&
            Text(root, "executionModel") == "TransactionFsm" && Text(root, "timingUnit") == "enabledEdges" &&
            Text(root, "evidenceScope") == "EnumeratedStructuralCandidates" &&
            Text(root, "verification") == "NotRun" && Text(root, "targetMeasurements") == "NotRun" &&
            Text(root, "publication") == "NotRun" && Text(root, "policy") == "NotEstablished");
        string[] objectives = ["hwirNodes", "operations", "registers", "muxes", "maximumEnabledEdges",
            "declaredInitiationIntervalCeilingEnabledEdges"];
        string[] order = priorities.Split(',');
        Require(order.Length > 0 && order.Length <= objectives.Length &&
            order.Distinct(StringComparer.Ordinal).Count() == order.Length &&
            order.All(objectives.Contains) &&
            root.GetProperty("priorities").EnumerateArray().Select(x => x.GetString()).SequenceEqual(order));
        Require(root.GetProperty("objectives").EnumerateArray().Select(x => Text(x, "name")).SequenceEqual(objectives));
        static int? Number(JsonElement e, string name) =>
            e.GetProperty(name) is { ValueKind: JsonValueKind.Null } ? null : e.GetProperty(name).GetInt32();
        Require(Number(root, "maximumEnabledEdges") == intent.MaximumEnabledEdges &&
            Number(root, "maximumInitiationInterval") == intent.MaximumInitiationInterval);
        var budget = root.GetProperty("operatorBudget");
        Require(intent.Budget is null ? budget.ValueKind == JsonValueKind.Null :
            budget.ValueKind == JsonValueKind.Object && Number(budget, "add") == intent.Budget.Add &&
            Number(budget, "mul") == intent.Budget.Mul);
        string status = Text(root, "status") ?? "";
        string? search = Text(root, "searchStatus");
        Require(status switch
        {
            "CandidateOnly" => exitCode == 0 && search == "Feasible",
            "BackendFailed" => exitCode == 2 && search == "BackendFailed",
            "Refused" => exitCode == 2 && search is "ProvenInfeasible" or "SearchExhausted" or "Unsupported",
            _ => false
        });
        var selected = root.GetProperty("selected");
        var rows = root.GetProperty("structuralRows");
        string scope = $"Ranked RAM · {status} · {search}\nPriorities {priorities}\nPublication, verification and target measurements NotRun";
        if (rows.ValueKind == JsonValueKind.Null)
        {
            Require(selected.ValueKind == JsonValueKind.Null && status == "Refused" &&
                root.GetProperty("rtlSha256").ValueKind == JsonValueKind.Null);
            return scope + $"\nNo completed search inventory · {Text(root, "reason")}";
        }
        Require(baseline.RequestSha256 == request && baseline.SnapshotSha256 == snapshot &&
            baseline.BirCheckpointSha256 == checkpoint && baseline.BirSha256 == Text(root,"birSha256") &&
            root.GetProperty("requestedSelections").EnumerateArray().Select(x => x.GetString()).SequenceEqual(intent.Policies) &&
            rows.GetArrayLength() == baseline.StructuralRows.Length);
        foreach (var (row, prior) in rows.EnumerateArray().Zip(baseline.StructuralRows))
        {
            var metrics = row.GetProperty("metrics");
            Require(Text(row,"selection") == prior.Selection && Text(metrics,"birSha256") == baseline.BirSha256 &&
                Text(metrics,"hwirSha256") == prior.Metrics.HwirSha256 &&
                Number(metrics,"operations") == prior.Metrics.Operations && Number(metrics,"registers") == prior.Metrics.Registers &&
                Number(row,"hwirNodes") == prior.HwirNodes && Number(row,"muxes") == prior.Muxes &&
                Number(row.GetProperty("timing"),"maximumEnabledEdges") == prior.Timing.MaximumEnabledEdges &&
                Number(row,"declaredInitiationIntervalCeilingEnabledEdges") == prior.DeclaredInitiationIntervalCeilingEnabledEdges);
        }
        var front = root.GetProperty("pareto");
        Require(Text(front,"direction") == "Minimize" &&
            front.GetProperty("objectives").EnumerateArray().Select(x => x.GetString()).SequenceEqual(objectives) &&
            front.GetProperty("selections").EnumerateArray().Select(x => x.GetString()).SequenceEqual(baseline.Pareto.Selections) &&
            root.GetProperty("rejected").EnumerateArray().Select(x => Text(x,"selection")).SequenceEqual(baseline.Rejected.Select(x => x.Selection)));
        if (status == "Refused")
        {
            Require(selected.ValueKind == JsonValueKind.Null && baseline.Variants.IsEmpty && root.GetProperty("rtlSha256").ValueKind == JsonValueKind.Null);
            return scope;
        }
        var choice = baseline.Variants.SingleOrDefault(x => x.Selection == Text(selected,"selection"))
            ?? throw new InvalidDataException("Core selected a row outside the approved search.");
        Require(new[] { root.GetProperty("hwirSha256"), root.GetProperty("partialHwir") }.All(pin => pin.ValueKind == JsonValueKind.Null || pin.GetString() == choice.HwirSha256) &&
            (selected.GetProperty("rtlSha256").ValueKind == JsonValueKind.Null || Text(selected, "rtlSha256") == Text(root, "rtlSha256")) &&
            baseline.Pareto.Selections.Contains(choice.Selection) &&
            Text(selected,"birCheckpointSha256") == checkpoint && Text(selected,"birSha256") == baseline.BirSha256 &&
            Text(selected,"architectureCheckpointSha256") == choice.ArchitectureCheckpointSha256 &&
            Text(selected,"hwirCheckpointSha256") == choice.HwirCheckpointSha256 &&
            Text(selected,"hwirSha256") == choice.HwirSha256 &&
            Number(selected,"physicalMaximumEnabledEdges") == choice.PhysicalMaximumEnabledEdges &&
            Number(selected,"logicalMaximumEnabledEdges") == choice.LogicalMaximumEnabledEdges &&
            (status == "CandidateOnly" ? Digest(Text(root,"rtlSha256")) && Text(root,"hwirSha256") == choice.HwirSha256 :
                root.GetProperty("rtlSha256").ValueKind == JsonValueKind.Null));
        return $"{scope}\nCore selected {choice.Selection} · ≤ {choice.PhysicalMaximumEnabledEdges} enabled edges" +
            $"\nArchitecture {choice.ArchitectureCheckpointSha256}\nHWIR checkpoint {choice.HwirCheckpointSha256}" +
            $"\nHWIR {choice.HwirSha256}\nRTL {Text(root,"rtlSha256") ?? "unavailable"}";
    }
}