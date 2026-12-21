using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Checks an occurrence projection against the captured HWIR declarations.</summary>
public static class StudioHierarchyValidator
{
    private const int MaximumOccurrences = 4096;
    private const int MaximumRows = 65536;

    private readonly record struct SignalType(int Width, string Signedness, bool FourState);
    private sealed record SignalContract(SignalType Type, string? Direction = null, string? Kind = null);

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Validate(
        StudioGraphSnapshot graph, JsonElement hwir, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        static InvalidDataException Invalid() => new("Graph hierarchy differs from the pinned HWIR declarations.");
        static string Text(JsonElement obj, string name) =>
            obj.GetProperty(name).ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(obj.GetProperty(name).GetString())
                ? obj.GetProperty(name).GetString()! : throw Invalid();
        static string? Optional(JsonElement obj, string name) =>
            obj.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.Null ? Text(obj, name) : null;
        static string PathId(string[] segments)
        {
            if (segments.Length is < 1 or > 128 ||
                segments.Any(s => string.IsNullOrWhiteSpace(s) || Encoding.UTF8.GetByteCount(s) > 1024))
                throw Invalid();
            return "instance-path:" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(segments)));
        }
        static string EnumName(JsonElement obj, string field, params string[] names)
        {
            string value = Text(obj, field);
            return names.SingleOrDefault(name => string.Equals(name, value, StringComparison.OrdinalIgnoreCase)) ?? throw Invalid();
        }
        static SignalType Type(JsonElement obj)
        {
            int width = obj.GetProperty("width").GetInt32();
            if (width is < 1 or > 1_000_000) throw Invalid();
            string sign = EnumName(obj, "signedness", "Unsigned", "Signed", "Mixed");
            return new(width, sign, obj.GetProperty("fourState").GetBoolean());
        }
        if (graph.SchemaVersion != StudioContractVersions.GraphV2 ||
            graph.Hierarchy is not { Scope: "StructuralOnly", Instances: { } declaredInstances,
                PortBindings: { } declaredBindings, Channels: { } declaredChannels } hierarchy ||
            declaredInstances.Count is < 1 or > MaximumOccurrences ||
            (long)declaredBindings.Count + declaredChannels.Count > MaximumRows) throw Invalid();
        string top = Text(hwir, "topModule");
        Dictionary<string, JsonElement> modules = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (JsonElement module in hwir.GetProperty("modules").EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            if (modules.Count >= 10_000 || !modules.TryAdd(Text(module, "id"), module)) throw Invalid();
        }
        if (!modules.ContainsKey(top) || graph.TopModuleId != "module:" + top) throw Invalid();
        Dictionary<string, StudioGraphNode> graphNodes = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        Dictionary<string, StudioGraphEdge> graphEdges = graph.Edges.ToDictionary(edge => edge.Id, StringComparer.Ordinal);
        HashSet<string> verifiedEdges = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, IReadOnlyDictionary<string, string>> declaredFacts = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        // Display facts are taken only from the pinned declarations, after validation.
        static void AddFact(Dictionary<string, string> facts, string label, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Null) return;
            if (value.ValueKind != JsonValueKind.String) throw Invalid();
            string text = value.GetString()!;
            facts.Add(label, text.Length <= 256 && !text.Any(c => char.IsControl(c) ||
                char.IsSurrogate(c) || char.GetUnicodeCategory(c) is
                    System.Globalization.UnicodeCategory.Format or
                    System.Globalization.UnicodeCategory.LineSeparator or
                    System.Globalization.UnicodeCategory.ParagraphSeparator)
                ? text : $"[omitted, {text.Length} characters]");
        }
        void AddModuleFacts(string nodeId, JsonElement module)
        {
            if (!module.TryGetProperty("clockDomains", out JsonElement domains) || domains.ValueKind == JsonValueKind.Null) return;
            if (domains.ValueKind != JsonValueKind.Array) return;
            Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal);
            int index = 0;
            foreach (JsonElement domain in domains.EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (index >= 8) break;
                string label = "Clock domain " + (++index).ToString(System.Globalization.CultureInfo.InvariantCulture);
                AddFact(facts, label + " name", domain.GetProperty("name"));
                AddFact(facts, label + " edge", domain.GetProperty("edge"));
                if (domain.TryGetProperty("resetName", out JsonElement resetName)) AddFact(facts, label + " reset", resetName);
            }
            if (domains.GetArrayLength() > index)
                facts.Add("Declared clock domain count", domains.GetArrayLength().ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (facts.Count != 0) declaredFacts.Add(nodeId,
                new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(facts));
        }
        void AddPortFacts(string nodeId, JsonElement port, IReadOnlyDictionary<string, JsonElement> domains)
        {
            string kind = EnumName(port, "kind", "Data", "Clock", "Reset", "Channel", "Memory");
            string? domainName = Optional(port, "clockDomain");
            if (domainName is null && kind is not ("Clock" or "Reset" or "Channel")) return;
            Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Port kind"] = kind
            };
            if (domainName is not null)
            {
                AddFact(facts, "Port clock domain", port.GetProperty("clockDomain"));
                if (domains.TryGetValue(domainName, out JsonElement domain))
                {
                    AddFact(facts, "Declared clock edge", domain.GetProperty("edge"));
                    if (domain.TryGetProperty("resetName", out JsonElement reset))
                        AddFact(facts, "Declared domain reset", reset);
                }
                else facts.Add("Clock domain declaration", "Unavailable in pinned HWIR");
            }
            else facts.Add("Port clock domain", "Unavailable in pinned HWIR");
            declaredFacts.Add(nodeId, new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(facts));
        }
        void AddRegisterFacts(string nodeId, JsonElement node)
        {
            Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal);
            AddFact(facts, "Clock", node.GetProperty("clock"));
            if (node.TryGetProperty("enable", out JsonElement enable)) AddFact(facts, "Enable", enable);
            if (node.TryGetProperty("enablePolicy", out JsonElement policy)) AddFact(facts, "Enable policy", policy);
            if (node.TryGetProperty("reset", out JsonElement reset) && reset.ValueKind != JsonValueKind.Null)
            {
                _ = Text(reset, "signal");
                _ = EnumName(reset, "kind", "Synchronous", "Asynchronous");
                _ = EnumName(reset, "polarity", "ActiveHigh", "ActiveLow");
                AddFact(facts, "Reset signal", reset.GetProperty("signal"));
                AddFact(facts, "Reset kind", reset.GetProperty("kind"));
                AddFact(facts, "Reset polarity", reset.GetProperty("polarity"));
                AddFact(facts, "Reset value", reset.GetProperty("value"));
            }
            if (node.TryGetProperty("initialValue", out JsonElement initial)) AddFact(facts, "Initial value", initial);
            declaredFacts.Add(nodeId, new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(facts));
        }
        void AddRamFacts(string nodeId, JsonElement node)
        {
            Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach ((string? field, string? label) in new (string, string)[]
            {
                ("clock", "Clock"), ("readAddress", "Read address"), ("readEnable", "Read enable"),
                ("writeAddress", "Write address"), ("writeData", "Write data"), ("writeEnable", "Write enable")
            })
                AddFact(facts, label, node.GetProperty(field));
            JsonElement contract = node.GetProperty("contract");
            foreach ((string? field, string? label) in new (string, string)[]
            {
                ("depth", "Memory depth"), ("wordWidth", "Word width"), ("readPorts", "Read ports"),
                ("writePorts", "Write ports"), ("readLatency", "Read latency")
            })
            {
                JsonElement value = contract.GetProperty(field);
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int number) || number < 0)
                    throw Invalid();
                facts.Add(label, number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            AddFact(facts, "Read during write", contract.GetProperty("readDuringWrite"));
            JsonElement byteEnable = contract.GetProperty("byteEnable");
            if (byteEnable.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw Invalid();
            facts.Add("Byte enable", byteEnable.GetBoolean() ? "true" : "false");
            if (contract.TryGetProperty("clockDomain", out JsonElement domain) && domain.ValueKind != JsonValueKind.Null)
                AddFact(facts, "Memory clock domain", domain);
            else
                facts.Add("Memory clock domain", "Not declared");
            JsonElement initial = node.GetProperty("initialBytes");
            if (initial.ValueKind != JsonValueKind.String || initial.GetString() is not { Length: <= 5464 } ||
                !initial.TryGetBytesFromBase64(out byte[]? bytes) || bytes.Length > 4096) throw Invalid();
            facts.Add("Initial byte count", bytes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            declaredFacts.Add(nodeId, new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(facts));
        }
        void AddChannelFacts(string nodeId, JsonElement node, IReadOnlyDictionary<string, JsonElement> clockDomains)
        {
            string name = Text(node, "clockDomain");
            Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal);
            AddFact(facts, "Channel clock domain", node.GetProperty("clockDomain"));
            AddFact(facts, "Valid signal", node.GetProperty("valid"));
            AddFact(facts, "Ready signal", node.GetProperty("ready"));
            facts.Add("Channel protocol", "Not declared by this HWIR channel schema");
            if (clockDomains.TryGetValue(name, out JsonElement domain))
            {
                AddFact(facts, "Declared clock edge", domain.GetProperty("edge"));
                if (domain.TryGetProperty("resetName", out JsonElement reset))
                    AddFact(facts, "Declared domain reset", reset);
            }
            else
                facts.Add("Clock domain declaration", "Unavailable in pinned HWIR");
            declaredFacts.Add(nodeId, new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(facts));
        }
        void RequireNode(string id, StudioGraphNodeKind? kind = null)
        {
            if (!graphNodes.TryGetValue(id, out StudioGraphNode? node) || kind is not null && node.Kind != kind) throw Invalid();
        }
        void RequireName(string id, string name)
        {
            if (!graphNodes.TryGetValue(id, out StudioGraphNode? node) || node.DisplayName != name) throw Invalid();
        }
        void RequireOrigin(string id, JsonElement declaration)
        {
            if (!graphNodes.TryGetValue(id, out StudioGraphNode? node)) throw Invalid();
            StudioSourceLocation? source = null;
            string? assembly = null, digest = null, role = null;
            if (declaration.ValueKind == JsonValueKind.Object && declaration.TryGetProperty("origin", out JsonElement origin) && origin.ValueKind != JsonValueKind.Null)
            {
                string Read(string name) => origin.GetProperty(name).GetString() ?? throw Invalid();
                int? Number(string name) => origin.TryGetProperty(name, out JsonElement value) &&
                    value.ValueKind != JsonValueKind.Null ? value.GetInt32() : null;
                source = new(Read("repository"), Read("commit"), Read("path"),
                    Number("line"), Number("column"), Read("type") + "." + Read("member"));
                assembly = Read("assembly");
                digest = Read("identityDigest");
                role = Read("role");
            }
            if (node.Source != source ||
                node.Properties?.GetValueOrDefault("assembly") != assembly ||
                node.Properties?.GetValueOrDefault("sourceIdentityDigest") != digest ||
                node.Properties?.GetValueOrDefault("sourceRole") != role)
                throw Invalid();
        }
        void RequireEdge(string id, string from, string to, StudioGraphEdgeKind kind, string? label = null)
        {
            if (!graphEdges.TryGetValue(id, out StudioGraphEdge? edge) || edge.FromId != from || edge.ToId != to ||
                edge.Kind != kind || edge.Label != label) throw Invalid();
            verifiedEdges.Add(id);
        }
        ValidateContainment();
        string topPath = PathId([top]);
        if (hierarchy.TopInstancePathId != topPath) throw Invalid();
        List<StudioHierarchyInstance> instances = new List<StudioHierarchyInstance>();
        List<StudioHierarchyPortBinding> bindings = new List<StudioHierarchyPortBinding>();
        List<StudioHierarchyChannel> channels = new List<StudioHierarchyChannel>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        Stack<(string[] Segments, string Module, string? Parent, string? Instance, string? Ip)> pending = new Stack<(string[] Segments, string Module, string? Parent, string? Instance, string? Ip)>();
        pending.Push(([top], top, null, null, null));
        void CheckRows()
        {
            if ((long)bindings.Count + channels.Count > MaximumRows) throw Invalid();
        }
        while (pending.TryPop(out (string[] Segments, string Module, string? Parent, string? Instance, string? Ip) occurrence))
        {
            token.ThrowIfCancellationRequested();
            string path = PathId(occurrence.Segments);
            if (!seen.Add(path) || seen.Count > MaximumOccurrences) throw Invalid();
            instances.Add(new(path, occurrence.Parent, occurrence.Module, occurrence.Instance, occurrence.Ip));
            if (occurrence.Ip is not null) continue;
            if (!modules.TryGetValue(occurrence.Module, out JsonElement module)) throw Invalid();
            RequireNode("module:" + occurrence.Module, StudioGraphNodeKind.Module);
            Dictionary<string, string> signals = new Dictionary<string, string>(StringComparer.Ordinal);
            Dictionary<string, SignalContract> contracts = new Dictionary<string, SignalContract>(StringComparer.Ordinal);
            HashSet<string> instanceOutputTargets = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> driven = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonElement port in module.GetProperty("ports").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                string name = Text(port, "name");
                string direction = EnumName(port, "direction", "Input", "Output", "InOut");
                string kind = EnumName(port, "kind", "Data", "Clock", "Reset", "Channel", "Memory");
                if (direction == "InOut") throw Invalid();
                string signal = $"port:{occurrence.Module}:{name}";
                SignalType type = Type(port.GetProperty("type"));
                if (!signals.TryAdd(name, signal) || !contracts.TryAdd(name, new(type, direction, kind)))
                    throw Invalid();
                if (direction == "Output" && kind is not ("Clock" or "Reset")) instanceOutputTargets.Add(name);
                RequireNode(signal, direction == "Input" ? StudioGraphNodeKind.InputPort : StudioGraphNodeKind.OutputPort);
                if (graphNodes[signal].Width != type.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)) throw Invalid();
            }
            JsonElement[] nodes = module.GetProperty("nodes").EnumerateArray().ToArray();
            foreach (JsonElement node in nodes)
            {
                token.ThrowIfCancellationRequested();
                string id = Text(node, "id");
                string signal = $"hwir:{occurrence.Module}:{id}";
                if (!signals.TryAdd(id, signal)) throw Invalid();
                string? tag = Optional(node, "kind");
                if (tag == "wire" || tag is null && node.TryGetProperty("wireType", out _))
                    instanceOutputTargets.Add(id);
                if (tag == "drive" || tag is null && node.TryGetProperty("outputPort", out _) && node.TryGetProperty("value", out _))
                    driven.Add(Text(node, "outputPort"));
                // HWIR preview serializes concrete node types. A node without a
                // result type cannot serve as a typed connection.
                string[] typeFields = ["type", "resultType", "wireType", "payloadType"];
                string[] present = typeFields.Where(field => node.TryGetProperty(field, out _)).ToArray();
                if (present.Length > 1) throw Invalid();
                if (present.Length == 1)
                {
                    string field = present[0];
                    if (tag is not null && (tag, field) is not
                        (("const", "type") or ("register", "type") or ("wire", "type") or
                         ("op", "resultType") or ("mux", "resultType") or ("romRead", "resultType") or
                         ("channel", "payloadType"))) throw Invalid();
                    SignalType type = Type(node.GetProperty(field));
                    StudioGraphNodeKind expected = field switch
                    {
                        "payloadType" => StudioGraphNodeKind.Channel,
                        "type" when tag == "register" ||
                            node.TryGetProperty("nextValue", out _) && node.TryGetProperty("clock", out _) =>
                            StudioGraphNodeKind.Register,
                        "resultType" when tag == "romRead" ||
                            node.TryGetProperty("words", out _) && node.TryGetProperty("address", out _) =>
                            StudioGraphNodeKind.Unknown,
                        _ => StudioGraphNodeKind.Operation
                    };
                    RequireNode(signal, expected);
                    if (expected != StudioGraphNodeKind.Unknown && expected != StudioGraphNodeKind.Channel &&
                        graphNodes[signal].Width != type.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)) throw Invalid();
                    contracts.Add(id, new(type));
                }
                else if (Optional(node, "kind") == "ram1r1w" ||
                    node.TryGetProperty("readAddress", out _) && node.TryGetProperty("readEnable", out _) &&
                    node.TryGetProperty("writeAddress", out _) && node.TryGetProperty("writeData", out _) &&
                    node.TryGetProperty("writeEnable", out _) && node.TryGetProperty("clock", out _))
                {
                    RequireNode(signal, StudioGraphNodeKind.Unknown);
                    contracts.Add(id, new(new(8, "Unsigned", false)));
                }
            }
            string Signal(string id)
            {
                if (!signals.TryGetValue(id, out string? signal)) throw Invalid();
                RequireNode(signal);
                return signal;
            }
            SignalContract Contract(string id) =>
                contracts.TryGetValue(id, out SignalContract? contract) ? contract : throw Invalid();
            foreach (JsonElement node in nodes)
            {
                token.ThrowIfCancellationRequested();
                if (!(Optional(node, "kind") == "channel" ||
                    !node.TryGetProperty("kind", out _) && node.TryGetProperty("payloadType", out _) &&
                    node.TryGetProperty("valid", out _) && node.TryGetProperty("ready", out _) &&
                    node.TryGetProperty("clockDomain", out _))) continue;
                SignalType type = Type(node.GetProperty("payloadType"));
                string channelId = Text(node, "id"), valid = Text(node, "valid"), ready = Text(node, "ready");
                SignalContract validContract = Contract(valid);
                SignalContract readyContract = Contract(ready);
                SignalType controlType = new(1, "Unsigned", false);
                if (valid == ready || valid == channelId || ready == channelId ||
                    validContract.Type != controlType || readyContract.Type != controlType ||
                    validContract.Kind is "Clock" or "Reset" || readyContract.Kind is "Clock" or "Reset" ||
                    validContract.Direction is not null && readyContract.Direction is not null &&
                    (validContract.Direction, readyContract.Direction) is not (("Input", "Output") or ("Output", "Input")))
                    throw Invalid();
                string channelSignal = Signal(channelId), validSignal = Signal(valid), readySignal = Signal(ready);
                RequireNode(channelSignal, StudioGraphNodeKind.Channel);
                StudioGraphNode channelNode = graphNodes[channelSignal];
                if (channelNode.Width != type.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                    channelNode.Properties?.GetValueOrDefault("clockDomain") != Text(node, "clockDomain")) throw Invalid();
                channels.Add(new(path, channelSignal, validSignal, readySignal,
                    Text(node, "clockDomain"), type.Width, type.Signedness, type.FourState));
                CheckRows();
            }
            foreach (JsonElement child in module.GetProperty("instances").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (occurrence.Segments.Length >= 128 || instances.Count + pending.Count >= MaximumOccurrences) throw Invalid();
                string id = Text(child, "id"), target = Text(child, "moduleReference");
                string? ip = Optional(child, "ipBindingId");
                bool exists = modules.TryGetValue(target, out JsonElement childModule);
                string[] segments = [.. occurrence.Segments, id];
                string childPath = PathId(segments);
                Dictionary<string, string> connections = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (JsonProperty pin in child.GetProperty("portConnections").EnumerateObject())
                {
                    token.ThrowIfCancellationRequested();
                    if (string.IsNullOrWhiteSpace(pin.Name) || pin.Value.ValueKind != JsonValueKind.String ||
                        !connections.TryAdd(pin.Name, pin.Value.GetString()!)) throw Invalid();
                }
                if (ip is not null)
                {
                    foreach ((string? pin, string? local) in connections)
                    {
                        token.ThrowIfCancellationRequested();
                        string signal = Signal(local);
                        bindings.Add(new(path, childPath, pin, signal, "ExternalContractUnavailable",
                            null, null, null, null, null));
                        CheckRows();
                    }
                }
                else
                {
                    if (!exists) throw Invalid();
                    JsonElement ports = childModule.GetProperty("ports");
                    if (ports.GetArrayLength() != connections.Count) throw Invalid();
                    HashSet<string> portNames = new HashSet<string>(StringComparer.Ordinal);
                    foreach (JsonElement port in ports.EnumerateArray())
                    {
                        token.ThrowIfCancellationRequested();
                        string name = Text(port, "name");
                        if (!portNames.Add(name) || !connections.TryGetValue(name, out string? local)) throw Invalid();
                        SignalType type = Type(port.GetProperty("type"));
                        string direction = EnumName(port, "direction", "Input", "Output", "InOut");
                        string kind = EnumName(port, "kind", "Data", "Clock", "Reset", "Channel", "Memory");
                        SignalContract parent = Contract(local);
                        if (direction == "InOut" || parent.Type != type ||
                            kind is "Clock" or "Reset" && (direction != "Input" || parent.Direction != "Input" || parent.Kind != kind) ||
                            kind is not ("Clock" or "Reset") && parent.Kind is ("Clock" or "Reset") ||
                            direction == "Output" && (!instanceOutputTargets.Contains(local) || !driven.Add(local))) throw Invalid();
                        string signal = Signal(local);
                        bindings.Add(new(path, childPath, name, signal, "Bound", direction, type.Width,
                            type.Signedness, type.FourState, kind));
                        CheckRows();
                    }
                }
                pending.Push((segments, target, path, id, ip));
            }
        }
        if (!hierarchy.Instances.SequenceEqual(instances.OrderBy(row => row.InstancePathId, StringComparer.Ordinal)) ||
            !hierarchy.PortBindings.SequenceEqual(bindings.OrderBy(row => row.InstancePathId, StringComparer.Ordinal)
                .ThenBy(row => row.PortId, StringComparer.Ordinal)) ||
            !hierarchy.Channels.SequenceEqual(channels.OrderBy(row => row.InstancePathId, StringComparer.Ordinal)
                .ThenBy(row => row.LogicalNodeId, StringComparer.Ordinal))) throw Invalid();
        token.ThrowIfCancellationRequested();
        return new System.Collections.ObjectModel.ReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>(declaredFacts);

        void ValidateContainment()
        {
            // Occurrence expansion below starts at top. The module definition
            // graph must be acyclic even outside that reachable subtree.
            Dictionary<string, List<string>> children = modules.Keys.ToDictionary(id => id, _ => new List<string>(), StringComparer.Ordinal);
            Dictionary<string, int> incoming = modules.Keys.ToDictionary(id => id, _ => 0, StringComparer.Ordinal);
            HashSet<string> declaredNodes = new HashSet<string>(StringComparer.Ordinal);
            void Declare(string id)
            {
                if (declaredNodes.Count >= 100_000 || !declaredNodes.Add(id)) throw Invalid();
            }
            foreach ((string? moduleId, JsonElement module) in modules)
            {
                token.ThrowIfCancellationRequested();
                Declare("module:" + moduleId);
                RequireNode("module:" + moduleId, StudioGraphNodeKind.Module);
                RequireName("module:" + moduleId, Text(module, "name"));
                RequireOrigin("module:" + moduleId, module);
                Dictionary<string, JsonElement> clockDomains = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
                if (module.TryGetProperty("clockDomains", out JsonElement domains) && domains.ValueKind != JsonValueKind.Null)
                {
                    if (domains.ValueKind != JsonValueKind.Array || domains.GetArrayLength() > 32) throw Invalid();
                    foreach (JsonElement domain in domains.EnumerateArray())
                    {
                        token.ThrowIfCancellationRequested();
                        _ = EnumName(domain, "edge", "Rising", "Falling");
                        _ = Optional(domain, "resetName");
                        if (!clockDomains.TryAdd(Text(domain, "name"), domain)) throw Invalid();
                    }
                }
                AddModuleFacts("module:" + moduleId, module);
                Dictionary<string, string> signals = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (JsonElement port in module.GetProperty("ports").EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    string name = Text(port, "name");
                    string id = $"port:{moduleId}:{name}";
                    Declare(id);
                    string direction = EnumName(port, "direction", "Input", "Output", "InOut");
                    if (direction == "InOut") throw Invalid();
                    RequireNode(id, direction == "Input" ? StudioGraphNodeKind.InputPort : StudioGraphNodeKind.OutputPort);
                    RequireName(id, name);
                    SignalType type = Type(port.GetProperty("type"));
                    if (graphNodes[id].ModuleId != moduleId ||
                        graphNodes[id].Width != type.Width.ToString(System.Globalization.CultureInfo.InvariantCulture))
                        throw Invalid();
                    RequireOrigin(id, default);
                    AddPortFacts(id, port, clockDomains);
                    if (!signals.TryAdd(name, id)) throw Invalid();
                    RequireEdge("owns:" + id, "module:" + moduleId, id, StudioGraphEdgeKind.Data);
                }
                foreach (JsonElement node in module.GetProperty("nodes").EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    string nodeId = Text(node, "id");
                    string id = $"hwir:{moduleId}:{nodeId}";
                    Declare(id);
                    RequireNode(id);
                    string name = Optional(node, "kind") switch
                    {
                        "op" => Text(node, "opcode"),
                        "const" => "constant",
                        "mux" => "mux",
                        "wire" => "wire",
                        "assertion" => "assert",
                        "register" or "memory" or "ram1r1w" or "channel" or "romRead" or "drive" => nodeId,
                        _ => throw Invalid()
                    };
                    RequireName(id, name);
                    if (graphNodes[id].ModuleId != moduleId) throw Invalid();
                    RequireOrigin(id, node);
                    if (!signals.TryAdd(nodeId, id)) throw Invalid();
                    RequireEdge("owns:" + id, "module:" + moduleId, id, StudioGraphEdgeKind.Data);
                }
                foreach (JsonElement node in module.GetProperty("nodes").EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    string nodeId = Text(node, "id"), target = signals[nodeId];
                    string? kind = Optional(node, "kind");
                    if (kind == "register") AddRegisterFacts(target, node);
                    if (kind == "ram1r1w") AddRamFacts(target, node);
                    void Reference(string field, string label, StudioGraphEdgeKind edgeKind)
                    {
                        string signal = Text(node, field);
                        if (signals.TryGetValue(signal, out string? from))
                            RequireEdge($"ref:{moduleId}:{nodeId}:{label}", from, target, edgeKind, label);
                    }
                    switch (kind)
                    {
                        case "op":
                            int ordinal = 0;
                            foreach (JsonElement operand in node.GetProperty("operands").EnumerateArray())
                            {
                                token.ThrowIfCancellationRequested();
                                string label = (ordinal++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                                if (operand.ValueKind != JsonValueKind.String) throw Invalid();
                                if (signals.TryGetValue(operand.GetString()!, out string? from))
                                    RequireEdge($"ref:{moduleId}:{nodeId}:{label}", from, target, StudioGraphEdgeKind.Data, label);
                            }
                            break;
                        case "mux":
                            Reference("condition", "condition", StudioGraphEdgeKind.Data);
                            Reference("whenTrue", "true", StudioGraphEdgeKind.Data);
                            Reference("whenFalse", "false", StudioGraphEdgeKind.Data);
                            break;
                        case "register":
                            Reference("nextValue", "next", StudioGraphEdgeKind.Data);
                            Reference("clock", "clock", StudioGraphEdgeKind.Clock);
                            break;
                        case "channel":
                            AddChannelFacts(target, node, clockDomains);
                            Reference("valid", "valid", StudioGraphEdgeKind.Protocol);
                            Reference("ready", "ready", StudioGraphEdgeKind.Protocol);
                            break;
                        case "drive":
                            Reference("value", "source", StudioGraphEdgeKind.Data);
                            string output = Text(node, "outputPort");
                            if (signals.TryGetValue(output, out string? outputId))
                                RequireEdge($"drive:{moduleId}:{nodeId}", target, outputId, StudioGraphEdgeKind.Drives, output);
                            break;
                    }
                }
                JsonElement declared = module.GetProperty("instances");
                if (declared.ValueKind != JsonValueKind.Array || declared.GetArrayLength() > 512) throw Invalid();
                foreach (JsonElement instance in declared.EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    string id = Text(instance, "id"), target = Text(instance, "moduleReference");
                    string? ip = Optional(instance, "ipBindingId");
                    string nodeId = $"instance:{moduleId}:{id}";
                    Declare(nodeId);
                    if ((ip is not null) == modules.ContainsKey(target))
                        throw Invalid();
                    RequireNode(nodeId, ip is null ? StudioGraphNodeKind.Instance : StudioGraphNodeKind.IpBlock);
                    RequireName(nodeId, id);
                    RequireOrigin(nodeId, instance);
                    StudioGraphNode node = graphNodes[nodeId];
                    if (node.ModuleId != moduleId || node.Properties is not { } properties ||
                        properties.GetValueOrDefault("targetModule") != target ||
                        properties.GetValueOrDefault("targetStatus") != (ip is null ? "present" : "external") ||
                        properties.GetValueOrDefault("ipBindingId") != ip) throw Invalid();
                    RequireEdge("owns:" + nodeId, "module:" + moduleId, nodeId, StudioGraphEdgeKind.Instantiates);
                    JsonElement connections = instance.GetProperty("portConnections");
                    if (ip is not null)
                    {
                        // Match the producer's per-instance limit before occurrence expansion.
                        int pinCount = 0;
                        HashSet<string> pins = new HashSet<string>(StringComparer.Ordinal);
                        foreach (JsonProperty pin in connections.EnumerateObject())
                        {
                            token.ThrowIfCancellationRequested();
                            if (++pinCount > 1024 || !pins.Add(pin.Name) ||
                                string.IsNullOrWhiteSpace(pin.Name) || pin.Value.ValueKind != JsonValueKind.String ||
                                !signals.TryGetValue(pin.Value.GetString()!, out string? signal) ||
                                properties.GetValueOrDefault("externalPort:" + pin.Name) != signal) throw Invalid();
                        }
                        if (properties.Keys.Count(key => key.StartsWith("externalPort:", StringComparison.Ordinal)) != pinCount)
                            throw Invalid();
                        Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal);
                        AddFact(facts, "External IP binding", instance.GetProperty("ipBindingId"));
                        AddFact(facts, "External module", instance.GetProperty("moduleReference"));
                        facts.Add("Mapped pins", pinCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        facts.Add("IP implementation provenance", "Unavailable in this binding");
                        declaredFacts.Add(nodeId, new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(facts));
                        continue;
                    }
                    RequireEdge("target:" + nodeId, nodeId, "module:" + target, StudioGraphEdgeKind.Instantiates);
                    Dictionary<string, JsonElement> targetPorts = modules[target].GetProperty("ports").EnumerateArray()
                        .ToDictionary(port => Text(port, "name"), StringComparer.Ordinal);
                    if (connections.EnumerateObject().Count() != targetPorts.Count) throw Invalid();
                    foreach ((string? pin, JsonElement port) in targetPorts)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!connections.TryGetProperty(pin, out JsonElement local) || local.ValueKind != JsonValueKind.String ||
                            !signals.TryGetValue(local.GetString()!, out string? signal)) throw Invalid();
                        string direction = EnumName(port, "direction", "Input", "Output", "InOut");
                        string edgeId = $"pin:{moduleId}:{id}:{pin}";
                        if (direction == "Input") RequireEdge(edgeId, signal, nodeId, StudioGraphEdgeKind.Data, pin);
                        else if (direction == "Output") RequireEdge(edgeId, nodeId, signal, StudioGraphEdgeKind.Drives, pin);
                        else throw Invalid();
                    }
                    children[moduleId].Add(target);
                    incoming[target]++;
                }
            }
            if (!declaredNodes.SetEquals(graphNodes.Keys))
                throw Invalid();
            if (!verifiedEdges.SetEquals(graphEdges.Keys)) throw Invalid();
            Queue<string> ready = new Queue<string>(incoming.Where(pair => pair.Value == 0).Select(pair => pair.Key));
            int visited = 0;
            while (ready.TryDequeue(out string? moduleId))
            {
                token.ThrowIfCancellationRequested();
                visited++;
                foreach (string child in children[moduleId])
                    if (--incoming[child] == 0) ready.Enqueue(child);
            }
            if (visited != modules.Count)
                throw new InvalidDataException("Pinned HWIR contains cyclic module containment.");
        }
    }

    internal static StudioHierarchy Freeze(StudioHierarchy hierarchy) => hierarchy with
    {
        Instances = Array.AsReadOnly(hierarchy.Instances.ToArray()),
        PortBindings = Array.AsReadOnly(hierarchy.PortBindings.ToArray()),
        Channels = Array.AsReadOnly(hierarchy.Channels.ToArray())
    };
}
