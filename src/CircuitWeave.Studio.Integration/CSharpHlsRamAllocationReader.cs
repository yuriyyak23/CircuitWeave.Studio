using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamUnitTiming(int ResultLatency, int Occupancy, int IssueInterval);
public sealed record StudioRamUnitUse(string Result, string OriginalNode, int Phase, string Left, string Right,
    string? LeftMux, string? RightMux, IReadOnlyList<string> Consumers);
public sealed record StudioRamSharedUnit(string Id, int Width, bool Signed, string? Opcode,
    StudioRamUnitTiming? Timing, IReadOnlyList<StudioRamUnitUse> Uses);
public sealed record StudioRamRegisterBank(string Target, int Ordinal, int Elements);
public sealed record StudioRamAllocation(string BirSha256, string? Opcode,
    IReadOnlyList<int> Phases, IReadOnlyList<StudioRamRegisterBank> Banks, IReadOnlyList<StudioRamSharedUnit> Units);
public sealed record StudioRamMetrics(string BirSha256, string HwirSha256, string? SharedOpcode,
    int Operations, int SharedUnits, int OperandMuxes, int Registers);
public sealed record StudioRamArchitecture(string Profile, string RamBirSha256, string Strategy,
    string? SharedOpcode, string RequestSha256, string SnapshotSha256, string HwirSha256, string? RtlSha256,
    StudioRamAllocation Allocation, StudioRamMetrics Metrics, IReadOnlyList<StudioRamMultiCycleUnit> MultiCycleUnits);
public sealed record StudioRamMultiCycleUse(string Result, int Launch, int Low, int High, int Commit);
public sealed record StudioRamMultiCycleUnit(string Id, StudioRamUnitTiming Timing, string ResultRegister,
    IReadOnlyList<StudioRamMultiCycleUse> Uses);

/// <summary>Reads compiler-owned RAM allocation and architecture lineage artifacts. This projection is diagnostic metadata only.</summary>
public static class CSharpHlsRamAllocationReader
{
    private const int MaximumBytes = 2 * 1024 * 1024;
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 32, AllowDuplicateProperties = false };

    public static StudioRamArchitecture Read(ReadOnlyMemory<byte> allocationBytes, ReadOnlyMemory<byte> lineageBytes,
        string requestSha256, string snapshotSha256, string hwirSha256, string? rtlSha256, string? approvedOpcode)
    {
        if (allocationBytes.Length is < 1 or > MaximumBytes || lineageBytes.Length is < 1 or > 64 * 1024 ||
            !Digest(requestSha256) || !Digest(snapshotSha256) || !Digest(hwirSha256) ||
            rtlSha256 is not null && !Digest(rtlSha256) || approvedOpcode is { Length: > 64 })
            throw new InvalidDataException("Invalid RAM allocation artifact bounds or pins.");
        using var allocationDoc = JsonDocument.Parse(allocationBytes, Options);
        using var lineageDoc = JsonDocument.Parse(lineageBytes, Options);
        var a = allocationDoc.RootElement;
        var l = lineageDoc.RootElement;
        RequireObject(a, "Invalid RAM allocation artifact.");
        RequireObject(l, "Invalid RAM architecture lineage.");
        if (Text(a, "schema") != "circuitweave.ram-allocation/v1" ||
            Text(l, "schema") != "circuitweave.ram-architecture-lineage/v1" ||
            Text(l, "profile") != "hwp-clocked-transaction-fsm-v1" ||
            !Same(Text(a, "requestSha256"), requestSha256) || !Same(Text(l, "requestSha256"), requestSha256) ||
            !Same(Text(a, "snapshotSha256"), snapshotSha256) || !Same(Text(l, "snapshotSha256"), snapshotSha256) ||
            !Same(Text(a, "hwirSha256"), hwirSha256) || !Same(Text(l, "hwirSha256"), hwirSha256) ||
            !NullableSame(Text(a, "rtlSha256"), rtlSha256) || !NullableSame(Text(l, "rtlSha256"), rtlSha256))
            throw new InvalidDataException("RAM allocation artifacts differ from approved pins.");

        JsonElement allocation = a.GetProperty("allocation");
        JsonElement metrics = a.GetProperty("metrics");
        RequireObject(allocation, "Missing RAM allocation plan.");
        RequireObject(metrics, "Missing RAM architecture metrics.");
        string bir = RequiredDigest(Text(allocation, "birSha256"));
        string lineageBir = RequiredDigest(Text(l, "ramBirSha256"));
        string? opcode = allocation.GetProperty("opcode").GetString();
        string? sharedOpcode = metrics.GetProperty("sharedOpcode").GetString();
        string strategy = Text(l, "strategy") ?? throw new InvalidDataException("Missing RAM strategy.");
        if (!Same(bir, lineageBir) || !Same(RequiredDigest(Text(metrics, "birSha256")), bir) ||
            !Same(RequiredDigest(Text(metrics, "hwirSha256")), hwirSha256) ||
            opcode != sharedOpcode || opcode != l.GetProperty("sharedOpcode").GetString() ||
            opcode != approvedOpcode || opcode is not (null or "add" or "mul" or "add,mul" or "mul3") ||
            strategy is not ("DedicatedFsm" or "TemporalSharing") ||
            (strategy == "DedicatedFsm") != (opcode is null))
            throw new InvalidDataException("RAM allocation identity or strategy is inconsistent.");

        var phases = System.Array.AsReadOnly(Array(allocation, "phases", 4096).Select(p => Positive(p, "phase")).ToArray());
        if (phases.Count is < 2 or > 64 || !phases.SequenceEqual(Enumerable.Range(1, phases.Count)))
            throw new InvalidDataException("RAM allocation phases are empty or duplicated.");
        var banks = new List<StudioRamRegisterBank>();
        foreach (var row in Array(allocation, "banks", 4096))
        {
            string target = RequiredText(row, "target", 512);
            int ordinal = PositiveOrZero(row, "ordinal");
            int elements = Positive(row, "elements");
            banks.Add(new(target, ordinal, elements));
        }
        if (banks.Count == 0 || banks.Select(x => x.Ordinal).Distinct().Count() != banks.Count ||
            banks.Select(x => x.Target).Distinct(StringComparer.Ordinal).Count() != banks.Count)
            throw new InvalidDataException("RAM allocation banks are empty or duplicated.");

        var units = new List<StudioRamSharedUnit>();
        foreach (var row in Array(allocation, "units", 4096))
        {
            string id = RequiredText(row, "id", 512);
            int width = Positive(row, "width");
            bool signed = Bool(row, "signed");
            string? unitOpcode = Text(row, "opcode") ?? opcode;
            StudioRamUnitTiming? timing = row.TryGetProperty("timing", out var t) && t.ValueKind != JsonValueKind.Null
                ? new(Positive(t, "resultLatency"), Positive(t, "occupancy"), Positive(t, "issueInterval")) : null;
            var uses = new List<StudioRamUnitUse>();
            foreach (var use in Array(row, "uses", 4096))
            {
                string result = RequiredText(use, "result", 512);
                int phase = PositiveOrZero(use, "phase");
                string original = RequiredText(use, "originalNode", 512);
                if (!phases.Contains(phase)) throw new InvalidDataException("Unknown RAM phase.");
                var consumer = Array(use, "consumers", 4096).Select(x => BoundedString(x, 512)).ToArray();
                // Launch windows are compiler serialized alongside each multi-cycle use.
                uses.Add(new(result, original, phase, RequiredText(use, "left", 512), RequiredText(use, "right", 512),
                    OptionalText(use, "leftMux", 512), OptionalText(use, "rightMux", 512), System.Array.AsReadOnly(consumer)));
            }
            if (uses.Count < 2 || uses.Select(x => x.Result).Distinct(StringComparer.Ordinal).Count() != uses.Count ||
                !uses.Select(x => x.Phase).SequenceEqual(uses.Select(x => x.Phase).Distinct().Order()))
                throw new InvalidDataException("RAM shared unit uses are empty or duplicated.");
            units.Add(new(id, width, signed, unitOpcode, timing, uses.AsReadOnly()));
        }
        if (opcode == "add,mul" && units.Select(u => u.Opcode).Distinct().Count() != 2 ||
            units.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != units.Count ||
            units.Any(x => opcode is null || x.Opcode is null || (opcode switch { "mul3" => x.Opcode != "mul" || x.Timing != new StudioRamUnitTiming(3, 3, 4), "add,mul" => x.Opcode is not ("add" or "mul") || x.Timing is not null, _ => x.Opcode != opcode || x.Timing is not null })))
            throw new InvalidDataException("RAM allocation unit identities or opcodes are inconsistent.");
        var plan = new StudioRamAllocation(bir, opcode, phases, banks.AsReadOnly(), units.AsReadOnly());

        var metricsModel = new StudioRamMetrics(bir, hwirSha256, sharedOpcode,
            NonNegative(metrics, "operations"), NonNegative(metrics, "sharedUnits"),
            NonNegative(metrics, "operandMuxes"), NonNegative(metrics, "registers"));
        if (metricsModel.SharedUnits != units.Count || (opcode is null && metricsModel.SharedUnits != 0) ||
            opcode is not null && metricsModel.SharedUnits == 0)
            throw new InvalidDataException("RAM allocation units disagree with architecture metrics.");

        var launches = units.Where(unit => unit.Timing is not null).SelectMany(unit => unit.Uses)
            .Select(use => use.Phase).Distinct().Order().Select((phase, index) => (phase, index))
            .ToDictionary(item => item.phase, item => phases.Count + 1 + 3 * item.index);
        var multi = new List<StudioRamMultiCycleUnit>();
        foreach (var row in Array(a, "multiCycleUnits", 4096))
        {
            string id = RequiredText(row, "id", 512);
            var timing = row.GetProperty("timing");
            var unitTiming = new StudioRamUnitTiming(Positive(timing, "resultLatency"), Positive(timing, "occupancy"), Positive(timing, "issueInterval"));
            string resultRegister = RequiredText(row, "resultRegister", 512);
            var uses = Array(row, "uses", 4096).Select(use => new StudioRamMultiCycleUse(
                RequiredText(use, "result", 512), PositiveOrZero(use, "launch"), PositiveOrZero(use, "low"),
                PositiveOrZero(use, "high"), PositiveOrZero(use, "commit"))).ToArray();
            if (uses.Length == 0 || uses.Any(x => x.Low != x.Launch + 1 || x.High != x.Launch + 2 ||
                !launches.TryGetValue(x.Commit, out int launch) || x.Launch != launch))
                throw new InvalidDataException("Invalid multi-cycle RAM use window.");
            multi.Add(new(id, unitTiming, resultRegister, System.Array.AsReadOnly(uses)));
        }
        if (multi.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != multi.Count ||
            multi.Any(x => !units.Any(u => u.Id == x.Id && u.Timing == x.Timing &&
                u.Uses.Select(use => use.Result).Order(StringComparer.Ordinal).SequenceEqual(
                    x.Uses.Select(use => use.Result).Order(StringComparer.Ordinal), StringComparer.Ordinal))))
            throw new InvalidDataException("Multi-cycle RAM records do not match allocation units.");
        var timedUnits = units.Where(x => x.Timing is not null).Select(x => x.Id).Order(StringComparer.Ordinal);
        if (!timedUnits.SequenceEqual(multi.Select(x => x.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("RAM multi-cycle records are incomplete.");
        return new(Text(l, "profile")!, lineageBir, strategy, opcode, requestSha256.ToLowerInvariant(),
            snapshotSha256.ToLowerInvariant(), hwirSha256.ToLowerInvariant(), rtlSha256?.ToLowerInvariant(), plan,
            metricsModel, multi.AsReadOnly());
    }

    public static void BindHardware(StudioRamArchitecture architecture, StudioRamLoopWitness loop,
        JsonElement module, JsonElement completion)
    {
        var nodes = module.GetProperty("nodes").EnumerateArray()
            .ToDictionary(n => RequiredText(n, "id", 1024), StringComparer.Ordinal);
        JsonElement Node(string id, string kind) => nodes.TryGetValue(id, out var node) && Text(node, "kind") == kind
            ? node : throw new InvalidDataException("RAM witness references a missing or incompatible " + kind + " node.");
        var metrics = architecture.Metrics;
        if (loop.Clock != Text(completion, "clockDomain") || loop.Enable != Text(completion, "enableSignal") ||
            Text(Node(loop.CompareNode, "op"), "opcode") != "lt_signed" ||
            Text(Node(loop.IncrementNode, "op"), "opcode") != "add" ||
            Text(Node("cw_done", "register"), "nextValue") != loop.CompletionEdge ||
            nodes.Values.Count(n => Text(n, "kind") == "op") != metrics.Operations ||
            nodes.Values.Count(n => Text(n, "kind") == "register") != metrics.Registers ||
            nodes.Keys.Count(id => id.StartsWith("cw_ram_shared_fu", StringComparison.Ordinal)) != metrics.SharedUnits ||
            nodes.Keys.Count(id => id.StartsWith("cw_ram_share_operand_", StringComparison.Ordinal)) != metrics.OperandMuxes)
            throw new InvalidDataException("RAM control or resource counts differ from pinned HWIR.");
        _ = Node(loop.InductionRegister, "register");
        _ = Node(loop.CompletionEdge, "mux");
        if (architecture.Allocation.Banks.Sum(b => (long)b.Elements) !=
            nodes.Keys.Count(id => id.StartsWith("cw_mem_", StringComparison.Ordinal)))
            throw new InvalidDataException("RAM bank inventory differs from pinned HWIR.");
        foreach (var bank in architecture.Allocation.Banks)
            for (int i = 0; i < bank.Elements; i++)
                if (Positive(Node($"cw_mem_{bank.Ordinal}_{i}", "register").GetProperty("type"), "width") != 8)
                    throw new InvalidDataException("RAM bank width differs from the supported byte profile.");
        var timed = architecture.MultiCycleUnits.ToDictionary(u => u.Id, StringComparer.Ordinal);
        var muxes = new HashSet<string>(StringComparer.Ordinal);
        var results = new HashSet<string>(StringComparer.Ordinal);
        foreach (var unit in architecture.Allocation.Units)
        {
            var op = Node(unit.Id, "op");
            if (Text(op, "opcode") != unit.Opcode || Positive(op.GetProperty("resultType"), "width") != unit.Width)
                throw new InvalidDataException("RAM functional unit differs from pinned HWIR.");
            JsonElement type = op.GetProperty("resultType");
            if (timed.TryGetValue(unit.Id, out var cycle))
            {
                if (cycle.ResultRegister != unit.Id.Replace("shared_fu", "mul_result", StringComparison.Ordinal))
                    throw new InvalidDataException("Unexpected multiplier result register.");
                type = Node(cycle.ResultRegister, "register").GetProperty("type");
            }
            if (Positive(type, "width") != unit.Width || Text(type, "signedness") != (unit.Signed ? "Signed" : "Unsigned"))
                throw new InvalidDataException("RAM unit result type differs from pinned HWIR.");
            var windows = cycle?.Uses.ToDictionary(w => w.Result, StringComparer.Ordinal);
            for (int i = 0; i < unit.Uses.Count; i++)
            {
                var use = unit.Uses[i];
                var window = windows?[use.Result];
                if (!results.Add(use.Result) || window is not null && window.Commit != use.Phase)
                    throw new InvalidDataException("RAM use has a duplicate result or different commit phase.");
                if (i == 0 && use.LeftMux is null && use.RightMux is null) continue;
                string condition = $"cw_pc_{window?.Launch ?? use.Phase}";
                if (i == 0 || use.LeftMux is null || use.RightMux is null ||
                    !muxes.Add(use.LeftMux) || !muxes.Add(use.RightMux) ||
                    Text(Node(use.LeftMux, "mux"), "condition") != condition ||
                    Text(Node(use.RightMux, "mux"), "condition") != condition)
                    throw new InvalidDataException("RAM operand mux differs from the allocation phase.");
            }
        }
        if (muxes.Count != metrics.OperandMuxes)
            throw new InvalidDataException("Incomplete RAM operand mux inventory.");
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string RequiredDigest(string? value) => Digest(value) ? value! : throw new InvalidDataException("Invalid RAM digest.");
    private static bool Same(string? x, string? y) => x is not null && y is not null && StringComparer.OrdinalIgnoreCase.Equals(x, y);
    private static bool NullableSame(string? x, string? y) => x is null ? y is null : Same(x, y);
    private static void RequireObject(JsonElement x, string message) { if (x.ValueKind != JsonValueKind.Object) throw new InvalidDataException(message); }
    private static string? Text(JsonElement x, string name) => x.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    private static string RequiredText(JsonElement x, string name, int limit) => Text(x, name) is { Length: > 0 } s && s.Length <= limit && !s.Any(char.IsControl) ? s : throw new InvalidDataException("Invalid RAM field " + name + ".");
    private static string? OptionalText(JsonElement x, string name, int limit) => !x.TryGetProperty(name, out var p) || p.ValueKind == JsonValueKind.Null ? null : BoundedString(p, limit);
    private static string BoundedString(JsonElement x, int limit) => x.ValueKind == JsonValueKind.String && x.GetString() is { Length: <= 512 } s && !s.Any(char.IsControl) ? s : throw new InvalidDataException("Invalid RAM string.");
    private static bool Bool(JsonElement x, string name) => x.TryGetProperty(name, out var p) && (p.ValueKind == JsonValueKind.True || p.ValueKind == JsonValueKind.False) ? p.GetBoolean() : throw new InvalidDataException("Invalid RAM boolean.");
    private static int Positive(JsonElement x, string name) => x.TryGetProperty(name, out var p) && p.TryGetInt32(out int n) && n > 0 ? n : throw new InvalidDataException("Invalid RAM integer " + name + ".");
    private static int PositiveOrZero(JsonElement x, string name) => x.TryGetProperty(name, out var p) && p.TryGetInt32(out int n) && n >= 0 ? n : throw new InvalidDataException("Invalid RAM integer " + name + ".");
    private static int NonNegative(JsonElement x, string name) => PositiveOrZero(x, name);
    private static IEnumerable<JsonElement> Array(JsonElement x, string name, int max) => x.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() <= max ? p.EnumerateArray() : throw new InvalidDataException("Invalid RAM array " + name + ".");
}
