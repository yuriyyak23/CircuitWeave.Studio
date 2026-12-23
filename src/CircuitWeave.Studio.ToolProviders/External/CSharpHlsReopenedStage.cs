using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Historical receipt inspection. No input lease, file locator or replay grant.</summary>
public sealed record CSharpHlsReopenedStage(string Run, Guid Invocation, string Project, string Ledger,
    long? Generation, string Request, string Snapshot, string Format, string Stop, string Status,
    string? Hwir, string? Rtl, bool PartialHwir, string? Composition, IReadOnlyList<string> Roots)
{
    public IReadOnlyList<string> Mapping { get; private init; } = [];
    public const int MaximumBytes = 1024 * 1024;
    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Reopened stage identity or outcome mismatch.");
    }

    private static string Text(JsonElement row, string key)
    {
        string? value = row.GetProperty(key).GetString();
        return value is { Length: > 0 and <= 256 } && !value.Any(char.IsControl) && value.Trim() == value
            ? value : throw new InvalidDataException("Invalid receipt field " + key);
    }

    private static string Pin(JsonElement row, string key)
    {
        string value = Text(row, key);
        Require(value.Length == 64 && value.All(char.IsAsciiHexDigitLower));
        return value;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Identity supplied independently by the Host that selected the retained stage.</summary>
    public sealed record ExpectedContext(string Run, Guid Invocation, string Project, string Ledger,
        long? Generation, string Request, string Snapshot, string Format, string Stop, string StageSha256);

    /// <summary>Validates an in-process delivery before asking the workspace owner for its decision.</summary>
    public static bool DeliverForHost(ReadOnlyMemory<byte> input, ExpectedContext expected,
        DateTimeOffset deadlineUtc, Action revalidate, Func<CSharpHlsReopenedStage, bool> decide,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(revalidate);
        ArgumentNullException.ThrowIfNull(decide);
        Require(deadlineUtc.Offset == TimeSpan.Zero);
        CheckDeadline();
        CSharpHlsReopenedStage stage = InspectForHost(input, expected, token);
        CheckDeadline();
        revalidate();
        CheckDeadline();
        return decide(stage);

        void CheckDeadline()
        {
            token.ThrowIfCancellationRequested();
            if (DateTimeOffset.UtcNow >= deadlineUtc)
                throw new OperationCanceledException("Reopened stage delivery expired.");
        }
    }

    public static CSharpHlsReopenedStage InspectForHost(ReadOnlyMemory<byte> input, ExpectedContext expected,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        CSharpHlsReopenedStage stage;
        try
        {
            stage = Inspect(input, expected.StageSha256, token);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or
            InvalidOperationException or FormatException or OverflowException)
        {
            throw new InvalidDataException("Malformed reopened stage receipt.", error);
        }
        Require(stage.Run == expected.Run && stage.Invocation == expected.Invocation &&
            stage.Project == expected.Project && stage.Ledger == expected.Ledger &&
            stage.Generation == expected.Generation && stage.Request == expected.Request &&
            stage.Snapshot == expected.Snapshot && stage.Format == expected.Format && stage.Stop == expected.Stop);
        token.ThrowIfCancellationRequested();
        return stage;
    }

    public static CSharpHlsReopenedStage Inspect(ReadOnlyMemory<byte> input, string expectedDigest, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Require(input.Length is > 0 and <= MaximumBytes && expectedDigest is { Length: 64 });
        byte[] owned = input.ToArray();
        Require(Hash(owned).Equals(expectedDigest, StringComparison.OrdinalIgnoreCase));
        JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        using JsonDocument doc = JsonDocument.Parse(owned, options);
        JsonElement r = doc.RootElement;
        Require(r.EnumerateObject().Count() == 22 && Text(r, "schema") == "circuitweave.reopened-stage/v1" &&
            !r.GetProperty("hasFreshCscEvidence").GetBoolean() && Text(r, "publication") == "NotRun" &&
            Text(r, "verification") == "NotRun");
        JsonElement revision = r.GetProperty("approvedRevision");
        JsonElement inputs = r.GetProperty("inputs");
        JsonElement project = inputs.GetProperty("project");
        string id = Text(project, "projectId");
        Require(Text(revision, "schema") == "hardwarebridge/project-pin/v1" &&
            Text(revision, "projectId") == id && JsonElement.DeepEquals(project, revision.GetProperty("retention")));
        foreach (string? key in new[] { "captureSha256", "snapshotSha256", "compilerGraphSha256" }) Pin(project, key);
        foreach (string? key in new[] { "manifestSha256", "selectionSha256", "environmentSha256" }) Pin(inputs, key);
        Text(inputs, "targetFramework");
        Text(inputs, "configuration");
        Require(revision.EnumerateObject().Count() == 5 && project.EnumerateObject().Count() == 4 &&
            inputs.EnumerateObject().Count() == 8);
        if (inputs.GetProperty("runtimeIdentifier").ValueKind != JsonValueKind.Null) Text(inputs, "runtimeIdentifier");
        long? generation = revision.GetProperty("generation").ValueKind == JsonValueKind.Null ? null :
            revision.GetProperty("generation").GetInt64();
        Require(generation is null or > 0);
        string format = Text(r, "format"), stop = Text(r, "stop"), status = Text(r, "status");
        bool transition = format == "transition-stage-v1", failed = status == "BackendFailed";
        string request = Pin(r, "requestSha256"), snapshot = Pin(r, "snapshotSha256"), scalar = Pin(inputs, "requestSha256");
        Guid invocation = r.GetProperty("invocation").GetGuid();
        Require(invocation != Guid.Empty && status is "CandidateOnly" or "BackendFailed" &&
            r.GetProperty("partialHwir").GetBoolean() == failed && (!failed || stop == "rtl") &&
            (format switch
            {
                "scalar-stage-v2" => stop is "bir" or "architecture" or "schedule" or "hwir" or "rtl",
                "scalar-mapping-v3" or "scalar-mapping-v4" => stop is "schedule" or "hwir" or "rtl",
                "elastic-v2" => stop == "rtl",
                "transition-stage-v1" => stop is "hwir" or "rtl",
                _ => false
            }) && (transition ? Pin(r, "transitionSha256") == request && scalar != request :
                r.GetProperty("transitionSha256").ValueKind == JsonValueKind.Null && request == scalar));
        string? hwir = r.GetProperty("hwirSha256").GetString(), rtl = r.GetProperty("rtlSha256").GetString();
        Require((stop is "hwir" or "rtl") == (hwir is not null) && (stop == "rtl" && !failed) == (rtl is not null));
        if (hwir is not null) Pin(r, "hwirSha256");
        if (rtl is not null) Pin(r, "rtlSha256");
        byte[] bytes = r.GetProperty("payloadBase64").GetBytesFromBase64();
        Require(bytes.Length is > 0 and <= CSharpHlsProducerReceiptReader.MaximumBytes && Hash(bytes) == Pin(r, "payloadSha256"));
        token.ThrowIfCancellationRequested();
        using JsonDocument payload = JsonDocument.Parse(bytes, options);
        JsonElement row = payload.RootElement;
        bool elastic = format == "elastic-v2" && !failed;
        bool scalarPayload = !transition && !elastic;
        FixedBindingObservation? physical = null;
        IReadOnlyList<CSharpHlsStageKey>? scalarKeys = null;
        if (scalarPayload)
        {
            JsonElement result = row.GetProperty("result");
            CSharpHlsScalarStage parsed = CSharpHlsScalarStage.Read(bytes, request, snapshot, Pin(result, "producerImageSha256"),
                Pin(result, "producerSourceSnapshotSha256"), Pin(result, "scheduleInputSha256"),
                char.ToUpperInvariant(stop[0]) + stop[1..]);
            row = parsed.Result;
            Require(row.GetProperty("partialHwir").GetBoolean() == failed);
            Pin(row, "checkpointSha256");
            CSharpHlsStopStage terminal = failed ? CSharpHlsStopStage.Hwir : Enum.Parse<CSharpHlsStopStage>(stop, true);
            IReadOnlyList<CSharpHlsStageKey> stageKeys = CSharpHlsProducerHost.ReadApprovedStageKeys(row.GetProperty("stages").GetProperty("keys"),
                terminal, null, stringSteps: true);
            scalarKeys = stageKeys;
            physical = parsed.ReadBindings(stageKeys);
        }
        else if (transition && !failed)
            Require(Text(row, "schema") == "circuitweave.transition-stage-result/v1" &&
                Pin(row, "scalarRequestSha256") == scalar && Text(row, "stage").ToLowerInvariant() == stop);
        else if (transition)
            Require(CSharpHlsBackendFailureReader.ReadFailurePayload(bytes, request, snapshot) is { PartialStages: null });
        else if (elastic)
        {
            Require(Text(row, "schema") == "circuitweave.elastic-stage-result/v2" && Text(row, "stage") == "Elastic" &&
                Text(row, "flowControl") == "GlobalStall" && !row.GetProperty("independentlyVerified").GetBoolean() &&
                Hash(row.GetProperty("handshakeBase64").GetBytesFromBase64()) == Pin(row, "handshakeSha256"));
            using JsonDocument sidecar = JsonDocument.Parse(row.GetProperty("handshakeBase64").GetBytesFromBase64(), options);
            JsonElement plan = sidecar.RootElement;
            Require(Text(plan, "schema") == "circuitweave.fixed-pipeline-elastic/v1" &&
                plan.GetProperty("invocation").GetGuid() == invocation &&
                plan.GetProperty("outputStages").GetInt32() == row.GetProperty("bufferTopology").GetArrayLength());
            foreach (string? key in new[] { "requestSha256", "snapshotSha256", "coreHwirSha256", "coreRtlSha256", "wrapperSha256", "architectureSha256" })
                Require(Pin(plan, key) == Pin(row, key));
            Pin(row, "coreCheckpointSha256");
            Pin(row, "checkpointSha256");
            CSharpHlsProducerHost.ReadElasticKeys(row, Pin(row, "coreArchitectureId"));
            CSharpHlsProducerHost.ReadBufferTopology(row.GetProperty("bufferTopology"), plan);
        }
        Require(Text(row, "status") == status && row.GetProperty("invocation").GetGuid() == invocation &&
            Pin(row, "requestSha256") == request && Pin(row, transition && failed ? "snapshotDigest" : "snapshotSha256") == snapshot &&
            Text(row, "publication") == "NotRun" && Text(row, "verification") == "NotRun" &&
            row.GetProperty(elastic ? "coreHwirSha256" : "hwirSha256").GetString() == hwir &&
            (transition && failed ? !row.TryGetProperty("rtlSha256", out JsonElement unexpected) || unexpected.ValueKind == JsonValueKind.Null :
                row.GetProperty(elastic ? "coreRtlSha256" : "rtlSha256").GetString() == rtl));

        List<string> roots = new List<string>();
        List<string> mapping = new List<string>();
        string? composition = r.GetProperty("compositionSha256").GetString();
        JsonElement inline = r.GetProperty("compositionBase64");
        if (physical is not null)
        {
            mapping.Add($"Fixed pipeline · latency {physical.EnabledEdges} enabled edges · II {physical.InitiationInterval} · {physical.Registers} forwarding registers · structural only");
            foreach (FixedOperationObservation op in physical.Operations)
            {
                token.ThrowIfCancellationRequested();
                mapping.Add($"{op.Id} · {op.LogicalValue} → {op.PhysicalNode} · {op.Resource}[{op.Instance}] · issue {op.Issue} · ready {op.Ready} · occupancy {op.Occupancy} · unit II {op.IssueInterval}");
            }
        }
        if (format is "scalar-mapping-v3" or "scalar-mapping-v4")
        {
            if (composition is null)
            {
                Require(failed && physical is null && inline.ValueKind == JsonValueKind.Null &&
                    r.GetProperty("compositionBytes").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("bindingsSha256").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("bindingsBytes").ValueKind == JsonValueKind.Null &&
                    row.GetProperty("bindingsBase64").ValueKind == JsonValueKind.Null);
            }
            else
            {
                Require(scalarKeys is not null && physical is not null && inline.ValueKind == JsonValueKind.String &&
                    Pin(r, "compositionSha256") == Pin(row, "bindingsSha256"));
                int size = r.GetProperty("compositionBytes").GetInt32();
                Require(size is > 0 and <= 96 * 1024 && size == row.GetProperty("bindingsBytes").GetInt32());
                byte[] data = inline.GetBytesFromBase64();
                Require(data.Length == size && Hash(data) == composition &&
                    data.AsSpan().SequenceEqual(row.GetProperty("bindingsBase64").GetBytesFromBase64()));
                using JsonDocument compositionDoc = JsonDocument.Parse(data, options);
                JsonElement c = compositionDoc.RootElement;
                string[] stageHashes = scalarKeys!.Select(key => key.Sha256).ToArray();
                FixedMappingObservation? observation = format == "scalar-mapping-v4"
                    ? CSharpHlsScalarMappingV3.ReadHistoricalV4(c, composition, request, snapshot, Pin(row, "birId"), stageHashes)
                    : CSharpHlsScalarMappingV3.ReadHistorical(c, composition, request, snapshot, Pin(row, "birId"), stageHashes);
                Require(observation is not null);
                if (format == "scalar-mapping-v4")
                {
                    Require(observation!.ReportedHwirSha256 == hwir &&
                        (observation.ReportedInstancePathId is not null) == (hwir is not null));
                    if (hwir is not null)
                        mapping.Add($"Declared HWIR {hwir} · path {observation.ReportedInstancePathId} · historical binding only");
                }
                foreach (JsonElement root in c.GetProperty("roots").EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    JsonElement iface = root.GetProperty("interface");
                    roots.Add($"{Text(iface, "rootId")} · {root.GetProperty("arguments").GetArrayLength()} arguments · " +
                        $"{root.GetProperty("operations").GetArrayLength()} operations · {Text(root, "returnValueId")} → {Text(root, "outputSignal")} → {Text(root, "outputDriver")} → {Text(iface.GetProperty("output"), "name")}");
                }
                foreach (FixedMappingRow item in observation!.Rows)
                {
                    token.ThrowIfCancellationRequested();
                    string certified = format == "scalar-mapping-v4"
                        ? $" · certified {item.CertifiedResourceId}[{item.CertifiedResourceInstance}]" : "";
                    mapping.Add($"{item.RootId ?? item.InstancePathId} · {item.LogicalNodeId} → {item.PhysicalResourceId}{certified} · port {item.PortId ?? "—"} · issue {item.StartCycle} · latency {item.LatencyCycles} · occupancy {item.OccupancyCycles} · historical structure only");
                }
            }
        }
        else if (composition is null)
            Require(physical is null && inline.ValueKind == JsonValueKind.Null && r.GetProperty("compositionBytes").ValueKind == JsonValueKind.Null &&
                (!scalarPayload || row.GetProperty("bindingsSha256").ValueKind == JsonValueKind.Null));
        else
        {
            Pin(r, "compositionSha256");
            int size = r.GetProperty("compositionBytes").GetInt32();
            Require(scalarPayload && physical is not null && size > 0 &&
                inline.ValueKind == (size > 96 * 1024 ? JsonValueKind.Null : JsonValueKind.String));
            string bindingsPin = Pin(row, "bindingsSha256");
            Require(physical!.Sha256 == bindingsPin);
            if (size <= 96 * 1024)
            {
                byte[] data = inline.GetBytesFromBase64();
                Require(data.Length == size && Hash(data) == composition);
                using JsonDocument compositionDoc = JsonDocument.Parse(data, options);
                JsonElement c = compositionDoc.RootElement;
                Require(Text(c, "schema") == "circuitweave.fixed-bindings/v2" &&
                    c.GetProperty("roots").GetArrayLength() is >= 1 and <= 16);
                JsonElement bindings = c.GetProperty("bindings");
                byte[] original = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.fixed-bindings/v1", bindings });
                Require(Hash(original) == bindingsPin);
                JsonElement keys = row.GetProperty("stages").GetProperty("keys");
                Require(keys.GetArrayLength() >= 4 &&
                    Pin(keys[2], "digest") == Pin(bindings, "architectureStageSha256") &&
                    Pin(keys[3], "digest") == Pin(bindings, "scheduleStageSha256"));
                Dictionary<string, JsonElement> operations = bindings.GetProperty("operations").EnumerateArray()
                    .ToDictionary(item => Text(item, "operationId"), StringComparer.Ordinal);
                JsonElement outputs = bindings.GetProperty("outputValues");
                Require(outputs.GetArrayLength() == c.GetProperty("roots").GetArrayLength());
                int latency = bindings.GetProperty("latencyEnabledEdges").GetInt32();
                int interval = bindings.GetProperty("initiationIntervalEnabledEdges").GetInt32();
                Require(latency >= 0 && interval == 1);

                Dictionary<string, (string Selector, bool Side, string Result)> arms = new Dictionary<string, (string Selector, bool Side, string Result)>(StringComparer.Ordinal);
                foreach (JsonElement unit in c.GetProperty("conditionalUnits").EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    string selector = Text(unit, "selectorValue"), result = Text(unit, "resultValue");
                    Require(arms.TryAdd(Text(unit, "trueValue"), (selector, true, result)) &&
                        arms.TryAdd(Text(unit, "falseValue"), (selector, false, result)));
                    foreach (JsonElement operand in unit.GetProperty("operands").EnumerateArray())
                        mapping.Add($"{Text(unit, "resourceId")} · {Text(operand, "inputMux")} ← {selector} ? " +
                            $"{Text(operand, "trueInput")} : {Text(operand, "falseInput")} · result {result}");
                }
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonElement root in c.GetProperty("roots").EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    string name = Text(root.GetProperty("interface"), "rootId");
                    string outputPort = Text(root.GetProperty("interface").GetProperty("output"), "name");
                    Pin(root, "behavioralDigest");
                    Require(seen.Add(name) && outputs[roots.Count].ValueEquals(Text(root, "outputSignal")));
                    JsonElement ports = root.GetProperty("interface").GetProperty("inputs");
                    foreach (JsonElement argument in root.GetProperty("arguments").EnumerateArray())
                    {
                        int ordinal = argument.GetProperty("ordinal").GetInt32();
                        Require(ordinal >= 0 && ordinal < ports.GetArrayLength() &&
                            Text(ports[ordinal], "name") == Text(argument, "inputPort"));
                        mapping.Add($"{name} · {Text(argument, "valueId")} → {Text(argument, "inputPort")}");
                    }
                    string scope = outputs.GetArrayLength() == 1 ? "" : FormattableString.Invariant($"res{roots.Count}_");
                    HashSet<string> sources = new HashSet<string>(StringComparer.Ordinal);
                    foreach (JsonElement op in root.GetProperty("operations").EnumerateArray())
                    {
                        token.ThrowIfCancellationRequested();
                        string scheduled = Text(op, "scheduledOperationId");
                        JsonElement bound = operations[scheduled];
                        JsonElement issue = bound.GetProperty("issue");
                        int start = issue.GetProperty("startCycle").GetInt32(), ready = bound.GetProperty("readyCycle").GetInt32();
                        Require(Text(bound, "physicalNode") == Text(op, "physicalNode") &&
                            Text(issue, "operationId") == scheduled && start >= 0 && ready >= start);
                        JsonElement side = op.GetProperty("selectedWhen");
                        string steering = op.GetProperty("selector").ValueKind == JsonValueKind.Null
                            ? "" : $" · {Text(op, "selector")}={side.GetBoolean()}";
                        string source = scope + Text(op, "sourceValueId");
                        Require(sources.Add(source));
                        if (arms.Remove(source, out (string Selector, bool Side, string Result) arm))
                            Require(steering.Length > 0 && Text(op, "selector") == arm.Selector &&
                                side.GetBoolean() == arm.Side && Text(bound, "logicalValue") == arm.Result);
                        else
                            Require(steering.Length == 0 && side.ValueKind == JsonValueKind.Null &&
                                Text(bound, "logicalValue") == source);
                        mapping.Add($"{name} · {Text(op, "sourceOperationId")} / {Text(op, "sourceValueId")} → {scheduled} → " +
                            $"{Text(bound, "physicalNode")} · issue {start} · ready {ready}{steering}");
                    }
                    roots.Add($"{name} · {root.GetProperty("arguments").GetArrayLength()} arguments · " +
                        $"{root.GetProperty("operations").GetArrayLength()} operations · {Text(root, "returnValueId")} → {Text(root, "outputSignal")} → {Text(root, "outputDriver")} → {outputPort}");
                }
                Require(arms.Count == 0);
            }
        }
        token.ThrowIfCancellationRequested();
        return new(Text(r, "runId"), invocation, id, Pin(revision, "ledgerSha256"), generation, request,
            snapshot, format, stop, status, hwir, rtl, failed, composition, roots.AsReadOnly()) { Mapping = mapping.AsReadOnly() };
    }
}
