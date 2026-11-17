using System.Text.Json;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;

namespace CircuitWeave.Studio.Integration;

/// <summary>
/// Adapts a versioned CircuitWeave HWIR JSON artifact to a read-only graph.
/// Structural inspection != successful hardware admission and never implies verified RTL.
/// </summary>
public sealed class HwirGraphImport : IStudioGraphReader
{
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
            JsonElement root = document.RootElement;
            RejectDuplicateProperties(root, cancellationToken);
            if (Text(root, "schemaVersion") != "hwir/v0.1" ||
                !root.TryGetProperty("modules", out JsonElement modules) ||
                modules.ValueKind != JsonValueKind.Array)
                return new(null, "Expected CircuitWeave HWIR schema hwir/v0.1.");
            var top = Text(root, "topModule");
            if (string.IsNullOrWhiteSpace(top))
                return new(null, "Missing HWIR top module.");

            List<StudioGraphNode> nodes = new List<StudioGraphNode>();
            List<StudioGraphEdge> edges = new List<StudioGraphEdge>();
            HashSet<string> knownModules = new HashSet<string>(StringComparer.Ordinal);
            Dictionary<string, JsonElement> moduleElements = new(StringComparer.Ordinal);
            foreach (JsonElement module in modules.EnumerateArray())
            {
                var id = Text(module, "id");
                if (string.IsNullOrWhiteSpace(id) ||
                    !knownModules.Add(id))
                    return new(null, "Duplicate or missing HWIR module ID.");
                moduleElements.Add(id, module);
                nodes.Add(new("module:" + id, Text(module, "name") ?? id, StudioGraphNodeKind.Module));
            }
            foreach (JsonElement module in modules.EnumerateArray())
            {
                var moduleId = Text(module, "id")!;
                if (module.TryGetProperty("ports", out JsonElement ports) &&
                    ports.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement port in ports.EnumerateArray())
                    {
                        var name = Text(port, "name");
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        var nodeId = $"port:{moduleId}:{name}";
                        var direction = Text(port, "direction");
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
                        var id = Text(op, "id");
                        if (string.IsNullOrWhiteSpace(id)) continue;
                        var nodeId = $"hwir:{moduleId}:{id}";
                        var opcode = Text(op, "opcode");
                        var outputPort = Text(op, "outputPort");
                        var isWire = op.TryGetProperty("wireType", out var wireType) && wireType.ValueKind == JsonValueKind.Object;
                        var isMux = op.TryGetProperty("condition", out _) && op.TryGetProperty("whenTrue", out _) && op.TryGetProperty("whenFalse", out _);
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
                        var id = Text(op, "id");
                        if (!string.IsNullOrWhiteSpace(id)) declaredOps.Add(id);
                    }
                    Dictionary<string, string> declaredPorts = new Dictionary<string, string>(StringComparer.Ordinal);
                    if (module.TryGetProperty("ports", out JsonElement declared) &&
                        declared.ValueKind == JsonValueKind.Array)
                        foreach (JsonElement port in declared.EnumerateArray())
                        {
                            var portName = Text(port, "name");
                            if (!string.IsNullOrWhiteSpace(portName))
                                declaredPorts.TryAdd(portName, Text(port, "direction") ?? "");
                        }

                    string? OperandNode(string name)
                    {
                        bool isOp = declaredOps.Contains(name);
                        bool isPort = declaredPorts.ContainsKey(name);
                        // Repeated/ambiguous/absent references are not guessed.
                        if (isOp == isPort) return null;
                        return isOp ? $"hwir:{moduleId}:{name}" : $"port:{moduleId}:{name}";
                    }

                    foreach (JsonElement op in wires.EnumerateArray())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var id = Text(op, "id");
                        if (string.IsNullOrWhiteSpace(id)) continue;
                        var destination = $"hwir:{moduleId}:{id}";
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
                                var inputNode = text is null ? null : OperandNode(text);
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
                            var output = driven.ValueKind == JsonValueKind.String
                                ? driven.GetString() : null;
                            var value = Text(op, "value");
                            string? valueNode = value is null ? null : OperandNode(value);
                            if (output is null || !declaredPorts.TryGetValue(output,
                                    out var direction) || !string.Equals(direction, "output", StringComparison.OrdinalIgnoreCase) ||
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
                            foreach (var (name, label) in new[] { ("condition", "condition"), ("whenTrue", "true"), ("whenFalse", "false") })
                            {
                                var reference = Text(op, name);
                                var inputNode = reference is null ? null : OperandNode(reference);
                                if (inputNode is null) return new(null, "Unresolved HWIR mux input.");
                                edges.Add(new($"wire:{moduleId}:{id}:mux:{label}", inputNode, destination, StudioGraphEdgeKind.Data, label));
                            }
                        }
                    }
                }
                if (module.TryGetProperty("instances", out JsonElement instances) &&
                    instances.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement instance in instances.EnumerateArray())
                    {
                        var id = Text(instance, "id");
                        var target = Text(instance, "moduleReference");
                        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target)) continue;
                        var instanceId = $"instance:{moduleId}:{id}";
                        nodes.Add(new(instanceId, id, StudioGraphNodeKind.Instance, moduleId, Properties:
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["targetModule"] = target,
                                ["targetStatus"] = knownModules.Contains(target) ? "present" : "unresolved" }));
                        edges.Add(new("owns:" + instanceId, "module:" + moduleId,
                            instanceId, StudioGraphEdgeKind.Instantiates));
                        if (knownModules.Contains(target))
                        {
                            edges.Add(new("target:" + instanceId, instanceId, "module:" + target,
                                StudioGraphEdgeKind.Instantiates));
                            if (instance.TryGetProperty("portConnections", out var connections))
                            {
                                if (connections.ValueKind != JsonValueKind.Object ||
                                    !moduleElements[target].TryGetProperty("ports", out var childPorts) || childPorts.ValueKind != JsonValueKind.Array)
                                    return new(null, "Instance pin mapping or target ports are invalid.");
                                var localSignals = new Dictionary<string, string?>(StringComparer.Ordinal);
                                void AddLocal(string? name, string prefix)
                                {
                                    if (string.IsNullOrWhiteSpace(name)) return;
                                    if (!localSignals.TryAdd(name, $"{prefix}:{moduleId}:{name}")) localSignals[name] = null;
                                }
                                if (module.TryGetProperty("ports", out var parentPorts) && parentPorts.ValueKind == JsonValueKind.Array)
                                    foreach (var parentPort in parentPorts.EnumerateArray()) AddLocal(Text(parentPort, "name"), "port");
                                if (module.TryGetProperty("nodes", out var parentNodes) && parentNodes.ValueKind == JsonValueKind.Array)
                                    foreach (var parentNode in parentNodes.EnumerateArray()) AddLocal(Text(parentNode, "id"), "hwir");
                                var childDirections = new Dictionary<string, string>(StringComparer.Ordinal);
                                foreach (var childPort in childPorts.EnumerateArray())
                                {
                                    var name = Text(childPort, "name");
                                    if (name is null || !childDirections.TryAdd(name, Text(childPort, "direction") ?? ""))
                                        return new(null, "Invalid or duplicate child port.");
                                }
                                var seenPins = new HashSet<string>(StringComparer.Ordinal);
                                foreach (var pin in connections.EnumerateObject())
                                {
                                    if (!seenPins.Add(pin.Name) || !childDirections.TryGetValue(pin.Name, out var direction) ||
                                        pin.Value.ValueKind != JsonValueKind.String || pin.Value.GetString() is not { } local ||
                                        !localSignals.TryGetValue(local, out var signal) || signal is null)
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
                "CircuitWeave HWIR (structural inspection)", nodes, edges,
                null, StudioDocumentTrust.StructuralOnly,
                "Unverified candidate. Visualization does not perform HWIR admission or proof.");
            IReadOnlyList<string> issues = StudioSnapshotValidator.Validate(snapshot);
            return issues.Count == 0 ? new(snapshot, null) : new(null, string.Join("; ", issues));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or
            UnauthorizedAccessException or InvalidOperationException)
        {
            return new(null, ex.Message);
        }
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
