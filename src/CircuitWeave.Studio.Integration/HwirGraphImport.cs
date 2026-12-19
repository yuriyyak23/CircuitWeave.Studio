using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;
using CircuitWeave.Studio.Model.SecureArtifacts;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Adapts a versioned CircuitWeave HWIR JSON artifact to a read-only graph.
/// Structural inspection != successful hardware admission and never implies verified RTL.
/// </summary>
public sealed class HwirGraphImport : IStudioGraphReader
{
    internal static string OperationId(string moduleId, string localId) => $"hwir:{moduleId}:{localId}";
    public async Task<StudioLoadResult<StudioGraphSnapshot>> ReadAsync(
        string graphPath, CancellationToken cancellationToken = default)
    {
        try
        {
            FileInfo info = new FileInfo(graphPath);
            if (!info.Exists || info.Length > 32 * 1024 * 1024)
                return new(null, "HWIR absent or exceeds the 32 MiB inspection limit.");
            await using FileStream stream = info.OpenRead();
            using JsonDocument document = await JsonDocument.ParseAsync(stream,
                new JsonDocumentOptions { MaxDepth = 64 }, cancellationToken);
            return ReadDocument(document, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            return new(null, ex.Message);
        }
    }

    /// <summary>Structural graph from the same bounded, handle-verified artifact
    /// bytes. Never opens a path. Byte integrity does not imply semantic admission.</summary>
    public StudioLoadResult<StudioGraphSnapshot> ReadVerifiedSnapshot(
        StudioVerifiedArtifact artifact, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artifact);
        cancellationToken.ThrowIfCancellationRequested();
        if (artifact.ByteLength is < 1 or > StudioSecureArtifactReader.HardMaximumBytes)
            return new(null, "HWIR absent or exceeds the 32 MiB inspection limit.");
        try
        {
            // Content returns a defensive copy, private to this parser.
            using JsonDocument document = JsonDocument.Parse(artifact.Content,
                new JsonDocumentOptions { MaxDepth = 64 });
            return ReadDocument(document, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            return new(null, ex.Message);
        }
    }

    // One structural adapter for the path-based legacy reader and verified snapshots.
    private static StudioLoadResult<StudioGraphSnapshot> ReadDocument(
        JsonDocument document, CancellationToken cancellationToken)
    {
        JsonElement root = document.RootElement;
        RejectDuplicateProperties(root, cancellationToken);
        if (Text(root, "schemaVersion") != "hwir/v0.1" ||
            !root.TryGetProperty("modules", out JsonElement modules) ||
            modules.ValueKind != JsonValueKind.Array)
            return new(null, "Expected CircuitWeave HWIR schema hwir/v0.1.");
        string? top = Text(root, "topModule");
        if (string.IsNullOrWhiteSpace(top))
            return new(null, "Missing HWIR top module.");

        List<StudioGraphNode> nodes = new List<StudioGraphNode>();
        List<StudioGraphEdge> edges = new List<StudioGraphEdge>();
        HashSet<string> knownModules = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, Dictionary<string, string>> directionsByModule = new(StringComparer.Ordinal);
        Dictionary<string, JsonElement> moduleElements = new(StringComparer.Ordinal);
        foreach (JsonElement module in modules.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? id = Text(module, "id");
            if (string.IsNullOrWhiteSpace(id) ||
                !knownModules.Add(id))
                return new(null, "Duplicate or missing HWIR module ID.");
            moduleElements.Add(id, module);
            nodes.Add(new("module:" + id, Text(module, "name") ?? id, StudioGraphNodeKind.Module));
        }
        foreach (JsonElement module in modules.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string moduleId = Text(module, "id")!;
            if (module.TryGetProperty("ports", out JsonElement ports) &&
                ports.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement port in ports.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? name = Text(port, "name");
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    string nodeId = $"port:{moduleId}:{name}";
                    string? direction = Text(port, "direction");
                    nodes.Add(new(nodeId, name, string.Equals(direction, "output", StringComparison.OrdinalIgnoreCase)
                        ? StudioGraphNodeKind.OutputPort : StudioGraphNodeKind.InputPort,
                        moduleId));
                    edges.Add(new("owns:" + nodeId, "module:" + moduleId,
                        nodeId, StudioGraphEdgeKind.Data, "port"));
                }
            }
            if (module.TryGetProperty("nodes", out JsonElement ops) && ops.ValueKind == JsonValueKind.Array)
                foreach (JsonElement op in ops.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? id = Text(op, "id");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    string nodeId = OperationId(moduleId, id);
                    string? opcode = Text(op, "opcode");
                    string? outputPort = Text(op, "outputPort");
                    bool isWire = op.TryGetProperty("wireType", out JsonElement wireType) && wireType.ValueKind == JsonValueKind.Object;
                    bool isMux = op.TryGetProperty("condition", out _) && op.TryGetProperty("whenTrue", out _) && op.TryGetProperty("whenFalse", out _);
                    nodes.Add(new(nodeId, opcode ?? (outputPort is not null ? "drive " + outputPort : isWire ? "wire" : isMux ? "mux" : id),
                        opcode is not null || outputPort is not null || isWire || isMux
                            ? StudioGraphNodeKind.Operation : StudioGraphNodeKind.Unknown,
                        moduleId));
                    edges.Add(new("owns:" + nodeId, "module:" + moduleId, nodeId,
                        StudioGraphEdgeKind.Data, "HWIR node"));
                }
            // Exact producer-supplied operand and output-drive edges. The old adapter
            // drew only "module owns node" edges, making a real compiled AddWord
            // look disconnected. No AST reconstruction, alias inference or HDL parsing.
            if (module.TryGetProperty("nodes", out JsonElement wires) &&
                wires.ValueKind == JsonValueKind.Array)
            {
                HashSet<string> declaredOps = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonElement op in wires.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? id = Text(op, "id");
                    if (!string.IsNullOrWhiteSpace(id)) declaredOps.Add(id);
                }
                Dictionary<string, string> declaredPorts = new Dictionary<string, string>(StringComparer.Ordinal);
                if (module.TryGetProperty("ports", out JsonElement declared) &&
                    declared.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement port in declared.EnumerateArray())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string? portName = Text(port, "name");
                        if (!string.IsNullOrWhiteSpace(portName))
                            declaredPorts.TryAdd(portName, Text(port, "direction") ?? "");
                    }

                string? OperandNode(string name)
                {
                    bool isOp = declaredOps.Contains(name);
                    bool isPort = declaredPorts.ContainsKey(name);
                    // Repeated/ambiguous/absent references are not guessed.
                    if (isOp == isPort) return null;
                    return isOp ? OperationId(moduleId, name) : $"port:{moduleId}:{name}";
                }

                foreach (JsonElement op in wires.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? id = Text(op, "id");
                    if (string.IsNullOrWhiteSpace(id)) continue;
                    string destination = OperationId(moduleId, id);
                    if (op.TryGetProperty("operands", out JsonElement operands))
                    {
                        if (operands.ValueKind != JsonValueKind.Array ||
                            operands.GetArrayLength() > 1024)
                            return new(null, "HWIR operand list must be a bounded array.");
                        int index = 0;
                        foreach (JsonElement operand in operands.EnumerateArray())
                        {
                            string? text = operand.ValueKind == JsonValueKind.String
                                ? operand.GetString() : null;
                            string? inputNode = text is null ? null : OperandNode(text);
                            if (inputNode is null)
                            {
                                // Legacy structural fixtures can omit the entire
                                // port inventory. Keep those importable, but never
                                // invent an edge from an unresolved name.
                                if (declaredPorts.Count != 0)
                                    return new(null, "Unresolved or ambiguous HWIR operand.");
                            }
                            else edges.Add(new($"wire:{moduleId}:{id}:arg:{index}", inputNode,
                                destination, StudioGraphEdgeKind.Data, $"operand {index}"));
                            index++;
                        }
                    }
                    if (op.TryGetProperty("outputPort", out JsonElement driven))
                    {
                        string? output = driven.ValueKind == JsonValueKind.String
                            ? driven.GetString() : null;
                        string? value = Text(op, "value");
                        string? valueNode = value is null ? null : OperandNode(value);
                        if (output is null || !declaredPorts.TryGetValue(output,
                                out string? direction) || !string.Equals(direction, "output", StringComparison.OrdinalIgnoreCase) ||
                            valueNode is null)
                            return new(null, "Unresolved HWIR output drive; no guessed connection.");
                        edges.Add(new($"wire:{moduleId}:{id}:source", valueNode,
                            destination, StudioGraphEdgeKind.Data, "drive source"));
                        edges.Add(new($"wire:{moduleId}:{id}:output",
                            destination, $"port:{moduleId}:{output}",
                            StudioGraphEdgeKind.Drives, "output " + output));
                    }
                    if (op.TryGetProperty("condition", out _))
                    {
                        foreach ((string? name, string? label) in new[] { ("condition", "condition"), ("whenTrue", "true"), ("whenFalse", "false") })
                        {
                            string? reference = Text(op, name);
                            string? inputNode = reference is null ? null : OperandNode(reference);
                            if (inputNode is null) return new(null, "Unresolved HWIR mux input.");
                            edges.Add(new($"wire:{moduleId}:{id}:mux:{label}", inputNode, destination, StudioGraphEdgeKind.Data, label));
                        }
                    }
                }
            }
            Dictionary<string, string?>? localSignals = null;
            if (module.TryGetProperty("instances", out JsonElement instances) &&
                instances.ValueKind == JsonValueKind.Array)
                foreach (JsonElement instance in instances.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? id = Text(instance, "id");
                    string? target = Text(instance, "moduleReference");
                    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target)) continue;
                    string instanceId = $"instance:{moduleId}:{id}";
                    nodes.Add(new(instanceId, id, StudioGraphNodeKind.Instance, moduleId, Properties:
                        new Dictionary<string, string>(StringComparer.Ordinal) { ["targetModule"] = target,
                            ["targetStatus"] = knownModules.Contains(target) ? "present" : "unresolved" }.AsReadOnly()));
                    edges.Add(new("owns:" + instanceId, "module:" + moduleId,
                        instanceId, StudioGraphEdgeKind.Instantiates));
                    if (knownModules.Contains(target))
                    {
                        edges.Add(new("target:" + instanceId, instanceId, "module:" + target,
                            StudioGraphEdgeKind.Instantiates));
                        if (instance.TryGetProperty("portConnections", out JsonElement connections))
                        {
                            if (connections.ValueKind != JsonValueKind.Object ||
                                !moduleElements[target].TryGetProperty("ports", out JsonElement childPorts) || childPorts.ValueKind != JsonValueKind.Array)
                                return new(null, "Instance pin mapping or target ports are invalid.");
                            // A parent signal table and each target interface are invariant across instances.
                            if (localSignals is null)
                            {
                                localSignals = new(StringComparer.Ordinal);
                                void AddLocal(string? name, string prefix)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    if (string.IsNullOrWhiteSpace(name)) return;
                                    if (!localSignals.TryAdd(name, $"{prefix}:{moduleId}:{name}")) localSignals[name] = null;
                                }
                                if (module.TryGetProperty("ports", out JsonElement parentPorts) && parentPorts.ValueKind == JsonValueKind.Array)
                                    foreach (JsonElement parentPort in parentPorts.EnumerateArray()) AddLocal(Text(parentPort, "name"), "port");
                                if (module.TryGetProperty("nodes", out JsonElement parentNodes) && parentNodes.ValueKind == JsonValueKind.Array)
                                    foreach (JsonElement parentNode in parentNodes.EnumerateArray()) AddLocal(Text(parentNode, "id"), "hwir");
                            }
                            if (!directionsByModule.TryGetValue(target, out var childDirections))
                            {
                                childDirections = new(StringComparer.Ordinal);
                                foreach (JsonElement childPort in childPorts.EnumerateArray())
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    string? name = Text(childPort, "name");
                                    if (name is null || !childDirections.TryAdd(name, Text(childPort, "direction") ?? ""))
                                        return new(null, "Invalid or duplicate child port.");
                                }
                                directionsByModule.Add(target, childDirections);
                            }
                            HashSet<string> seenPins = new HashSet<string>(StringComparer.Ordinal);
                            foreach (JsonProperty pin in connections.EnumerateObject())
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (!seenPins.Add(pin.Name) || !childDirections.TryGetValue(pin.Name, out string? direction) ||
                                    pin.Value.ValueKind != JsonValueKind.String || pin.Value.GetString() is not { } local ||
                                    !localSignals.TryGetValue(local, out string? signal) || signal is null)
                                    return new(null, "Unresolved or duplicate instance pin mapping.");
                                if (string.Equals(direction, "input", StringComparison.OrdinalIgnoreCase))
                                    edges.Add(new($"pin:{moduleId}:{id}:{pin.Name}", signal, instanceId, StudioGraphEdgeKind.Data, pin.Name));
                                else if (string.Equals(direction, "output", StringComparison.OrdinalIgnoreCase))
                                    edges.Add(new($"pin:{moduleId}:{id}:{pin.Name}", instanceId, signal, StudioGraphEdgeKind.Drives, pin.Name));
                                else return new(null, "Unsupported instance port direction.");
                            }
                        }
                    }
                }
        }
        StudioGraphSnapshot snapshot = new StudioGraphSnapshot(
            StudioContractVersions.Graph, "hwir:" + top, "module:" + top,
            "CircuitWeave HWIR (structural inspection)", nodes.AsReadOnly(), edges.AsReadOnly(),
            null, StudioDocumentTrust.StructuralOnly,
            "Unverified candidate. Visualization does not perform HWIR admission or proof.");
        IReadOnlyList<string> issues = StudioSnapshotValidator.Validate(snapshot);
        return issues.Count == 0 ? new(snapshot, null) : new(null, string.Join("; ", issues));
    }

    private static string? Text(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(key, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static void RejectDuplicateProperties(JsonElement element, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!names.Add(property.Name))
                    throw new InvalidDataException("Duplicate HWIR JSON property.");
                RejectDuplicateProperties(property.Value, cancellationToken);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray())
                RejectDuplicateProperties(item, cancellationToken);
    }
}
