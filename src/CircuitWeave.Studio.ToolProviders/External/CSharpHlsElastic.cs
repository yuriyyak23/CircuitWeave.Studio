using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record ElasticObservation(string Module, int OutputStages, int MaximumInflight,
    int UnstalledEdges, long? OutputRegisterBits, string ArchitectureSha256, string WrapperSha256,
    string HandshakeSha256, string? WrapperRtl, string? CoreRtl, ReadOnlyMemory<byte> Handshake)
{
    public string? CoreCheckpointSha256 { get; internal init; }
    public string? CheckpointSha256 { get; init; }
    public bool Replayed { get; init; }
    public CSharpHlsStageCheckpoint? RtlParent { get; internal init; }
    public IReadOnlyList<string> BufferSummary { get; internal init; } = Array.Empty<string>();
}

public static partial class CSharpHlsProducerHost
{
    public static Task<string> ElasticParentAddressAsync(CSharpHlsStageCheckpoint entry, CancellationToken token) =>
        Task.Run(() => CSharpHlsElasticStore.ParentAddress(entry, token), token);

    private static bool SupportsElastic(byte[] bytes)
    {
        if (bytes.Length is < 1 or > 16384) return false;
        using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
        JsonElement r = doc.RootElement;
        bool Match(string field, string expected) => r.TryGetProperty(field, out JsonElement item) &&
            item.ValueKind == JsonValueKind.String && item.ValueEquals(expected);
        bool Number(string field, int expected) => r.TryGetProperty(field, out JsonElement item) &&
            item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int value) && value == expected;
        return r.ValueKind == JsonValueKind.Object && r.EnumerateObject().Count() == 15 &&
            Match("schema", "circuitweave.elastic-capabilities/v1") &&
            Match("resultSchema", "circuitweave.elastic-stage-result/v1") &&
            Match("architecture", "fixed") && Match("schedule", "circuitweave.retained-schedule/v1") &&
            Match("stopAfter", "rtl") && Match("clockedRtl", "CandidateOnly") && Match("flowControl", "GlobalStall") &&
            Match("wrapperOption", "--elastic-module") && Match("outputStagesOption", "--elastic-stages") &&
            Number("minimumOutputStages", 0) && Number("maximumOutputStages", 16) &&
            Match("checkpointSchema", "circuitweave.fixed-pipeline-elastic/v1") &&
            Number("maximumResponseBytes", MaximumOutputBytesPerStream - 2) &&
            Match("publication", "NotRun") && Match("verification", "NotRun");
    }


    private static bool SupportsPersistentElastic(byte[] bytes)
    {
        if (bytes.Length is < 1 or > 16384) return false;
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 4, AllowDuplicateProperties = false });
            JsonElement r = doc.RootElement;
            bool Match(string field, string expected) => r.TryGetProperty(field, out JsonElement item) &&
                item.ValueKind == JsonValueKind.String && item.ValueEquals(expected);
            bool Number(string field, int expected) => r.TryGetProperty(field, out JsonElement item) &&
                item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int value) && value == expected;
            return r.ValueKind == JsonValueKind.Object && r.EnumerateObject().Count() == 19 &&
                Match("schema", "circuitweave.elastic-capabilities/v2") &&
                Match("resultSchema", "circuitweave.elastic-stage-result/v2") &&
                Match("architecture", "fixed") && Match("schedule", "circuitweave.retained-schedule/v1") &&
                Match("stopAfter", "rtl") && Match("clockedRtl", "CandidateOnly") && Match("flowControl", "GlobalStall") &&
                Match("wrapperOption", "--elastic-module") && Match("outputStagesOption", "--elastic-stages") &&
                Number("minimumOutputStages", 0) && Number("maximumOutputStages", 16) &&
                r.TryGetProperty("stageStoreRequired", out JsonElement store) && store.ValueKind == JsonValueKind.True &&
                Match("replayOption", "--resume-elastic") && Match("checkpointSchema", "circuitweave.elastic-checkpoint/v1") &&
                Match("sidecarSchema", "circuitweave.fixed-pipeline-elastic/v1") &&
                Match("coreFailureSchema", "circuitweave.compiler-stage-result/v2") &&
                r.TryGetProperty("coreFailureOutcomes", out JsonElement outcomes) && outcomes.ValueKind == JsonValueKind.Array &&
                outcomes.EnumerateArray().Select(x => x.GetString()).SequenceEqual(new[] { "BackendFailed", "Refused" }) &&
                Match("publication", "NotRun") && Match("verification", "NotRun");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException) { return false; }
    }

    private static CSharpHlsStageObservation ReadPersistentElastic(JsonElement row, ElasticIntent intent,
        CSharpHlsProducerRunPreview preview, string stdout, string nonce)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Persistent elastic result differs from the approved pipeline.");
        }
        string Pin(string name) => row.GetProperty(name).GetString() is { Length: 64 } pin &&
            pin.All(char.IsAsciiHexDigitLower) ? pin : throw new InvalidDataException("Invalid elastic digest: " + name);
        Guid invocation = row.GetProperty("invocation").GetGuid();
        bool replayed = row.GetProperty("replayed").GetBoolean();
        Require(row.GetProperty("schema").ValueEquals("circuitweave.elastic-stage-result/v2") &&
            row.GetProperty("stage").ValueEquals("Elastic") && row.GetProperty("status").ValueEquals("CandidateOnly") &&
            row.GetProperty("publication").ValueEquals("NotRun") && row.GetProperty("verification").ValueEquals("NotRun") &&
            row.GetProperty("independentlyVerified").ValueKind == JsonValueKind.False &&
            row.GetProperty("flowControl").ValueEquals("GlobalStall") && invocation != Guid.Empty &&
            EqualDigest(Pin("requestSha256"), preview.RequestSha256) &&
            EqualDigest(Pin("snapshotSha256"), ReadApprovedCompanionSnapshot(preview.RequestBytes)) &&
            EqualDigest(Pin("scheduleInputSha256"), preview.ScheduleSha256!) &&
            EqualDigest(Pin("producerImageSha256"), preview.ProducerImageSha256) &&
            EqualDigest(Pin("producerSourceSnapshotSha256"), preview.ProducerSourceSnapshotSha256) &&
            replayed == (intent.ReplaySha256 is not null) &&
            (intent.ReplaySha256 is null || EqualDigest(Pin("checkpointSha256"), intent.ReplaySha256)));
        IReadOnlyList<CSharpHlsStageKey> keys = ReadElasticKeys(row, Pin("coreArchitectureId"));
        string checkpoint = Pin("checkpointSha256");
        string parent = Pin("coreCheckpointSha256");
        Require(!replayed || preview.Schedule?.ElasticParent is { } approvedParent &&
            parent == approvedParent.Sha256);
        byte[] handshake = row.GetProperty("handshakeBase64").GetBytesFromBase64();
        Require(EqualDigest(Convert.ToHexString(SHA256.HashData(handshake)), Pin("handshakeSha256")));
        using JsonDocument doc = JsonDocument.Parse(handshake, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement plan = doc.RootElement;
        int stages = row.GetProperty("outputStages").GetInt32(), edges = row.GetProperty("unstalledEdges").GetInt32(),
            capacity = row.GetProperty("maximumInflight").GetInt32();
        Require(plan.GetProperty("schema").ValueEquals("circuitweave.fixed-pipeline-elastic/v1") &&
            plan.GetProperty("invocation").GetGuid() == invocation && plan.GetProperty("wrapperModule").ValueEquals(intent.WrapperModule) &&
            stages == intent.OutputStages && plan.GetProperty("outputStages").GetInt32() == stages &&
            row.GetProperty("bufferTopology").GetArrayLength() == stages && capacity > 0 && edges > 0 &&
            plan.GetProperty("maximumInflight").GetInt32() == capacity && plan.GetProperty("unstalledEdges").GetInt32() == edges);
        foreach (string? name in new[] { "requestSha256", "snapshotSha256", "architectureSha256", "coreHwirSha256", "wrapperSha256", "coreRtlSha256" })
            Require(plan.GetProperty(name).ValueEquals(Pin(name)));
        return new(CSharpHlsStopStage.Rtl, invocation, Pin("requestSha256"), Pin("snapshotSha256"),
            Pin("semanticId"), Pin("birId"), Pin("coreArchitectureId"), Pin("coreHwirSha256"), Pin("coreRtlSha256"), stdout, nonce)
        {
            StageKeys = keys, ScheduleInputSha256 = preview.ScheduleSha256,
            ProducerImageSha256 = preview.ProducerImageSha256, ProducerSourceSnapshotSha256 = preview.ProducerSourceSnapshotSha256,
            ProducerRuntimeIdentitySha256 = preview.ProducerIdentitySha256, SystemRuntimeIdentitySha256 = preview.SystemIdentitySha256,
            FirtoolRuntimeIdentitySha256 = preview.FirtoolRuntimeIdentitySha256,
            Elastic = new(intent.WrapperModule, stages, capacity, edges, plan.GetProperty("outputRegisterBits").GetInt64(),
                Pin("architectureSha256"), Pin("wrapperSha256"), Pin("handshakeSha256"), null, null, handshake)
                { CoreCheckpointSha256 = parent, CheckpointSha256 = checkpoint, Replayed = replayed,
                  BufferSummary = ReadBufferTopology(row.GetProperty("bufferTopology"), plan) }
        };
    }
    internal static IReadOnlyList<CSharpHlsStageKey> ReadElasticKeys(JsonElement row, string architecture)
    {
        static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Elastic stage lacks its exact RTL parent.");
        }
        JsonElement graph = row.GetProperty("stages").GetProperty("keys");
        Require(graph.ValueKind == JsonValueKind.Array && graph.GetArrayLength() == 7);
        IReadOnlyList<CSharpHlsStageKey> keys = ReadApprovedStageKeys(graph, CSharpHlsStopStage.Rtl, architecture, elastic: true);
        JsonElement last = graph[6];
        Require(last.GetProperty("step").GetInt32() == 7 &&
            last.GetProperty("digest").GetString() is { Length: 64 } digest && digest.All(char.IsAsciiHexDigitLower) &&
            !keys.Any(k => EqualDigest(k.Sha256, digest)) &&
            last.GetProperty("dependencies").EnumerateArray().Select(x => x.GetString())
                .SequenceEqual(new[] { keys[5].Sha256 }, StringComparer.OrdinalIgnoreCase));
        return Array.AsReadOnly(keys.Append(new CSharpHlsStageKey("Elastic", last.GetProperty("digest").GetString()!,
            Array.AsReadOnly(new[] { keys[5].Sha256 }))).ToArray());
    }

    // The result uses Web naming while the checkpoint embeds Core's PascalCase port DTOs.
    // Compare the producer's connections with the handshake, without synthesizing a schedule.
    internal static IReadOnlyList<string> ReadBufferTopology(JsonElement topology, JsonElement plan)
    {
        static void Check(bool valid)
        {
            if (!valid) throw new InvalidDataException("Elastic buffer topology differs from the handshake.");
        }
        static string Signal(JsonElement slot, string name) =>
            slot.GetProperty(name).GetString() is { Length: > 0 } signal && !string.IsNullOrWhiteSpace(signal)
                ? signal : throw new InvalidDataException("Missing elastic signal.");
        JsonElement[] allPorts = plan.GetProperty("ports").EnumerateArray().ToArray();
        // HwPortDirection.Input = 0, HwSignalKind.Clock = 1 in the pinned sidecar.
        JsonElement[] clocks = allPorts.Where(p => p.GetProperty("Direction").GetInt32() == 0 &&
            p.GetProperty("Kind").GetInt32() == 1).ToArray();
        Check(topology.GetArrayLength() == 0 || clocks.Length == 1 &&
            clocks[0].GetProperty("Type").GetProperty("Width").GetInt32() == 1);
        JsonElement[] ports = allPorts
            .Where(p => p.GetProperty("Direction").GetInt32() == 1 &&
                p.GetProperty("Name").GetString() is not ("in_ready" or "out_valid")).ToArray();
        int count = topology.GetArrayLength();
        long bits = allPorts.Where(p => p.GetProperty("Direction").GetInt32() == 1 &&
            !p.GetProperty("Name").ValueEquals("in_ready"))
            .Sum(p => (long)p.GetProperty("Type").GetProperty("Width").GetInt32());
        Check(count is >= 0 and <= 16 && plan.GetProperty("outputRegisterBits").GetInt64() == checked(count * bits) &&
            plan.GetProperty("unstalledEdges").GetInt32() == plan.GetProperty("validStages").GetArrayLength() + count &&
            plan.GetProperty("maximumInflight").GetInt32() == plan.GetProperty("unstalledEdges").GetInt32());
        List<string> summary = new List<string>();
        HashSet<string> signals = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < topology.GetArrayLength(); i++)
        {
            JsonElement slot = topology[i];
            string full = Signal(slot, "full"), ready = Signal(slot, "ready");
            string valid = Signal(slot, "inputValid"), downstream = Signal(slot, "downstreamReady");
            Check(slot.GetProperty("index").GetInt32() == i && signals.Add(full) && signals.Add(ready) &&
                Signal(slot, "reset") == "\\" + plan.GetProperty("resetPort").GetString() + " " &&
                Signal(slot, "clock") == "\\" + Signal(clocks[0], "Name") + " " &&
                (i == 0 || valid == Signal(topology[i - 1], "full")) &&
                downstream == (i + 1 == topology.GetArrayLength() ? "out_ready" : Signal(topology[i + 1], "ready")));
            JsonElement fields = slot.GetProperty("fields");
            Check(ports.Length > 0 && fields.GetArrayLength() == ports.Length);
            for (int j = 0; j < ports.Length; j++)
            {
                JsonElement field = fields[j];
                JsonElement type = field.GetProperty("type");
                JsonElement expected = ports[j].GetProperty("Type");
                string port = Signal(field, "port");
                string input = Signal(field, "input"), output = Signal(field, "output");
                Check(ports[j].GetProperty("Name").ValueEquals(port) &&
                    type.GetProperty("width").GetInt32() == expected.GetProperty("Width").GetInt32() &&
                    type.GetProperty("signedness").GetInt32() == expected.GetProperty("Signedness").GetInt32() &&
                    type.GetProperty("fourState").GetBoolean() == expected.GetProperty("FourState").GetBoolean() &&
                    (i == 0 || input == Signal(topology[i - 1].GetProperty("fields")[j], "output")) &&
                    (i + 1 < topology.GetArrayLength() || output == "\\" + port + " "));
            }
            summary.Add($"Buffer {i} · {ports.Length} fields · valid {valid} → {full} · ready {downstream} → {ready}");
        }
        return summary.AsReadOnly();
    }

    private static CSharpHlsStageObservation ReadElastic(JsonElement row, ElasticIntent intent,
        CSharpHlsProducerRunPreview preview, string stdout, string nonce)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Elastic result differs from the approved fixed pipeline or its sidecar.");
        }
        string Pin(string name) => row.GetProperty(name).GetString() is { Length: 64 } pin && pin.All(char.IsAsciiHexDigit)
            ? pin : throw new InvalidDataException("Invalid elastic digest: " + name);
        byte[] Artifact(string role)
        {
            byte[] bytes = row.GetProperty(role + "Base64").GetBytesFromBase64();
            Require(bytes.Length > 0 && EqualDigest(Convert.ToHexString(SHA256.HashData(bytes)), Pin(role + "Sha256")));
            return bytes;
        }
        Guid invocation = row.GetProperty("invocation").GetGuid();
        Require(row.GetProperty("schema").ValueEquals("circuitweave.elastic-stage-result/v1") &&
            row.GetProperty("stage").ValueEquals("Rtl") && row.GetProperty("status").ValueEquals("CandidateOnly") &&
            row.GetProperty("publication").ValueEquals("NotRun") && row.GetProperty("verification").ValueEquals("NotRun") &&
            row.GetProperty("independentlyVerified").ValueKind == JsonValueKind.False &&
            row.GetProperty("flowControl").ValueEquals("GlobalStall") && invocation != Guid.Empty &&
            EqualDigest(Pin("requestSha256"), preview.RequestSha256) &&
            EqualDigest(Pin("snapshotSha256"), ReadApprovedCompanionSnapshot(preview.RequestBytes)) &&
            EqualDigest(Pin("scheduleInputSha256"), preview.ScheduleSha256!) &&
            EqualDigest(Pin("producerImageSha256"), preview.ProducerImageSha256) &&
            EqualDigest(Pin("producerSourceSnapshotSha256"), preview.ProducerSourceSnapshotSha256));
        IReadOnlyList<CSharpHlsStageKey> keys = ReadApprovedStageKeys(row.GetProperty("coreStages").GetProperty("keys"),
            CSharpHlsStopStage.Rtl, Pin("coreArchitectureId"));
        byte[] handshake = Artifact("handshake");
        using JsonDocument doc = JsonDocument.Parse(handshake, new JsonDocumentOptions { MaxDepth = 32, AllowDuplicateProperties = false });
        JsonElement plan = doc.RootElement;
        int stages = row.GetProperty("outputStages").GetInt32();
        int edges = row.GetProperty("unstalledEdges").GetInt32();
        int capacity = row.GetProperty("maximumInflight").GetInt32();
        long bits = plan.GetProperty("outputRegisterBits").GetInt64();
        Require(plan.GetProperty("schema").ValueEquals("circuitweave.fixed-pipeline-elastic/v1") &&
            plan.GetProperty("invocation").GetGuid() == invocation && plan.GetProperty("wrapperModule").ValueEquals(intent.WrapperModule) &&
            stages == intent.OutputStages && plan.GetProperty("outputStages").GetInt32() == stages &&
            row.GetProperty("bufferTopology").GetArrayLength() == stages &&
            bits >= 0 && capacity > 0 && edges > 0 && plan.GetProperty("maximumInflight").GetInt32() == capacity &&
            plan.GetProperty("unstalledEdges").GetInt32() == edges);
        foreach (string? name in new[] { "requestSha256", "snapshotSha256", "architectureSha256", "coreHwirSha256", "wrapperSha256", "coreRtlSha256" })
            Require(plan.GetProperty(name).ValueEquals(Pin(name)));
        UTF8Encoding utf8 = new UTF8Encoding(false, true);
        return new(CSharpHlsStopStage.Rtl, invocation, Pin("requestSha256"), Pin("snapshotSha256"),
            Pin("semanticId"), Pin("birId"), Pin("coreArchitectureId"), Pin("coreHwirSha256"), Pin("coreRtlSha256"), stdout, nonce)
        {
            StageKeys = keys, ScheduleInputSha256 = preview.ScheduleSha256,
            ProducerImageSha256 = preview.ProducerImageSha256, ProducerSourceSnapshotSha256 = preview.ProducerSourceSnapshotSha256,
            ProducerRuntimeIdentitySha256 = preview.ProducerIdentitySha256, SystemRuntimeIdentitySha256 = preview.SystemIdentitySha256,
            FirtoolRuntimeIdentitySha256 = preview.FirtoolRuntimeIdentitySha256,
            Elastic = new(intent.WrapperModule, stages, capacity, edges, bits, Pin("architectureSha256"),
                Pin("wrapperSha256"), Pin("handshakeSha256"), utf8.GetString(Artifact("wrapper")), utf8.GetString(Artifact("coreRtl")), handshake)
                { CoreCheckpointSha256 = Pin("coreCheckpointSha256"),
                  BufferSummary = ReadBufferTopology(row.GetProperty("bufferTopology"), plan) }
        };
    }
}
