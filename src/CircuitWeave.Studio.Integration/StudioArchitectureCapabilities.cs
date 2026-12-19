using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

public static class StudioArchitectureCapabilities
{
    public sealed record Limits(int MaximumPublishedBankElements, int MaximumSearchSeconds,
        int TemporalMinimumEnabledEdges, int TemporalMaximumEnabledEdges);

    public static void Validate(ReadOnlyMemory<byte> bytes)
        => _ = ReadLimits(bytes);

    public static bool ReadScalarResumeV2(ReadOnlyMemory<byte> bytes) => ReadReopenHost(bytes, false);
    public static bool ReadTransitionStageV1(ReadOnlyMemory<byte> bytes) => ReadReopenHost(bytes, true);

    private static bool ReadReopenHost(ReadOnlyMemory<byte> bytes, bool transition)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid reopen capability size.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Fields(root, "schema resultSchema hostMethod stops hostAvailable requiresCurrentInputLease publication verification " +
            (transition ? "clockedRtl requiresTransitionPin" :
                "refusalSchema architecture scheduleMaximumBytes automaticRetry hasFreshCscEvidence"));
        Match(root, "schema", transition ? "circuitweave.transition-stage-capabilities/v1" : "circuitweave.scalar-resume-capabilities/v2");
        Match(root, "resultSchema", transition ? "circuitweave.transition-stage-result/v1" : "circuitweave.compiler-stage-result/v2");
        Match(root, "hostMethod", transition ? "CompileReopenedTransitionAsync" : "ResumeScalarAsync");
        Match(root, "publication", "NotRun");
        Match(root, "verification", "NotRun");
        string[] expected = transition ? ["hwir", "rtl"] : ["schedule", "hwir", "rtl"];
        var stops = root.GetProperty("stops");
        if (stops.ValueKind != JsonValueKind.Array || stops.GetArrayLength() != expected.Length ||
            !stops.EnumerateArray().Select(s => s.ValueKind == JsonValueKind.String ? s.GetString() : null).SequenceEqual(expected) ||
            root.GetProperty("requiresCurrentInputLease").ValueKind != JsonValueKind.True ||
            root.GetProperty("hostAvailable").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Unsupported reopen stops or input lease contract.");
        if (transition)
        {
            Match(root, "clockedRtl", "CandidateOnly");
            if (root.GetProperty("requiresTransitionPin").ValueKind != JsonValueKind.True)
                throw new InvalidDataException("Missing transition approval requirement.");
        }
        else
        {
            Match(root, "refusalSchema", "circuitweave.project-reuse-refusal/v1");
            Match(root, "architecture", "fixed");
            var limit = root.GetProperty("scheduleMaximumBytes");
            if (limit.ValueKind != JsonValueKind.Number || !limit.TryGetInt32(out int size) || size != 1024 * 1024 ||
                root.GetProperty("automaticRetry").ValueKind != JsonValueKind.False ||
                root.GetProperty("hasFreshCscEvidence").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Unsupported scalar resume admission contract.");
        }
        return root.GetProperty("hostAvailable").GetBoolean();
    }

    public static bool ReadProjectReuseV2(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid project reuse capability size.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Fields(root, "schema projectPin reuse refusalSchema hostMethod hostFormats hostAvailable atomicLeaseRevisionCheck conflictReason automaticRetry requiresCurrentInputLease hasFreshCscEvidence publication verification");
        Match(root, "schema", "circuitweave.project-reuse-capabilities/v2");
        Match(root, "projectPin", "hardwarebridge/project-pin/v1");
        Match(root, "reuse", "hardwarebridge/project-request-reuse/v1");
        Match(root, "refusalSchema", "circuitweave.project-reuse-refusal/v1");
        Match(root, "hostMethod", "CompileReopenedAsync");
        Match(root, "conflictReason", "Stale");
        Match(root, "publication", "NotRun");
        Match(root, "verification", "NotRun");
        var formats = root.GetProperty("hostFormats");
        if (formats.ValueKind != JsonValueKind.Array || formats.GetArrayLength() != 2 ||
            formats[0].ValueKind != JsonValueKind.String || !formats[0].ValueEquals("scalar-stage-v2") ||
            formats[1].ValueKind != JsonValueKind.String || !formats[1].ValueEquals("elastic-v2") ||
            root.GetProperty("automaticRetry").ValueKind != JsonValueKind.False ||
            root.GetProperty("requiresCurrentInputLease").ValueKind != JsonValueKind.True ||
            root.GetProperty("hasFreshCscEvidence").ValueKind != JsonValueKind.False ||
            root.GetProperty("hostAvailable").ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            root.GetProperty("atomicLeaseRevisionCheck").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Unsupported Core project reuse contract.");
        return root.GetProperty("hostAvailable").GetBoolean() && root.GetProperty("atomicLeaseRevisionCheck").GetBoolean();
    }

    // Core Program.cs, architecture-capabilities --result-format scalar-resume-v1.
    // The response identifies a build feature only. No selection, authority or run is admitted.
    public static bool ReadScalarResumeV1(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid scalar resume capability size.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Fields(root, "schema resultSchema architecture option keys stops authority available ambiguity missingSchedule publication verification rtl");
        Match(root, "schema", "circuitweave.scalar-resume-capabilities/v1");
        Match(root, "resultSchema", "circuitweave.compiler-stage-result/v1");
        Match(root, "architecture", "fixed");
        Match(root, "option", "--resume-compatible");
        Match(root, "keys", "semanticStageSha256,birStageSha256");
        Match(root, "authority", "HardwareBridge");
        Match(root, "ambiguity", "Refused");
        Match(root, "missingSchedule", "Refused");
        Match(root, "publication", "NotRun");
        Match(root, "verification", "NotRun");
        Match(root, "rtl", "CandidateOnly");
        var stops = root.GetProperty("stops");
        if (stops.ValueKind != JsonValueKind.Array || stops.GetArrayLength() != 3 ||
            !stops.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null)
                .SequenceEqual(new[] { "schedule", "hwir", "rtl" }))
            throw new InvalidDataException("Unsupported scalar resume stops.");
        return root.GetProperty("available").ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("Invalid scalar resume availability.")
        };
    }

    public static Limits ReadLimits(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid architecture capabilities size.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { MaxDepth = 8, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Fields(root, "schema maximumBytes publication verification targetMeasurements policy timingUnit ranked temporal");
        Match(root, "schema", "circuitweave.architecture-capabilities/v1");
        Number(root, "maximumBytes", 8388608);
        foreach (var name in new[] { "publication", "verification", "targetMeasurements" }) Match(root, name, "NotRun");
        Match(root, "policy", "NotEstablished");
        Match(root, "timingUnit", "enabledEdges");
        var ranked = root.GetProperty("ranked");
        Fields(ranked, "resultFormat schema architecture stopAfter clockedRtl resume exactReplay executionModel maximumSearchSeconds priorities separator direction objectives selection searchContract maximumBankElements");
        Match(ranked, "resultFormat", "ram-ranked-v1");
        Match(ranked, "schema", "circuitweave.ram-ranked/v1");
        Match(ranked, "architecture", "ram-variants");
        Match(ranked, "stopAfter", "rtl");
        Match(ranked, "clockedRtl", "CandidateOnly");
        Match(ranked, "resume", "Bir");
        Match(ranked, "exactReplay", "Hwir");
        Match(ranked, "executionModel", "TransactionFsm");
        int seconds = Positive(ranked, "maximumSearchSeconds");
        Match(ranked, "priorities", "--ram-priorities");
        Match(ranked, "separator", ",");
        Match(ranked, "direction", "Minimize");
        Match(ranked, "selection", "boundedParetoLexicographic");
        Match(ranked, "searchContract", "circuitweave.ram-structural-capabilities/v3");
        int bankElements = Positive(ranked, "maximumBankElements");
        var objectives = ranked.GetProperty("objectives");
        string[] names = ["hwirNodes", "operations", "registers", "muxes", "maximumEnabledEdges", "declaredInitiationIntervalCeilingEnabledEdges"];
        string[] units = ["nodes", "operations", "registers", "muxes", "enabledEdges", "enabledEdges"];
        if (objectives.ValueKind != JsonValueKind.Array || objectives.GetArrayLength() != names.Length)
            throw new InvalidDataException("Invalid ranked objectives.");
        int index = 0;
        foreach (var objective in objectives.EnumerateArray())
        {
            Fields(objective, "name unit");
            Match(objective, "name", names[index]);
            Match(objective, "unit", units[index++]);
        }
        var temporal = root.GetProperty("temporal");
        Fields(temporal, "resultFormat schema architecture stopAfter schedule bound minimum maximum opcodes order roots checkpoint");
        Match(temporal, "resultFormat", "temporal-structural-v1");
        Match(temporal, "schema", "circuitweave.temporal-structural/v1");
        Match(temporal, "architecture", "temporal");
        Match(temporal, "stopAfter", "hwir");
        Match(temporal, "schedule", "interfaceOnly");
        Match(temporal, "bound", "--temporal-max-edges");
        int minimum = Positive(temporal, "minimum");
        int maximum = Positive(temporal, "maximum");
        if (minimum > maximum) throw new InvalidDataException("Invalid temporal capability range.");
        Number(temporal, "roots", 1);
        Match(temporal, "order", "enabledEdgesThenOpcode");
        Match(temporal, "checkpoint", "Unsupported");
        var opcodes = temporal.GetProperty("opcodes");
        string[] expected = ["add", "sub", "mul", "and", "or", "xor"];
        if (opcodes.ValueKind != JsonValueKind.Array || opcodes.GetArrayLength() != expected.Length ||
            !opcodes.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null).SequenceEqual(expected))
            throw new InvalidDataException("Invalid temporal opcodes.");
        return new(bankElements, seconds, minimum, maximum);
    }

    private static int Positive(JsonElement element, string name)
    {
        var value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int actual) || actual <= 0)
            throw new InvalidDataException("Invalid architecture capability: " + name);
        return actual;
    }

    internal static void Fields(JsonElement element, string fields)
    {
        string[] expected = fields.Split(' ');
        if (element.ValueKind != JsonValueKind.Object || element.EnumerateObject().Count() != expected.Length ||
            expected.Any(name => !element.TryGetProperty(name, out _)))
            throw new InvalidDataException("Unexpected or missing architecture contract fields.");
    }

    private static void Match(JsonElement element, string name, string expected)
    {
        var value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() != expected)
            throw new InvalidDataException("Unsupported architecture capability: " + name);
    }

    private static void Number(JsonElement element, string name, int expected)
    {
        var value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int actual) || actual != expected)
            throw new InvalidDataException("Unsupported architecture capability: " + name);
    }
}
