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
        Dictionary<string, Dictionary<string, JsonElement>> portsByModule = new(StringComparer.Ordinal);
        Dictionary<string, JsonElement> moduleElements = new(StringComparer.Ordinal);
        Dictionary<string, List<string>> containment = new(StringComparer.Ordinal);
        Dictionary<string, int> incoming = new(StringComparer.Ordinal);
        foreach (JsonElement module in modules.EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? id = Text(module, "id");
            if (string.IsNullOrWhiteSpace(id) ||
                !knownModules.Add(id))
                return new(null, "Duplicate or missing HWIR module ID.");
            moduleElements.Add(id, module);
            containment.Add(id, new());
            incoming.Add(id, 0);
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
                    bool channel = IsChannel(op);
                    bool register = Text(op, "kind") == "register";
                    string? width = null;
                    Dictionary<string, string>? channelProperties = null;
                    Dictionary<string, string>? registerProperties = null;
                    SignalType? registerType = null;
                    if (channel)
                    {
                        if (!op.TryGetProperty("payloadType", out JsonElement payload) ||
                            payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("width", out JsonElement w) ||
                            w.ValueKind != JsonValueKind.Number || !w.TryGetInt32(out int bits) || bits is < 1 or > 1_000_000 ||
                            string.IsNullOrWhiteSpace(Text(op, "clockDomain")) ||
                            string.IsNullOrWhiteSpace(Text(op, "valid")) || string.IsNullOrWhiteSpace(Text(op, "ready")))
                            return new(null, "Invalid HWIR channel payload, clock domain or controls.");
                        width = bits.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        channelProperties = new(StringComparer.Ordinal) { ["clockDomain"] = Text(op, "clockDomain")! };
                    }
                    if (register)
                    {
                        if (!op.TryGetProperty("type", out JsonElement declaredType) ||
                            declaredType.ValueKind != JsonValueKind.Object ||
                            !declaredType.TryGetProperty("width", out _))
                            return new(null, "Invalid HWIR register type shape.");
                        registerType = ReadSignalType(op, false);
                        if (registerType is null ||
                            !TryRegisterReference(op, "clock", out _) ||
                            !TryRegisterReference(op, "nextValue", out _) ||
                            !TryOptionalRegisterReference(op, "enable", out string? enable) ||
                            !TryOptionalRegisterPolicy(op, out string? enablePolicy))
                            return new(null, "Invalid HWIR register type or control shape.");
                        string? resetSignal = null;
                        string? resetKind = null;
                        string? resetPolarity = null;
                        string? resetValue = null;
                        if (op.TryGetProperty("reset", out JsonElement reset) && reset.ValueKind != JsonValueKind.Null)
                        {
                            if (reset.ValueKind != JsonValueKind.Object ||
                                !TryRegisterReference(reset, "signal", out string parsedResetSignal) ||
                                Text(reset, "kind") is not ("Synchronous" or "Asynchronous") ||
                                Text(reset, "polarity") is not ("ActiveHigh" or "ActiveLow") ||
                                Text(reset, "value") is not { } parsedResetValue ||
                                !IsBitPattern(parsedResetValue, registerType.Value.Width, registerType.Value.FourState))
                                return new(null, "Invalid HWIR register reset shape or value.");
                            resetSignal = parsedResetSignal;
                            resetKind = Text(reset, "kind");
                            resetPolarity = Text(reset, "polarity");
                            resetValue = parsedResetValue;
                        }
                        string? initialValue = null;
                        if (op.TryGetProperty("initialValue", out JsonElement initial))
                        {
                            if (initial.ValueKind != JsonValueKind.Null &&
                                (initial.ValueKind != JsonValueKind.String || initial.GetString() is not { } parsedInitial ||
                                 !IsBitPattern(parsedInitial, registerType.Value.Width, registerType.Value.FourState)))
                                return new(null, "Invalid HWIR register initial value.");
                            if (initial.ValueKind == JsonValueKind.String) initialValue = initial.GetString();
                        }
                        width = registerType.Value.Width.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        registerProperties = new(StringComparer.Ordinal)
                        {
                            ["signedness"] = registerType.Value.Signedness switch { 0 => "Unsigned", 1 => "Signed", _ => "Mixed" },
                            ["fourState"] = registerType.Value.FourState ? "true" : "false",
                            ["clock"] = Text(op, "clock")!,
                            ["nextValue"] = Text(op, "nextValue")!
                        };
                        if (enable is not null) registerProperties["enable"] = enable;
                        if (enablePolicy is not null) registerProperties["enablePolicy"] = enablePolicy;
                        if (resetSignal is not null)
                        {
                            registerProperties["resetSignal"] = resetSignal;
                            registerProperties["resetKind"] = resetKind!;
                            registerProperties["resetPolarity"] = resetPolarity!;
                            registerProperties["resetValue"] = resetValue!;
                        }
                        if (initialValue is not null) registerProperties["initialValue"] = initialValue;
                    }
                    bool isWire = op.TryGetProperty("wireType", out JsonElement wireType) && wireType.ValueKind == JsonValueKind.Object;
                    bool isMux = op.TryGetProperty("condition", out _) && op.TryGetProperty("whenTrue", out _) && op.TryGetProperty("whenFalse", out _);
                    nodes.Add(new(nodeId, opcode ?? (outputPort is not null ? "drive " + outputPort : isWire ? "wire" : isMux ? "mux" : id),
                        register ? StudioGraphNodeKind.Register : channel ? StudioGraphNodeKind.Channel : opcode is not null || outputPort is not null || isWire || isMux
                            ? StudioGraphNodeKind.Operation : StudioGraphNodeKind.Unknown,
                        moduleId, width, Properties: registerProperties ?? channelProperties));
                    edges.Add(new("owns:" + nodeId, "module:" + moduleId, nodeId,
                        StudioGraphEdgeKind.Data, "HWIR node"));
                }
            // Exact producer-supplied operand and output-drive edges. The old adapter
            // drew only "module owns node" edges, making a real compiled AddWord
            // look disconnected. No AST reconstruction, alias inference or HDL parsing.
            if (module.TryGetProperty("nodes", out JsonElement wires) &&
                wires.ValueKind == JsonValueKind.Array)
            {
                Dictionary<string, JsonElement> declaredOps = new(StringComparer.Ordinal);
                foreach (JsonElement op in wires.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? id = Text(op, "id");
                    if (!string.IsNullOrWhiteSpace(id))
                        declaredOps.TryAdd(id, op);
                }
                Dictionary<string, JsonElement> declaredPorts = new(StringComparer.Ordinal);
                if (module.TryGetProperty("ports", out JsonElement declared) &&
                    declared.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement port in declared.EnumerateArray())
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        string? portName = Text(port, "name");
                        if (!string.IsNullOrWhiteSpace(portName))
                            declaredPorts.TryAdd(portName, port);
                    }

                string? OperandNode(string name)
                {
                    bool isOp = declaredOps.ContainsKey(name);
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
                    if (Text(op, "kind") == "register")
                    {
                        string? nextValue = Text(op, "nextValue");
                        string? clock = Text(op, "clock");
                        string? enable = null;
                        TryOptionalRegisterReference(op, "enable", out enable);
                        string? resetSignal = null;
                        if (op.TryGetProperty("reset", out JsonElement reset) && reset.ValueKind == JsonValueKind.Object)
                            resetSignal = Text(reset, "signal");
                        string? nextNode = nextValue is null ? null : OperandNode(nextValue);
                        string? clockNode = clock is null ? null : OperandNode(clock);
                        string? enableNode = enable is null ? null : OperandNode(enable);
                        string? resetNode = resetSignal is null ? null : OperandNode(resetSignal);
                        if (nextNode is null || clockNode is null || clockNode == destination ||
                            (enable is not null && (enableNode is null || enableNode == destination)) ||
                            (resetSignal is not null && (resetNode is null || resetNode == destination)))
                            return new(null, "Unresolved or ambiguous HWIR register control reference.");
                        SignalType expectedControl = new(1, 0, false);
                        SignalType? SignalTypeFor(string name) => declaredPorts.TryGetValue(name, out JsonElement port)
                            ? ReadSignalType(port, true) : ReadSignalType(declaredOps[name], false);
                        SignalType? nextType = SignalTypeFor(nextValue!);
                        if ((nextType.HasValue && nextType.Value != ReadSignalType(op, false)) ||
                            (enable is not null && SignalTypeFor(enable) is { } enableType && enableType != expectedControl) ||
                            (resetSignal is not null && SignalTypeFor(resetSignal) is { } resetType && resetType != expectedControl) ||
                            (SignalTypeFor(clock!) is { } clockType && clockType != expectedControl))
                            return new(null, "HWIR register signal type does not match its declared state or control.");
                        edges.Add(new($"ref:{moduleId}:{id}:nextValue", nextNode, destination, StudioGraphEdgeKind.Data, "next value"));
                        edges.Add(new($"ref:{moduleId}:{id}:clock", clockNode, destination, StudioGraphEdgeKind.Clock, "clock"));
                        if (enableNode is not null)
                            edges.Add(new($"ref:{moduleId}:{id}:enable", enableNode, destination, StudioGraphEdgeKind.Protocol, "enable"));
                        if (resetNode is not null)
                            edges.Add(new($"ref:{moduleId}:{id}:reset", resetNode, destination, StudioGraphEdgeKind.Reset, "reset"));
                    }
                    if (IsChannel(op))
                    {
                        string valid = Text(op, "valid")!;
                        string ready = Text(op, "ready")!;
                        string? validNode = OperandNode(valid);
                        string? readyNode = OperandNode(ready);
                        if (valid == ready || valid == id || ready == id || validNode is null || readyNode is null)
                            return new(null, "Unresolved or ambiguous HWIR channel controls.");
                        SignalType? ControlType(string name) => declaredPorts.TryGetValue(name, out JsonElement port)
                            ? ReadSignalType(port, true) : ReadSignalType(declaredOps[name], false);
                        SignalType controlType = new(1, 0, false);
                        if ((ControlType(valid) is { } validType && validType != controlType) ||
                            (ControlType(ready) is { } readyType && readyType != controlType))
                            return new(null, "HWIR channel controls must be unsigned one-bit two-state signals.");
                        if (declaredPorts.TryGetValue(valid, out JsonElement validPort) &&
                            declaredPorts.TryGetValue(ready, out JsonElement readyPort) &&
                            Text(validPort, "direction") is { Length: > 0 } validDirection &&
                            Text(readyPort, "direction") is { Length: > 0 } readyDirection &&
                            !((IsInput(validDirection) && string.Equals(readyDirection, "output", StringComparison.OrdinalIgnoreCase)) ||
                              (IsInput(readyDirection) && string.Equals(validDirection, "output", StringComparison.OrdinalIgnoreCase))))
                            return new(null, "HWIR channel control ports must have opposite input/output directions.");
                        edges.Add(new($"ref:{moduleId}:{id}:valid", validNode, destination, StudioGraphEdgeKind.Protocol, "valid"));
                        edges.Add(new($"ref:{moduleId}:{id}:ready", readyNode, destination, StudioGraphEdgeKind.Protocol, "ready"));
                    }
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
                        if (output is null || !declaredPorts.TryGetValue(output, out JsonElement outputPort) ||
                            !string.Equals(Text(outputPort, "direction"), "output", StringComparison.OrdinalIgnoreCase) ||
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
            Dictionary<string, (string Id, JsonElement Source, bool IsPort)?>? localSignals = null;
            Dictionary<string, (string Id, JsonElement Source, bool IsPort)?> ReadLocalSignals()
            {
                Dictionary<string, (string Id, JsonElement Source, bool IsPort)?> result = new(StringComparer.Ordinal);
                void AddLocal(string? name, string prefix, JsonElement source, bool isPort)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(name)) return;
                    if (!result.TryAdd(name, ($"{prefix}:{moduleId}:{name}", source, isPort))) result[name] = null;
                }
                if (module.TryGetProperty("ports", out JsonElement parentPorts) && parentPorts.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement parentPort in parentPorts.EnumerateArray()) AddLocal(Text(parentPort, "name"), "port", parentPort, true);
                if (module.TryGetProperty("nodes", out JsonElement parentNodes) && parentNodes.ValueKind == JsonValueKind.Array)
                    foreach (JsonElement parentNode in parentNodes.EnumerateArray()) AddLocal(Text(parentNode, "id"), "hwir", parentNode, false);
                return result;
            }
            if (module.TryGetProperty("instances", out JsonElement instances) &&
                instances.ValueKind == JsonValueKind.Array)
                foreach (JsonElement instance in instances.EnumerateArray())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? id = Text(instance, "id");
                    string? target = Text(instance, "moduleReference");
                    if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(target)) continue;
                    string? ipBinding = Text(instance, "ipBindingId");
                    if (instance.TryGetProperty("ipBindingId", out JsonElement ip) && ip.ValueKind != JsonValueKind.Null &&
                        (string.IsNullOrWhiteSpace(ipBinding) || knownModules.Contains(target)))
                        return new(null, "Ambiguous or invalid external IP binding.");
                    bool external = ipBinding is not null;
                    bool internalTarget = !external && knownModules.Contains(target);
                    string instanceId = $"instance:{moduleId}:{id}";
                    Dictionary<string, string> properties = new(StringComparer.Ordinal)
                    {
                        ["targetModule"] = target,
                        ["targetStatus"] = external ? "external" : internalTarget ? "present" : "unresolved"
                    };
                    if (external) properties["ipBindingId"] = ipBinding!;
                    if (external && instance.TryGetProperty("portConnections", out JsonElement externalConnections))
                    {
                        if (externalConnections.ValueKind != JsonValueKind.Object)
                            return new(null, "Invalid external IP port mapping.");
                        localSignals ??= ReadLocalSignals();
                        HashSet<string> pins = new(StringComparer.Ordinal);
                        foreach (JsonProperty pin in externalConnections.EnumerateObject())
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (pins.Count >= 1024 || string.IsNullOrWhiteSpace(pin.Name) || !pins.Add(pin.Name) ||
                                pin.Value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(pin.Value.GetString()) ||
                                !localSignals.TryGetValue(pin.Value.GetString()!, out (string Id, JsonElement Source, bool IsPort)? signal) || signal is null)
                                return new(null, "Invalid or unresolved external IP port mapping.");
                            properties.Add("externalPort:" + pin.Name, signal.Value.Id);
                        }
                    }
                    nodes.Add(new(instanceId, id, external ? StudioGraphNodeKind.IpBlock : StudioGraphNodeKind.Instance,
                        moduleId, Properties: properties.AsReadOnly()));
                    edges.Add(new("owns:" + instanceId, "module:" + moduleId,
                        instanceId, StudioGraphEdgeKind.Instantiates));
                    if (internalTarget)
                    {
                        containment[moduleId].Add(target);
                        incoming[target]++;
                        edges.Add(new("target:" + instanceId, instanceId, "module:" + target,
                            StudioGraphEdgeKind.Instantiates));
                        if (instance.TryGetProperty("portConnections", out JsonElement connections))
                        {
                            if (connections.ValueKind != JsonValueKind.Object ||
                                !moduleElements[target].TryGetProperty("ports", out JsonElement childPorts) || childPorts.ValueKind != JsonValueKind.Array)
                                return new(null, "Instance pin mapping or target ports are invalid.");
                            // A parent signal table and each target interface are invariant across instances.
                            localSignals ??= ReadLocalSignals();
                            if (!portsByModule.TryGetValue(target, out Dictionary<string, JsonElement>? childPortMap))
                            {
                                childPortMap = new(StringComparer.Ordinal);
                                foreach (JsonElement childPort in childPorts.EnumerateArray())
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    string? name = Text(childPort, "name");
                                    if (name is null || !childPortMap.TryAdd(name, childPort))
                                        return new(null, "Invalid or duplicate child port.");
                                }
                                portsByModule.Add(target, childPortMap);
                            }
                            HashSet<string> seenPins = new HashSet<string>(StringComparer.Ordinal);
                            foreach (JsonProperty pin in connections.EnumerateObject())
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (!seenPins.Add(pin.Name) || !childPortMap.TryGetValue(pin.Name, out JsonElement childPort) ||
                                    pin.Value.ValueKind != JsonValueKind.String || pin.Value.GetString() is not { } local ||
                                    !localSignals.TryGetValue(local, out (string Id, JsonElement Source, bool IsPort)? entry) || entry is null)
                                    return new(null, "Unresolved or duplicate instance pin mapping.");
                                (string? signal, JsonElement source, bool isPort) = entry.Value;
                                SignalType? childType = ReadSignalType(childPort, true);
                                SignalType? parentType = ReadSignalType(source, isPort);
                                if (childType.HasValue && parentType.HasValue && childType != parentType)
                                    return new(null, "Instance pin type does not match its parent signal.");
                                string? direction = Text(childPort, "direction");
                                string? childKind = Text(childPort, "kind");
                                string? parentKind = isPort ? Text(source, "kind") : null;
                                if (IsClockOrReset(childKind) &&
                                    (!IsInput(direction) || !isPort || !IsInput(Text(source, "direction")) ||
                                     (source.TryGetProperty("kind", out _) &&
                                      !string.Equals(childKind, parentKind, StringComparison.OrdinalIgnoreCase))))
                                    return new(null, "Instance clock/reset pin must connect to a matching parent input.");
                                if (string.Equals(direction, "output", StringComparison.OrdinalIgnoreCase) && IsClockOrReset(parentKind))
                                    return new(null, "Instance output cannot drive a parent clock/reset port.");
                                if (IsInput(direction))
                                    edges.Add(new($"pin:{moduleId}:{id}:{pin.Name}", signal, instanceId, StudioGraphEdgeKind.Data, pin.Name));
                                else if (string.Equals(direction, "output", StringComparison.OrdinalIgnoreCase))
                                    edges.Add(new($"pin:{moduleId}:{id}:{pin.Name}", instanceId, signal, StudioGraphEdgeKind.Drives, pin.Name));
                                else return new(null, "Unsupported instance port direction.");
                            }
                            if (seenPins.Count != childPortMap.Count)
                                return new(null, "Incomplete instance pin mapping.");
                        }
                    }
                }
        }
        // Check every declared module, including those unreachable from the top.
        // Count each instance separately so parallel instances are handled correctly.
        Queue<string> roots = new();
        foreach (KeyValuePair<string, int> entry in incoming)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.Value == 0) roots.Enqueue(entry.Key);
        }
        int visited = 0;
        while (roots.Count != 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string current = roots.Dequeue();
            visited++;
            foreach (string target in containment[current])
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (--incoming[target] == 0) roots.Enqueue(target);
            }
        }
        if (visited != knownModules.Count)
            return new(null, "Cyclic HWIR module instance containment.");
        StudioGraphSnapshot snapshot = new StudioGraphSnapshot(
            StudioContractVersions.Graph, "hwir:" + top, "module:" + top,
            "CircuitWeave HWIR (structural inspection)", nodes.AsReadOnly(), edges.AsReadOnly(),
            null, StudioDocumentTrust.StructuralOnly,
            "Unverified candidate. Visualization does not perform HWIR admission or proof.");
        IReadOnlyList<string> issues = StudioSnapshotValidator.Validate(snapshot);
        return issues.Count == 0 ? new(snapshot, null) : new(null, string.Join("; ", issues));
    }

    private readonly record struct SignalType(int Width, int Signedness, bool FourState);

    private static bool TryRegisterReference(JsonElement source, string key, out string reference)
    {
        reference = Text(source, key) ?? string.Empty;
        return reference.Length is > 0 and <= 256 && !string.IsNullOrWhiteSpace(reference);
    }

    private static bool TryOptionalRegisterReference(JsonElement source, string key, out string? reference)
    {
        reference = null;
        if (!source.TryGetProperty(key, out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return true;
        if (value.ValueKind != JsonValueKind.String) return false;
        reference = value.GetString();
        return reference is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(reference);
    }

    private static bool TryOptionalRegisterPolicy(JsonElement source, out string? policy)
    {
        policy = null;
        if (!source.TryGetProperty("enablePolicy", out JsonElement value) || value.ValueKind == JsonValueKind.Null)
            return true;
        if (value.ValueKind != JsonValueKind.String || value.GetString() != "ResetDominatesHold") return false;
        policy = value.GetString();
        return true;
    }

    private static bool IsBitPattern(string value, int width, bool fourState) =>
        value.Length == width && value.All(c => c is '0' or '1' ||
            (fourState && c is 'x' or 'X' or 'z' or 'Z'));

    // Older structural previews omit types. An explicitly supplied type must
    // describe a valid bit vector, using the HWIR defaults for omitted fields.
    private static bool IsInput(string? direction) =>
        string.Equals(direction, "input", StringComparison.OrdinalIgnoreCase);

    private static bool IsClockOrReset(string? kind) =>
        string.Equals(kind, "clock", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(kind, "reset", StringComparison.OrdinalIgnoreCase);

    private static SignalType? ReadSignalType(JsonElement source, bool isPort)
    {
        if (!isPort && Text(source, "kind") == "ram1r1w")
            return new SignalType(8, 0, false);

        SignalType? result = null;
        foreach (string key in isPort
            ? new[] { "type" }
            : new[] { "type", "resultType", "wireType", "payloadType" })
        {
            if (!source.TryGetProperty(key, out JsonElement type)) continue;
            if (type.ValueKind != JsonValueKind.Object ||
                !type.TryGetProperty("width", out JsonElement width) ||
                width.ValueKind != JsonValueKind.Number || !width.TryGetInt32(out int bits) ||
                bits is < 1 or > 65536)
                throw new InvalidDataException("Invalid HWIR signal width.");

            int signedness = 0;
            if (type.TryGetProperty("signedness", out JsonElement sign))
            {
                if (sign.ValueKind == JsonValueKind.Number)
                {
                    if (!sign.TryGetInt32(out signedness) || signedness is < 0 or > 2)
                        throw new InvalidDataException("Invalid HWIR signal signedness.");
                }
                else if (sign.ValueKind == JsonValueKind.String)
                {
                    string? name = sign.GetString();
                    signedness = string.Equals(name, "Unsigned", StringComparison.OrdinalIgnoreCase) ? 0 :
                        string.Equals(name, "Signed", StringComparison.OrdinalIgnoreCase) ? 1 :
                        string.Equals(name, "Mixed", StringComparison.OrdinalIgnoreCase) ? 2 : -1;
                    if (signedness < 0) throw new InvalidDataException("Invalid HWIR signal signedness.");
                }
                else throw new InvalidDataException("Invalid HWIR signal signedness.");
            }
            bool fourState = false;
            if (type.TryGetProperty("fourState", out JsonElement four))
            {
                if (four.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    throw new InvalidDataException("Invalid HWIR signal state.");
                fourState = four.GetBoolean();
            }
            SignalType current = new(bits, signedness, fourState);
            if (result.HasValue && result.Value != current)
                throw new InvalidDataException("Conflicting HWIR signal types.");
            result = current;
        }
        return result;
    }

    private static string? Text(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object &&
        obj.TryGetProperty(key, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static bool IsChannel(JsonElement node) =>
        Text(node, "kind") == "channel" ||
        (node.ValueKind == JsonValueKind.Object && !node.TryGetProperty("kind", out _) &&
         node.TryGetProperty("payloadType", out _) && node.TryGetProperty("valid", out _) &&
         node.TryGetProperty("ready", out _) && node.TryGetProperty("clockDomain", out _));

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
