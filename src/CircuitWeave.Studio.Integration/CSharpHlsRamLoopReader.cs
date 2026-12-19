using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public sealed record StudioRamExecutionPhase(int Phase, string? Block, string Action, int? NextPhase);
public sealed record StudioRamExecutionMap(int MaximumEnabledEdges, string Clock, string Enable,
    IReadOnlyList<StudioRamExecutionPhase> Phases);

/// <summary>Diagnostic projection of a Core loop witness. This does not independently verify HWIR semantics.</summary>
public sealed record StudioRamLoopWitness(
    string BirSha256,
    string RequestSha256,
    string SnapshotSha256,
    string HwirSha256,
    string? RtlSha256,
    int MaximumIterations,
    int MaximumEnabledEdges,
    string CompareNode,
    string InductionRegister,
    string IncrementNode,
    string CompletionEdge,
    string Clock,
    string Enable,
    IReadOnlyList<string> SharedUnits)
{
    public const string EvidenceBoundary = "Pinned Core diagnostic witness; independent loop, allocation, HWIR and RTL semantic verification has not been performed by Studio.";
    public StudioRamExecutionMap? ExecutionMap { get; init; }
    public int LogicalMaximumEnabledEdges { get; init; }
    public StudioRamInductionRange? Induction { get; init; }
}

public sealed record StudioRamInductionRange(int Start, int Stride, int ExclusiveExtent, int LowerInclusive);

public static class CSharpHlsRamLoopReader
{
    private const string WitnessSchema = "circuitweave.ram-loop-bound/v1";
    private const string AllocationSchema = "circuitweave.ram-allocation/v1";
    private const string LineageSchema = "circuitweave.ram-architecture-lineage/v1";
    private const int MaximumBytes = 1024 * 1024;

    public static StudioRamLoopWitness Read(ReadOnlyMemory<byte> witnessBytes,
        ReadOnlyMemory<byte> allocationBytes, ReadOnlyMemory<byte> lineageBytes, int maximumEnabledEdges)
    {
        if (witnessBytes.Length is < 1 or > MaximumBytes || allocationBytes.Length is < 1 or > MaximumBytes ||
            lineageBytes.Length is < 1 or > MaximumBytes || maximumEnabledEdges < 1)
            throw new InvalidDataException("RAM loop witness inputs exceed the diagnostic reader bounds.");

        using var witnessDoc = JsonDocument.Parse(witnessBytes, Options);
        using var allocationDoc = JsonDocument.Parse(allocationBytes, Options);
        using var lineageDoc = JsonDocument.Parse(lineageBytes, Options);
        JsonElement witness = witnessDoc.RootElement;
        JsonElement certificate = witness.GetProperty("certificate");
        JsonElement allocationRoot = allocationDoc.RootElement;
        JsonElement lineage = lineageDoc.RootElement;
        RequireSchema(certificate, "schema", WitnessSchema);
        bool staged = Text(allocationRoot, "schema") == "circuitweave.ram-allocation/v2";
        RequireSchema(allocationRoot, "schema", staged ? "circuitweave.ram-allocation/v2" : AllocationSchema);
        RequireSchema(lineage, "schema", staged ? "circuitweave.ram-architecture-lineage/v2" : LineageSchema);

        JsonElement loop = certificate.GetProperty("loop");
        JsonElement architecture = certificate.GetProperty("architecture");
        string bir = Pin(loop, "birSha256");
        string request = Pin(certificate, "requestSha256");
        string snapshot = Pin(certificate, "snapshotSha256");
        string hwir = Pin(certificate, "hwirSha256");
        string? rtl = OptionalPin(certificate, "rtlSha256");
        string allocationPin = Pin(witness, "allocationSha256");
        string lineagePin = Pin(witness, "architectureLineageSha256");
        if (!Equal(allocationPin, Hash(allocationBytes.Span)) || !Equal(lineagePin, Hash(lineageBytes.Span)))
            throw new InvalidDataException("RAM loop witness does not pin the supplied allocation and architecture lineage bytes.");
        Match(Pin(allocationRoot, "requestSha256"), request, "request");
        Match(Pin(allocationRoot, "snapshotSha256"), snapshot, "snapshot");
        Match(Pin(allocationRoot, "hwirSha256"), hwir, "HWIR");
        Match(Pin(lineage, "requestSha256"), request, "request");
        Match(Pin(lineage, "snapshotSha256"), snapshot, "snapshot");
        Match(Pin(lineage, "hwirSha256"), hwir, "HWIR");
        Match(Pin(lineage, "ramBirSha256"), bir, "RAM BIR");
        Match(OptionalPin(lineage, "rtlSha256"), rtl, "RTL");

        JsonElement allocation = allocationRoot.GetProperty("allocation");
        JsonElement metrics = allocationRoot.GetProperty("metrics");
        if (allocation.ValueKind != JsonValueKind.Object || metrics.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("RAM allocation plan or metrics are malformed.");
        Match(Pin(allocation, "birSha256"), bir, "RAM BIR");
        Match(Pin(metrics, "birSha256"), bir, "RAM BIR");
        Match(Pin(metrics, "hwirSha256"), hwir, "HWIR");
        if (!JsonElement.DeepEquals(architecture, metrics) ||
            !JsonElement.DeepEquals(loop.GetProperty("phases"), allocation.GetProperty("phases")) ||
            metrics.GetProperty("sharedOpcode").GetString() != lineage.GetProperty("sharedOpcode").GetString())
            throw new InvalidDataException("RAM control witness has different metrics, phases or opcode.");
        Match(OptionalPin(allocationRoot, "rtlSha256"), rtl, "allocation RTL");
        int witnessEdges = loop.GetProperty("maximumEnabledEdges").GetInt32();
        int phases = allocation.GetProperty("phases").GetArrayLength();
        var offsets = new int[phases + 1];
        var reads = new int[phases + 1];
        var events = new Dictionary<(int Phase, int Offset), string>();
        foreach (var unit in allocation.GetProperty("units").EnumerateArray())
        {
            int latency = unit.TryGetProperty("timing", out var timing) && timing.ValueKind == JsonValueKind.Object
                ? timing.GetProperty("resultLatency").GetInt32() : 0;
            if (latency is < 0 or > 3) throw new InvalidDataException("Unsupported RAM unit timing.");
            foreach (var use in unit.GetProperty("uses").EnumerateArray())
            {
                int phase = use.GetProperty("phase").GetInt32();
                if (phase < 1 || phase > phases) throw new InvalidDataException("Invalid RAM unit phase.");
                int start = use.TryGetProperty("issueOffset", out var offset) ? offset.GetInt32() : 0;
                if (start is < 0 or >= 128 || start != 0 && (!staged || latency != 2))
                    throw new InvalidDataException("Unsupported RAM issue offset.");
                offsets[phase] = Math.Max(offsets[phase], start + latency);
                if (latency > 0)
                {
                    events[(phase, start)] = "CaptureOperands";
                    events.TryAdd((phase, start + latency - 1), "CaptureResult");
                    if (latency == 3) events.TryAdd((phase, start + 1), "CaptureLowProduct");
                }
            }
        }
        if (allocation.TryGetProperty("memorySchedule", out var schedule) && schedule.ValueKind == JsonValueKind.Object)
            foreach (var access in schedule.GetProperty("accesses").EnumerateArray())
                if (access.GetProperty("outputVersion").ValueKind == JsonValueKind.Null)
                {
                    int phase = access.GetProperty("phase").GetInt32(), cycle = access.GetProperty("cycle").GetInt32();
                    if (phase < 1 || phase > phases || cycle is < 0 or > 127)
                        throw new InvalidDataException("Invalid RAM memory read phase.");
                    reads[phase] = Math.Max(reads[phase], cycle + 1);
                }
        for (int i = 1; i <= phases; i++) offsets[i] += reads[i];
        if (phases < 1 || phases + offsets.Sum() > 128 || witnessEdges < 1 || (witnessEdges - 1) % phases != 0 ||
            1L + (witnessEdges - 1L) / phases * (phases + offsets.Sum()) != maximumEnabledEdges)
            throw new InvalidDataException("RAM loop bound differs from the pinned transaction timing limit.");
        int iterations = loop.GetProperty("maximumIterations").GetInt32();
        StudioRamInductionRange? induction = null;
        if (loop.TryGetProperty("induction", out var range) && range.ValueKind != JsonValueKind.Null)
        {
            int start = range.GetProperty("start").GetInt32();
            int stride = range.GetProperty("stride").GetInt32();
            int extent = range.GetProperty("exclusiveExtent").GetInt32();
            int lower = range.GetProperty("lowerInclusive").GetInt32();
            if (lower < 0 || start < lower || start >= extent || extent > 65534 ||
                stride == 0 || Math.Abs((long)stride) > 65534 ||
                (stride < 0 ? start != extent - 1 : lower != 0))
                throw new InvalidDataException("Unsupported RAM induction range.");
            int trips = 1 + (stride > 0 ? (extent - 1 - start) / stride : (start - lower) / -stride);
            if (trips != iterations)
                throw new InvalidDataException("RAM induction range differs from the certified iteration bound.");
            induction = new(start, stride, extent, lower);
        }
        if (iterations < 0 || phases is < 2 or > 32 ||
            1L + (iterations + 1L) * phases != witnessEdges)
            throw new InvalidDataException("RAM loop iteration bound is outside the enabled-edge bound.");
        var blocks = loop.GetProperty("phases").EnumerateArray().Select(p => Text(p, "block")).ToHashSet(StringComparer.Ordinal);
        if (blocks.Count != phases || new[] { "entry", "header", "preheader", "latch" }.Any(key => !blocks.Contains(Text(loop, key))) ||
            !loop.GetProperty("banks").EnumerateArray().Select(b => Text(b, "target")).SequenceEqual(
                allocation.GetProperty("banks").EnumerateArray().Select(b => Text(b, "target")), StringComparer.Ordinal))
            throw new InvalidDataException("RAM witness has incompatible block or bank membership.");

        string[] sharedUnits = certificate.GetProperty("sharedUnits").EnumerateArray()
            .Select(item => item.ValueKind == JsonValueKind.String ? item.GetString()! :
                throw new InvalidDataException("RAM loop shared unit identity is malformed."))
            .ToArray();
        if (sharedUnits.Any(string.IsNullOrWhiteSpace) || sharedUnits.Distinct(StringComparer.Ordinal).Count() != sharedUnits.Length)
            throw new InvalidDataException("RAM loop shared unit identities are empty or duplicated.");

        if (!sharedUnits.SequenceEqual(allocation.GetProperty("units").EnumerateArray()
                .Select(unit => unit.GetProperty("id").GetString()).Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Loop witness shared units differ from the RAM plan.");
        string clock = Text(certificate, "clock"), enable = Text(certificate, "enable");
        return new(bir, request, snapshot, hwir, rtl, iterations, maximumEnabledEdges,
            Text(certificate, "compareNode"), Text(certificate, "inductionRegister"),
            Text(certificate, "incrementNode"), Text(certificate, "completionEdge"),
            clock, enable, Array.AsReadOnly(sharedUnits))
        {
            LogicalMaximumEnabledEdges = witnessEdges,
            Induction = induction,
            ExecutionMap = allocationRoot.TryGetProperty("executionMap", out var map)
                ? ReadExecutionMap(map, clock, enable, maximumEnabledEdges, loop.GetProperty("phases"), offsets, reads, events)
                : null
        };
    }

    private static StudioRamExecutionMap ReadExecutionMap(JsonElement map, string clock, string enable,
        int maximumEnabledEdges, JsonElement controlPhases, IReadOnlyList<int> offsets, IReadOnlyList<int> reads,
        IReadOnlyDictionary<(int Phase, int Offset), string> events)
    {
        RequireSchema(map, "schema", "circuitweave.ram-execution-map/v1");
        var phases = map.GetProperty("phases");
        int count = controlPhases.GetArrayLength();
        if (Text(map, "clock") != clock || Text(map, "enable") != enable ||
            map.GetProperty("resetDominatesHold").ValueKind != JsonValueKind.True ||
            map.GetProperty("maximumEnabledEdges").GetInt32() != maximumEnabledEdges ||
            phases.GetArrayLength() != 1 + count + offsets.Sum())
            throw new InvalidDataException("RAM execution map differs from the pinned loop and timing.");

        var typed = phases.EnumerateArray().Select(row => new StudioRamExecutionPhase(row.GetProperty("phase").GetInt32(),
            row.GetProperty("block").GetString(), Text(row, "action"),
            row.GetProperty("nextPhase") is { ValueKind: JsonValueKind.Null } ? null : row.GetProperty("nextPhase").GetInt32())).ToArray();
        RequirePhase(0, null, "SampleInputs", null);
        int launch = count + 1;
        for (int i = 1; i <= count; i++)
        {
            var row = controlPhases[i - 1];
            if (row.GetProperty("phase").GetInt32() != i)
                throw new InvalidDataException("RAM logical control phases are out of order.");
            string block = Text(row, "block");
            RequirePhase(i, block, "CommitBlock", null);
            for (int j = 0; j < offsets[i]; j++)
            {
                string action = j < reads[i] ? "CaptureMemoryRead" :
                    events.TryGetValue((i, j - reads[i]), out var issued) ? issued :
                    throw new InvalidDataException("Unaccounted registered issue cycle.");
                RequirePhase(launch + j, block, action, j + 1 == offsets[i] ? i : launch + j + 1);
            }
            launch += offsets[i];
        }
        return new(maximumEnabledEdges, clock, enable, Array.AsReadOnly(typed));

        void RequirePhase(int phase, string? block, string action, int? next)
        {
            var row = typed[phase];
            if (row.Phase != phase || row.Block != block || row.Action != action || row.NextPhase != next)
                throw new InvalidDataException("RAM execution phase differs from its typed logical and physical bindings.");
        }
    }
    private static readonly JsonDocumentOptions Options = new() { MaxDepth = 32, AllowDuplicateProperties = false };
    private static void RequireSchema(JsonElement row, string field, string expected)
    { if (Text(row, field) != expected) throw new InvalidDataException("Unsupported RAM lineage schema."); }
    private static string Text(JsonElement row, string field) => row.GetProperty(field).GetString() is { Length: > 0 } value
        ? value : throw new InvalidDataException("Malformed RAM loop witness field " + field + ".");
    private static string Pin(JsonElement row, string field) => IsDigest(Text(row, field))
        ? Text(row, field) : throw new InvalidDataException("Malformed RAM loop pin " + field + ".");
    private static string? OptionalPin(JsonElement row, string field)
    {
        if (!row.TryGetProperty(field, out JsonElement value) || value.ValueKind == JsonValueKind.Null) return null;
        string pin = value.GetString() ?? throw new InvalidDataException("Malformed optional RAM loop pin " + field + ".");
        return IsDigest(pin) ? pin : throw new InvalidDataException("Malformed optional RAM loop pin " + field + ".");
    }
    private static bool IsDigest(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool Equal(string? left, string? right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    private static void Match(string? actual, string? expected, string label)
    { if (!Equal(actual, expected)) throw new InvalidDataException("RAM loop " + label + " identity mismatch."); }
}
