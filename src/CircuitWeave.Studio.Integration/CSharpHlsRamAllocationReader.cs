using System.Text.Json;
using System.Globalization;
using System.Collections.ObjectModel;

namespace CircuitWeave.Studio.Integration;

// Consumer projection of Core RamStagedPolicy. Recognizing a selector never grants execution.
public enum StudioRamRegisteredOperations { None, Add, Subtract, Multiply, AddAndMultiply }

public sealed record StudioRamStagedPolicy(int? WritePorts, StudioRamRegisteredOperations Registered)
{
    public int? ReadPorts => WritePorts.HasValue ? 1 : null;

    public static StudioRamStagedPolicy? Parse(string? selection)
    {
        if (selection is null || !selection.StartsWith("v1-", StringComparison.Ordinal)) return null;
        string tail = selection[3..];
        int? writes = null;
        if (tail is ['r', '1', 'w', >= '1' and <= '4', ..])
        {
            writes = tail[3] - '0';
            if (tail.Length == 4) return new(writes, StudioRamRegisteredOperations.None);
            if (tail[4] != '+') return null;
            tail = tail[5..];
        }
        return tail switch
        {
            "reg-add" => new(writes, StudioRamRegisteredOperations.Add),
            "reg-sub" => new(writes, StudioRamRegisteredOperations.Subtract),
            "reg-mul" => new(writes, StudioRamRegisteredOperations.Multiply),
            "reg-add,mul" => new(writes, StudioRamRegisteredOperations.AddAndMultiply),
            _ => null
        };
    }
}

public sealed record StudioRamUnitTiming(int ResultLatency, int Occupancy, int IssueInterval);
public sealed record StudioRamUnitUse(string Result, string OriginalNode, int Phase, string Left, string Right,
    string? LeftMux, string? RightMux, IReadOnlyList<string> Consumers)
{
    public int IssueOffset { get; internal init; }
    public string? ReadyAfter { get; internal init; }
}
public sealed record StudioRamSharedUnit(string Id, int Width, bool Signed, string? Opcode,
    StudioRamUnitTiming? Timing, IReadOnlyList<StudioRamUnitUse> Uses);
public sealed record StudioRamRegisterBank(string Target, int Ordinal, int Elements);
public sealed record StudioRamChannelCapacity(int Add, int Mul)
{
    public static StudioRamChannelCapacity? Parse(string? value)
    {
        if (value is null || !value.StartsWith("add", StringComparison.Ordinal)) return null;
        int separator = value.IndexOf(",mul", StringComparison.Ordinal);
        return separator > 3 && Count(value.AsSpan(3, separator - 3), out int add) &&
            Count(value.AsSpan(separator + 4), out int mul) ? new(add, mul) : null;

        static bool Count(ReadOnlySpan<char> text, out int count)
        {
            count = 0;
            if (text.IsEmpty || text[0] == '0') return false;
            foreach (char character in text)
                if (!char.IsAsciiDigit(character)) return false;
            return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out count);
        }
    }
}
public sealed record StudioRamChannelPool(string Opcode, int Width, bool Signed, int Capacity,
    int PeakConcurrentIssues, IReadOnlyList<string> ChannelIds);
public sealed record StudioRamUnitReservation(string UnitId, int Capacity, StudioRamUnitTiming Timing,
    int? StructuralMinimumIntraTransactionIssueGapEnabledEdges);
public sealed record StudioRamControlPhase(int Phase, string Block, string? TrueTarget, string? FalseTarget);
public sealed record StudioRamAllocation(string BirSha256, string? Opcode,
    IReadOnlyList<int> Phases, IReadOnlyList<StudioRamRegisterBank> Banks, IReadOnlyList<StudioRamSharedUnit> Units)
{
    public StudioRamChannelCapacity? ChannelCapacity { get; init; }
    public IReadOnlyList<StudioRamChannelPool>? ChannelPools { get; init; }
    public IReadOnlyList<StudioRamUnitReservation>? UnitReservations { get; init; }
    public IReadOnlyList<StudioRamControlPhase> ControlPhases { get; init; } = [];
}
public sealed record StudioRamMetrics(string BirSha256, string HwirSha256, string? SharedOpcode,
    int Operations, int SharedUnits, int OperandMuxes, int Registers);
public sealed record StudioRamArchitecture(string Profile, string RamBirSha256, string Strategy,
    string? SharedOpcode, string RequestSha256, string SnapshotSha256, string HwirSha256, string? RtlSha256,
    StudioRamAllocation Allocation, StudioRamMetrics Metrics, IReadOnlyList<StudioRamMultiCycleUnit> MultiCycleUnits)
{
    public string? AllocationSchema { get; init; }
    public string? LineageSchema { get; init; }
    public StudioRamMemorySchedule? MemorySchedule { get; init; }
    public StudioRamExecutionMap? ExecutionMap { get; init; }
    public string? ArchitectureCheckpointSha256 { get; init; }
    public string? HwirCheckpointSha256 { get; init; }
}
public sealed record StudioRamMultiCycleUse(string Result, int Launch, int Low, int High, int Commit);
public sealed record StudioRamMultiCycleUnit(string Id, StudioRamUnitTiming Timing, string ResultRegister,
    IReadOnlyList<StudioRamMultiCycleUse> Uses);

/// <summary>Reads compiler-owned RAM allocation and architecture lineage artifacts. This projection is diagnostic metadata only.</summary>
public static class CSharpHlsRamAllocationReader
{
    private const int MaximumBytes = 2 * 1024 * 1024;
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 32, AllowDuplicateProperties = false };

    public static bool SupportsPhysicalPolicy(string? policy) =>
        policy is null or "add" or "sub" or "mul" or "and" or "or" or "xor" or "add,mul" or "mul3" ||
        StudioRamChannelCapacity.Parse(policy) is not null || StudioRamStagedPolicy.Parse(policy) is not null;

    public static StudioRamArchitecture Read(ReadOnlyMemory<byte> allocationBytes, ReadOnlyMemory<byte> lineageBytes,
        string requestSha256, string snapshotSha256, string hwirSha256, string? rtlSha256, string? approvedOpcode)
        => ParsePlan(allocationBytes, lineageBytes, requestSha256, snapshotSha256, hwirSha256, rtlSha256,
            approvedOpcode, bindHardware: false);

    // A single registered use has no steering mux witness. Never return such a
    // plan to a caller that has only the allocation and lineage sidecars.
    public static StudioRamArchitecture ReadBound(ReadOnlyMemory<byte> allocationBytes, ReadOnlyMemory<byte> lineageBytes,
        string requestSha256, string snapshotSha256, string hwirSha256, string? rtlSha256, string? approvedOpcode,
        StudioRamLoopWitness loop, JsonElement module, JsonElement completion)
    {
        StudioRamArchitecture architecture = ParsePlan(allocationBytes, lineageBytes, requestSha256, snapshotSha256,
            hwirSha256, rtlSha256, approvedOpcode, bindHardware: true);
        BindHardware(architecture, loop, module, completion);
        return architecture;
    }

    private static StudioRamArchitecture ParsePlan(ReadOnlyMemory<byte> allocationBytes, ReadOnlyMemory<byte> lineageBytes,
        string requestSha256, string snapshotSha256, string hwirSha256, string? rtlSha256, string? approvedOpcode,
        bool bindHardware)
    {
        if (allocationBytes.Length is < 1 or > MaximumBytes || lineageBytes.Length is < 1 or > 64 * 1024 ||
            !Digest(requestSha256) || !Digest(snapshotSha256) || !Digest(hwirSha256) ||
            rtlSha256 is not null && !Digest(rtlSha256) || approvedOpcode is { Length: > 64 })
            throw new InvalidDataException("Invalid RAM allocation artifact bounds or pins.");
        using JsonDocument allocationDoc = JsonDocument.Parse(allocationBytes, Options);
        using JsonDocument lineageDoc = JsonDocument.Parse(lineageBytes, Options);
        JsonElement a = allocationDoc.RootElement;
        JsonElement l = lineageDoc.RootElement;
        RequireObject(a, "Invalid RAM allocation artifact.");
        RequireObject(l, "Invalid RAM architecture lineage.");
        bool staged = StudioRamStagedPolicy.Parse(approvedOpcode) is not null;
        Fields(a, ["schema", "requestSha256", "snapshotSha256", "hwirSha256", "rtlSha256", "allocation", "metrics"],
            ["channelPools", "unitReservations", "executionMap", "multiCycleUnits"]);
        Fields(l, ["schema", "profile", "ramBirSha256", "strategy", "sharedOpcode", "requestSha256", "snapshotSha256",
            "hwirSha256", "rtlSha256"], ["architectureCheckpointSha256", "hwirCheckpointSha256"]);
        if (staged && (!a.TryGetProperty("channelPools", out _) || !a.TryGetProperty("unitReservations", out _) ||
            !a.TryGetProperty("executionMap", out _) || !a.TryGetProperty("multiCycleUnits", out _) ||
            OptionalDigest(l, "architectureCheckpointSha256") is null || OptionalDigest(l, "hwirCheckpointSha256") is null ||
            rtlSha256 is null))
            throw new InvalidDataException("Missing staged RAM timing, reservation or publication pins.");
        if (Text(a, "schema") != (staged ? "circuitweave.ram-allocation/v2" : "circuitweave.ram-allocation/v1") ||
            Text(l, "schema") != (staged ? "circuitweave.ram-architecture-lineage/v2" : "circuitweave.ram-architecture-lineage/v1") ||
            Text(l, "profile") != "hwp-clocked-transaction-fsm-v1" ||
            !Same(Text(a, "requestSha256"), requestSha256) || !Same(Text(l, "requestSha256"), requestSha256) ||
            !Same(Text(a, "snapshotSha256"), snapshotSha256) || !Same(Text(l, "snapshotSha256"), snapshotSha256) ||
            !Same(Text(a, "hwirSha256"), hwirSha256) || !Same(Text(l, "hwirSha256"), hwirSha256) ||
            !NullableSame(OptionalDigest(a, "rtlSha256"), rtlSha256) || !NullableSame(OptionalDigest(l, "rtlSha256"), rtlSha256))
            throw new InvalidDataException("RAM allocation artifacts differ from approved pins.");

        JsonElement allocation = a.GetProperty("allocation");
        JsonElement metrics = a.GetProperty("metrics");
        RequireObject(allocation, "Missing RAM allocation plan.");
        RequireObject(metrics, "Missing RAM architecture metrics.");
        Fields(allocation, ["birSha256", "opcode", "phases", "banks", "units"], ["memorySchedule"]);
        Fields(metrics, ["birSha256", "hwirSha256", "sharedOpcode", "operations", "sharedUnits", "operandMuxes", "registers"]);
        string bir = RequiredDigest(Text(allocation, "birSha256"));
        string lineageBir = RequiredDigest(Text(l, "ramBirSha256"));
        string? opcode = allocation.GetProperty("opcode").GetString();
        string? sharedOpcode = metrics.GetProperty("sharedOpcode").GetString();
        StudioRamChannelCapacity? capacity = StudioRamChannelCapacity.Parse(opcode);
        string strategy = Text(l, "strategy") ?? throw new InvalidDataException("Missing RAM strategy.");
        if (!Same(bir, lineageBir) || !Same(RequiredDigest(Text(metrics, "birSha256")), bir) ||
            !Same(RequiredDigest(Text(metrics, "hwirSha256")), hwirSha256) ||
            opcode != sharedOpcode || opcode != l.GetProperty("sharedOpcode").GetString() ||
            opcode != approvedOpcode || !SupportsPhysicalPolicy(opcode) ||
            strategy != (staged ? "StagedFsm" : opcode is null ? "DedicatedFsm" : "TemporalSharing"))
            throw new InvalidDataException("RAM allocation identity or strategy is inconsistent.");

        StudioRamControlPhase[] control = Array(allocation, "phases", 64).Select(p => { Fields(p, ["phase", "block", "trueTarget", "falseTarget"]); return new StudioRamControlPhase(
            Positive(p, "phase"), RequiredText(p, "block", 512), OptionalText(p, "trueTarget", 512),
            OptionalText(p, "falseTarget", 512)); }).ToArray();
        ReadOnlyCollection<int> phases = System.Array.AsReadOnly(control.Select(p => p.Phase).ToArray());
        HashSet<string> blocks = control.Select(p => p.Block).ToHashSet(StringComparer.Ordinal);
        if (phases.Count < 2 || !phases.SequenceEqual(Enumerable.Range(1, phases.Count)) || blocks.Count != phases.Count ||
            control.Any(p => p.TrueTarget is not null && !blocks.Contains(p.TrueTarget) ||
                p.FalseTarget is not null && !blocks.Contains(p.FalseTarget)))
            throw new InvalidDataException("RAM allocation control phases or branch targets are inconsistent.");
        List<StudioRamRegisterBank> banks = new List<StudioRamRegisterBank>();
        foreach (JsonElement row in Array(allocation, "banks", 4))
        {
            Fields(row, ["target", "ordinal", "elements"]);
            string target = RequiredText(row, "target", 512);
            int ordinal = PositiveOrZero(row, "ordinal");
            int elements = Positive(row, "elements");
            if (elements is < 2 or > 16 || !System.Numerics.BitOperations.IsPow2(elements) || ordinal != banks.Count)
                throw new InvalidDataException("Unsupported RAM bank capacity or ordinal.");
            banks.Add(new(target, ordinal, elements));
        }
        if (banks.Count == 0 || banks.Select(x => x.Ordinal).Distinct().Count() != banks.Count ||
            banks.Select(x => x.Target).Distinct(StringComparer.Ordinal).Count() != banks.Count)
            throw new InvalidDataException("RAM allocation banks are empty or duplicated.");

        List<StudioRamSharedUnit> units = new List<StudioRamSharedUnit>();
        foreach (JsonElement row in Array(allocation, "units", 4096))
        {
            Fields(row, ["id", "width", "signed", "uses"], ["opcode", "timing"]);
            string id = RequiredText(row, "id", 512);
            int width = Positive(row, "width");
            bool signed = Bool(row, "signed");
            string? unitOpcode = Text(row, "opcode") ?? (staged ? RegisteredOpcode(StudioRamStagedPolicy.Parse(approvedOpcode)!) : opcode);
            StudioRamUnitTiming? timing = row.TryGetProperty("timing", out JsonElement t) && t.ValueKind != JsonValueKind.Null
                ? new(Positive(t, "resultLatency"), Positive(t, "occupancy"), Positive(t, "issueInterval")) : null;
            if (timing is not null) Fields(t, ["resultLatency", "occupancy", "issueInterval"]);
            List<StudioRamUnitUse> uses = new List<StudioRamUnitUse>();
            foreach (JsonElement use in Array(row, "uses", 4096))
            {
                Fields(use, ["result", "originalNode", "phase", "left", "right", "leftMux", "rightMux", "consumers"],
                    staged && bindHardware ? ["issueOffset", "readyAfter"] : null);
                int issueOffset = use.TryGetProperty("issueOffset", out _) ? NonNegative(use, "issueOffset") : 0;
                string? readyAfter = OptionalText(use, "readyAfter", 512);
                if (issueOffset >= 128 || (issueOffset != 0) != (readyAfter is not null) ||
                    issueOffset != 0 && timing is null)
                    throw new InvalidDataException("Invalid registered RAM issue offset or missing readiness witness.");
                string result = RequiredText(use, "result", 512);
                int phase = PositiveOrZero(use, "phase");
                string original = RequiredText(use, "originalNode", 512);
                if (!phases.Contains(phase)) throw new InvalidDataException("Unknown RAM phase.");
                string[] consumer = Array(use, "consumers", 4096).Select(x => BoundedString(x, 512)).ToArray();
                // Launch windows are compiler serialized alongside each multi-cycle use.
                uses.Add(new(result, original, phase, RequiredText(use, "left", 512), RequiredText(use, "right", 512),
                    OptionalText(use, "leftMux", 512), OptionalText(use, "rightMux", 512), System.Array.AsReadOnly(consumer))
                    { IssueOffset = issueOffset, ReadyAfter = readyAfter });
            }
            if (uses.Count == 1 && (!bindHardware || timing is not { ResultLatency: > 1 } ||
                id != (units.Count == 0 ? "cw_ram_shared_fu" : $"cw_ram_shared_fu_{units.Count}") ||
                width > 64 || opcode == "mul3" && width is not (32 or 64) ||
                uses[0].LeftMux is not null || uses[0].RightMux is not null ||
                !a.TryGetProperty("unitReservations", out _)))
                throw new InvalidDataException("A single RAM use requires a reserved multi-cycle unit and pinned HWIR binding.");
            if (uses.Count == 0 || uses.Select(x => x.Result).Distinct(StringComparer.Ordinal).Count() != uses.Count ||
                !uses.Select(x => x.Phase).SequenceEqual(uses.Select(x => x.Phase).Distinct().Order()))
                throw new InvalidDataException("RAM shared unit uses are empty or duplicated.");
            units.Add(new(id, width, signed, unitOpcode, timing, uses.AsReadOnly()));
        }
        if ((opcode == "add,mul" || staged && RegisteredOpcode(StudioRamStagedPolicy.Parse(approvedOpcode)!) == "add,mul") && units.Select(u => u.Opcode).Distinct().Count() != 2 ||
            units.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != units.Count ||
            units.Any(x => !MatchesPolicy(x)) ||
            units.SelectMany(x => x.Uses).GroupBy(x => x.OriginalNode, StringComparer.Ordinal).Any(g => g.Count() != 1))
            throw new InvalidDataException("RAM allocation unit identities or opcodes are inconsistent.");
        bool MatchesPolicy(StudioRamSharedUnit unit) => opcode switch
        {
            null => false,
            "mul3" => unit.Opcode == "mul" && unit.Timing == new StudioRamUnitTiming(3, 3, 4),
            _ when staged => (RegisteredOpcode(StudioRamStagedPolicy.Parse(approvedOpcode)!) == "add,mul" ? unit.Opcode is "add" or "mul" : unit.Opcode == RegisteredOpcode(StudioRamStagedPolicy.Parse(approvedOpcode)!)) && unit.Timing == new StudioRamUnitTiming(2, 2, 3),
            _ when opcode == "add,mul" || capacity is not null => unit.Opcode is "add" or "mul" && unit.Timing is null,
            _ => unit.Opcode == opcode && unit.Timing is null
        };
        IReadOnlyList<StudioRamChannelPool>? pools = ReadChannelPools(a, units, capacity);
        StudioRamAllocation plan = new StudioRamAllocation(bir, opcode, phases, banks.AsReadOnly(), units.AsReadOnly())
        {
            ChannelCapacity = capacity, ChannelPools = pools, UnitReservations = ReadReservations(a, units),
            ControlPhases = System.Array.AsReadOnly(control)
        };

        StudioRamMetrics metricsModel = new StudioRamMetrics(bir, hwirSha256, sharedOpcode,
            NonNegative(metrics, "operations"), NonNegative(metrics, "sharedUnits"),
            NonNegative(metrics, "operandMuxes"), NonNegative(metrics, "registers"));
        if (metricsModel.SharedUnits != units.Count || (opcode is null && metricsModel.SharedUnits != 0) ||
            opcode is not null && (!staged || RegisteredOpcode(StudioRamStagedPolicy.Parse(approvedOpcode)!) is not null) && metricsModel.SharedUnits == 0)
            throw new InvalidDataException("RAM allocation units disagree with architecture metrics.");

        Dictionary<int, int> launches = units.Where(unit => unit.Timing is not null).SelectMany(unit => unit.Uses)
            .Select(use => use.Phase).Distinct().Order().Select((phase, index) => (phase, index))
            .ToDictionary(item => item.phase, item => phases.Count + 1 + 3 * item.index);
        StudioRamMemorySchedule? memorySchedule = ReadMemorySchedule(allocation, staged, phases);
        if (memorySchedule?.WritePorts != (staged ? StudioRamStagedPolicy.Parse(approvedOpcode)?.WritePorts : null))
            throw new InvalidDataException("RAM memory policy differs from the approved selection.");
        int[] stageOffsets = new int[phases.Count + 1];
        int[] readCycles = new int[phases.Count + 1];
        Dictionary<string, StudioRamUnitUse> usesByResult = new Dictionary<string, StudioRamUnitUse>(StringComparer.Ordinal);
        foreach (StudioRamSharedUnit unit in units)
            foreach (StudioRamUnitUse use in unit.Uses)
            {
                if (!usesByResult.TryAdd(use.Result, use))
                    throw new InvalidDataException("Duplicate RAM allocation result.");
                stageOffsets[use.Phase] = Math.Max(stageOffsets[use.Phase], use.IssueOffset + (unit.Timing?.ResultLatency ?? 0));
            }
        if (memorySchedule is not null)
            foreach (StudioRamScheduledAccess? access in memorySchedule.Accesses.Where(a => a.OutputVersion is null))
                readCycles[access.Phase] = Math.Max(readCycles[access.Phase], access.Cycle + 1);
        for (int i = 1; i <= phases.Count; i++) stageOffsets[i] += readCycles[i];
        if (phases.Count + stageOffsets.Sum() > 128)
            throw new InvalidDataException("RAM execution exceeds the physical phase limit.");
        if (memorySchedule is not null)
        {
            if (memorySchedule.Accesses.Any(a => a.Bank >= banks.Count ||
                    a.OutputVersion.HasValue && a.Cycle != stageOffsets[a.Phase]) ||
                memorySchedule.Accesses.GroupBy(a => a.Bank).Any(g => g.Select(a => a.Region).Distinct(StringComparer.Ordinal).Count() != 1) ||
                memorySchedule.Accesses.GroupBy(a => a.Region).Any(g => g.Select(a => a.Bank).Distinct().Count() != 1) ||
                memorySchedule.Accesses.Where(a => a.OutputVersion.HasValue).GroupBy(a => (a.Phase, a.Bank))
                    .Any(g => !g.Select(a => a.Lane).SequenceEqual(Enumerable.Range(0, g.Count()))) ||
                !memorySchedule.Accesses.Select(a => (a.Phase, a.Order)).SequenceEqual(
                    memorySchedule.Accesses.Select(a => (a.Phase, a.Order)).Distinct().Order()))
                throw new InvalidDataException("RAM memory schedule violates physical bank reservations.");
        }
        List<StudioRamMultiCycleUnit> multi = new List<StudioRamMultiCycleUnit>();
        foreach (JsonElement row in Array(a, "multiCycleUnits", 4096))
        {
            Fields(row, ["id", "timing", "resultRegister", "uses"], staged ? ["opcode"] : null);
            string id = RequiredText(row, "id", 512);
            JsonElement timing = row.GetProperty("timing");
            Fields(timing, ["resultLatency", "occupancy", "issueInterval"]);
            if (staged && !units.Any(u => u.Id == id && u.Opcode == row.GetProperty("opcode").GetString()))
                throw new InvalidDataException("Registered unit opcode differs from the allocation.");
            StudioRamUnitTiming unitTiming = new StudioRamUnitTiming(Positive(timing, "resultLatency"), Positive(timing, "occupancy"), Positive(timing, "issueInterval"));
            string resultRegister = RequiredText(row, "resultRegister", 512);
            StudioRamMultiCycleUse[] uses = Array(row, "uses", 4096).Select(use => { Fields(use, staged ? ["result", "launch", "issue", "capture", "commit"] : ["result", "launch", "low", "high", "commit"]); return new StudioRamMultiCycleUse(
                RequiredText(use, "result", 512), PositiveOrZero(use, "launch"), PositiveOrZero(use, staged ? "issue" : "low"),
                PositiveOrZero(use, staged ? "capture" : "high"), PositiveOrZero(use, "commit")); }).ToArray();
            if (uses.Length == 0 || uses.Any(x => staged ? !usesByResult.TryGetValue(x.Result, out StudioRamUnitUse? bound) ||
                bound.Phase != x.Commit || !phases.Contains(x.Commit) ||
                x.Launch != phases.Count + 1 + stageOffsets.Take(x.Commit).Sum() ||
                x.Low != x.Launch + readCycles[x.Commit] + bound.IssueOffset || x.High != x.Low + unitTiming.ResultLatency - 1 :
                x.Low != x.Launch + 1 || x.High != x.Launch + 2 ||
                !launches.TryGetValue(x.Commit, out int launch) || x.Launch != launch))
                throw new InvalidDataException("Invalid multi-cycle RAM use window.");
            if (!units.Any(u => u.Id == id && resultRegister == id.Replace("shared_fu", u.Timing?.ResultLatency == 2 ? "reg_result" : "mul_result", StringComparison.Ordinal)))
                throw new InvalidDataException("RAM result register differs from its physical unit.");
            multi.Add(new(id, unitTiming, resultRegister, System.Array.AsReadOnly(uses)));
        }
        if (multi.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count() != multi.Count ||
            multi.Any(x => !units.Any(u => u.Id == x.Id && u.Timing == x.Timing &&
                u.Uses.Select(use => use.Result).Order(StringComparer.Ordinal).SequenceEqual(
                    x.Uses.Select(use => use.Result).Order(StringComparer.Ordinal), StringComparer.Ordinal))))
            throw new InvalidDataException("Multi-cycle RAM records do not match allocation units.");
        IOrderedEnumerable<string> timedUnits = units.Where(x => x.Timing is not null).Select(x => x.Id).Order(StringComparer.Ordinal);
        if (!timedUnits.SequenceEqual(multi.Select(x => x.Id).Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("RAM multi-cycle records are incomplete.");
        if (staged)
        {
            // Validate Core's issued windows. A witness may name an indirect
            // dependency through memory, so it need not be a direct operand.
            Dictionary<string, StudioRamMultiCycleUse> windows = multi.SelectMany(unit => unit.Uses).ToDictionary(x => x.Result, StringComparer.Ordinal);
            foreach (StudioRamMultiCycleUse? window in windows.Values)
            {
                StudioRamUnitUse use = usesByResult[window.Result];
                if (use.ReadyAfter is { } predecessor)
                {
                    if (!windows.TryGetValue(predecessor, out StudioRamMultiCycleUse? producer) || producer.Commit != window.Commit ||
                        producer.High + 1 != window.Low ||
                        use.IssueOffset != window.Low - window.Launch - readCycles[window.Commit])
                        throw new InvalidDataException("RAM issue differs from the producer readiness witness.");
                }
                else if (use.IssueOffset != 0)
                    throw new InvalidDataException("RAM delayed issue has no producer readiness witness.");                foreach (string operand in new[] { use.Left, use.Right })
                    if (windows.TryGetValue(operand, out StudioRamMultiCycleUse? input) && input.Commit == window.Commit && input.High >= window.Low)
                        throw new InvalidDataException("Registered RAM operand is unavailable at issue.");
            }
        }
        string? architectureCheckpoint = OptionalDigest(l, "architectureCheckpointSha256");
        string? hwirCheckpoint = OptionalDigest(l, "hwirCheckpointSha256");
        if ((architectureCheckpoint is null) != (hwirCheckpoint is null) ||
            architectureCheckpoint is not null && Same(architectureCheckpoint, hwirCheckpoint))
            throw new InvalidDataException("RAM physical checkpoint lineage is incomplete or duplicated.");
        return new(Text(l, "profile")!, lineageBir, strategy, opcode, requestSha256.ToLowerInvariant(),
            snapshotSha256.ToLowerInvariant(), hwirSha256.ToLowerInvariant(), rtlSha256?.ToLowerInvariant(), plan,
            metricsModel, multi.AsReadOnly())
        {
            AllocationSchema = Text(a, "schema"), LineageSchema = Text(l, "schema"),
            MemorySchedule = memorySchedule,
            ExecutionMap = ReadExecutionMap(a),
            ArchitectureCheckpointSha256 = architectureCheckpoint, HwirCheckpointSha256 = hwirCheckpoint
        };
    }

    private static StudioRamExecutionMap? ReadExecutionMap(JsonElement artifact)
    {
        if (!artifact.TryGetProperty("executionMap", out JsonElement map)) return null;
        Fields(map, ["schema", "phases", "maximumEnabledEdges", "clock", "enable", "resetDominatesHold"]);
        foreach (JsonElement row in Array(map, "phases", 129))
            Fields(row, ["phase", "block", "action", "nextPhase"]);
        StudioRamExecutionPhase[] phases = Array(map, "phases", 129).Select(p => new StudioRamExecutionPhase(
            PositiveOrZero(p, "phase"), OptionalText(p, "block", 512), RequiredText(p, "action", 64),
            p.GetProperty("nextPhase").ValueKind == JsonValueKind.Null ? null : Positive(p, "nextPhase"))).ToArray();
        if (Text(map, "schema") != "circuitweave.ram-execution-map/v1" || !Bool(map, "resetDominatesHold") ||
            phases.Length == 0 || !phases.Select(p => p.Phase).SequenceEqual(Enumerable.Range(0, phases.Length)) ||
            phases.Any(p => p.NextPhase >= phases.Length))
            throw new InvalidDataException("Invalid RAM execution map.");
        return new(Positive(map, "maximumEnabledEdges"), RequiredText(map, "clock", 512),
            RequiredText(map, "enable", 512), System.Array.AsReadOnly(phases));
    }

    private static StudioRamMemorySchedule? ReadMemorySchedule(JsonElement allocation, bool staged, IReadOnlyList<int> phases)
    {
        if (!allocation.TryGetProperty("memorySchedule", out JsonElement schedule) || schedule.ValueKind == JsonValueKind.Null) return null;
        if (!staged) throw new InvalidDataException("Unexpected legacy RAM memory schedule.");
        Fields(schedule, ["policy", "accesses", "dependencies"]);
        Fields(schedule.GetProperty("policy"), ["writePorts"]);
        int ports = Positive(schedule.GetProperty("policy"), "writePorts");
        if (ports > 4) throw new InvalidDataException("Invalid RAM write port count.");
        StudioRamScheduledAccess[] accesses = Array(schedule, "accesses", 512).Select(a => { Fields(a, ["bank", "region", "phase", "order", "address", "data", "guard", "inputVersion", "outputVersion", "cycle", "lane"]); return new StudioRamScheduledAccess(
            PositiveOrZero(a, "bank"), RequiredText(a, "region", 512), Positive(a, "phase"), PositiveOrZero(a, "order"),
            RequiredText(a, "address", 512), RequiredText(a, "data", 512), OptionalText(a, "guard", 512),
            PositiveOrZero(a, "inputVersion"), a.GetProperty("outputVersion").ValueKind == JsonValueKind.Null ? null : PositiveOrZero(a, "outputVersion"),
            PositiveOrZero(a, "cycle"), PositiveOrZero(a, "lane")); }).ToArray();
        StudioRamMemoryDependency[] dependencies = Array(schedule, "dependencies", 16384).Select(d => { Fields(d, ["from", "to", "hazard", "acrossIteration"]); return new StudioRamMemoryDependency(
            PositiveOrZero(d, "from"), PositiveOrZero(d, "to"), PositiveOrZero(d, "hazard"), Bool(d, "acrossIteration")); }).ToArray();
        Dictionary<int, string> regions = new Dictionary<int, string>();
        Dictionary<(int Phase, int Bank), int> reads = new Dictionary<(int Phase, int Bank), int>();
        Dictionary<(int Phase, int Bank), int> writes = new Dictionary<(int Phase, int Bank), int>();
        (int Phase, int Order) previous = (0, -1);
        foreach (StudioRamScheduledAccess? a in accesses)
        {
            (int Phase, int Bank) key = (a.Phase, a.Bank);
            if (previous.CompareTo((a.Phase, a.Order)) >= 0 || a.Cycle >= 128 || !phases.Contains(a.Phase) ||
                a.Lane >= ports || !regions.TryAdd(a.Bank, a.Region) && regions[a.Bank] != a.Region ||
                (a.OutputVersion is null ? a.Lane != 0 || a.Cycle < reads.GetValueOrDefault(key)
                                         : a.Lane != writes.GetValueOrDefault(key)))
                throw new InvalidDataException("Invalid RAM access order or port reservation.");
            previous = (a.Phase, a.Order);
            if (a.OutputVersion is null) reads[key] = a.Cycle + 1;
            else writes[key] = a.Lane + 1;
        }
        (int From, int To, bool Carried) lastEdge = (-1, -1, false);
        foreach (StudioRamMemoryDependency? d in dependencies)
        {
            (int From, int To, bool AcrossIteration) edge = (d.From, d.To, d.AcrossIteration);
            if (lastEdge.CompareTo(edge) >= 0)
                throw new InvalidDataException("Duplicate or unordered RAM dependency.");
            lastEdge = edge;
        }
        if (regions.Values.Distinct(StringComparer.Ordinal).Count() != regions.Count ||
            dependencies.Any(d => d.From >= accesses.Length || d.To >= accesses.Length || d.Hazard > 2 ||
                accesses[d.From].Bank != accesses[d.To].Bank ||
                accesses[d.From].OutputVersion is null && accesses[d.To].OutputVersion is null ||
                !d.AcrossIteration && accesses[d.From].Phase == accesses[d.To].Phase &&
                    accesses[d.From].Order >= accesses[d.To].Order ||
                d.Hazard != (accesses[d.From].OutputVersion is null ? 1 : accesses[d.To].OutputVersion is null ? 0 : 2)))
            throw new InvalidDataException("Invalid RAM memory schedule dependencies.");
        return new(ports, System.Array.AsReadOnly(accesses), System.Array.AsReadOnly(dependencies));
    }
    private static string? RegisteredOpcode(StudioRamStagedPolicy policy) => policy.Registered switch
    {
        StudioRamRegisteredOperations.Add => "add", StudioRamRegisteredOperations.Subtract => "sub",
        StudioRamRegisteredOperations.Multiply => "mul", StudioRamRegisteredOperations.AddAndMultiply => "add,mul", _ => null
    };

    private static IReadOnlyList<StudioRamUnitReservation>? ReadReservations(JsonElement artifact,
        IReadOnlyList<StudioRamSharedUnit> units)
    {
        if (!artifact.TryGetProperty("unitReservations", out _)) return null;
        if (!artifact.TryGetProperty("executionMap", out _) || !artifact.TryGetProperty("channelPools", out _))
            throw new InvalidDataException("RAM reservation evidence requires the execution map and channel pools.");
        JsonElement[] rows = Array(artifact, "unitReservations", 4096).ToArray();
        if (rows.Length != units.Count)
            throw new InvalidDataException("RAM reservations differ from the functional unit inventory.");
        StudioRamUnitReservation[] reservations = new StudioRamUnitReservation[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            JsonElement row = rows[i];
            StudioRamSharedUnit unit = units[i];
            JsonElement timing = row.GetProperty("timing");
            Fields(row, ["unitId", "capacity", "timing", "structuralMinimumIntraTransactionIssueGapEnabledEdges"]);
            Fields(timing, ["resultLatency", "occupancy", "issueInterval"]);
            StudioRamUnitReservation reservation = new StudioRamUnitReservation(RequiredText(row, "unitId", 512),
                Positive(row, "capacity"), new(NonNegative(timing, "resultLatency"),
                    Positive(timing, "occupancy"), Positive(timing, "issueInterval")),
                row.GetProperty("structuralMinimumIntraTransactionIssueGapEnabledEdges").ValueKind == JsonValueKind.Null
                    ? null : Positive(row, "structuralMinimumIntraTransactionIssueGapEnabledEdges"));
            if (reservation.UnitId != unit.Id || reservation.Capacity != 1 ||
                reservation.Timing != (unit.Timing ?? new StudioRamUnitTiming(0, 1, 1)) ||
                reservation.StructuralMinimumIntraTransactionIssueGapEnabledEdges is int gap &&
                gap < Math.Max(reservation.Timing.Occupancy, reservation.Timing.IssueInterval))
                throw new InvalidDataException("RAM reservation differs from the pinned functional unit timing.");
            reservations[i] = reservation;
        }
        return System.Array.AsReadOnly(reservations);
    }

    private static IReadOnlyList<StudioRamChannelPool>? ReadChannelPools(JsonElement artifact,
        IReadOnlyList<StudioRamSharedUnit> units, StudioRamChannelCapacity? capacity)
    {
        if (!artifact.TryGetProperty("channelPools", out _))
        {
            if (capacity is not null) throw new InvalidDataException("Capacity-controlled RAM requires a channel pool inventory.");
            return null;
        }
        JsonElement[] rows = Array(artifact, "channelPools", 4096).ToArray();
        IGrouping<(string? Opcode, int Width, bool Signed), StudioRamSharedUnit>[] groups = units.GroupBy(u => (u.Opcode, u.Width, u.Signed)).ToArray();
        if (rows.Length != groups.Length || capacity is not null && rows.Length != 2)
            throw new InvalidDataException("RAM channel pool inventory differs from the allocation.");
        List<StudioRamChannelPool> pools = new List<StudioRamChannelPool>(rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            JsonElement row = rows[i];
            Fields(row, ["opcode", "width", "signed", "capacity", "peakConcurrentIssues", "channelIds"]);
            IGrouping<(string? Opcode, int Width, bool Signed), StudioRamSharedUnit> group = groups[i];
            string opcode = RequiredText(row, "opcode", 64);
            int width = Positive(row, "width"), channelCount = Positive(row, "capacity");
            bool signed = Bool(row, "signed");
            int peak = Positive(row, "peakConcurrentIssues");
            string[] ids = Array(row, "channelIds", 4096).Select(id => BoundedString(id, 512)).ToArray();
            if ((opcode, width, signed) != group.Key || channelCount != ids.Length ||
                !ids.SequenceEqual(group.Select(u => u.Id), StringComparer.Ordinal) ||
                peak != group.SelectMany(u => u.Uses).GroupBy(u => u.Phase).Max(g => g.Count()) ||
                capacity is not null && (opcode != (i == 0 ? "add" : "mul") ||
                    channelCount != (i == 0 ? capacity.Add : capacity.Mul) || peak != channelCount))
                throw new InvalidDataException("RAM channel pool differs from the approved capacity or allocation.");
            pools.Add(new(opcode, width, signed, channelCount, peak, System.Array.AsReadOnly(ids)));
        }
        return pools.AsReadOnly();
    }

    public static void BindHardware(StudioRamArchitecture architecture, StudioRamLoopWitness loop,
        JsonElement module, JsonElement completion)
    {
        Dictionary<string, JsonElement> nodes = module.GetProperty("nodes").EnumerateArray()
            .ToDictionary(n => RequiredText(n, "id", 1024), StringComparer.Ordinal);
        JsonElement Node(string id, string kind) => nodes.TryGetValue(id, out JsonElement node) && Text(node, "kind") == kind
            ? node : throw new InvalidDataException("RAM witness references a missing or incompatible " + kind + " node.");
        // Core RamControlBinding returns the actual guard. Inclusive comparisons
        // invert a reversed signed comparison, descending loops reverse it again.
        JsonElement guard = Node(loop.CompareNode, "op");
        bool inclusive = Text(guard, "opcode") == "not";
        if (inclusive)
        {
            JsonElement operands = guard.GetProperty("operands");
            if (operands.GetArrayLength() != 1) throw new InvalidDataException("Invalid RAM comparison inversion.");
            guard = Node(BoundedString(operands[0], 1024), "op");
        }
        bool descending = loop.Induction is { Stride: < 0 };
        JsonElement comparison = guard.GetProperty("operands");
        JsonElement increment = Node(loop.IncrementNode, "op");
        JsonElement counter = Node(loop.InductionRegister, "register").GetProperty("type");
        StudioRamMetrics metrics = architecture.Metrics;
        if (loop.Clock != Text(completion, "clockDomain") || loop.Enable != Text(completion, "enableSignal") ||
            Text(guard, "opcode") != "lt_signed" || comparison.GetArrayLength() != 2 ||
            !comparison[inclusive ^ descending ? 1 : 0].ValueEquals(loop.InductionRegister) ||
            Positive(counter, "width") != 32 || Text(counter, "signedness") != "Signed" ||
            Text(increment, "opcode") != (descending ? "sub" : "add") ||
            increment.GetProperty("operands").GetArrayLength() != 2 ||
            Text(Node("cw_done", "register"), "nextValue") != loop.CompletionEdge ||
            nodes.Values.Count(n => Text(n, "kind") == "op") != metrics.Operations ||
            nodes.Values.Count(n => Text(n, "kind") == "register") != metrics.Registers ||
            nodes.Keys.Count(id => id.StartsWith("cw_ram_shared_fu", StringComparison.Ordinal)) != metrics.SharedUnits ||
            nodes.Keys.Count(id => id.StartsWith("cw_ram_share_operand_", StringComparison.Ordinal)) != metrics.OperandMuxes)
            throw new InvalidDataException("RAM control or resource counts differ from pinned HWIR.");
        _ = Node(loop.CompletionEdge, "mux");
        if (architecture.Allocation.Banks.Sum(b => (long)b.Elements) !=
            nodes.Keys.Count(id => id.StartsWith("cw_mem_", StringComparison.Ordinal)))
            throw new InvalidDataException("RAM bank inventory differs from pinned HWIR.");
        foreach (StudioRamRegisterBank bank in architecture.Allocation.Banks)
            for (int i = 0; i < bank.Elements; i++)
                if (Positive(Node($"cw_mem_{bank.Ordinal}_{i}", "register").GetProperty("type"), "width") != 8)
                    throw new InvalidDataException("RAM bank width differs from the supported byte profile.");
        if (architecture.MemorySchedule is { } schedule)
        {
            StudioRamScheduledAccess[] captures = schedule.Accesses.Where(a => a.OutputVersion is null).ToArray();
            if (loop.ExecutionMap is not { } execution ||
                nodes.Keys.Count(id => id.StartsWith("cw_read_", StringComparison.Ordinal)) != captures.Length)
                throw new InvalidDataException("Registered memory reads differ from the execution map.");
            foreach (StudioRamScheduledAccess? access in captures)
            {
                string id = $"cw_read_{access.Phase}_{access.Order}";
                JsonElement register = Node(id, "register");
                JsonElement hold = Node(RequiredText(register, "nextValue", 1024), "mux");
                string block = architecture.Allocation.ControlPhases.Single(p => p.Phase == access.Phase).Block;
                StudioRamExecutionPhase? launch = execution.Phases.FirstOrDefault(p => p.Block == block && p.Action == "CaptureMemoryRead");
                if (launch is null || Positive(register.GetProperty("type"), "width") != 8 ||
                    Text(hold, "whenFalse") != id || Text(hold, "condition") != $"cw_pc_{launch.Phase + access.Cycle}")
                    throw new InvalidDataException("Registered RAM read differs from its reserved bank cycle.");
            }
        }
        Dictionary<string, StudioRamMultiCycleUnit> timed = architecture.MultiCycleUnits.ToDictionary(u => u.Id, StringComparer.Ordinal);
        HashSet<string> muxes = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> results = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioRamSharedUnit unit in architecture.Allocation.Units)
        {
            JsonElement op = Node(unit.Id, "op");
            if (Text(op, "opcode") != unit.Opcode || Positive(op.GetProperty("resultType"), "width") != unit.Width)
                throw new InvalidDataException("RAM functional unit differs from pinned HWIR.");
            JsonElement type = op.GetProperty("resultType");
            if (timed.TryGetValue(unit.Id, out StudioRamMultiCycleUnit? cycle))
            {
                if (cycle.ResultRegister != unit.Id.Replace("shared_fu", unit.Timing?.ResultLatency == 2 ? "reg_result" : "mul_result", StringComparison.Ordinal))
                    throw new InvalidDataException("Unexpected multiplier result register.");
                type = Node(cycle.ResultRegister, "register").GetProperty("type");
            }
            if (Positive(type, "width") != unit.Width || Text(type, "signedness") != (unit.Signed ? "Signed" : "Unsigned"))
                throw new InvalidDataException("RAM unit result type differs from pinned HWIR.");
            Dictionary<string, StudioRamMultiCycleUse>? windows = cycle?.Uses.ToDictionary(w => w.Result, StringComparer.Ordinal);
            if (unit.Uses.Count == 1)
            {
                if (cycle is not { Uses.Count: 1 } || cycle.Uses[0].Result != unit.Uses[0].Result ||
                    cycle.Uses[0].Commit != unit.Uses[0].Phase || architecture.ExecutionMap is not { } map)
                    throw new InvalidDataException("Single-use RAM lane lacks a matching execution window.");
                BindRegisteredLane(unit, cycle, map, nodes, Node);
            }
            for (int i = 0; i < unit.Uses.Count; i++)
            {
                StudioRamUnitUse use = unit.Uses[i];
                StudioRamMultiCycleUse? window = windows?[use.Result];
                if (!results.Add(use.Result) || window is not null && window.Commit != use.Phase)
                    throw new InvalidDataException("RAM use has a duplicate result or different commit phase.");
                if (i == 0 && use.LeftMux is null && use.RightMux is null) continue;
                // v2 records issue after any registered reads. Legacy mul3 launches at operand capture.
                int issue = window is null ? use.Phase :
                    architecture.AllocationSchema == "circuitweave.ram-allocation/v2" ? window.Low : window.Launch;
                string condition = $"cw_pc_{issue}";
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

    private static void BindRegisteredLane(StudioRamSharedUnit unit, StudioRamMultiCycleUnit cycle,
        StudioRamExecutionMap map, IReadOnlyDictionary<string, JsonElement> nodes, Func<string, string, JsonElement> node)
    {
        StudioRamMultiCycleUse window = cycle.Uses[0];
        bool split = cycle.Timing.ResultLatency == 3;
        int issue = split ? window.Launch : window.Low;
        string prefix = unit.Id.Replace("shared_fu", split ? "mul_stage" : "reg_stage", StringComparison.Ordinal) + "_";
        string lhs = prefix + "lhs", rhs = prefix + "rhs";
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Single-use RAM lane differs from its pinned physical binding.");
        }
        void CheckType(JsonElement type, bool output = false) =>
            Require(Positive(type, "width") == unit.Width &&
                Text(type, "signedness") == (unit.Signed && (!split || output) ? "Signed" : "Unsigned"));
        string Capture(string id, int phase)
        {
            JsonElement register = node(id, "register");
            JsonElement hold = node(RequiredText(register, "nextValue", 1024), "mux");
            CheckType(register.GetProperty("type"), id == cycle.ResultRegister);
            CheckType(hold.GetProperty("resultType"), id == cycle.ResultRegister);
            Require(Text(register, "clock") == map.Clock && Text(register, "enable") == map.Enable &&
                Text(register, "enablePolicy") == "ResetDominatesHold" &&
                Text(register.GetProperty("reset"), "value") == new string('0', unit.Width) &&
                Text(hold, "whenFalse") == id && Text(hold, "condition") == $"cw_pc_{phase}");
            _ = node($"cw_pc_{phase}", "register");
            return RequiredText(hold, "whenTrue", 1024);
        }
        void Operation(string id, string opcode, params string[] operands)
        {
            JsonElement op = node(id, "op");
            CheckType(op.GetProperty("resultType"), id == prefix + "result_bits");
            Require(Text(op, "opcode") == opcode && Array(op, "operands", 2)
                .Select(x => x.GetString()).SequenceEqual(operands, StringComparer.Ordinal));
        }
        foreach (string? input in new[] { lhs, rhs })
        {
            string source = Capture(input, issue);
            if (split)
            {
                Require(source == input + "_bits");
                JsonElement cast = node(source, "op");
                JsonElement operands = cast.GetProperty("operands");
                Require(operands.ValueKind == JsonValueKind.Array && operands.GetArrayLength() == 1);
                string wire = BoundedString(operands[0], 1024);
                Operation(source, "bitcast", wire);
                source = wire;
            }
            Require(source != lhs && source != rhs && source != cycle.ResultRegister && source != unit.Id &&
                !source.StartsWith(prefix, StringComparison.Ordinal) && nodes.ContainsKey(source));
        }
        string result = Capture(cycle.ResultRegister, window.High);
        if (!split)
        {
            Operation(unit.Id, unit.Opcode!, lhs, rhs);
            Require(result == unit.Id);
            return;
        }
        string slice = prefix + "slice", partial = prefix + "partial", shift = prefix + "shift";
        Operation(unit.Id, "mul", lhs, slice);
        JsonElement selector = node(slice, "mux");
        CheckType(selector.GetProperty("resultType"));
        Require(Text(selector, "condition") == $"cw_pc_{window.High}" &&
            Text(selector, "whenFalse") == prefix + "low_bits" && Text(selector, "whenTrue") == prefix + "high_bits" &&
            Capture(partial, window.Low) == unit.Id && result == prefix + "result_bits");
        JsonElement amount = node(shift, "const");
        JsonElement mask = node(prefix + "mask", "const");
        CheckType(mask.GetProperty("type"));
        int half = unit.Width / 2;
        Require(Positive(amount.GetProperty("type"), "width") == 32 &&
            Text(amount, "bitPattern") == Convert.ToString(half, 2).PadLeft(32, '0') &&
            Text(mask, "bitPattern") == new string('0', half) + new string('1', half));
        Operation(prefix + "low_bits", "and", rhs, prefix + "mask");
        Operation(prefix + "high_bits", unit.Width == 32 ? "lshr32_mask5" : "lshr64_mask6", rhs, shift);
        Operation(prefix + "shifted", unit.Width == 32 ? "shl32_mask5" : "shl64_mask6", unit.Id, shift);
        Operation(prefix + "sum", "add", partial, prefix + "shifted");
        Operation(result, "bitcast", prefix + "sum");
    }

    private static void Fields(JsonElement row, string[] required, string[]? optional = null)
    {
        if (row.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected RAM object.");
        HashSet<string> names = row.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (!required.All(names.Contains) || names.Any(n => !required.Contains(n, StringComparer.Ordinal) &&
            !(optional?.Contains(n, StringComparer.Ordinal) ?? false)))
            throw new InvalidDataException("Missing or unknown RAM artifact field.");
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string RequiredDigest(string? value) => Digest(value) ? value! : throw new InvalidDataException("Invalid RAM digest.");
    private static string? OptionalDigest(JsonElement row, string name) =>
        !row.TryGetProperty(name, out JsonElement value) || value.ValueKind == JsonValueKind.Null ? null :
        RequiredDigest(value.ValueKind == JsonValueKind.String ? value.GetString() : null);
    private static bool Same(string? x, string? y) => x is not null && y is not null && StringComparer.OrdinalIgnoreCase.Equals(x, y);
    private static bool NullableSame(string? x, string? y) => x is null ? y is null : Same(x, y);
    private static void RequireObject(JsonElement x, string message) { if (x.ValueKind != JsonValueKind.Object) throw new InvalidDataException(message); }
    private static string? Text(JsonElement x, string name) => x.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
    private static string RequiredText(JsonElement x, string name, int limit) => Text(x, name) is { Length: > 0 } s && s.Length <= limit && !s.Any(char.IsControl) ? s : throw new InvalidDataException("Invalid RAM field " + name + ".");
    private static string? OptionalText(JsonElement x, string name, int limit) => !x.TryGetProperty(name, out JsonElement p) || p.ValueKind == JsonValueKind.Null ? null : BoundedString(p, limit);
    private static string BoundedString(JsonElement x, int limit) => x.ValueKind == JsonValueKind.String && x.GetString() is { Length: > 0 } s && s.Length <= limit && !s.Any(char.IsControl) ? s : throw new InvalidDataException("Invalid RAM string.");
    private static bool Bool(JsonElement x, string name) => x.TryGetProperty(name, out JsonElement p) && (p.ValueKind == JsonValueKind.True || p.ValueKind == JsonValueKind.False) ? p.GetBoolean() : throw new InvalidDataException("Invalid RAM boolean.");
    private static int Positive(JsonElement x, string name) => x.TryGetProperty(name, out JsonElement p) && p.TryGetInt32(out int n) && n > 0 ? n : throw new InvalidDataException("Invalid RAM integer " + name + ".");
    private static int PositiveOrZero(JsonElement x, string name) => x.TryGetProperty(name, out JsonElement p) && p.TryGetInt32(out int n) && n >= 0 ? n : throw new InvalidDataException("Invalid RAM integer " + name + ".");
    private static int NonNegative(JsonElement x, string name) => PositiveOrZero(x, name);
    private static IEnumerable<JsonElement> Array(JsonElement x, string name, int max) => x.TryGetProperty(name, out JsonElement p) && p.ValueKind == JsonValueKind.Array && p.GetArrayLength() <= max ? p.EnumerateArray() : throw new InvalidDataException("Invalid RAM array " + name + ".");
}

public sealed record StudioRamScheduledAccess(int Bank, string Region, int Phase, int Order, string Address,
    string Data, string? Guard, int InputVersion, int? OutputVersion, int Cycle, int Lane);
public sealed record StudioRamMemoryDependency(int From, int To, int Hazard, bool AcrossIteration);
public sealed record StudioRamMemorySchedule(int WritePorts, IReadOnlyList<StudioRamScheduledAccess> Accesses,
    IReadOnlyList<StudioRamMemoryDependency> Dependencies);
