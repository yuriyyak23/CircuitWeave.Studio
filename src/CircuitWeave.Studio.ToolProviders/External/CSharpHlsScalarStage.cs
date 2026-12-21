using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

internal sealed class ScalarBackendFailure(string message, string address, IReadOnlyList<CSharpHlsStageKey> keys)
    : IOException(message)
{
    internal string Address { get; } = address;
    internal IReadOnlyList<CSharpHlsStageKey> Keys { get; } = keys;
}

public sealed record FixedBindingObservation(string Sha256, int EnabledEdges, int InitiationInterval,
    bool DedicatedForwarding, int Registers, IReadOnlyList<FixedOperationObservation> Operations);
public sealed record FixedOperationObservation(string Id, string LogicalValue, string PhysicalNode,
    string Resource, int Instance, int Issue, int Ready, int Occupancy, int ResultLatency, int IssueInterval);

internal sealed record CSharpHlsScalarStage(string Status, string Stage, Guid Invocation,
    string RequestSha256, string SnapshotSha256, string ResultSha256, JsonElement Result)
{
    internal const string Schema = "circuitweave.compiler-stage-result/v2";
    private byte[]? VerifiedBindings { get; init; }

    internal static bool Supports(byte[] bytes)
    {
        if (bytes.Length is < 1 or > 1024 * 1024) return false;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
            JsonElement r = doc.RootElement;
            return r.ValueKind == JsonValueKind.Object && r.EnumerateObject().Count() == 9 &&
                r.GetProperty("schema").ValueEquals("circuitweave.scalar-stage-capabilities/v2") &&
                r.GetProperty("resultSchema").ValueEquals(Schema) && r.GetProperty("architecture").ValueEquals("fixed") &&
                r.GetProperty("schedulePinRequired").ValueKind == JsonValueKind.True &&
                r.GetProperty("stops").EnumerateArray().Select(e => e.GetString()).SequenceEqual(new[] { "bir", "architecture", "schedule", "hwir", "rtl" }) &&
                r.GetProperty("outcomes").EnumerateArray().Select(e => e.GetString()).SequenceEqual(new[] { "CandidateOnly", "Refused", "BackendFailed" }) &&
                r.GetProperty("publication").ValueEquals("NotRun") && r.GetProperty("verification").ValueEquals("NotRun") &&
                r.GetProperty("rtl").ValueEquals("CandidateOnly");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException) { return false; }
    }

    internal static CSharpHlsStageObservation Observe(byte[] bytes, CSharpHlsProducerRunPreview preview,
        string stdout, string nonce)
    {
        Require(preview.StopAfter is not null, "Missing requested scalar stage.");
        CSharpHlsStopStage stage = preview.StopAfter!.Value;
        CSharpHlsScalarStage parsed = Read(bytes, preview.RequestSha256.ToLowerInvariant(),
            CSharpHlsProducerHost.ReadApprovedCompanionSnapshot(preview.RequestBytes).ToLowerInvariant(),
            preview.ProducerImageSha256.ToLowerInvariant(), preview.ProducerSourceSnapshotSha256.ToLowerInvariant(),
            preview.ScheduleSha256 ?? throw new InvalidDataException("Missing schedule input pin."), stage.ToString());
        JsonElement row = parsed.Result;
        string? Value(string name) => row.GetProperty(name).GetString();
        if (parsed.Status != "CandidateOnly")
        {
            string diagnostics = row.GetProperty("diagnostics").GetRawText();
            if (parsed.Status == "BackendFailed")
            {
                Require(stage == CSharpHlsStopStage.Rtl && row.GetProperty("partialHwir").GetBoolean() &&
                    Digest(Value("hwirSha256")) && Digest(Value("checkpointSha256")) && Value("rtlSha256") is null,
                    "Inconsistent backend failure.");
                IReadOnlyList<CSharpHlsStageKey> parents = CSharpHlsProducerHost.ReadApprovedStageKeys(row.GetProperty("stages").GetProperty("keys"),
                    CSharpHlsStopStage.Hwir, null, stringSteps: true);
                throw new ScalarBackendFailure($"BackendFailed · invocation {parsed.Invocation} · partial HWIR {Value("hwirSha256")} · publication and verification NotRun\n{diagnostics}",
                    Value("checkpointSha256")!, parents);
            }
            Require(Value("hwirSha256") is null && Value("rtlSha256") is null && !row.GetProperty("partialHwir").GetBoolean(),
                "Refusal contains unexpected output.");
            throw new CSharpHlsHostException(CSharpHlsHostFailure.Refused,
                $"Refused · invocation {parsed.Invocation} · publication and verification NotRun\n{diagnostics}");
        }
        string Pin(string name) => Value(name) is { } value && Digest(value)
            ? value : throw new InvalidDataException("Invalid scalar stage pin: " + name);
        string? Optional(string name, bool required)
        {
            if (required) return Pin(name);
            Require(row.GetProperty(name).ValueKind == JsonValueKind.Null, "Unexpected scalar stage output.");
            return null;
        }
        string? architecture = stage == CSharpHlsStopStage.Bir ? null :
            row.GetProperty("stages").GetProperty("keys").GetArrayLength() >= 3
                ? row.GetProperty("stages").GetProperty("keys")[2].GetProperty("digest").GetString()
                : throw new InvalidDataException("Missing architecture stage.");
        IReadOnlyList<CSharpHlsStageKey> keys = CSharpHlsProducerHost.ReadApprovedStageKeys(row.GetProperty("stages").GetProperty("keys"), stage, architecture, stringSteps: true);
        string checkpoint = Pin("checkpointSha256");
        Require(!row.GetProperty("partialHwir").GetBoolean(), "A partial stage cannot be a completed candidate.");
        FixedBindingObservation? plan = parsed.ReadBindings(keys);
        bool mappingV3 = preview.Schedule?.ScalarMappingV3 == true;
        bool mappingV4 = preview.Schedule?.ScalarMappingV4 == true;
        FixedMappingObservation? mapping = parsed.ReadMapping(keys, mappingV3, mappingV4,
            mappingV3 || mappingV4 ? ReadApprovedRoots(preview) : []);
        if (mappingV4)
        {
            string? expectedHwir = Optional("hwirSha256", stage is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl);
            Require(mapping!.ReportedHwirSha256 == expectedHwir &&
                (mapping.ReportedInstancePathId is not null) == (expectedHwir is not null),
                "Fixed mapping is not bound to the requested stage.");
        }
        return new(stage, parsed.Invocation, parsed.RequestSha256, parsed.SnapshotSha256, Pin("semanticId"),
            Pin("birId"), architecture, Optional("hwirSha256", stage is CSharpHlsStopStage.Hwir or CSharpHlsStopStage.Rtl),
            Optional("rtlSha256", stage == CSharpHlsStopStage.Rtl),
            stdout, nonce)
        {
            CheckpointSha256 = checkpoint, StageKeys = keys, ScheduleInputSha256 = preview.ScheduleSha256,
            FixedBindings = plan, FixedMapping = mapping, ForwardingRegisters = plan?.Registers, DedicatedForwarding = plan?.DedicatedForwarding ?? false,
            ProducerRuntimeIdentitySha256 = preview.ProducerIdentitySha256,
            SystemRuntimeIdentitySha256 = preview.SystemIdentitySha256,
            FirtoolRuntimeIdentitySha256 = preview.FirtoolRuntimeIdentitySha256,
            ProducerImageSha256 = preview.ProducerImageSha256,
            ProducerSourceSnapshotSha256 = preview.ProducerSourceSnapshotSha256
        };
    }


    private static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static void ValidateArtifacts(JsonElement row, string status, string stage)
    {
        string? Value(string name) => row.GetProperty(name).GetString();
        JsonElement artifacts = row.GetProperty("artifacts");
        int count = status == "Refused" ? 0 : status == "BackendFailed" ? 1 :
            stage == "Rtl" ? 2 : stage == "Hwir" ? 1 : 0;
        Require(artifacts.GetArrayLength() == count, "Unexpected scalar artifact inventory.");
        for (int i = 0; i < count; i++)
        {
            JsonElement artifact = artifacts[i];
            string? digest = Value(i == 0 ? "hwirSha256" : "rtlSha256");
            Require(artifact.GetProperty("id").ValueEquals(i == 0 ? "transition-design" : "transition-rtl") &&
                artifact.GetProperty("kind").ValueEquals(i == 0 ? "HardwareIr" : "SystemVerilog") &&
                artifact.GetProperty("relativePath").ValueEquals(i == 0 ? "transition.hwir.json" : "transition.sv") &&
                artifact.GetProperty("byteLength").GetInt64() > 0 && Digest(digest) &&
                artifact.GetProperty("sha256").ValueEquals(digest), "Unbound scalar artifact.");
        }
    }

    internal FixedBindingObservation? ReadBindings(IReadOnlyList<CSharpHlsStageKey> keys)
    {
        FixedBindingObservation? plan = null;
        if (VerifiedBindings is { } verified)
        {
            using JsonDocument doc = JsonDocument.Parse(verified,
                new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
            JsonElement bindings = doc.RootElement.GetProperty("bindings");
            Require(keys.Count >= 4 && (doc.RootElement.GetProperty("schema").ValueEquals("circuitweave.fixed-bindings/v1") ||
                doc.RootElement.GetProperty("schema").ValueEquals("circuitweave.fixed-bindings/v3") ||
                doc.RootElement.GetProperty("schema").ValueEquals("circuitweave.fixed-bindings/v4")) &&
                bindings.GetProperty("architectureStageSha256").ValueEquals(keys[2].Sha256) &&
                bindings.GetProperty("scheduleStageSha256").ValueEquals(keys[3].Sha256) &&
                Digest(bindings.GetProperty("problemDigest").GetString()), "Unbound fixed operation plan.");
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            FixedOperationObservation[] operations = bindings.GetProperty("operations").EnumerateArray().Select(op =>
            {
                JsonElement unit = op.GetProperty("unit");
                JsonElement issue = op.GetProperty("issue");
                string Text(JsonElement element, string name) => element.GetProperty(name).GetString() is { Length: > 0 } text
                    ? text : throw new InvalidDataException("Missing fixed operation identity.");
                FixedOperationObservation operation = new FixedOperationObservation(Text(op, "operationId"), Text(op, "logicalValue"), Text(op, "physicalNode"),
                    Text(unit, "resourceId"), unit.GetProperty("instance").GetInt32(),
                    issue.GetProperty("startCycle").GetInt32(), op.GetProperty("readyCycle").GetInt32(),
                    unit.GetProperty("occupancy").GetInt32(), unit.GetProperty("resultLatency").GetInt32(),
                    unit.GetProperty("issueInterval").GetInt32());
                Require(ids.Add(operation.Id) && issue.GetProperty("operationId").ValueEquals(operation.Id) &&
                    !string.IsNullOrWhiteSpace(operation.Resource) && operation.Instance >= 0 &&
                    operation.Instance < unit.GetProperty("capacity").GetInt32() &&
                    operation.Issue >= 0 && operation.Ready == (long)operation.Issue + operation.ResultLatency && operation.ResultLatency >= 0 &&
                    operation.Occupancy > 0 && operation.IssueInterval > 0 &&
                    unit.GetProperty("feasible").ValueKind == JsonValueKind.True,
                    "Invalid physical reservation or duplicate fixed operation.");
                return operation;
            }).ToArray();
            plan = new(Result.GetProperty("bindingsSha256").GetString()!, bindings.GetProperty("latencyEnabledEdges").GetInt32(),
                bindings.GetProperty("initiationIntervalEnabledEdges").GetInt32(), bindings.GetProperty("dedicatedForwarding").GetBoolean(),
                bindings.GetProperty("forwarding").GetArrayLength(), Array.AsReadOnly(operations));
            Require(plan.EnabledEdges >= 0 && plan.InitiationInterval > 0, "Invalid fixed pipeline timing.");
        }
        return plan;
    }

    private static IReadOnlyList<FixedMappingSourcePin> ReadApprovedRoots(CSharpHlsProducerRunPreview preview)
    {
        JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        using JsonDocument requestDoc = JsonDocument.Parse(preview.RequestBytes, options);
        JsonElement request = requestDoc.RootElement;
        JsonElement sourceRows = request.GetProperty("snapshot").GetProperty("sources");
        Require(sourceRows.ValueKind == JsonValueKind.Array && sourceRows.GetArrayLength() is >= 1 and <= 2048,
            "Invalid frozen scalar source inventory.");
        Dictionary<string, (string Sha256, int Utf16Length)> decodedSources = new Dictionary<string, (string Sha256, int Utf16Length)>(StringComparer.Ordinal);
        JsonElement companion = request.GetProperty("companion");
        byte[] payload = companion.GetProperty("base64").GetBytesFromBase64();
        string? pin = companion.GetProperty("sha256").GetString();
        Require(payload.Length is > 0 and <= 1024 * 1024 && Digest(pin) &&
            Convert.ToHexStringLower(SHA256.HashData(payload)) == pin, "Unbound scalar companion.");
        using JsonDocument companionDoc = JsonDocument.Parse(payload, options);
        JsonElement set = companionDoc.RootElement;
        Require(set.GetProperty("schemaVersion").ValueEquals("circuitweave.csharp-hls-companions/v1") &&
            set.GetProperty("profileId").ValueEquals("hwp-scalar-v1"), "Unsupported scalar companion.");
        JsonElement root = request.GetProperty("root");
        JsonElement intent = request.GetProperty("intent");
        static bool Same(JsonElement a, JsonElement b, string field) =>
            a.GetProperty(field).GetString() == b.GetProperty(field).GetString();
        static bool SameNumber(JsonElement a, JsonElement b, string field) =>
            a.GetProperty(field).GetInt32() == b.GetProperty(field).GetInt32();
        JsonElement[] roots = set.GetProperty("roots").EnumerateArray().ToArray();
        JsonElement[] primary = roots.Where(candidate =>
            Same(candidate, root, "metadataType") && Same(candidate, root, "member") &&
            Same(candidate, root, "returnType") && SameNumber(candidate, root, "genericArity") &&
            candidate.GetProperty("parameterTypes").EnumerateArray().Select(p => p.GetString())
                .SequenceEqual(root.GetProperty("parameterTypes").EnumerateArray().Select(p => p.GetString()), StringComparer.Ordinal) &&
            Same(candidate, intent, "moduleName") && Same(candidate, intent, "semanticId") &&
            SameNumber(candidate, intent, "resultWidth") && Same(candidate, intent, "signedness") &&
            Same(candidate, intent, "overflow") && SameNumber(candidate, intent, "latencyCycles") &&
            SameNumber(candidate, intent, "initiationInterval")).ToArray();
        Require(primary.Length == 1, "Scalar companion does not uniquely match the approved request.");
        CSharpHlsScheduledInput schedule = preview.Schedule ?? throw new InvalidDataException("Missing approved scalar schedule.");
        Require(Digest(schedule.Sha256) && Convert.ToHexStringLower(SHA256.HashData(schedule.Bytes.Span)) == schedule.Sha256,
            "Unbound scalar schedule.");
        using JsonDocument scheduleDoc = JsonDocument.Parse(schedule.Bytes, options);
        JsonElement scheduleRoot = scheduleDoc.RootElement;
        Require(scheduleRoot.GetProperty("requestSha256").ValueEquals(preview.RequestSha256), "Unbound schedule request.");
        List<JsonElement> selected = new List<JsonElement> { primary[0] };
        if (scheduleRoot.TryGetProperty("additionalResults", out JsonElement extra) && extra.ValueKind != JsonValueKind.Null)
        {
            Require(extra.ValueKind == JsonValueKind.Array && extra.GetArrayLength() is > 0 and <= 15,
                "Invalid additional scalar results.");
            foreach (JsonElement output in extra.EnumerateArray())
            {
                string? id = output.GetProperty("rootId").GetString();
                JsonElement[] match = roots.Where(candidate => candidate.GetProperty("rootId").GetString() == id).ToArray();
                Require(!string.IsNullOrWhiteSpace(id) && match.Length == 1, "Unknown or ambiguous scheduled scalar root.");
                selected.Add(match[0]);
            }
        }
        FixedMappingSourcePin[] pins = selected.Select(candidate =>
        {
            string? id = candidate.GetProperty("rootId").GetString();
            string? path = candidate.GetProperty("sourcePath").GetString();
            string? sha = candidate.GetProperty("sourceSha256").GetString()?.ToLowerInvariant();
            int start = candidate.GetProperty("declarationStart").GetInt32();
            int length = candidate.GetProperty("declarationLength").GetInt32();
            Require(!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(path) && Digest(sha),
                "Invalid approved scalar source.");
            if (!decodedSources.TryGetValue(path!, out (string Sha256, int Utf16Length) source))
            {
                source = DecodePinnedSource(path!, sourceRows);
                decodedSources.Add(path!, source);
            }
            Require(source.Sha256 == sha && start >= 0 && length > 0 && (long)start + length <= source.Utf16Length,
                "Approved scalar declaration is outside its pinned source.");
            return new FixedMappingSourcePin(id!, path!, sha!, start, checked(start + length));
        }).ToArray();
        Require(pins.Select(p => p.RootId).Distinct(StringComparer.Ordinal).Count() == pins.Length,
            "Duplicate scheduled scalar root.");
        return pins;

        static (string Sha256, int Utf16Length) DecodePinnedSource(string path, JsonElement rows)
        {
            JsonElement[] matches = rows.EnumerateArray().Where(row => row.GetProperty("path").GetString() == path).ToArray();
            Require(matches.Length == 1, "Approved scalar source is missing or ambiguous in the frozen snapshot.");
            JsonElement row = matches[0];
            const int maximumBytes = 4 * 1024 * 1024;
            string? encoded = row.GetProperty("base64").GetString();
            Require(encoded is { Length: > 0 and <= 4 * ((maximumBytes + 2) / 3) }, "Oversized frozen scalar source.");
            byte[] bytes = Convert.FromBase64String(encoded!);
            string? rawPin = row.GetProperty("sha256").GetString()?.ToLowerInvariant();
            Require(bytes.Length is >= 1 and <= maximumBytes && Digest(rawPin) &&
                Convert.ToHexStringLower(SHA256.HashData(bytes)) == rawPin, "Frozen scalar source digest mismatch.");
            // Core strips the UTF-8 signature before giving text to Roslyn.
            ReadOnlySpan<byte> text = bytes;
            if (text.Length >= 3 && text[0] == 0xef && text[1] == 0xbb && text[2] == 0xbf) text = text[3..];
            int utf16Length = new UTF8Encoding(false, true).GetCharCount(text);
            return (Convert.ToHexStringLower(SHA256.HashData(text)), utf16Length);
        }
    }

    internal FixedMappingObservation? ReadMapping(IReadOnlyList<CSharpHlsStageKey> keys, bool required, bool v4,
        IReadOnlyList<FixedMappingSourcePin> approvedRoots)
    {
        if (VerifiedBindings is not { } verified)
        {
            Require(!required && !v4, "Missing requested fixed mapping.");
            return null;
        }
        using JsonDocument doc = JsonDocument.Parse(verified,
            new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement root = doc.RootElement;
        bool v3 = root.GetProperty("schema").ValueEquals("circuitweave.fixed-bindings/v3");
        bool isV4 = root.GetProperty("schema").ValueEquals("circuitweave.fixed-bindings/v4");
        Require(v4 ? isV4 : v3 == required && !isV4, "Unexpected fixed mapping version.");
        if (!v3 && !isV4) return null;
        string digest = Result.GetProperty("bindingsSha256").GetString()!;
        string bir = Result.GetProperty("birId").GetString()!;
        string[] stageHashes = keys.Select(key => key.Sha256).ToArray();
        return isV4 ? CSharpHlsScalarMappingV3.ReadV4(root, digest, RequestSha256, SnapshotSha256, bir, stageHashes, approvedRoots)
            : CSharpHlsScalarMappingV3.Read(root, digest, RequestSha256, SnapshotSha256, bir, stageHashes, approvedRoots);
    }

    // Called only for a live v3 result after the content-addressed stage
    // manifest and its complete lineage have been read from the secure store.
    internal static FixedMappingObservation ConfirmMaterializedMapping(
        CSharpHlsStageObservation observed, byte[] manifest, CancellationToken token)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Fixed mapping differs from the retained HWIR checkpoint.");
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        token.ThrowIfCancellationRequested();
        Require(observed.FixedMapping is not null && observed.FixedBindings is not null &&
            observed.HwirSha256 is { Length: 64 } && manifest.Length is > 0 and <= 32 * 1024 * 1024);
        JsonDocumentOptions options = new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false };
        using JsonDocument outer = JsonDocument.Parse(manifest, options);
        JsonElement envelope = outer.RootElement;
        Require(envelope.GetProperty("Schema").ValueEquals("circuitweave.compiler-stage-manifest/v1"));
        byte[] payload = envelope.GetProperty("Payload").GetBytesFromBase64();
        Require(payload.Length is > 0 and <= 32 * 1024 * 1024 &&
            envelope.GetProperty("PayloadSha256").ValueEquals(Hash(payload)));
        using JsonDocument inner = JsonDocument.Parse(payload, options);
        JsonElement state = inner.RootElement;
        JsonElement certificate = state.GetProperty("Certificate");
        JsonElement assignments = certificate.GetProperty("Assignments");
        Require(assignments.GetArrayLength() is >= 1 and <= 128);
        // Core hashes the Web JSON encoding of ScheduleCertificate and its
        // ScheduleAssignment records, whose checkpoint names use Pascal case.
        var canonicalCertificate = new
        {
            problemDigest = certificate.GetProperty("ProblemDigest").GetString(),
            assignments = assignments.EnumerateArray().Select(a => new
            {
                operationId = a.GetProperty("OperationId").GetString(),
                startCycle = a.GetProperty("StartCycle").GetInt32(),
                resourceId = a.GetProperty("ResourceId").GetString(),
                resourceInstance = a.GetProperty("ResourceInstance").ValueKind == JsonValueKind.Null
                    ? (int?)null : a.GetProperty("ResourceInstance").GetInt32()
            }).ToArray()
        };
        Require(Hash(JsonSerializer.SerializeToUtf8Bytes(canonicalCertificate, JsonSerializerOptions.Web)) ==
            observed.FixedMapping!.CertificateSha256);
        byte[] hwir = state.GetProperty("Hwir").GetBytesFromBase64();
        Require(hwir.Length is > 0 and <= 32 * 1024 * 1024 && Hash(hwir) == observed.HwirSha256);
        using JsonDocument design = JsonDocument.Parse(hwir, options);
        JsonElement root = design.RootElement;
        Require(root.GetProperty("domain").ValueEquals("CircuitWeave/HWIR/canonical/v1") &&
            root.GetProperty("schemaVersion").ValueEquals("hwir/v0.1"));
        string? top = root.GetProperty("topModule").GetString();
        JsonElement modules = root.GetProperty("modules");
        Require(!string.IsNullOrWhiteSpace(top) && modules.GetArrayLength() == 1);
        JsonElement module = modules[0];
        Require(module.GetProperty("id").ValueEquals(top!) && module.GetProperty("instances").GetArrayLength() == 0);
        Dictionary<string, JsonElement> nodes = module.GetProperty("nodes").EnumerateArray().ToDictionary(
            n => n.GetProperty("id").GetString()!, StringComparer.Ordinal);
        foreach (FixedOperationObservation operation in observed.FixedBindings!.Operations)
        {
            token.ThrowIfCancellationRequested();
            Require(nodes.TryGetValue(operation.PhysicalNode, out JsonElement node) &&
                node.GetProperty("kind").GetString() is "op" or "mux" or "romRead");
        }
        Dictionary<string, JsonElement> ports = module.GetProperty("ports").EnumerateArray().ToDictionary(
            port => port.GetProperty("name").GetString()!, StringComparer.Ordinal);
        foreach (FixedMappingRootOutput output in observed.FixedMapping!.RootOutputs)
        {
            token.ThrowIfCancellationRequested();
            Require(ports.TryGetValue(output.Port, out JsonElement port) && port.GetProperty("direction").ValueEquals("Output") &&
                nodes.TryGetValue(output.Driver, out JsonElement driver) && driver.GetProperty("kind").ValueEquals("drive") &&
                driver.GetProperty("outputPort").ValueEquals(output.Port) && driver.GetProperty("value").ValueEquals(output.Signal) &&
                nodes.TryGetValue(output.Signal, out JsonElement register) && register.GetProperty("kind").ValueEquals("register"));
        }
        string pathId = "instance-path:" + Hash(JsonSerializer.SerializeToUtf8Bytes(new[] { top }));
        Require(!observed.FixedMapping!.IsV4 ||
            (observed.FixedMapping.ReportedInstancePathId == pathId &&
             observed.FixedMapping.ReportedHwirSha256 == observed.HwirSha256));
        token.ThrowIfCancellationRequested();
        return observed.FixedMapping! with { MaterializedInstancePathId = pathId, MaterializedHwirSha256 = observed.HwirSha256 };
    }
    // The caller must independently bind producer, snapshot and schedule pins.
    // A stage result never constitutes a publication.
    internal static CSharpHlsScalarStage Read(ReadOnlyMemory<byte> bytes, string requestSha256,
        string snapshotSha256, string producerImageSha256, string producerSourceSnapshotSha256,
        string scheduleInputSha256, string requestedStage)
    {
        static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException("Invalid scalar stage v2 result.");
        }
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        Require(bytes.Length is > 0 and <= 1024 * 1024);
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { AllowDuplicateProperties = false, MaxDepth = 32 });
        JsonElement root = doc.RootElement;
        static void Fields(JsonElement item, params string[] names)
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(names))
                throw new InvalidDataException("Unexpected scalar stage fields.");
        }
        Fields(root, "schema", "resultSha256", "result");
        Require(root.GetProperty("schema").ValueEquals(Schema));
        JsonElement result = root.GetProperty("result");
        Fields(result, "status", "stage", "invocation", "bindingsSha256", "bindingsBase64", "bindingsBytes",
            "requestSha256", "snapshotSha256", "semanticId", "birId", "scheduleInputSha256",
            "producerImageSha256", "producerSourceSnapshotSha256", "stages", "checkpointSha256",
            "hwirSha256", "rtlSha256", "partialHwir", "artifacts", "stageResults", "diagnostics",
            "omittedDiagnostics", "publication", "verification", "manifestSha256");
        string? Value(string name) => result.GetProperty(name).GetString();
        string? digest = root.GetProperty("resultSha256").GetString();
        Require(Digest(digest) && digest == Convert.ToHexStringLower(SHA256.HashData(
            Encoding.UTF8.GetBytes(result.GetRawText()))));
        Require(Digest(requestSha256) && Value("requestSha256") == requestSha256 &&
            Digest(snapshotSha256) && Value("snapshotSha256") == snapshotSha256 &&
            Digest(producerImageSha256) && Value("producerImageSha256") == producerImageSha256 &&
            Digest(producerSourceSnapshotSha256) && Value("producerSourceSnapshotSha256") == producerSourceSnapshotSha256 &&
            Digest(scheduleInputSha256) && Value("scheduleInputSha256") == scheduleInputSha256);
        Require(requestedStage is "Bir" or "Architecture" or "Schedule" or "Hwir" or "Rtl" && Value("stage") == requestedStage &&
            Value("status") is "CandidateOnly" or "BackendFailed" or "Refused" &&
            Value("publication") == "NotRun" && Value("verification") == "NotRun" &&
            result.GetProperty("manifestSha256").ValueKind == JsonValueKind.Null);
        Guid invocation = result.GetProperty("invocation").GetGuid();
        Require(invocation != Guid.Empty);
        JsonElement bindings = result.GetProperty("bindingsBase64");
        byte[]? data = null;
        if (bindings.ValueKind != JsonValueKind.Null)
        {
            data = bindings.GetBytesFromBase64();
            Require(data.Length is > 0 and <= 96 * 1024 && result.GetProperty("bindingsBytes").GetInt32() == data.Length &&
                Value("bindingsSha256") == Convert.ToHexStringLower(SHA256.HashData(data)));
        }
        else Require(Value("bindingsSha256") is null
            ? result.GetProperty("bindingsBytes").ValueKind == JsonValueKind.Null
            : Digest(Value("bindingsSha256")) && result.GetProperty("bindingsBytes").GetInt32() > 96 * 1024);
        ValidateArtifacts(result, Value("status")!, requestedStage);
        return new(Value("status")!, requestedStage, invocation, requestSha256, snapshotSha256, digest!, result.Clone())
            { VerifiedBindings = data };
    }
}
