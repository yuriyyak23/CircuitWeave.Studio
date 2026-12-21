using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Correlates Core's decision with an admitted structural report. Replay still requires checked stage bytes.</summary>
public static class StudioRankedRamReader
{
    internal static void RequireFields(JsonElement root) =>
        StudioArchitectureCapabilities.Fields(root, "schema status searchStatus reason requestSha256 snapshotSha256 " +
            "producerImageSha256 producerSourceSnapshotSha256 birCheckpointSha256 priorities objectives maximumEnabledEdges " +
            "maximumInitiationInterval operatorBudget executionModel timingUnit birSha256 banks loop requestedSelections " +
            "structuralRows rejected pareto selected invocation diagnostics stages hwirSha256 rtlSha256 partialHwir " +
            "evidenceScope verification targetMeasurements publication policy");

    // Ranked v1 serializes CompilationStage and CompilationStageStatus as numbers.
    // The transition reader uses named stages and is not wire-compatible here.
    private static void RequireStages(JsonElement root, string outcome)
    {
        JsonElement stages = root.GetProperty("stages");
        if (outcome == "Refused" && stages.ValueKind == JsonValueKind.Null) return;
        if (outcome is not ("CandidateOnly" or "BackendFailed") ||
            stages.ValueKind != JsonValueKind.Array || stages.GetArrayLength() != 7)
            throw new InvalidDataException("Invalid ranked compilation stage inventory.");
        const int notRun = 0, completed = 1, refused = 2;
        int index = 0;
        foreach (JsonElement row in stages.EnumerateArray())
        {
            StudioArchitectureCapabilities.Fields(row, "stage status message");
            if (row.GetProperty("stage") is not { ValueKind: JsonValueKind.Number } stage ||
                !stage.TryGetInt32(out int ordinal) || ordinal != index ||
                row.GetProperty("message").ValueKind != JsonValueKind.String ||
                row.GetProperty("status") is not { ValueKind: JsonValueKind.Number } status ||
                !status.TryGetInt32(out int value))
                throw new InvalidDataException("Malformed ranked compilation stage.");
            bool matches = index switch
            {
                0 or 1 => value is notRun or completed, // binding and symbol resolution
                2 or 3 => value == completed, // admission and HWIR validation
                4 => value == (outcome == "CandidateOnly" ? completed : refused),
                _ => value == notRun // independent verification and evidence promotion
            };
            if (!matches) throw new InvalidDataException("Ranked stages contradict the compilation outcome.");
            index++;
        }
    }

    // Reopen has no live v3 baseline. Check the producer inventory and selected
    // checkpoint against the closed structural types without choosing a fallback.
    internal static (string Summary, string ParentIntentSha256, StudioRamStructuralReport.Variant Selected,
        ImmutableArray<StudioRamVariantMetricV1> Metrics) ValidatePublishedInventory(JsonElement root)
    {
        static void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool valid)
        {
            if (!valid) throw new InvalidDataException("Inconsistent saved RAM ranking inventory.");
        }
        T Read<T>(string field) where T : class => StudioRamStructuralReport.DecodeField<T>(root.GetProperty(field));
        int? Limit(string key) => root.GetProperty(key) is { ValueKind: JsonValueKind.Null } ? null : root.GetProperty(key).GetInt32();
        RequireStages(root, "CandidateOnly");
        StudioRamBudget? budget = root.GetProperty("operatorBudget").ValueKind == JsonValueKind.Null ? null : Read<StudioRamBudget>("operatorBudget");
        int policyCount = root.GetProperty("requestedSelections").GetArrayLength();
        Check(policyCount is >= 4 and <= 259 &&
            root.GetProperty("structuralRows").GetArrayLength() + root.GetProperty("rejected").GetArrayLength() == policyCount &&
            root.GetProperty("priorities").GetArrayLength() is >= 1 and <= 6 &&
            root.GetProperty("objectives").GetArrayLength() == Objectives.Length);
        string[] policies = Read<string[]>("requestedSelections");
        Check(policies.All(p => p is { Length: > 0 and <= 128 }));
        StudioRamIntent intent = new StudioRamIntent([.. policies], budget, Limit("maximumEnabledEdges"), Limit("maximumInitiationInterval"));
        intent.Validate();
        Dictionary<string, int> pending = policies.Select((selection, ordinal) => (selection, ordinal))
            .ToDictionary(item => item.selection, item => item.ordinal, StringComparer.Ordinal);
        int previous = -1;
        StudioRamStructuralReport.LoopWitness loop = Read<StudioRamStructuralReport.LoopWitness>("loop");
        StudioRamStructuralReport.Bank[] banks = Read<StudioRamStructuralReport.Bank[]>("banks");
        Check(loop.MaximumIterations > 0 && loop.BirSha256 == root.GetProperty("birSha256").GetString() &&
            !loop.Phases.IsDefault && !loop.Banks.IsDefault && banks.Length is >= 1 and <= 4);
        // Ranked v1 omits the field inventory. Only the bank and loop layout is available here.
        StudioRamStructuralReport.ValidateLayout(loop, [.. banks], []);
        StudioRamStructuralReport.Row[] rows = Read<StudioRamStructuralReport.Row[]>("structuralRows");
        StudioRamStructuralReport.Variant selected = Read<StudioRamStructuralReport.Variant>("selected");
        StudioRamStructuralReport.Front front = Read<StudioRamStructuralReport.Front>("pareto");
        string[] priorities = Read<string[]>("priorities");
        StudioRamStructuralReport.Metric[] objectives = Read<StudioRamStructuralReport.Metric[]>("objectives");
        Check(objectives.All(m => m is not null) && objectives.Select(m => m.Name).SequenceEqual(Objectives) &&
            objectives.Select(m => m.Unit).SequenceEqual(Units) &&
            priorities.Length > 0 && priorities.Distinct(StringComparer.Ordinal).Count() == priorities.Length &&
            priorities.All(Objectives.Contains) && front.Direction == "Minimize" && front.Objectives.SequenceEqual(Objectives));
        Check(StudioRamStructuralReport.ValidVariant(selected, root.GetProperty("birCheckpointSha256").GetString()!,
            root.GetProperty("birSha256").GetString()!) && StudioRamStagedPolicy.Parse(selected.Selection) is not null);
        Check(rows.Length <= policies.Length && !front.Selections.IsDefault && front.Selections.Length <= rows.Length &&
            selected.LogicalMaximumEnabledEdges == loop.MaximumEnabledEdges);
        StringBuilder inventory = new System.Text.StringBuilder();
        HashSet<string> pareto = front.Selections.ToHashSet(StringComparer.Ordinal);
        foreach (StudioRamStructuralReport.Row row in rows)
        {
            Check(row is { PhysicalOperators: { Add: >= 0, Mul: >= 0 }, Timing.MaximumEnabledEdges: > 0,
                DeclaredInitiationIntervalCeilingEnabledEdges: > 0 } &&
                (budget is null || budget.Allows(row.PhysicalOperators)) &&
                !(row.Timing.MaximumEnabledEdges > intent.MaximumEnabledEdges) &&
                !(row.DeclaredInitiationIntervalCeilingEnabledEdges > intent.MaximumInitiationInterval));
            previous = StudioRamStructuralReportV3.ConsumeInOrder(pending, row.Selection, previous);
            StudioRamStructuralReportV3.ValidateRow(row, loop, banks);
            inventory.AppendLine($"{row.Selection} · {(pareto.Contains(row.Selection) ? "Pareto" : "feasible")} · " +
                $"HWIR nodes {row.HwirNodes} · muxes {row.Muxes} · phases {row.PhysicalPhases} · " +
                $"add {row.PhysicalOperators.Add} · mul {row.PhysicalOperators.Mul} · " +
                $"{row.Timing.MinimumEnabledEdges}–{row.Timing.MaximumEnabledEdges} enabled edges · " +
                $"declared II ceiling {row.DeclaredInitiationIntervalCeilingEnabledEdges} enabled edges");
            if (row.Selection == selected.Selection)
                Check(row.Metrics == selected.Metrics && row.Timing.MaximumEnabledEdges == selected.PhysicalMaximumEnabledEdges);
        }
        Check(front.Selections.Contains(selected.Selection) &&
            StudioRamStructuralReportV3.MatchesFront(rows, front.Selections));
        RequireConsistentChoice(rows, front.Selections, priorities, selected.Selection);
        previous = -1;
        foreach (StudioRamStructuralReport.Refusal? item in Read<StudioRamStructuralReport.Refusal[]>("rejected"))
        {
            Check(item is not null && !string.IsNullOrWhiteSpace(item.Reason));
            previous = StudioRamStructuralReportV3.ConsumeInOrder(pending, item.Selection, previous);
            Check(item.ReasonCode switch
            {
                "plannedMinimumExceeded" or "hwirBudgetExceeded" => budget is not null && item.Available == budget &&
                    item.Required is { Add: >= 0, Mul: >= 0 } required && !budget.Allows(required) &&
                    item.IsLowerBound == (item.ReasonCode == "plannedMinimumExceeded"),
                "declaredTimingExceeded" when intent.MaximumEnabledEdges is null && intent.MaximumInitiationInterval is null => false,
                "declaredTimingExceeded" or "channelUnavailable" or "atomicWriteLanesExceeded" or "searchExhausted" =>
                    !item.IsLowerBound && item.Required is null && item.Available is null,
                _ => false
            });
        }
        Check(pending.Count == 0);
        return (inventory.ToString(), intent.IntentSha256(), selected,
            StudioRamVariantComparisonReaderV1.ProjectMetrics(
                rows.Single(row => row.Selection == selected.Selection), objectives));
    }

    private static readonly string[] Objectives = ["hwirNodes", "operations", "registers", "muxes",
        "maximumEnabledEdges", "declaredInitiationIntervalCeilingEnabledEdges"];
    private static readonly string[] Units = ["nodes", "operations", "registers", "muxes", "enabledEdges", "enabledEdges"];

    // Validate Core OrderFront on the admitted frontier only. Ties use the
    // ordinal selection name, not the position in the requested inventory.
    private static void RequireConsistentChoice(IReadOnlyList<StudioRamStructuralReport.Row> rows,
        ImmutableArray<string> frontier, string[] priorities, string selection)
    {
        HashSet<string> members = frontier.ToHashSet(StringComparer.Ordinal);
        int[] columns = priorities.Select(name => Array.IndexOf(Objectives, name)).ToArray();
        StudioRamStructuralReport.Row? chosen = rows.FirstOrDefault(row => row.Selection == selection);
        if (chosen is null || !members.Contains(selection) || columns.Any(column => column < 0))
            throw new InvalidDataException("Ranked choice is outside the structural inventory.");
        int[] expected = StudioRamStructuralReportV3.StructuralCosts(chosen);
        foreach (StudioRamStructuralReport.Row row in rows)
        {
            if (row.Selection == selection || !members.Contains(row.Selection)) continue;
            int[] costs = StudioRamStructuralReportV3.StructuralCosts(row);
            int comparison = 0;
            foreach (int column in columns)
            {
                comparison = costs[column].CompareTo(expected[column]);
                if (comparison != 0) break;
            }
            if (comparison < 0 || comparison == 0 && string.CompareOrdinal(row.Selection, selection) < 0)
                throw new InvalidDataException("Ranked choice conflicts with the approved priority order.");
        }
    }

    public sealed record Result(string Summary, StudioRamStructuralReport.Variant? Candidate = null,
        string? RtlSha256 = null);

    public static string Describe(ReadOnlyMemory<byte> bytes, int exitCode, string request, string snapshot,
        string image, string source, string checkpoint, StudioRamIntent intent, string priorities, StudioRamStructuralReportV3 baseline)
        => Read(bytes, exitCode, request, snapshot, image, source, checkpoint, intent, priorities, baseline).Summary;

    public static Result Read(ReadOnlyMemory<byte> bytes, int exitCode, string request, string snapshot,
        string image, string source, string checkpoint, StudioRamIntent intent, string priorities, StudioRamStructuralReportV3 baseline)
    {
        intent.Validate();
        if (bytes.Length is < 1 or > 8 * 1024 * 1024)
            throw new InvalidDataException("Ranked report exceeds its byte bound.");
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement root = doc.RootElement;
        RequireFields(root);
        static string? Text(JsonElement e, string key) =>
            e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static bool Digest(string? s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigitLower);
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
        string[] objectives = Objectives;
        string[] order = priorities.Split(',');
        Require(order.Length > 0 && order.Length <= objectives.Length &&
            order.Distinct(StringComparer.Ordinal).Count() == order.Length &&
            order.All(objectives.Contains) &&
            root.GetProperty("priorities").EnumerateArray().Select(x => x.GetString()).SequenceEqual(order));
        string[] units = Units;
        JsonElement[] reportedObjectives = root.GetProperty("objectives").EnumerateArray().ToArray();
        foreach (JsonElement metric in reportedObjectives) StudioArchitectureCapabilities.Fields(metric, "name unit");
        Require(reportedObjectives.Select(x => Text(x, "name")).SequenceEqual(objectives) &&
            reportedObjectives.Select(x => Text(x, "unit")).SequenceEqual(units));
        static int? Number(JsonElement e, string name) =>
            e.GetProperty(name) is { ValueKind: JsonValueKind.Null } ? null : e.GetProperty(name).GetInt32();
        Require(Number(root, "maximumEnabledEdges") == intent.MaximumEnabledEdges &&
            Number(root, "maximumInitiationInterval") == intent.MaximumInitiationInterval);
        JsonElement budget = root.GetProperty("operatorBudget");
        Require(JsonElement.DeepEquals(budget, JsonSerializer.SerializeToElement(intent.Budget, JsonSerializerOptions.Web)));
        string status = Text(root, "status") ?? "";
        RequireStages(root, status);
        string? search = Text(root, "searchStatus");
        Require(status switch
        {
            "CandidateOnly" => exitCode == 0 && search == "Feasible" && Text(root, "reason") == "candidateFound",
            "BackendFailed" => exitCode == 2 && search == "BackendFailed",
            "Refused" => exitCode == 2 && search is "ProvenInfeasible" or "SearchExhausted" or "Unsupported",
            _ => false
        });
        JsonElement selected = root.GetProperty("selected");
        JsonElement rows = root.GetProperty("structuralRows");
        string scope = $"Ranked RAM · {status} · {search} · {Text(root, "reason")}\nPriorities {priorities}\nPublication, verification and target measurements NotRun";
        if (search == "ProvenInfeasible")
        {
            Require(rows.ValueKind == JsonValueKind.Array && Text(root, "reason") == "enumeratedPlanLowerBounds" &&
                !baseline.Rejected.IsEmpty && baseline.Rejected.All(item =>
                    item.IsLowerBound || item.AtomicWriteDemand is not null));
            scope += "\nCore reports infeasibility for the enumerated implementations only.";
        }
        else if (search == "SearchExhausted")
        {
            Require(Text(root, "reason") == (rows.ValueKind == JsonValueKind.Null
                ? "timeBudgetExceeded" : "noFeasiblePlanFound"));
            scope += "\nFeasibility unresolved. No proof of infeasibility.";
        }
        if (rows.ValueKind == JsonValueKind.Null)
        {
            Require(status is "Refused" or "BackendFailed" &&
                new[] { "selected", "birSha256", "banks", "loop", "requestedSelections", "rejected", "pareto", "rtlSha256" }
                    .All(name => root.GetProperty(name).ValueKind == JsonValueKind.Null));
            string? partial = root.GetProperty("partialHwir").GetString();
            string? hwir = root.GetProperty("hwirSha256").GetString();
            Require(status == "Refused" ? partial is null && hwir is null :
                root.GetProperty("invocation").GetGuid() != Guid.Empty &&
                (partial is null || Digest(partial)) && (hwir is null || Digest(hwir)) &&
                (partial is null || hwir is null || partial == hwir));
            return new(scope + "\nNo completed search inventory" +
                (partial is null ? "" : $"\nPartial HWIR {partial} · replay unavailable"));
        }
        Require(baseline.RequestSha256 == request && baseline.SnapshotSha256 == snapshot &&
            baseline.BirCheckpointSha256 == checkpoint && baseline.BirSha256 == Text(root,"birSha256") &&
            root.GetProperty("requestedSelections").EnumerateArray().Select(x => x.GetString()).SequenceEqual(intent.Policies) &&
            rows.GetArrayLength() == baseline.StructuralRows.Length &&
            baseline.RequestedSelections.SequenceEqual(intent.Policies) && baseline.Budget == intent.Budget &&
            baseline.MaximumEnabledEdges == intent.MaximumEnabledEdges &&
            baseline.MaximumInitiationInterval == intent.MaximumInitiationInterval &&
            JsonElement.DeepEquals(root.GetProperty("banks"), JsonSerializer.SerializeToElement(baseline.Banks, JsonSerializerOptions.Web)) &&
            JsonElement.DeepEquals(root.GetProperty("loop"), JsonSerializer.SerializeToElement(baseline.Loop, JsonSerializerOptions.Web)));
        foreach ((JsonElement row, StudioRamStructuralReport.Row? prior) in rows.EnumerateArray().Zip(baseline.StructuralRows))
        {
            Require(JsonElement.DeepEquals(row, JsonSerializer.SerializeToElement(prior, JsonSerializerOptions.Web)));
        }
        JsonElement front = root.GetProperty("pareto");
        StudioArchitectureCapabilities.Fields(front, "direction objectives selections");
        Require(Text(front,"direction") == "Minimize" &&
            front.GetProperty("objectives").EnumerateArray().Select(x => x.GetString()).SequenceEqual(objectives) &&
            front.GetProperty("selections").EnumerateArray().Select(x => x.GetString()).SequenceEqual(baseline.Pareto.Selections) &&
            baseline.Pareto.Selections.Distinct(StringComparer.Ordinal).Count() == baseline.Pareto.Selections.Length &&
            root.GetProperty("rejected").EnumerateArray().Select(x => Text(x,"selection")).SequenceEqual(baseline.Rejected.Select(x => x.Selection)));
        // The ranked wire projects the structural refusal to six fields.
        // Compare that projection with the separately admitted structural report.
        foreach ((JsonElement wire, StudioRamRefusalV3? refusal) in root.GetProperty("rejected").EnumerateArray().Zip(baseline.Rejected))
        {
            JsonElement expected = JsonSerializer.SerializeToElement(new
            {
                selection = refusal.Selection, reason = refusal.Reason,
                required = refusal.Required, available = refusal.Available,
                reasonCode = refusal.ReasonCode, isLowerBound = refusal.IsLowerBound
            }, JsonSerializerOptions.Web);
            Require(JsonElement.DeepEquals(wire, expected));
        }
        string?[] inventory = rows.EnumerateArray().Select(x => Text(x, "selection"))
            .Concat(root.GetProperty("rejected").EnumerateArray().Select(x => Text(x, "selection"))).ToArray();
        Require(inventory.Length == intent.Policies.Length &&
            inventory.Distinct(StringComparer.Ordinal).Count() == inventory.Length &&
            baseline.Pareto.Selections.All(name => baseline.Variants.Any(v => v.Selection == name)) &&
            inventory.ToHashSet(StringComparer.Ordinal).SetEquals(intent.Policies));
        if (status == "Refused")
        {
            Require(selected.ValueKind == JsonValueKind.Null && baseline.Variants.IsEmpty &&
                root.GetProperty("rtlSha256").ValueKind == JsonValueKind.Null &&
                root.GetProperty("hwirSha256").ValueKind == JsonValueKind.Null &&
                root.GetProperty("partialHwir").ValueKind == JsonValueKind.Null);
            return new(scope);
        }
        StudioRamStructuralReport.Variant choice = baseline.Variants.SingleOrDefault(x => x.Selection == Text(selected,"selection"))
            ?? throw new InvalidDataException("Core selected a row outside the approved search.");
        RequireConsistentChoice(baseline.StructuralRows, baseline.Pareto.Selections, order, choice.Selection);
        Require(new[] { root.GetProperty("hwirSha256"), root.GetProperty("partialHwir") }.All(pin => pin.ValueKind == JsonValueKind.Null || pin.GetString() == choice.HwirSha256) &&
            JsonElement.DeepEquals(selected, JsonSerializer.SerializeToElement(choice, JsonSerializerOptions.Web)) &&
            baseline.Pareto.Selections.Contains(choice.Selection) &&
            (status == "CandidateOnly" ? Digest(Text(root,"rtlSha256")) && Text(root,"hwirSha256") == choice.HwirSha256 :
                root.GetProperty("rtlSha256").ValueKind == JsonValueKind.Null));
        Require(root.GetProperty("invocation").GetGuid() != Guid.Empty &&
            (status != "CandidateOnly" || root.GetProperty("partialHwir").ValueKind == JsonValueKind.Null));
        string summary = $"{scope}\nPareto {string.Join(", ", baseline.Pareto.Selections)}" +
            $"\nCore selected {choice.Selection} · ≤ {choice.PhysicalMaximumEnabledEdges} enabled edges" +
            $"\nArchitecture {choice.ArchitectureCheckpointSha256}\nHWIR checkpoint {choice.HwirCheckpointSha256}" +
            $"\nHWIR {choice.HwirSha256}\nRTL {Text(root,"rtlSha256") ?? "unavailable"}" +
            $"\nInvocation {root.GetProperty("invocation").GetGuid():D}";
        return status == "CandidateOnly" ? new(summary, choice, Text(root, "rtlSha256"))
            : new(summary + $"\nPartial HWIR {Text(root, "partialHwir") ?? "unavailable"}");
    }
}
