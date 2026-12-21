using System.Text.Json;
using System.Text.Json.Nodes;

namespace CircuitWeave.Studio.Integration;

public static class StudioStructuralGraphCapability
{
    public const string Format = "studio-structural-graph-v1";
    public const string FormatV2 = "studio-structural-graph-v2";
    public const string ScheduledFormatV2 = "studio-scheduled-structural-graph-v2";
    public const string RamFormatV2 = "studio-ram-graph-v2";
    public const string GraphSchema = Contracts.StudioContractVersions.Graph;
    public const string GraphSchemaV2 = Contracts.StudioContractVersions.GraphV2;
    public const string ArtifactId = "structural-graph";
    public const string MediaType = "application/vnd.circuitweave.structural-graph+json";

    public static string FormatForSchema(string schema) => schema switch
    {
        GraphSchema => Format,
        GraphSchemaV2 => FormatV2,
        _ => throw new InvalidDataException("Unsupported Studio structural graph format.")
    };

    public static void Validate(ReadOnlyMemory<byte> bytes) => Validate(bytes, GraphSchema);

    public static void Validate(ReadOnlyMemory<byte> bytes, string schema) => Validate(bytes, schema, scheduled: false);

    public static void Validate(ReadOnlyMemory<byte> bytes, string schema, bool scheduled) =>
        Validate(bytes, schema, scheduled, ram: false);

    public static void Validate(ReadOnlyMemory<byte> bytes, string schema, bool scheduled, bool ram)
    {
        if (bytes.Length is < 1 or > 4096)
            throw new InvalidDataException("Invalid structural graph capability size.");
        if (scheduled && ram || (scheduled || ram) && schema != GraphSchemaV2)
            throw new InvalidDataException("Scheduled structural graph requires the v2 graph schema.");
        bool hierarchy = FormatForSchema(schema) == FormatV2;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            var capability = new
                {
                    schema = ram ? "circuitweave.studio-ram-structural-graph-capabilities/v1" :
                        scheduled ? "circuitweave.studio-scheduled-structural-graph-capabilities/v1" :
                        "circuitweave.studio-structural-graph-capabilities/" + (hierarchy ? "v2" : "v1"),
                    graphSchema = schema,
                    projectSchema = Contracts.StudioContractVersions.Project,
                    artifactId = ArtifactId,
                    artifactKind = "structuralGraph",
                    mediaType = MediaType,
                    maximumGraphBytes = Model.StudioJson.MaxGraphBytes,
                    scope = ram ? "FinalUnrankedRamPublication" :
                        scheduled ? "FinalScheduledFixedBindingsPublication" : "FinalUnscheduledScalarPublication",
                    trust = "StructuralOnly"
                };
            JsonObject expected = JsonSerializer.SerializeToNode(capability)!.AsObject();
            if (hierarchy)
            {
                expected["maximumHierarchyOccurrences"] = 4096;
                expected["maximumHierarchyRows"] = 65536;
                expected["maximumHierarchyDepth"] = 128;
                expected["maximumHierarchySegmentBytes"] = 1024;
            }
            if (!JsonElement.DeepEquals(document.RootElement, JsonSerializer.SerializeToElement(expected)))
                throw new InvalidDataException("Incompatible structural graph capability.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Malformed structural graph capability.", exception);
        }
    }
}

public static class StudioArchitectureCapabilities
{
    public sealed record Limits(int MaximumPublishedBankElements, int MaximumSearchSeconds,
        int TemporalMinimumEnabledEdges, int TemporalMaximumEnabledEdges);

    public sealed record ExecutionModel(string Model, string Scope, string TimingSource,
        string Progress, int? FixedInitiationInterval, string? HardwareProfile);

    // Probe data describes the SDK surface only. No UI execution grant is derived.
    public static IReadOnlyList<ExecutionModel> ReadExecutionModels(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Execution model inventory exceeds its limit.");
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement root = doc.RootElement;
        Fields(root, "schema models modulo targetMeasurements publication verification");
        Match(root, "schema", "circuitweave.execution-models/v1");
        Match(root, "modulo", "AnalyticalCertificatesOnly");
        foreach (string? key in new[] { "targetMeasurements", "publication", "verification" }) Match(root, key, "NotRun");
        JsonElement models = root.GetProperty("models");
        if (models.GetArrayLength() is < 1 or > 7) throw new InvalidDataException("Unsupported execution model inventory.");
        List<ExecutionModel> result = new List<ExecutionModel>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement row in models.EnumerateArray())
        {
            Fields(row, "model scope timingSource progress fixedInitiationInterval hardwareProfile");
            ExecutionModel item = row.Deserialize<ExecutionModel>(JsonSerializerOptions.Web)!;
            if (item.Model is not ("Combinational" or "CycleExact" or "FixedLatency" or "AutoScheduled" or
                "Pipelined" or "Elastic" or "TransactionFsm") || !seen.Add(item.Model) ||
                new[] { item.Scope, item.TimingSource, item.Progress, item.HardwareProfile ?? "absent" }
                    .Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.Any(char.IsControl)) ||
                row.GetProperty("fixedInitiationInterval").ValueKind is not (JsonValueKind.Number or JsonValueKind.Null) ||
                item.FixedInitiationInterval is <= 0 ||
                item.Model == "Elastic" && (item.Scope != "FixedPipelineWrapperOnly" || item.Progress != "GlobalStall"))
                throw new InvalidDataException("Invalid or incompatible execution model.");
            result.Add(item);
        }
        return result.AsReadOnly();
    }

    public sealed record RamLoopLimits(int MaximumEnabledEdges, int MaximumPhysicalPhases,
        int SdkMaximumBankElements, int PublishedMaximumBankElements, IReadOnlyList<string> Bounds);

    public static RamLoopLimits ReadRamLoopV2(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid RAM loop inventory size.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        Fields(root, "schema nestedHeaders preheadersPerHeader multipleUnconditionalLatches combinedIterationBudget " +
            "cyclicHelperContinuation conditionalLatchesWithForwardExit cyclicIdentityTailCall induction commonConstantStride " +
            "inclusiveSupported bounds maximumEnabledEdges maximumPhysicalPhases sdkMaximumBankElements " +
            "publishedMaximumBankElements multipleLatchWritebackOverlap timing independentVerification");
        Match(root, "schema", "circuitweave.ram-loop-capabilities/v2");
        Match(root, "combinedIterationBudget", "product(trips+1)-1");
        Match(root, "cyclicHelperContinuation", "unchecked-int32-left-chain");
        Match(root, "induction", "int32");
        Match(root, "timing", "SingleFlight");
        Match(root, "independentVerification", "NotRun");
        Number(root, "preheadersPerHeader", 1);
        Number(root, "maximumEnabledEdges", 65536);
        Number(root, "maximumPhysicalPhases", 128);
        Number(root, "sdkMaximumBankElements", 64);
        Number(root, "publishedMaximumBankElements", 16);
        string[] bounds = ["constant", "byte", "sbyte", "masked-int32", "masked-byte", "masked-sbyte"];
        if (new[] { "nestedHeaders", "multipleUnconditionalLatches", "conditionalLatchesWithForwardExit",
                "cyclicIdentityTailCall", "commonConstantStride", "inclusiveSupported" }
                .Any(name => root.GetProperty(name).ValueKind != JsonValueKind.True) ||
            root.GetProperty("multipleLatchWritebackOverlap").ValueKind != JsonValueKind.False ||
            !root.GetProperty("bounds").EnumerateArray().Select(v => v.GetString()).SequenceEqual(bounds))
            throw new InvalidDataException("Unsupported RAM loop capabilities.");
        return new(65536, 128, 64, 16, Array.AsReadOnly(bounds));
    }

    public sealed record ReopenedStageCapabilities(bool ProjectSdk, bool TransitionSdk);

    public static ReopenedStageCapabilities ReadReopenedStageV1(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid reopened stage capability size.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        Fields(root, "schema resultSchema maximumBytes projectPin scalar scalarInput maximumInputBytes scheduleMaximumBytes requiresSelectionPin requiresTransitionPin transition elastic composition maximumInlineCompositionBytes projectSdk transitionSdk requiresIsolatedHost requiresCurrentInputLease automaticRetry hasFreshCscEvidence statuses publication verification");
        Match(root, "schema", "circuitweave.reopened-stage-capabilities/v1");
        Match(root, "resultSchema", "circuitweave.reopened-stage/v1");
        Match(root, "projectPin", "hardwarebridge/project-pin/v1");
        Match(root, "scalar", "scalar-resume-v2");
        Match(root, "scalarInput", "circuitweave.scalar-resume-input/v1");
        Match(root, "transition", "transition-stage-v1");
        Match(root, "elastic", "elastic-v2");
        Match(root, "composition", "circuitweave.fixed-bindings/v2");
        Number(root, "maximumBytes", 1024 * 1024);
        Number(root, "maximumInputBytes", 2 * 1024 * 1024);
        Number(root, "scheduleMaximumBytes", 1024 * 1024);
        Number(root, "maximumInlineCompositionBytes", 96 * 1024);
        Match(root, "publication", "NotRun");
        Match(root, "verification", "NotRun");
        foreach (string? name in new[] { "requiresSelectionPin", "requiresTransitionPin", "requiresIsolatedHost", "requiresCurrentInputLease" })
            if (root.GetProperty(name).ValueKind != JsonValueKind.True)
                throw new InvalidDataException("Missing reopened stage requirement: " + name);
        foreach (string? name in new[] { "automaticRetry", "hasFreshCscEvidence" })
            if (root.GetProperty(name).ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Unsupported reopened stage capability: " + name);
        JsonElement statuses = root.GetProperty("statuses");
        if (statuses.ValueKind != JsonValueKind.Array || statuses.GetArrayLength() != 2 ||
            statuses[0].ValueKind != JsonValueKind.String || !statuses[0].ValueEquals("CandidateOnly") ||
            statuses[1].ValueKind != JsonValueKind.String || !statuses[1].ValueEquals("BackendFailed"))
            throw new InvalidDataException("Unsupported reopened stage statuses.");
        static bool Available(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw new InvalidDataException("Invalid reopened stage SDK availability.")
        };
        bool project = Available(root.GetProperty("projectSdk"));
        bool transition = Available(root.GetProperty("transitionSdk"));
        if (transition && !project) throw new InvalidDataException("Transition requires project SDK.");
        return new(project, transition);
    }

    public static bool SupportsScalarMappingV3(ReadOnlyMemory<byte> bytes) => SupportsScalarMapping(bytes, "v3");

    public static bool SupportsScalarMappingV4(ReadOnlyMemory<byte> bytes) => SupportsScalarMapping(bytes, "v4");

    public static bool SupportsPublishedFixedBindingsV4(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 4096) return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            return JsonElement.DeepEquals(document.RootElement, JsonSerializer.SerializeToElement(new
            {
                schema = "circuitweave.fixed-binding-publication-capabilities/v1",
                resultFormat = "compilation-v1", composition = "circuitweave.fixed-bindings/v4",
                artifactId = "fixed-bindings", scope = "StandaloneScalarRoots", architecture = "fixed",
                schedulePinRequired = true, maximumRoots = 16, maximumArtifactBytes = 96 * 1024,
                publication = "CandidateOnly", verification = "NotRun"
            }));
        }
        catch (JsonException) { return false; }
    }

    public static bool SupportsRamCandidateReviewPinV1(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 4096) return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            return JsonElement.DeepEquals(document.RootElement, JsonSerializer.SerializeToElement(new
            {
                schema = "circuitweave.ram-candidate-pin-capabilities/v1", artifactId = "ram-candidate-review-pin",
                format = "circuitweave.ram-candidate-review-pin/v1", resultFormat = "ram-compilation-v2",
                maximumArtifactBytes = 4096
            }));
        }
        catch (JsonException) { return false; }
    }

    private static bool SupportsScalarMapping(ReadOnlyMemory<byte> bytes, string version)
    {
        if (bytes.Length is < 1 or > 4096) return false;
        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            return JsonElement.DeepEquals(document.RootElement, JsonSerializer.SerializeToElement(new
            {
                schema = "circuitweave.scalar-mapping-capabilities/" + version,
                resultSchema = "circuitweave.compiler-stage-result/v2",
                composition = "circuitweave.fixed-bindings/" + version,
                scope = "StandaloneScalarRoots", architecture = "fixed", schedulePinRequired = true,
                maximumRoots = 16, maximumInlineCompositionBytes = 96 * 1024,
                stops = new[] { "schedule", "hwir", "rtl" },
                publication = "NotRun", verification = "NotRun", rtl = "CandidateOnly"
            }));
        }
        catch (JsonException) { return false; }
    }

    public static void Validate(ReadOnlyMemory<byte> bytes)
        => _ = ReadLimits(bytes);

    public const int MaximumResumeScheduleBytes = 1024 * 1024;

    // These describe a single deployed Core build. Availability is not an
    // input lease, invocation transport, or permission to compile.
    public sealed record ReopenCapabilities(bool AtomicReuse, bool ScalarResume, bool? TransitionStage);

    public static ReopenCapabilities ReadReopenCapabilities(ReadOnlyMemory<byte> projectReuseV2,
        ReadOnlyMemory<byte> scalarResumeV2, ReadOnlyMemory<byte>? transitionStageV1)
    {
        bool reuse = ReadProjectReuseV2(projectReuseV2);
        bool scalar = ReadScalarResumeV2(scalarResumeV2);
        bool? transition = transitionStageV1 is { } probe ? ReadTransitionStageV1(probe) : null;
        if (!reuse && (scalar || transition == true))
            throw new InvalidDataException("Inconsistent Core Host capabilities. Check the pinned deployment version.");
        return new(reuse, scalar, transition);
    }

    public static bool ReadScalarResumeV2(ReadOnlyMemory<byte> bytes) => ReadReopenHost(bytes, false);
    public static bool ReadTransitionStageV1(ReadOnlyMemory<byte> bytes) => ReadReopenHost(bytes, true);

    private static bool ReadReopenHost(ReadOnlyMemory<byte> bytes, bool transition)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid reopen capability size.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        Fields(root, "schema resultSchema hostMethod stops hostAvailable requiresCurrentInputLease publication verification " +
            (transition ? "clockedRtl requiresTransitionPin" :
                "refusalSchema architecture scheduleMaximumBytes automaticRetry hasFreshCscEvidence"));
        Match(root, "schema", transition ? "circuitweave.transition-stage-capabilities/v1" : "circuitweave.scalar-resume-capabilities/v2");
        Match(root, "resultSchema", transition ? "circuitweave.transition-stage-result/v1" : "circuitweave.compiler-stage-result/v2");
        Match(root, "hostMethod", transition ? "CompileReopenedTransitionAsync" : "ResumeScalarAsync");
        Match(root, "publication", "NotRun");
        Match(root, "verification", "NotRun");
        string[] expected = transition ? ["hwir", "rtl"] : ["schedule", "hwir", "rtl"];
        JsonElement stops = root.GetProperty("stops");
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
            JsonElement limit = root.GetProperty("scheduleMaximumBytes");
            if (limit.ValueKind != JsonValueKind.Number || !limit.TryGetInt32(out int size) || size != MaximumResumeScheduleBytes ||
                root.GetProperty("automaticRetry").ValueKind != JsonValueKind.False ||
                root.GetProperty("hasFreshCscEvidence").ValueKind != JsonValueKind.False)
                throw new InvalidDataException("Unsupported scalar resume admission contract.");
        }
        return root.GetProperty("hostAvailable").GetBoolean();
    }

    public static bool ReadProjectReuseV2(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 16384) throw new InvalidDataException("Invalid project reuse capability size.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        Fields(root, "schema projectPin reuse refusalSchema hostMethod hostFormats hostAvailable atomicLeaseRevisionCheck conflictReason automaticRetry requiresCurrentInputLease hasFreshCscEvidence publication verification");
        Match(root, "schema", "circuitweave.project-reuse-capabilities/v2");
        Match(root, "projectPin", "hardwarebridge/project-pin/v1");
        Match(root, "reuse", "hardwarebridge/project-request-reuse/v1");
        Match(root, "refusalSchema", "circuitweave.project-reuse-refusal/v1");
        Match(root, "hostMethod", "CompileReopenedAsync");
        Match(root, "conflictReason", "Stale");
        Match(root, "publication", "NotRun");
        Match(root, "verification", "NotRun");
        JsonElement formats = root.GetProperty("hostFormats");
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
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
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
        JsonElement stops = root.GetProperty("stops");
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
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { MaxDepth = 8, AllowDuplicateProperties = false });
        JsonElement root = document.RootElement;
        Fields(root, "schema maximumBytes publication verification targetMeasurements policy timingUnit ranked temporal");
        Match(root, "schema", "circuitweave.architecture-capabilities/v1");
        Number(root, "maximumBytes", 8388608);
        foreach (string? name in new[] { "publication", "verification", "targetMeasurements" }) Match(root, name, "NotRun");
        Match(root, "policy", "NotEstablished");
        Match(root, "timingUnit", "enabledEdges");
        JsonElement ranked = root.GetProperty("ranked");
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
        JsonElement objectives = ranked.GetProperty("objectives");
        string[] names = ["hwirNodes", "operations", "registers", "muxes", "maximumEnabledEdges", "declaredInitiationIntervalCeilingEnabledEdges"];
        string[] units = ["nodes", "operations", "registers", "muxes", "enabledEdges", "enabledEdges"];
        if (objectives.ValueKind != JsonValueKind.Array || objectives.GetArrayLength() != names.Length)
            throw new InvalidDataException("Invalid ranked objectives.");
        int index = 0;
        foreach (JsonElement objective in objectives.EnumerateArray())
        {
            Fields(objective, "name unit");
            Match(objective, "name", names[index]);
            Match(objective, "unit", units[index++]);
        }
        JsonElement temporal = root.GetProperty("temporal");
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
        JsonElement opcodes = temporal.GetProperty("opcodes");
        string[] expected = ["add", "sub", "mul", "and", "or", "xor"];
        if (opcodes.ValueKind != JsonValueKind.Array || opcodes.GetArrayLength() != expected.Length ||
            !opcodes.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString() : null).SequenceEqual(expected))
            throw new InvalidDataException("Invalid temporal opcodes.");
        return new(bankElements, seconds, minimum, maximum);
    }

    private static int Positive(JsonElement element, string name)
    {
        JsonElement value = element.GetProperty(name);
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
        JsonElement value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() != expected)
            throw new InvalidDataException("Unsupported architecture capability: " + name);
    }

    private static void Number(JsonElement element, string name, int expected)
    {
        JsonElement value = element.GetProperty(name);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int actual) || actual != expected)
            throw new InvalidDataException("Unsupported architecture capability: " + name);
    }
}
