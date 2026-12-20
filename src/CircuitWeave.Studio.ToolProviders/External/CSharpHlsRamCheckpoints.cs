using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.ToolProviders.External;

public static partial class CSharpHlsProducerHost
{
    private static ImmutableArray<StudioRamWritebackAccessPin> ReadWritebackMappingAccesses(
        ReadOnlyMemory<byte> birPayload, StudioRamAllocation allocation, CancellationToken token)
    {
        _ = ReadSharedWritebackBankImages(birPayload, allocation, token);
        using var document = JsonDocument.Parse(birPayload, PartialStageJson);
        var input = document.RootElement;
        if (input.GetProperty("Schema").ValueEquals("circuitweave.memory-bir-snapshot/v1"))
            input = input.GetProperty("Input");
        byte[] boundary = input.GetProperty("Boundary").GetBytesFromBase64();
        using var decoded = JsonDocument.Parse(boundary, new JsonDocumentOptions { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = decoded.RootElement;
        var targets = root.GetProperty("memoryTargets").EnumerateArray().ToArray();
        var banks = allocation.Banks.ToDictionary(bank => bank.Target, bank => bank.Ordinal, StringComparer.Ordinal);
        var phases = allocation.ControlPhases.ToDictionary(phase => phase.Block, phase => phase.Phase, StringComparer.Ordinal);
        var backing = targets.ToDictionary(target => target.GetProperty("id").GetString()!,
            target => target.GetProperty("backingRegionId").GetString() ?? throw new InvalidDataException("Missing backing identity."), StringComparer.Ordinal);
        var rows = new List<StudioRamWritebackAccessPin>();
        var identities = new HashSet<(int, int, int)>();
        foreach (var effect in root.GetProperty("memoryOperations").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string target = effect.GetProperty("targetId").GetString() ?? throw new InvalidDataException("Missing memory target.");
            string block = effect.GetProperty("blockId").GetString() ?? throw new InvalidDataException("Missing memory block.");
            if (!banks.TryGetValue(target, out int bank) || !phases.TryGetValue(block, out int phase) || !backing.TryGetValue(target, out string? region))
                throw new InvalidDataException("Missing memory mapping identity.");
            int order = effect.GetProperty("order").GetInt32();
            if (order < 0 || !identities.Add((bank, phase, order))) throw new InvalidDataException("Duplicate memory mapping access.");
            StudioRamWritebackSourceOrigin? origin = null;
            if (effect.TryGetProperty("origin", out var source) && source.ValueKind != JsonValueKind.Null)
                origin = new(source.GetProperty("path").GetString()!, source.GetProperty("start").GetInt32(),
                    source.GetProperty("length").GetInt32(), source.GetProperty("sourceSha256").GetString()!);
            var output = effect.GetProperty("outputVersion");
            rows.Add(new(bank, phase, order, region, effect.GetProperty("inputVersion").GetInt32(),
                output.ValueKind == JsonValueKind.Null ? null : output.GetInt32(), origin));
        }
        return [.. rows.OrderBy(row => row.Bank).ThenBy(row => row.Phase).ThenBy(row => row.Order)];
    }

    private static ImmutableArray<StudioRamWritebackPhiTransfer> ReadHeaderFusionTransfers(
        ReadOnlyMemory<byte> birPayload, StudioRamAllocation allocation, int header, int latch, CancellationToken token)
    {
        _ = ReadSharedWritebackBankImages(birPayload, allocation, token);
        using var document = JsonDocument.Parse(birPayload, PartialStageJson);
        var input = document.RootElement;
        if (input.GetProperty("Schema").ValueEquals("circuitweave.memory-bir-snapshot/v1"))
            input = input.GetProperty("Input");
        byte[] boundary = input.GetProperty("Boundary").GetBytesFromBase64();
        using var decoded = JsonDocument.Parse(boundary, new JsonDocumentOptions
            { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = decoded.RootElement;
        var body = root.GetProperty("body");
        var blocks = body.GetProperty("blocks");
        if (header < 1 || latch < 1 || header > blocks.GetArrayLength() ||
            latch > blocks.GetArrayLength() || header == latch)
            throw new InvalidDataException("Invalid header fusion phases.");
        var phases = new Dictionary<string, int>(StringComparer.Ordinal);
        var predecessors = new Dictionary<string, HashSet<int>>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        for (int i = 0; i < blocks.GetArrayLength(); i++)
        {
            token.ThrowIfCancellationRequested();
            var block = blocks[i];
            string id = block.GetProperty("id").GetString() ?? throw new InvalidDataException("Missing block ID.");
            if (!phases.TryAdd(id, i + 1)) throw new InvalidDataException("Duplicate block ID.");
            predecessors.Add(id, []);
            var values = new HashSet<string>(StringComparer.Ordinal);
            definitions.Add(id, values);
            foreach (var instruction in block.GetProperty("instructions").EnumerateArray())
                if (instruction.GetProperty("result").GetString() is not { Length: > 0 } value || !values.Add(value))
                    throw new InvalidDataException("Invalid scalar definition.");
        }
        for (int i = 0; i < blocks.GetArrayLength(); i++)
        {
            token.ThrowIfCancellationRequested();
            foreach (string target in new[] { blocks[i].GetProperty("trueTarget").GetString(),
                         blocks[i].GetProperty("falseTarget").GetString() }.OfType<string>())
                if (!predecessors.TryGetValue(target, out var incoming) || !incoming.Add(i + 1))
                    throw new InvalidDataException("Invalid CFG predecessor.");
        }
        string headerId = allocation.ControlPhases[header - 1].Block;
        if (allocation.ControlPhases[header - 1].FalseTarget is null ||
            allocation.ControlPhases[header - 1].TrueTarget is null)
            throw new InvalidDataException("Header must have two successors.");
        if (allocation.ControlPhases[latch - 1].TrueTarget != headerId ||
            allocation.ControlPhases[latch - 1].FalseTarget is not null)
            throw new InvalidDataException("Invalid latch edge.");
        foreach (var effect in root.GetProperty("memoryOperations").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (effect.GetProperty("blockId").GetString() is not { } id || !phases.ContainsKey(id))
                throw new InvalidDataException("Unknown memory effect block.");
            if (id == headerId) throw new InvalidDataException("Header fusion cannot move memory effects.");
            if (effect.GetProperty("kind").GetString() == "read" &&
                (effect.GetProperty("resultValueId").GetString() is not { Length: > 0 } value ||
                 !definitions[id].Add(value)))
                throw new InvalidDataException("Invalid memory read definition.");
        }
        var arguments = body.GetProperty("blockArguments");
        if (arguments.GetArrayLength() > 1024) throw new InvalidDataException("Too many block arguments.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var rows = new List<(int Consumer, string Id, int Ordinal, Dictionary<int, string> Incoming)>();
        int ordinal = 0;
        foreach (var argument in arguments.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string? id = argument.GetProperty("id").GetString();
            string? block = argument.GetProperty("blockId").GetString();
            if (string.IsNullOrEmpty(id) || id.Length > 1024 || !ids.Add(id) ||
                block is null || !phases.TryGetValue(block, out int consumer) || !definitions[block].Add(id))
                throw new InvalidDataException("Invalid block argument identity.");
            var incoming = new Dictionary<int, string>();
            foreach (var pair in argument.GetProperty("incomingByPredecessor").EnumerateArray())
            {
                if (pair.GetProperty("key").GetString() is not { } prior ||
                    !phases.TryGetValue(prior, out int producer) || !predecessors[block].Contains(producer) ||
                    pair.GetProperty("value").GetString() is not { Length: > 0 } value ||
                    !incoming.TryAdd(producer, value))
                    throw new InvalidDataException("Invalid block argument predecessor.");
            }
            if (incoming.Count != predecessors[block].Count)
                throw new InvalidDataException("Incomplete block argument predecessors.");
            rows.Add((consumer, id, ordinal++, incoming));
        }
        string entry = body.GetProperty("entryBlock").GetString() ?? throw new InvalidDataException("Missing entry block.");
        if (!definitions.TryGetValue(entry, out var entryValues) || entry == headerId)
            throw new InvalidDataException("Invalid header fusion entry.");
        foreach (var commit in root.GetProperty("stateCommits").EnumerateArray())
            foreach (var read in commit.GetProperty("reads").EnumerateArray())
                if (read.GetProperty("value").GetString() is not { Length: > 0 } value || !entryValues.Add(value))
                    throw new InvalidDataException("Invalid state read definition.");
        var headerBlock = blocks[header - 1];
        var incomingHeader = predecessors[headerId];
        if (incomingHeader.Count != 2 || !incomingHeader.Contains(latch) ||
            headerBlock.GetProperty("terminatorKind").GetString() != "conditionalBranch" ||
            headerBlock.GetProperty("returnValues").GetArrayLength() != 0 ||
            headerBlock.GetProperty("condition").GetString() is not { } condition ||
            headerBlock.GetProperty("instructions").GetArrayLength() is < 1 or > 16)
            throw new InvalidDataException("Unsupported header fusion branch.");
        foreach (var selector in root.GetProperty("selectors").EnumerateArray())
            if (selector.GetProperty("blockId").GetString() is not { } selected || selected == headerId)
                throw new InvalidDataException("Header fusion cannot move result selectors.");
        foreach (var commit in root.GetProperty("stateCommits").EnumerateArray())
            foreach (var selector in commit.GetProperty("write").GetProperty("incoming").EnumerateArray())
                if (selector.GetProperty("blockId").GetString() is not { } selected || selected == headerId)
                    throw new InvalidDataException("Header fusion cannot move state commits.");
        var available = rows.Where(r => r.Consumer == header).Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        bool comparison = false;
        var positions = new HashSet<int>();
        foreach (var instruction in headerBlock.GetProperty("instructions").EnumerateArray()
                     .OrderBy(i => i.GetProperty("effectOrder").GetInt32()))
        {
            token.ThrowIfCancellationRequested();
            string? opcode = instruction.GetProperty("opcode").GetString();
            bool isComparison = opcode is "equal" or "notEqual" or "lessThan" or "lessThanOrEqual" or
                "greaterThan" or "greaterThanOrEqual";
            var type = instruction.GetProperty("type");
            string? result = instruction.GetProperty("result").GetString();
            if ((!isComparison && opcode is not ("constant" or "copy" or "convert" or "add" or "subtract" or
                    "bitwiseAnd" or "bitwiseOr" or "bitwiseXor" or "logicalNot")) ||
                type.GetProperty("width").GetInt32() is < 1 or > 64 ||
                !positions.Add(instruction.GetProperty("effectOrder").GetInt32()) ||
                instruction.GetProperty("operands").EnumerateArray().Any(o =>
                    o.GetString() is not { } operand || !available.Contains(operand)) ||
                result is null || !available.Add(result))
                throw new InvalidDataException("Unsupported header scalar instruction.");
            if (result == condition)
                comparison = isComparison && type.GetProperty("isBoolean").GetBoolean();
        }
        if (!comparison) throw new InvalidDataException("Unresolved header fusion predicate.");
        var transfers = ImmutableArray.CreateBuilder<StudioRamWritebackPhiTransfer>();
        foreach (var row in rows.OrderBy(r => r.Consumer).ThenBy(r => r.Id, StringComparer.Ordinal))
        foreach (var pair in row.Incoming.OrderBy(p => p.Key))
        {
            token.ThrowIfCancellationRequested();
            if (!definitions[allocation.ControlPhases[pair.Key - 1].Block].Contains(pair.Value) ||
                transfers.Count >= 16384)
                throw new InvalidDataException("Invalid block argument value or transfer bound.");
            transfers.Add(new(pair.Key, row.Consumer, row.Ordinal));
        }
        return transfers.ToImmutable();
    }

    private static ImmutableHashSet<(int Phase, int Order)> ReadFullBirOperations(
        ReadOnlyMemory<byte> birPayload, StudioRamAllocation allocation, int header, int latch, CancellationToken token)
    {
        // Validate the bank, block and boundary identities using the same parent as v3.
        _ = ReadSharedWritebackBankImages(birPayload, allocation, token);
        using var document = JsonDocument.Parse(birPayload, PartialStageJson);
        var input = document.RootElement;
        if (input.GetProperty("Schema").ValueEquals("circuitweave.memory-bir-snapshot/v1"))
            input = input.GetProperty("Input");
        byte[] boundary = input.GetProperty("Boundary").GetBytesFromBase64();
        using var decoded = JsonDocument.Parse(boundary, PartialStageJson);
        var root = decoded.RootElement;
        var blocks = root.GetProperty("body").GetProperty("blocks");
        if (header < 1 || latch < 1 || header > blocks.GetArrayLength() || latch > blocks.GetArrayLength())
            throw new InvalidDataException("Invalid full BIR loop range.");
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < blocks.GetArrayLength(); i++)
            if (!positions.TryAdd(blocks[i].GetProperty("id").GetString()!, i + 1))
                throw new InvalidDataException("Duplicate BIR block.");
        var periodic = new HashSet<int>();
        int current = header;
        while (periodic.Add(current))
        {
            token.ThrowIfCancellationRequested();
            if (current == latch) break;
            string? next = blocks[current - 1].GetProperty("trueTarget").GetString();
            if (next is null || !positions.TryGetValue(next, out current))
                throw new InvalidDataException("Invalid full BIR loop successor.");
        }
        if (!periodic.Contains(latch))
            throw new InvalidDataException("Full BIR loop does not reach its latch.");
        var operations = ImmutableHashSet.CreateBuilder<(int Phase, int Order)>();
        var all = new HashSet<(int Phase, int Order)>();
        void Add(int phase, int order)
        {
            token.ThrowIfCancellationRequested();
            if (order < 0 || !all.Add((phase, order)) || all.Count > 1024)
                throw new InvalidDataException("Invalid full BIR operation order.");
            if (periodic.Contains(phase)) operations.Add((phase, order));
        }
        for (int i = 0; i < blocks.GetArrayLength(); i++)
        {
            var block = blocks[i];
            int phase = i + 1;
            foreach (var instruction in block.GetProperty("instructions").EnumerateArray())
                Add(phase, instruction.GetProperty("effectOrder").GetInt32());
        }
        foreach (var effect in root.GetProperty("memoryOperations").EnumerateArray())
        {
            if (!positions.TryGetValue(effect.GetProperty("blockId").GetString()!, out int phase))
                throw new InvalidDataException("Unknown BIR effect block.");
            Add(phase, effect.GetProperty("order").GetInt32());
        }
        if (operations.Count == 0) throw new InvalidDataException("Empty full BIR operation inventory.");
        return operations.ToImmutable();
    }

    // A manifest SHA, a stage key and the digest of the serialized BIR boundary
    // have separate meanings. Core still validates the semantic prefix on resume.
    internal sealed record RamBirPins(IReadOnlyList<CSharpHlsStageKey> Keys, string BoundarySha256,
        string? SemanticSnapshotSha256, bool HasBoundSemanticSnapshot);

    // Writeback models one bank image per phase containing a read or a write.
    // Project membership only; dependence and guard legality remain in Core.
    private static ImmutableHashSet<(int Bank, int Phase)> ReadSharedWritebackBankImages(
        ReadOnlyMemory<byte> birPayload, StudioRamAllocation allocation, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var document = JsonDocument.Parse(birPayload, PartialStageJson);
        JsonElement row = document.RootElement;
        if (row.GetProperty("Schema").ValueEquals("circuitweave.memory-bir-snapshot/v1"))
            row = row.GetProperty("Input");
        byte[] boundary = row.GetProperty("Boundary").GetBytesFromBase64();
        if (!EqualDigest(Convert.ToHexStringLower(SHA256.HashData(boundary)), allocation.BirSha256))
            throw new InvalidDataException("Shared writeback bank inventory differs from the retained BIR.");
        using var decoded = JsonDocument.Parse(boundary, new JsonDocumentOptions
            { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = decoded.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() is not (1 or 2 or 3))
            throw new InvalidDataException("Unsupported shared writeback BIR boundary.");
        var targets = root.GetProperty("memoryTargets");
        var operations = root.GetProperty("memoryOperations");
        if (targets.GetArrayLength() is < 1 or > 4 || targets.GetArrayLength() != allocation.Banks.Count ||
            operations.GetArrayLength() is < 1 or > 512)
            throw new InvalidDataException("Shared writeback BIR bank inventory exceeds its bounds.");
        var banks = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < targets.GetArrayLength(); i++)
        {
            var bank = allocation.Banks[i];
            var target = targets[i];
            if (bank.Ordinal != i || !target.GetProperty("id").ValueEquals(bank.Target) ||
                target.GetProperty("elementCount").GetInt32() != bank.Elements || !banks.TryAdd(bank.Target, i))
                throw new InvalidDataException("Shared writeback bank identity differs from its allocation.");
        }
        var blocks = root.GetProperty("body").GetProperty("blocks");
        if (blocks.GetArrayLength() is < 2 or > 32 || blocks.GetArrayLength() != allocation.ControlPhases.Count)
            throw new InvalidDataException("Shared writeback phase inventory differs from the retained BIR.");
        var phases = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < blocks.GetArrayLength(); i++)
        {
            var phase = allocation.ControlPhases[i];
            var block = blocks[i];
            if (phase.Phase != i + 1 || !block.GetProperty("id").ValueEquals(phase.Block) ||
                block.GetProperty("trueTarget").GetString() != phase.TrueTarget ||
                block.GetProperty("falseTarget").GetString() != phase.FalseTarget ||
                !phases.TryAdd(phase.Block, phase.Phase))
                throw new InvalidDataException("Shared writeback phase differs from the retained BIR block.");
        }
        var images = ImmutableHashSet.CreateBuilder<(int Bank, int Phase)>();
        foreach (var operation in operations.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string? kind = operation.GetProperty("kind").GetString();
            if (kind is not ("read" or "write") ||
                operation.GetProperty("outputVersion").ValueKind !=
                    (kind == "read" ? JsonValueKind.Null : JsonValueKind.Number) ||
                operation.GetProperty("targetId").GetString() is not { } target ||
                operation.GetProperty("blockId").GetString() is not { } block ||
                !banks.TryGetValue(target, out int bank) || !phases.TryGetValue(block, out int phase))
                throw new InvalidDataException("Shared writeback access has no retained bank or phase.");
            images.Add((bank, phase));
        }
        return images.ToImmutable();
    }

    internal static RamBirPins? InspectRamBir(ReadOnlyMemory<byte> bytes, bool discovery = false,
        string? expectedSemanticSnapshotSha256 = null)
    {
        if (bytes.Length is < 1 or > 64 * 1024 * 1024)
            throw new InvalidDataException("RAM checkpoint exceeds the manifest bound.");
        using var document = JsonDocument.Parse(bytes, PartialStageJson);
        var entry = document.RootElement;
        if (entry.ValueKind != JsonValueKind.Object || entry.EnumerateObject().Count() != 4 ||
            entry.GetProperty("Schema").GetString() != "circuitweave.compiler-stage-manifest/v1")
            throw new InvalidDataException("Unsupported RAM checkpoint manifest.");
        var graph = entry.GetProperty("Graph");
        var keys = graph.GetProperty("Keys");
        if (graph.EnumerateObject().Count() != 1 || keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() < 1)
            throw new InvalidDataException("Invalid RAM checkpoint graph.");
        if (discovery && (keys.GetArrayLength() != 2 || keys[1].GetProperty("Step").GetInt32() != 1))
            return null;
        var stages = ReadMemoryBirStageKeys(keys, "Step", "Digest", "Dependencies");
        if (keys.EnumerateArray().Any(k => k.EnumerateObject().Count() != 3) ||
            stages.Any(k => !k.Sha256.All(char.IsAsciiHexDigitLower)) || stages[0].Sha256 == stages[1].Sha256)
            throw new InvalidDataException("Invalid RAM checkpoint stage identity.");
        const int maxPayload = 8 * 1024 * 1024;
        var encoded = entry.GetProperty("Payload");
        if (encoded.ValueKind != JsonValueKind.String || encoded.GetString()!.Length > (maxPayload + 2) / 3 * 4)
            throw new InvalidDataException("RAM BIR payload exceeds the Core bound.");
        byte[] payload = ReadPinnedPayload(encoded, entry.GetProperty("PayloadSha256").GetString() ?? "");
        if (payload.Length > maxPayload) throw new InvalidDataException("Oversized RAM BIR payload.");
        using var materialization = JsonDocument.Parse(payload, PartialStageJson);
        JsonElement row = materialization.RootElement;
        string? semanticSnapshot = null;
        bool hasBoundSnapshot = false;
        if (row.ValueKind == JsonValueKind.Object && row.TryGetProperty("Schema", out var envelopeSchema) &&
            envelopeSchema.ValueKind == JsonValueKind.String &&
            envelopeSchema.GetString() == "circuitweave.memory-bir-snapshot/v1")
        {
            if (row.EnumerateObject().Count() != 3 ||
                !row.TryGetProperty("SemanticSnapshotSha256", out var pin) || pin.ValueKind != JsonValueKind.String ||
                !row.TryGetProperty("Input", out var input) || input.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid snapshot-bound RAM BIR envelope.");
            semanticSnapshot = pin.GetString();
            if (semanticSnapshot is not { Length: 64 } || !semanticSnapshot.All(char.IsAsciiHexDigitLower) ||
                expectedSemanticSnapshotSha256 is not null &&
                !string.Equals(semanticSnapshot, expectedSemanticSnapshotSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("RAM BIR semantic snapshot differs from its independent pin.");
            row = input;
            hasBoundSnapshot = expectedSemanticSnapshotSha256 is not null;
        }
        if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("Schema", out var schema) ||
            schema.ValueKind != JsonValueKind.String ||
            schema.GetString() is not ("circuitweave.memory-materialization-input/v1" or
                "circuitweave.memory-materialization-input/v2" or "circuitweave.memory-semantic-input/v1"))
        {
            if (discovery) return null;
            throw new InvalidDataException("Unsupported RAM BIR payload schema.");
        }
        if (semanticSnapshot is not null && schema.GetString() != "circuitweave.memory-materialization-input/v2")
            throw new InvalidDataException("Unsupported snapshot-bound RAM BIR input schema.");
        if (row.EnumerateObject().Count() != 6 || !row.GetProperty("Boundary").TryGetBytesFromBase64(out var boundary) ||
            boundary.Length == 0 || row.GetProperty("Origin").ValueKind != JsonValueKind.Object ||
            row.GetProperty("OrderedInputPorts").GetArrayLength() > 128 ||
            !row.TryGetProperty("MaximumEnabledEdges", out var bound) ||
            bound.ValueKind != JsonValueKind.Null && bound.GetInt32() is < 1 or > 65536 ||
            !row.TryGetProperty("CanonicalHwirDigest", out var canonical) ||
            (schema.GetString() == "circuitweave.memory-materialization-input/v1"
                ? canonical.GetString() is not { Length: 64 } digest || !digest.All(char.IsAsciiHexDigitLower)
                : canonical.ValueKind != JsonValueKind.Null) ||
            schema.GetString() == "circuitweave.memory-semantic-input/v1" && bound.ValueKind == JsonValueKind.Null)
            throw new InvalidDataException("Incomplete RAM BIR evidence.");
        return new(stages, Convert.ToHexStringLower(SHA256.HashData(boundary)), semanticSnapshot, hasBoundSnapshot);
    }
}
