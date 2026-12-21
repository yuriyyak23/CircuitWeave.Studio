using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

/// <summary>Diagnostic snapshot of a failed run's retained, digest-checked artifacts.</summary>
public sealed class CSharpHlsPartialRamStage
{
    private readonly ReadOnlyMemory<byte> content;

    internal CSharpHlsPartialRamStage(string stage, string checkpointSha256, ReadOnlyMemory<byte> content)
    {
        Stage = stage;
        CheckpointSha256 = checkpointSha256;
        this.content = content;
    }

    public string Stage { get; }
    public string CheckpointSha256 { get; }
    public int ByteLength => content.Length;

    private const int PageBytes = 16 * 1024;
    public int PageCount => (content.Length + PageBytes - 1) / PageBytes;

    public string ReadPage(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, PageCount);
        int start = Boundary(index);
        int end = Boundary(index + 1);
        return Encoding.UTF8.GetString(content.Span[start..end]);
    }

    // Both neighboring pages use the same boundary, including for multi-byte UTF-8.
    private int Boundary(int index)
    {
        int offset = Math.Min(index * PageBytes, content.Length);
        while (offset > 0 && offset < content.Length && (content.Span[offset] & 0xc0) == 0x80) offset--;
        return offset;
    }

    public string Preview() => PageCount == 0 ? "" :
        ReadPage(0) + (PageCount > 1 ? "\n… Preview limited to 16 KiB." : "");
}

public static partial class CSharpHlsProducerHost
{
    private const int MaximumPartialStageBytes = 8 * 1024 * 1024;
    private static readonly JsonDocumentOptions PartialStageJson = new()
        { AllowDuplicateProperties = false, MaxDepth = 64 };

    private static async Task<IReadOnlyList<CSharpHlsPartialRamStage>> ReadPartialRamStagesAsync(
        string root, StudioCSharpHlsPartialArtifacts partial, CSharpHlsMemoryBirInput intent,
        string? failedSelection, CancellationToken token)
    {
        if (intent.ResumeCheckpoint is { } approved && !EqualDigest(approved.Sha256, partial.Bir.CheckpointSha256) ||
            (intent.Search is { } search
                ? failedSelection is null || !search.Includes(failedSelection)
                : failedSelection is not null && failedSelection != (intent.SharedOpcode ?? "dedicated")))
            throw new InvalidDataException("RAM stage lineage differs from the approved input.");

        RamLineage lineage = await ReadRamLineageAsync(root, partial.Bir.CheckpointSha256, partial.Architecture.CheckpointSha256,
            partial.Hwir.CheckpointSha256, partial.ArtifactSha256,
            intent.Search is null ? intent.SharedOpcode : failedSelection == "dedicated" ? null : failedSelection,
            MaximumPartialStageBytes, token, expectedBir: intent.PhysicalPlan?.Metrics.BirSha256).ConfigureAwait(false);
        return Array.AsReadOnly(new CSharpHlsPartialRamStage[]
        {
            new(partial.Bir.Stage, partial.Bir.CheckpointSha256, lineage.BirPayload),
            new(partial.Architecture.Stage, partial.Architecture.CheckpointSha256, lineage.ArchitecturePayload),
            new(partial.Hwir.Stage, partial.Hwir.CheckpointSha256, lineage.Artifact)
        });
    }

    private sealed record RamLineage(byte[] BirPayload, byte[] ArchitecturePayload, byte[] Artifact,
        byte[] ArchitectureManifest, byte[] HwirManifest, byte[] BirManifest);

    private static async Task<(StudioRamVariantComparisonV1 Value, string? IncompleteReason)>
        ReadVerifiedRamComparisonAsync(string root, StudioRamStructuralReportV3 report, StudioRamIntent approvedIntent,
            StudioRamStructuralCapabilitiesV3 capabilities, TimeSpan remaining, CancellationToken token,
            StudioRamPortLineage? portLineage = null, StudioRamStructuralV5? structuralIdentity = null,
            int? maximumVerifiedRows = null)
    {
        int verifyCount = maximumVerifiedRows ?? report.Variants.Length;
        if (verifyCount < 0 || verifyCount > report.Variants.Length)
            throw new InvalidDataException("Invalid RAM comparison prefix length.");
        List<StudioRamPhysicalPins> pins = new List<StudioRamPhysicalPins>(verifyCount);
        const string budgetExhausted = "The approved search time budget expired during checkpoint verification.";
        string? reason = verifyCount > 0 && remaining <= TimeSpan.Zero ? budgetExhausted : null;
        if (reason is null && verifyCount > 0)
        {
            using CancellationTokenSource budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(remaining);
            foreach (StudioRamStructuralReport.Variant? row in report.Variants.Take(verifyCount))
            {
                try
                {
                    await ReadRamLineageAsync(root, row.BirCheckpointSha256, row.ArchitectureCheckpointSha256,
                        row.HwirCheckpointSha256, row.HwirSha256, row.Metrics.SharedOpcode, 64 * 1024 * 1024,
                        budget.Token, expectedBir: row.BirSha256,
                        portMapping: portLineage?.Mappings[pins.Count], comparisonRow: report.StructuralRows[pins.Count],
                        expectedSemanticSnapshot: portLineage is null ? null : report.SnapshotSha256,
                        identity: structuralIdentity?.Rows[pins.Count])
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && budget.IsCancellationRequested)
                {
                    reason = budgetExhausted;
                    break;
                }
                catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException ||
                    error.InnerException is System.ComponentModel.Win32Exception { NativeErrorCode: 2 or 3 })
                {
                    reason = $"Checkpoint bytes for {row.Selection} are unavailable in this run.";
                    break;
                }
                pins.Add(new(row.Selection, row.BirSha256, row.BirCheckpointSha256, row.ArchitectureCheckpointSha256,
                    row.HwirCheckpointSha256, row.HwirSha256));
            }
        }
        token.ThrowIfCancellationRequested();
        return (StudioRamVariantComparisonReaderV1.ProjectPinnedPrefix(report, approvedIntent, pins, capabilities), reason);
    }

    private static async Task<RamLineage> ReadRamLineageAsync(string root, string birPin, string architecturePin,
        string hwirPin, string artifactPin, string? policy, int limit, CancellationToken token,
        Func<string, byte[]>? retained = null, string? expectedBir = null, StudioRamPortMapping? portMapping = null,
        StudioRamStructuralReport.Row? comparisonRow = null, string? expectedSemanticSnapshot = null,
        StudioRamStructuralIdentityRow? identity = null)
    {
        token.ThrowIfCancellationRequested();
        if (identity is not null &&
            (identity.Selection != (policy ?? "dedicated") ||
             identity.ArchitectureCheckpointSha256 != architecturePin ||
             identity.HwirCheckpointSha256 != hwirPin || identity.HwirSha256 != artifactPin))
            throw new InvalidDataException("RAM structural identity differs from the requested checkpoint lineage.");

        (string[] Keys, byte[] Payload, byte[] Manifest) bir = await ReadAsync(birPin, [0, 1]).ConfigureAwait(false);
        (string[] Keys, byte[] Payload, byte[] Manifest) architecture = await ReadAsync(architecturePin, [0, 1, 2]).ConfigureAwait(false);
        (string[] Keys, byte[] Payload, byte[] Manifest) hwir = await ReadAsync(hwirPin, [0, 1, 2, 4]).ConfigureAwait(false);
        if (!architecture.Keys.Take(bir.Keys.Length).SequenceEqual(bir.Keys) ||
            !hwir.Keys.Take(architecture.Keys.Length).SequenceEqual(architecture.Keys))
            throw new InvalidDataException("RAM checkpoints do not form a single stage lineage.");

        using JsonDocument architectureDoc = JsonDocument.Parse(architecture.Payload, PartialStageJson);
        JsonElement physical = architectureDoc.RootElement;
        if (physical.EnumerateObject().Count() != (policy is null ? 4 : 5) ||
            physical.GetProperty("Schema").GetString() != "circuitweave.memory-architecture-checkpoint/v3" ||
            physical.GetProperty("Allocation") is not { ValueKind: JsonValueKind.Object } allocation ||
            allocation.GetProperty("Opcode").GetString() != policy ||
            expectedBir is not null && !EqualDigest(allocation.GetProperty("BirSha256").GetString() ?? "", expectedBir) ||
            allocation.TryGetProperty("MemorySchedule", out JsonElement schedule) != (StudioRamStagedPolicy.Parse(policy)?.WritePorts is not null) ||
            schedule.ValueKind != JsonValueKind.Undefined &&
                (schedule.ValueKind != JsonValueKind.Object || schedule.EnumerateObject().Count() != 3 ||
                 schedule.GetProperty("Policy").GetProperty("WritePorts").GetInt32() != StudioRamStagedPolicy.Parse(policy)?.WritePorts ||
                 schedule.GetProperty("Accesses").ValueKind != JsonValueKind.Array ||
                 schedule.GetProperty("Dependencies").ValueKind != JsonValueKind.Array) ||
            physical.GetProperty("Implementation").GetString() != "transaction-fsm/v1" ||
            !EqualDigest(physical.GetProperty("Bir").GetString() ?? "", birPin) ||
            (physical.TryGetProperty("TemporalUnit", out JsonElement opcode) ? opcode.GetString() : null) !=
                policy)
            throw new InvalidDataException("RAM Architecture does not bind the approved allocation and BIR.");
        using JsonDocument hwirDoc = JsonDocument.Parse(hwir.Payload, PartialStageJson);
        if (identity is not null)
            StudioRamStructuralV5.ValidateRetainedSchedule(schedule, identity.ScheduleSha256);
        JsonElement retainedHwir = hwirDoc.RootElement;
        if (retainedHwir.EnumerateObject().Count() != 5 ||
            retainedHwir.GetProperty("Ports").ValueKind != JsonValueKind.Array ||
            retainedHwir.GetProperty("Nodes").ValueKind != JsonValueKind.Array ||
            retainedHwir.GetProperty("Schema").GetString() != "circuitweave.memory-hwir-checkpoint/v1" ||
            !EqualDigest(retainedHwir.GetProperty("Architecture").GetString() ?? "", architecturePin))
            throw new InvalidDataException("RAM HWIR does not bind the retained Architecture.");
        byte[] artifact = ReadPinnedPayload(retainedHwir.GetProperty("Bytes"), artifactPin, token);
        using JsonDocument artifactDoc = JsonDocument.Parse(artifact, PartialStageJson);
        if (artifactDoc.RootElement.GetProperty("schemaVersion").GetString() != "hwir/v0.1")
            throw new InvalidDataException("RAM HWIR has an unsupported schema.");
        if (comparisonRow is not null)
            RequireRetainedStructuralFacts(artifactDoc.RootElement, comparisonRow, token);
        if (portMapping is not null)
        {
            StudioRamPortLineage.ValidateRetainedMapping(portMapping, schedule,
                artifactDoc.RootElement.GetProperty("topModule").GetString());
            if (portMapping.Disposition == "Mapped")
            {
                if (expectedSemanticSnapshot is null)
                    throw new InvalidDataException("Mapped RAM lineage requires an independently bound semantic snapshot.");
                _ = InspectRamBir(bir.Manifest, expectedSemanticSnapshotSha256: expectedSemanticSnapshot,
                    token: token, requireBoundSnapshot: true);
                ValidatePortOrigins(portMapping, bir.Payload, token);
            }
        }
        token.ThrowIfCancellationRequested();
        return new(bir.Payload, architecture.Payload, artifact, architecture.Manifest, hwir.Manifest, bir.Manifest);

        async Task<(string[] Keys, byte[] Payload, byte[] Manifest)> ReadAsync(string pin, int[] steps)
        {
            token.ThrowIfCancellationRequested();
            if (pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit))
                throw new InvalidDataException("Malformed RAM stage digest.");
            byte[] bytes = retained is null
                ? await ReadRamCatalogFileAsync(Path.Combine(root, pin.ToLowerInvariant() + ".cw-stage"), limit, token).ConfigureAwait(false)
                : retained(pin);
            if (bytes.Length < 1 || bytes.Length > limit)
                throw new InvalidDataException("RAM stage exceeds the manifest size limit.");
            if (!EqualDigest(HashCheckpoint(bytes, token), pin))
                throw new InvalidDataException("RAM checkpoint bytes differ from their reported pin.");
            using JsonDocument document = JsonDocument.Parse(bytes, PartialStageJson);
            JsonElement entry = document.RootElement;
            if (entry.EnumerateObject().Count() != 4 || entry.GetProperty("Graph").EnumerateObject().Count() != 1 ||
                entry.GetProperty("Schema").GetString() != "circuitweave.compiler-stage-manifest/v1")
                throw new InvalidDataException("Unsupported RAM checkpoint envelope.");
            JsonElement graph = entry.GetProperty("Graph").GetProperty("Keys");
            if (graph.GetArrayLength() != steps.Length)
                throw new InvalidDataException("RAM checkpoint stage count differs from its lineage.");
            string[] keys = new string[steps.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                JsonElement row = graph[i];
                string? key = row.GetProperty("Digest").GetString();
                JsonElement parents = row.GetProperty("Dependencies");
                if (row.EnumerateObject().Count() != 3 || row.GetProperty("Step").GetInt32() != steps[i] ||
                    key is not { Length: 64 } || !key.All(char.IsAsciiHexDigitLower) ||
                    keys.Take(i).Contains(key, StringComparer.Ordinal) ||
                    parents.GetArrayLength() != (i == 0 ? 0 : 1) ||
                    i > 0 && parents[0].GetString() != keys[i - 1])
                    throw new InvalidDataException("RAM stage DAG has incompatible keys or dependencies.");
                keys[i] = key;
            }
            return (keys, ReadPinnedPayload(entry.GetProperty("Payload"), entry.GetProperty("PayloadSha256").GetString() ?? "", token), bytes);
        }
    }

    private static void RequireRetainedStructuralFacts(JsonElement design, StudioRamStructuralReport.Row row,
        CancellationToken token)
    {
        JsonElement modules = design.GetProperty("modules");
        if (modules.GetArrayLength() != 1 ||
            !modules[0].GetProperty("id").ValueEquals(design.GetProperty("topModule").GetString()))
            throw new InvalidDataException("RAM comparison requires the retained standalone HWIR module.");
        JsonElement module = modules[0];
        JsonElement timing = module.GetProperty("contract").GetProperty("timing");
        JsonElement nodes = module.GetProperty("nodes");
        int ops = 0, registers = 0, muxes = 0, add = 0, mul = 0;
        foreach (JsonElement node in nodes.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            switch (node.GetProperty("kind").GetString())
            {
                case "op":
                    ops++;
                    string? opcode = node.GetProperty("opcode").GetString();
                    if (opcode == "add") add++;
                    if (opcode == "mul") mul++;
                    break;
                case "register": registers++; break;
                case "mux": muxes++; break;
            }
        }
        if (nodes.GetArrayLength() != row.HwirNodes || ops != row.Metrics.Operations ||
            registers != row.Metrics.Registers || muxes != row.Muxes ||
            add != row.PhysicalOperators.Add || mul != row.PhysicalOperators.Mul ||
            timing.GetProperty("latencyCycles").GetInt32() != row.Timing.MaximumEnabledEdges ||
            timing.GetProperty("initiationInterval").GetInt32() != row.DeclaredInitiationIntervalCeilingEnabledEdges)
            throw new InvalidDataException("Comparison facts differ from the retained RAM HWIR.");
    }

    private static void ValidatePortOrigins(StudioRamPortMapping mapping, byte[] birPayload, CancellationToken token)
    {
        using JsonDocument envelope = JsonDocument.Parse(birPayload, PartialStageJson);
        JsonElement root = envelope.RootElement;
        if (root.GetProperty("Schema").GetString() == "circuitweave.memory-bir-snapshot/v1")
            root = root.GetProperty("Input");
        if (root.GetProperty("Schema").GetString() is not ("circuitweave.memory-materialization-input/v1" or
            "circuitweave.memory-materialization-input/v2" or "circuitweave.memory-semantic-input/v1"))
            throw new InvalidDataException("Unsupported RAM BIR materialization input.");
        JsonElement input = root;
        using JsonDocument document = JsonDocument.Parse(input.GetProperty("Boundary").GetBytesFromBase64(), PartialStageJson);
        JsonElement boundary = document.RootElement;
        JsonElement blocks = boundary.GetProperty("body").GetProperty("blocks");
        JsonElement targets = boundary.GetProperty("memoryTargets");
        JsonElement operations = boundary.GetProperty("memoryOperations");
        JsonElement accesses = mapping.Schedule?.GetProperty("accesses") ?? throw new InvalidDataException("Missing RAM schedule.");
        if (boundary.GetProperty("schemaVersion").GetInt32() != 3 || operations.GetArrayLength() != mapping.Rows.Length ||
            accesses.GetArrayLength() != mapping.Rows.Length)
            throw new InvalidDataException("RAM port source inventory differs from the retained BIR.");
        Dictionary<(string? Block, int Order), JsonElement> origins = new Dictionary<(string? Block, int Order), JsonElement>();
        foreach (JsonElement operation in operations.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (!origins.TryAdd((operation.GetProperty("blockId").GetString(), operation.GetProperty("order").GetInt32()), operation))
                throw new InvalidDataException("Retained BIR repeats a RAM access identity.");
        }
        for (int i = 0; i < mapping.Rows.Length; i++)
        {
            StudioRamPortRow row = mapping.Rows[i];
            JsonElement access = accesses[i];
            token.ThrowIfCancellationRequested();
            if ((uint)(row.Phase - 1) >= blocks.GetArrayLength() || (uint)row.Bank >= targets.GetArrayLength() ||
                !origins.Remove((blocks[row.Phase - 1].GetProperty("id").GetString(), row.Order), out JsonElement operation) ||
                operation.GetProperty("targetId").GetString() != targets[row.Bank].GetProperty("id").GetString() ||
                targets[row.Bank].GetProperty("backingRegionId").GetString() != row.BackingId ||
                access.GetProperty("bank").GetInt32() != row.Bank || access.GetProperty("phase").GetInt32() != row.Phase ||
                access.GetProperty("order").GetInt32() != row.Order ||
                operation.GetProperty("inputVersion").GetInt32() != row.InputVersion ||
                (operation.GetProperty("outputVersion").ValueKind == JsonValueKind.Null ? (int?)null :
                    operation.GetProperty("outputVersion").GetInt32()) != row.OutputVersion ||
                operation.GetProperty("kind").GetString() != (row.OutputVersion.HasValue ? "write" : "read") ||
                operation.GetProperty("indexValueId").GetString() != access.GetProperty("address").GetString() ||
                operation.GetProperty(row.OutputVersion.HasValue ? "valueId" : "resultValueId").GetString() != access.GetProperty("data").GetString() ||
                operation.GetProperty("guardValueId").GetString() != access.GetProperty("guard").GetString())
                throw new InvalidDataException("RAM port access differs from the retained BIR identity.");
            JsonElement origin = operation.GetProperty("origin");
            if (!origin.GetProperty("path").ValueEquals(row.SourceOrigin.FileId) ||
                !origin.GetProperty("sourceSha256").ValueEquals(row.SourceOrigin.SourceSha256) ||
                origin.GetProperty("start").GetInt32() != row.SourceOrigin.SpanStart ||
                origin.GetProperty("length").GetInt32() != row.SourceOrigin.SpanLength)
                throw new InvalidDataException("RAM port source range differs from the retained BIR.");
        }
        if (origins.Count != 0) throw new InvalidDataException("RAM port mapping omits retained BIR accesses.");
    }

    // Core serializes the same RamAllocationPlan with PascalCase in the stage and camelCase in the artifact.
    // Compare every field, including order-sensitive unit uses, guards, version edges and memory lanes.
    private static string? ValidateCheckpointAllocation(ReadOnlyMemory<byte> manifest, byte[]? artifact,
        CancellationToken token, bool readPortScheduleIdentity = false)
    {
        token.ThrowIfCancellationRequested();
        if (artifact is null) throw new InvalidDataException("The approved plan has no published allocation.");
        using JsonDocument entry = JsonDocument.Parse(manifest, PartialStageJson);
        JsonElement root = entry.RootElement;
        using JsonDocument checkpoint = JsonDocument.Parse(ReadPinnedPayload(root.GetProperty("Payload"),
            root.GetProperty("PayloadSha256").GetString()!, token), PartialStageJson);
        using JsonDocument published = JsonDocument.Parse(artifact, PartialStageJson);
        JsonElement allocation = checkpoint.RootElement.GetProperty("Allocation");
        Compare(allocation, published.RootElement.GetProperty("allocation"));
        token.ThrowIfCancellationRequested();
        if (!readPortScheduleIdentity) return null;
        allocation.TryGetProperty("MemorySchedule", out JsonElement schedule);
        string? digest = StudioRamStructuralV5.ComputeRetainedScheduleDigest(schedule);
        token.ThrowIfCancellationRequested();
        return digest;

        void Compare(JsonElement stage, JsonElement output)
        {
            token.ThrowIfCancellationRequested();
            if (stage.ValueKind == output.ValueKind)
            {
                if (stage.ValueKind == JsonValueKind.Object &&
                    stage.EnumerateObject().Count() == output.EnumerateObject().Count())
                {
                    foreach (JsonProperty property in stage.EnumerateObject())
                    {
                        if (property.Name.Length == 0 || !char.IsAsciiLetterUpper(property.Name[0]))
                            throw new InvalidDataException("Noncanonical Architecture allocation field.");
                        Compare(property.Value, output.GetProperty(JsonNamingPolicy.CamelCase.ConvertName(property.Name)));
                    }
                    return;
                }
                if (stage.ValueKind == JsonValueKind.Array && stage.GetArrayLength() == output.GetArrayLength())
                {
                    JsonElement.ArrayEnumerator items = output.EnumerateArray();
                    foreach (JsonElement item in stage.EnumerateArray())
                    {
                        items.MoveNext();
                        Compare(item, items.Current);
                    }
                    return;
                }
                if (JsonElement.DeepEquals(stage, output)) return;
            }
            throw new InvalidDataException("Published allocation differs from the approved Architecture checkpoint.");
        }
    }

    private static byte[] ReadPinnedPayload(JsonElement encoded, string expected, CancellationToken token = default,
        int maximumBytes = int.MaxValue)
    {
        token.ThrowIfCancellationRequested();
        if (!encoded.TryGetBytesFromBase64(out byte[]? bytes) || bytes.Length < 1 || bytes.Length > maximumBytes ||
            !EqualDigest(HashCheckpoint(bytes, token), expected))
            throw new InvalidDataException("RAM stage payload differs from its digest pin.");
        return bytes;
    }

    private static string HashCheckpoint(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            int length = Math.Min(bytes.Length, 128 * 1024);
            hash.AppendData(bytes[..length]);
            bytes = bytes[length..];
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
