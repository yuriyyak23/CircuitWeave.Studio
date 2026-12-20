using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Checks an occurrence projection against the captured HWIR declarations.</summary>
internal static class StudioHierarchyValidator
{
    private readonly record struct SignalType(int Width, string Signedness, bool FourState);
    private sealed record SignalContract(SignalType Type, string? Direction = null, string? Kind = null);

    internal static void Validate(StudioGraphSnapshot graph, JsonElement hwir, CancellationToken token)
    {
        static InvalidDataException Invalid() => new("Graph hierarchy differs from the pinned HWIR declarations.");
        static string Text(JsonElement obj, string name) =>
            obj.GetProperty(name).ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(obj.GetProperty(name).GetString())
                ? obj.GetProperty(name).GetString()! : throw Invalid();
        static string? Optional(JsonElement obj, string name) =>
            obj.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? Text(obj, name) : null;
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
            graph.Hierarchy is not { Scope: "StructuralOnly" } hierarchy) throw Invalid();
        string top = Text(hwir, "topModule");
        var modules = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var module in hwir.GetProperty("modules").EnumerateArray())
            if (!modules.TryAdd(Text(module, "id"), module)) throw Invalid();
        if (!modules.ContainsKey(top) || graph.TopModuleId != "module:" + top) throw Invalid();
        var graphNodes = graph.Nodes.ToDictionary(node => node.Id, StringComparer.Ordinal);
        var graphEdges = graph.Edges.ToDictionary(edge => edge.Id, StringComparer.Ordinal);
        var instanceNodes = new HashSet<string>(StringComparer.Ordinal);
        var channelNodes = new HashSet<string>(StringComparer.Ordinal);
        var verifiedEdges = new HashSet<string>(StringComparer.Ordinal);
        void RequireNode(string id, StudioGraphNodeKind? kind = null)
        {
            if (!graphNodes.TryGetValue(id, out var node) || kind is not null && node.Kind != kind) throw Invalid();
        }
        void RequireEdge(string id, string from, string to, StudioGraphEdgeKind kind, string? label = null)
        {
            if (!graphEdges.TryGetValue(id, out var edge) || edge.FromId != from || edge.ToId != to ||
                edge.Kind != kind || edge.Label != label) throw Invalid();
            verifiedEdges.Add(id);
        }
        string topPath = PathId([top]);
        if (hierarchy.TopInstancePathId != topPath) throw Invalid();
        var instances = new List<StudioHierarchyInstance>();
        var bindings = new List<StudioHierarchyPortBinding>();
        var channels = new List<StudioHierarchyChannel>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<(string[] Segments, string Module, string? Parent, string? Instance, string? Ip)>();
        pending.Push(([top], top, null, null, null));
        void CheckRows()
        {
            if ((long)bindings.Count + channels.Count > 65536) throw Invalid();
        }
        while (pending.TryPop(out var occurrence))
        {
            token.ThrowIfCancellationRequested();
            string path = PathId(occurrence.Segments);
            if (!seen.Add(path) || seen.Count > 4096) throw Invalid();
            instances.Add(new(path, occurrence.Parent, occurrence.Module, occurrence.Instance, occurrence.Ip));
            if (occurrence.Ip is not null) continue;
            if (!modules.TryGetValue(occurrence.Module, out var module)) throw Invalid();
            RequireNode("module:" + occurrence.Module, StudioGraphNodeKind.Module);
            var signals = new Dictionary<string, string>(StringComparer.Ordinal);
            var contracts = new Dictionary<string, SignalContract>(StringComparer.Ordinal);
            foreach (var port in module.GetProperty("ports").EnumerateArray())
            {
                string name = Text(port, "name");
                string direction = EnumName(port, "direction", "Input", "Output", "InOut");
                string kind = EnumName(port, "kind", "Data", "Clock", "Reset", "Channel", "Memory");
                if (direction == "InOut") throw Invalid();
                string signal = $"port:{occurrence.Module}:{name}";
                var type = Type(port.GetProperty("type"));
                if (!signals.TryAdd(name, signal) || !contracts.TryAdd(name, new(type, direction, kind)))
                    throw Invalid();
                RequireNode(signal, direction == "Input" ? StudioGraphNodeKind.InputPort : StudioGraphNodeKind.OutputPort);
                if (graphNodes[signal].Width != type.Width.ToString(System.Globalization.CultureInfo.InvariantCulture)) throw Invalid();
            }
            var nodes = module.GetProperty("nodes").EnumerateArray().ToArray();
            foreach (var node in nodes)
            {
                string id = Text(node, "id");
                string signal = $"hwir:{occurrence.Module}:{id}";
                if (!signals.TryAdd(id, signal)) throw Invalid();
                // HWIR preview serializes concrete node types. A node without a
                // result type cannot serve as a typed connection.
                string[] typeFields = ["type", "resultType", "wireType", "payloadType"];
                var present = typeFields.Where(field => node.TryGetProperty(field, out _)).ToArray();
                if (present.Length > 1) throw Invalid();
                if (present.Length == 1)
                {
                    string field = present[0];
                    string? tag = Optional(node, "kind");
                    if (tag is not null && (tag, field) is not
                        (("const", "type") or ("register", "type") or ("wire", "type") or
                         ("op", "resultType") or ("mux", "resultType") or ("romRead", "resultType") or
                         ("channel", "payloadType"))) throw Invalid();
                    var type = Type(node.GetProperty(field));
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
                if (!signals.TryGetValue(id, out var signal)) throw Invalid();
                RequireNode(signal);
                return signal;
            }
            SignalContract Contract(string id) =>
                contracts.TryGetValue(id, out var contract) ? contract : throw Invalid();
            foreach (var node in nodes)
            {
                token.ThrowIfCancellationRequested();
                if (!(Optional(node, "kind") == "channel" ||
                    !node.TryGetProperty("kind", out _) && node.TryGetProperty("payloadType", out _) &&
                    node.TryGetProperty("valid", out _) && node.TryGetProperty("ready", out _) &&
                    node.TryGetProperty("clockDomain", out _))) continue;
                var type = Type(node.GetProperty("payloadType"));
                string channelId = Text(node, "id"), valid = Text(node, "valid"), ready = Text(node, "ready");
                var validContract = Contract(valid);
                var readyContract = Contract(ready);
                SignalType controlType = new(1, "Unsigned", false);
                if (valid == ready || valid == channelId || ready == channelId ||
                    validContract.Type != controlType || readyContract.Type != controlType ||
                    validContract.Direction is not null && readyContract.Direction is not null &&
                    (validContract.Direction, readyContract.Direction) is not (("Input", "Output") or ("Output", "Input")))
                    throw Invalid();
                string channelSignal = Signal(channelId), validSignal = Signal(valid), readySignal = Signal(ready);
                RequireNode(channelSignal, StudioGraphNodeKind.Channel);
                var channelNode = graphNodes[channelSignal];
                if (channelNode.Width != type.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                    channelNode.Properties?.GetValueOrDefault("clockDomain") != Text(node, "clockDomain")) throw Invalid();
                channelNodes.Add(channelSignal);
                RequireEdge($"ref:{occurrence.Module}:{channelId}:valid", validSignal, channelSignal,
                    StudioGraphEdgeKind.Protocol, "valid");
                RequireEdge($"ref:{occurrence.Module}:{channelId}:ready", readySignal, channelSignal,
                    StudioGraphEdgeKind.Protocol, "ready");
                channels.Add(new(path, channelSignal, validSignal, readySignal,
                    Text(node, "clockDomain"), type.Width, type.Signedness, type.FourState));
                CheckRows();
            }
            foreach (var child in module.GetProperty("instances").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (occurrence.Segments.Length >= 128 || instances.Count + pending.Count >= 4096) throw Invalid();
                string id = Text(child, "id"), target = Text(child, "moduleReference");
                string? ip = Optional(child, "ipBindingId");
                bool exists = modules.TryGetValue(target, out var childModule);
                if ((ip is not null) == exists) throw Invalid();
                string instanceNodeId = $"instance:{occurrence.Module}:{id}";
                RequireNode(instanceNodeId, ip is null ? StudioGraphNodeKind.Instance : StudioGraphNodeKind.IpBlock);
                instanceNodes.Add(instanceNodeId);
                RequireEdge("owns:" + instanceNodeId, "module:" + occurrence.Module, instanceNodeId,
                    StudioGraphEdgeKind.Instantiates);
                var instanceProperties = graphNodes[instanceNodeId].Properties;
                if (instanceProperties is null || instanceProperties.GetValueOrDefault("targetModule") != target ||
                    instanceProperties.GetValueOrDefault("targetStatus") != (ip is null ? "present" : "external") ||
                    instanceProperties.GetValueOrDefault("ipBindingId") != ip) throw Invalid();
                string[] segments = [.. occurrence.Segments, id];
                string childPath = PathId(segments);
                var connections = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var pin in child.GetProperty("portConnections").EnumerateObject())
                    if (string.IsNullOrWhiteSpace(pin.Name) || pin.Value.ValueKind != JsonValueKind.String ||
                        !connections.TryAdd(pin.Name, pin.Value.GetString()!)) throw Invalid();
                if (ip is not null)
                {
                    if (instanceProperties.Keys.Count(key => key.StartsWith("externalPort:", StringComparison.Ordinal)) != connections.Count)
                        throw Invalid();
                    foreach (var (pin, local) in connections)
                    {
                        string signal = Signal(local);
                        if (instanceProperties.GetValueOrDefault("externalPort:" + pin) != signal) throw Invalid();
                        bindings.Add(new(path, childPath, pin, signal, "ExternalContractUnavailable",
                            null, null, null, null, null));
                        CheckRows();
                    }
                }
                else
                {
                    RequireEdge("target:" + instanceNodeId, instanceNodeId, "module:" + target,
                        StudioGraphEdgeKind.Instantiates);
                    var ports = childModule.GetProperty("ports").EnumerateArray().ToArray();
                    if (ports.Length != connections.Count) throw Invalid();
                    var portNames = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var port in ports)
                    {
                        string name = Text(port, "name");
                        if (!portNames.Add(name) || !connections.TryGetValue(name, out string? local)) throw Invalid();
                        var type = Type(port.GetProperty("type"));
                        string direction = EnumName(port, "direction", "Input", "Output", "InOut");
                        string kind = EnumName(port, "kind", "Data", "Clock", "Reset", "Channel", "Memory");
                        var parent = Contract(local);
                        if (direction == "InOut" || parent.Type != type ||
                            kind is "Clock" or "Reset" && (direction != "Input" || parent.Direction != "Input" || parent.Kind != kind) ||
                            direction == "Output" && parent.Kind is ("Clock" or "Reset")) throw Invalid();
                        string signal = Signal(local);
                        string edgeId = $"pin:{occurrence.Module}:{id}:{name}";
                        if (direction == "Input")
                            RequireEdge(edgeId, signal, instanceNodeId, StudioGraphEdgeKind.Data, name);
                        else
                            RequireEdge(edgeId, instanceNodeId, signal, StudioGraphEdgeKind.Drives, name);
                        bindings.Add(new(path, childPath, name, signal, "Bound", direction, type.Width,
                            type.Signedness, type.FourState, kind));
                        CheckRows();
                    }
                }
                pending.Push((segments, target, path, id, ip));
            }
        }
        foreach (var edge in graph.Edges)
        {
            token.ThrowIfCancellationRequested();
            if ((instanceNodes.Contains(edge.FromId) || instanceNodes.Contains(edge.ToId) ||
                 edge.Kind == StudioGraphEdgeKind.Protocol &&
                    (channelNodes.Contains(edge.FromId) || channelNodes.Contains(edge.ToId))) &&
                !verifiedEdges.Contains(edge.Id)) throw Invalid();
        }
        if (!hierarchy.Instances.SequenceEqual(instances.OrderBy(row => row.InstancePathId, StringComparer.Ordinal)) ||
            !hierarchy.PortBindings.SequenceEqual(bindings.OrderBy(row => row.InstancePathId, StringComparer.Ordinal)
                .ThenBy(row => row.PortId, StringComparer.Ordinal)) ||
            !hierarchy.Channels.SequenceEqual(channels.OrderBy(row => row.InstancePathId, StringComparer.Ordinal)
                .ThenBy(row => row.LogicalNodeId, StringComparer.Ordinal))) throw Invalid();
    }

    internal static StudioHierarchy Freeze(StudioHierarchy hierarchy) => hierarchy with
    {
        Instances = Array.AsReadOnly(hierarchy.Instances.ToArray()),
        PortBindings = Array.AsReadOnly(hierarchy.PortBindings.ToArray()),
        Channels = Array.AsReadOnly(hierarchy.Channels.ToArray())
    };
}
