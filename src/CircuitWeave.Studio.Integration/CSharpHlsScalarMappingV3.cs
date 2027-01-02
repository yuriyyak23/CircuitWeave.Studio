using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record FixedMappingRow(string? InstancePathId, string LogicalNodeId, string FileId,
    int SpanStart, int SpanLength, string SourceSha256, string PhysicalResourceId, string? PortId,
    string BackingId, string? MemoryVersionId, string SelectionId, string TimingUnit,
    int StartCycle, int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? PhysicalNodeId { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RootId { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? CertifiedResourceId { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public int? CertifiedResourceInstance { get; internal init; }
}

public sealed record FixedMappingObservation(string Sha256, string RequestSha256, string SnapshotSha256,
    string BirSha256, string CertificateSha256, IReadOnlyList<FixedMappingRow> Rows)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public string? MaterializedInstancePathId { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? MaterializedHwirSha256 { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? ReportedInstancePathId { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal string? ReportedHwirSha256 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool IsV4 { get; init; }
    internal IReadOnlyList<FixedMappingRootOutput> RootOutputs { get; init; } = [];
}

internal sealed record FixedMappingRootOutput(string Port, string Driver, string Signal);

internal sealed record FixedMappingSourcePin(string RootId, string FileId, string SourceSha256,
    int DeclarationStart, int DeclarationEnd);

internal static class CSharpHlsScalarMappingV3
{
    // The caller supplies independently pinned stage hashes, source declarations,
    // retained certificate and canonical HWIR from the same admitted publication.
    internal static FixedMappingObservation ReadPublishedV4(JsonElement composition, string sha256,
        string request, string snapshot, string bir, string architectureStageSha256, string scheduleStageSha256,
        IReadOnlyList<FixedMappingSourcePin> approvedRoots, JsonElement retainedCertificate,
        JsonElement canonicalHwir, string hwirSha256)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Published fixed mapping differs from its retained certificate or HWIR.");
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        Require(sha256.Length == 64 && sha256.All(char.IsAsciiHexDigitLower) &&
            Hash(Encoding.UTF8.GetBytes(composition.GetRawText())) == sha256 &&
            Hash(Encoding.UTF8.GetBytes(canonicalHwir.GetRawText())) == hwirSha256);
        FixedMappingObservation? observed = ReadV4(composition, sha256, request, snapshot, bir,
            new[] { "", "", architectureStageSha256, scheduleStageSha256 }, approvedRoots);
        Require(observed is not null && observed.ReportedHwirSha256 == hwirSha256 &&
            observed.ReportedInstancePathId is not null);
        Require(JsonElement.DeepEquals(retainedCertificate, composition.GetProperty("certificate")));
        Require(canonicalHwir.GetProperty("domain").ValueEquals("CircuitWeave/HWIR/canonical/v1") &&
            canonicalHwir.GetProperty("schemaVersion").ValueEquals("hwir/v0.1"));
        string? top = canonicalHwir.GetProperty("topModule").GetString();
        JsonElement modules = canonicalHwir.GetProperty("modules");
        Require(!string.IsNullOrWhiteSpace(top) && modules.GetArrayLength() == 1);
        JsonElement module = modules[0];
        Require(module.GetProperty("id").ValueEquals(top!) && module.GetProperty("instances").GetArrayLength() == 0);
        Dictionary<string, JsonElement> nodes = module.GetProperty("nodes").EnumerateArray().ToDictionary(
            n => n.GetProperty("id").GetString()!, StringComparer.Ordinal);
        foreach (JsonElement operation in composition.GetProperty("bindings").GetProperty("operations").EnumerateArray())
        {
            string? physicalNode = operation.GetProperty("physicalNode").GetString();
            Require(!string.IsNullOrWhiteSpace(physicalNode) && nodes.TryGetValue(physicalNode, out JsonElement node) &&
                node.GetProperty("kind").GetString() is "op" or "mux" or "romRead");
        }
        Dictionary<string, JsonElement> ports = module.GetProperty("ports").EnumerateArray().ToDictionary(
            p => p.GetProperty("name").GetString()!, StringComparer.Ordinal);
        foreach (FixedMappingRootOutput output in observed!.RootOutputs)
            Require(ports.TryGetValue(output.Port, out JsonElement port) && port.GetProperty("direction").ValueEquals("Output") &&
                nodes.TryGetValue(output.Driver, out JsonElement driver) && driver.GetProperty("kind").ValueEquals("drive") &&
                driver.GetProperty("outputPort").ValueEquals(output.Port) && driver.GetProperty("value").ValueEquals(output.Signal) &&
                nodes.TryGetValue(output.Signal, out JsonElement register) && register.GetProperty("kind").ValueEquals("register"));
        string pathId = "instance-path:" + Hash(JsonSerializer.SerializeToUtf8Bytes(new[] { top }));
        Require(pathId == observed.ReportedInstancePathId);
        return observed with { MaterializedInstancePathId = pathId, MaterializedHwirSha256 = hwirSha256 };
    }

    internal static FixedMappingObservation? Read(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<string> keys,
        IReadOnlyList<FixedMappingSourcePin> approvedRoots) =>
        ReadCore(composition, sha256, request, snapshot, bir, keys,
            approvedRoots ?? throw new ArgumentNullException(nameof(approvedRoots)), false);

    // Historical inspection can verify the retained mapping structure, but
    // lacks the live request and schedule bytes that pin source provenance.
    internal static FixedMappingObservation? ReadHistorical(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<string> keys) =>
        ReadCore(composition, sha256, request, snapshot, bir, keys, null, false);

    internal static FixedMappingObservation? ReadV4(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<string> keys,
        IReadOnlyList<FixedMappingSourcePin> approvedRoots) =>
        ReadCore(composition, sha256, request, snapshot, bir, keys, approvedRoots, true);

    internal static FixedMappingObservation? ReadHistoricalV4(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<string> keys) =>
        ReadCore(composition, sha256, request, snapshot, bir, keys, null, true);

    private static FixedMappingObservation? ReadCore(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<string> keys,
        IReadOnlyList<FixedMappingSourcePin>? approvedRoots, bool v4)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Invalid fixed mapping v3 identity or assignment.");
        }
        static string Text(JsonElement row, string name)
        {
            string? value = row.GetProperty(name).GetString();
            return value is { Length: > 0 and <= 256 } && value.Trim() == value && !value.Any(char.IsControl)
                ? value : throw new InvalidDataException("Invalid fixed mapping field " + name);
        }
        static string Pin(JsonElement row, string name)
        {
            string value = Text(row, name);
            Require(value.Length == 64 && value.All(char.IsAsciiHexDigitLower));
            return value;
        }
        static void Fields(JsonElement row, params string[] names)
        {
            Require(row.ValueKind == JsonValueKind.Object &&
                row.EnumerateObject().Count() == names.Length &&
                row.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(names));
        }
        if (Text(composition, "schema") != (v4 ? "circuitweave.fixed-bindings/v4" : "circuitweave.fixed-bindings/v3")) return null;
        string[] topFields = ["schema", "bindings", "roots", "conditionalUnits", "scope", "requestSha256",
            "snapshotSha256", "birSha256", "certificateSha256", "certificate", "mappings"];
        Fields(composition, v4 ? [.. topFields, "hwirSha256", "instancePathId"] : topFields);
        string? hwirPin = null, pathPin = null;
        if (v4)
        {
            JsonElement hwir = composition.GetProperty("hwirSha256");
            JsonElement path = composition.GetProperty("instancePathId");
            Require((hwir.ValueKind == JsonValueKind.Null) == (path.ValueKind == JsonValueKind.Null));
            if (hwir.ValueKind != JsonValueKind.Null)
            {
                hwirPin = Pin(composition, "hwirSha256");
                pathPin = Text(composition, "instancePathId");
                const string prefix = "instance-path:";
                Require(pathPin.StartsWith(prefix, StringComparison.Ordinal) && pathPin.Length == prefix.Length + 64 &&
                    pathPin[prefix.Length..].All(char.IsAsciiHexDigitLower));
            }
        }
        Require(Text(composition, "scope") == "StandaloneScalarRoots" &&
            Pin(composition, "requestSha256") == request && Pin(composition, "snapshotSha256") == snapshot &&
            Pin(composition, "birSha256") == bir);
        JsonElement certificate = composition.GetProperty("certificate");
        Fields(certificate, "problemDigest", "assignments");
        string certificatePin = Pin(composition, "certificateSha256");
        Require(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(certificate.GetRawText()))) == certificatePin);
        JsonElement bindings = composition.GetProperty("bindings");
        Fields(bindings, "architectureStageSha256", "scheduleStageSha256", "problemDigest", "latencyEnabledEdges",
            "initiationIntervalEnabledEdges", "clock", "reset", "enable", "dedicatedForwarding", "operations",
            "dependencies", "forwarding", "outputValues");
        Require(keys.Count >= 4 && Pin(bindings, "architectureStageSha256") == keys[2] &&
            Pin(bindings, "scheduleStageSha256") == keys[3] &&
            Pin(certificate, "problemDigest") == Pin(bindings, "problemDigest"));
        Dictionary<string, JsonElement> operations = bindings.GetProperty("operations").EnumerateArray()
            .ToDictionary(op => Text(op, "operationId"), StringComparer.Ordinal);
        Dictionary<string, JsonElement> assignments = certificate.GetProperty("assignments").EnumerateArray()
            .ToDictionary(a => Text(a, "operationId"), StringComparer.Ordinal);
        Require(assignments.Count == operations.Count);
        Dictionary<string, JsonElement> operationsByLogicalValue = v4
            ? operations.Values.ToDictionary(op => Text(op, "logicalValue"), StringComparer.Ordinal)
            : new(StringComparer.Ordinal);
        JsonElement dependencies = bindings.GetProperty("dependencies");
        JsonElement roots = composition.GetProperty("roots");
        JsonElement mappings = composition.GetProperty("mappings");
        Require(roots.GetArrayLength() is >= 1 and <= 16 &&
            (approvedRoots is null || roots.GetArrayLength() == approvedRoots.Count) &&
            mappings.GetArrayLength() == roots.EnumerateArray().Sum(root => root.GetProperty("operations").GetArrayLength()));
        HashSet<string> seenRoots = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> seenPorts = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> seenDrivers = new HashSet<string>(StringComparer.Ordinal);
        JsonElement outputValues = bindings.GetProperty("outputValues");
        Require(outputValues.GetArrayLength() == roots.GetArrayLength());
        int pipelineLatency = bindings.GetProperty("latencyEnabledEdges").GetInt32();
        Require(pipelineLatency is >= 1 and <= 64);
        Dictionary<string, JsonElement> forwarding = bindings.GetProperty("forwarding").EnumerateArray()
            .ToDictionary(r => Text(r, "id"), StringComparer.Ordinal);
        HashSet<(string, string)> seenNodes = new HashSet<(string, string)>();
        HashSet<string> seenOperations = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, (string Selector, bool Side, string Result)> arms = new Dictionary<string, (string Selector, bool Side, string Result)>(StringComparer.Ordinal);
        HashSet<string> derivedRouteOperations = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement unit in composition.GetProperty("conditionalUnits").EnumerateArray())
        {
            string selector = Text(unit, "selectorValue"), result = Text(unit, "resultValue");
            Require(arms.TryAdd(Text(unit, "trueValue"), (selector, true, result)) &&
                arms.TryAdd(Text(unit, "falseValue"), (selector, false, result)));
            if (v4)
            {
                Fields(unit, "resourceId", "opcode", "trueValue", "falseValue", "selectorValue", "operands",
                    "resultValue", "delayPicoseconds", "resultLatencyCycles", "occupancyCycles", "issueIntervalCycles", "capacity");
                int latency = unit.GetProperty("resultLatencyCycles").GetInt32();
                JsonElement operands = unit.GetProperty("operands");
                Require(operands.ValueKind == JsonValueKind.Array && latency >= 0);
                HashSet<int> slots = new HashSet<int>();
                foreach (JsonElement operand in operands.EnumerateArray())
                {
                    Fields(operand, "slot", "inputMux", "trueInput", "falseInput");
                    int slot = operand.GetProperty("slot").GetInt32();
                    string inputMux = Text(operand, "inputMux");
                    Text(operand, "trueInput");
                    Text(operand, "falseInput");
                    Require(slot is >= 0 and <= 1 && slots.Add(slot) &&
                        operationsByLogicalValue.TryGetValue(inputMux, out _) &&
                        operationsByLogicalValue.TryGetValue(result, out _));
                    JsonElement route = operationsByLogicalValue[inputMux];
                    JsonElement combined = operationsByLogicalValue[result];
                    string signature = Text(route, "signature");
                    int open = signature.IndexOf('('), close = signature.LastIndexOf(')');
                    string routeType = open > 7 && close == signature.Length - 1 ? signature[7..open] : "";
                    string[] types = open > 7 && close == signature.Length - 1
                        ? signature[(open + 1)..close].Split(',') : [];
                    string routeId = Text(route, "operationId"), combinedId = Text(combined, "operationId");
                    JsonElement routeAssignment = assignments[routeId];
                    JsonElement routeIssue = route.GetProperty("issue");
                    JsonElement routeUnit = route.GetProperty("unit");
                    int routeStart = routeIssue.GetProperty("startCycle").GetInt32();
                    int routeLatency = routeUnit.GetProperty("resultLatency").GetInt32();
                    int combinedStart = combined.GetProperty("issue").GetProperty("startCycle").GetInt32();
                    Require(signature.StartsWith("Select:", StringComparison.Ordinal) &&
                        routeId != combinedId &&
                        types.Length == 3 && types[0] == "bool" && types[1] == types[2] &&
                        routeType == types[1] && Text(route, "logicalValue") == inputMux &&
                        Text(combined.GetProperty("unit"), "resourceId") == Text(unit, "resourceId") &&
                        combined.GetProperty("unit").GetProperty("resultLatency").GetInt32() == latency &&
                        Text(route, "physicalNode").Length > 0 &&
                        routeStart >= 0 && routeLatency >= 0 && combinedStart >= 0 &&
                        (long)routeStart + routeLatency <= combinedStart &&
                        Text(routeIssue, "operationId") == routeId && JsonElement.DeepEquals(routeIssue, routeAssignment) &&
                        Text(routeAssignment, "resourceId") == Text(routeUnit, "resourceId") &&
                        route.GetProperty("readyCycle").GetInt64() == (long)routeStart + routeLatency &&
                        dependencies.EnumerateArray().Count(dependency => Text(dependency, "producerId") == routeId &&
                            Text(dependency, "consumerId") == combinedId &&
                            dependency.GetProperty("kind").GetInt32() == 0 &&
                            dependency.GetProperty("minimumSeparationCycles").GetInt32() == routeLatency &&
                            dependency.GetProperty("iterationDistance").GetInt32() == 0) == 1 &&
                        derivedRouteOperations.Add(routeId));
                }
            }
        }
        List<FixedMappingRow> rows = new List<FixedMappingRow>();
        List<FixedMappingRootOutput> rootOutputs = new List<FixedMappingRootOutput>();
        int rootIndex = 0;
        foreach (JsonElement root in roots.EnumerateArray())
        {
            JsonElement rootInterface = root.GetProperty("interface");
            string rootId = Text(rootInterface, "rootId");
            string port = Text(rootInterface.GetProperty("output"), "name");
            string driver = Text(root, "outputDriver"), signal = Text(root, "outputSignal");
            // FixedPipelinePlan forwards every output to the common commit edge.
            // Shared forwarding can legitimately give several roots the same signal.
            Require(seenPorts.Add(port) && seenDrivers.Add(driver) &&
                signal == outputValues[rootIndex].GetString() && forwarding.TryGetValue(signal, out JsonElement outputRegister) &&
                outputRegister.GetProperty("boundary").GetInt32() == pipelineLatency - 1);
            rootOutputs.Add(new(port, driver, signal));
            FixedMappingSourcePin? expected = approvedRoots?[rootIndex];
            Require((expected is null || rootId == expected.RootId) && seenRoots.Add(rootId));
            string scope = roots.GetArrayLength() == 1 ? "" : FormattableString.Invariant($"res{rootIndex}_");
            rootIndex++;
            foreach (JsonElement op in root.GetProperty("operations").EnumerateArray())
            {
                Require(rows.Count < mappings.GetArrayLength());
                string scheduled = Text(op, "scheduledOperationId"), source = Text(op, "sourceOperationId");
                seenOperations.Add(scheduled);
                Require(seenNodes.Add((rootId, source)));
                JsonElement bound = operations[scheduled];
                JsonElement assignment = assignments[scheduled];
                JsonElement unit = bound.GetProperty("unit");
                JsonElement issue = bound.GetProperty("issue");
                string sourceValue = scope + Text(op, "sourceValueId");
                JsonElement selector = op.GetProperty("selector");
                JsonElement selectedWhen = op.GetProperty("selectedWhen");
                if (arms.Remove(sourceValue, out (string Selector, bool Side, string Result) arm))
                    Require(selector.ValueKind == JsonValueKind.String && Text(op, "selector") == arm.Selector &&
                        selectedWhen.GetBoolean() == arm.Side && Text(bound, "logicalValue") == arm.Result);
                else
                    Require(selector.ValueKind == JsonValueKind.Null && selectedWhen.ValueKind == JsonValueKind.Null &&
                        Text(bound, "logicalValue") == sourceValue);
                JsonElement mapping = mappings[rows.Count];
                string[] rowFields = ["instancePathId", "logicalNodeId", "sourceOrigin", "physicalResourceId", "portId",
                    "backingId", "memoryVersionId", "selectionId", "timingUnit", "startCycle", "latencyCycles",
                    "occupancyCycles", "issueIntervalCycles"];
                Fields(mapping, v4 ? [.. rowFields, "rootId", "physicalNodeId", "certifiedResourceId", "certifiedResourceInstance"] : rowFields);
                string physicalNode = Text(bound, "physicalNode");
                Require((v4 ? mapping.GetProperty("instancePathId").GetString() == pathPin &&
                    Text(mapping, "rootId") == rootId && Text(mapping, "physicalNodeId") == physicalNode
                    : Text(mapping, "instancePathId") == rootId) && Text(mapping, "selectionId") == rootId &&
                    Text(mapping, "logicalNodeId") == source && physicalNode == Text(op, "physicalNode") &&
                    Text(issue, "operationId") == scheduled && JsonElement.DeepEquals(issue, assignment));
                JsonElement origin = mapping.GetProperty("sourceOrigin");
                Fields(origin, "fileId", "spanStart", "spanLength", "sourceSha256");
                string file = Text(origin, "fileId"), sourcePin = Pin(origin, "sourceSha256");
                int span = origin.GetProperty("spanStart").GetInt32(), length = origin.GetProperty("spanLength").GetInt32();
                string resource = Text(unit, "resourceId");
                int lane = unit.GetProperty("instance").GetInt32(), start = issue.GetProperty("startCycle").GetInt32(),
                    latency = unit.GetProperty("resultLatency").GetInt32(), occupancy = unit.GetProperty("occupancy").GetInt32(),
                    interval = unit.GetProperty("issueInterval").GetInt32();
                long end = (long)span + length;
                string certifiedResource = v4 ? Text(mapping, "certifiedResourceId") : resource;
                int certifiedLane = v4 ? mapping.GetProperty("certifiedResourceInstance").GetInt32() : lane;
                Require((expected is null || file == expected.FileId && sourcePin == expected.SourceSha256 &&
                    span >= expected.DeclarationStart && end <= expected.DeclarationEnd) &&
                    span >= 0 && length > 0 && end <= int.MaxValue &&
                    lane >= 0 && lane < unit.GetProperty("capacity").GetInt32() && start >= 0 && latency >= 0 &&
                    occupancy > 0 && interval > 0 && unit.GetProperty("feasible").GetBoolean() &&
                    bound.GetProperty("readyCycle").GetInt64() == (long)start + latency &&
                    Text(assignment, "resourceId") == certifiedResource && assignment.GetProperty("resourceInstance").GetInt32() == certifiedLane &&
                    certifiedLane >= 0 && certifiedLane < unit.GetProperty("capacity").GetInt32() &&
                    certifiedResource == resource &&
                    assignment.GetProperty("startCycle").GetInt32() == start &&
                    Text(mapping, "physicalResourceId") == FormattableString.Invariant($"{resource}#{lane}") &&
                    Text(mapping, "backingId") == resource && mapping.GetProperty("portId").ValueKind == JsonValueKind.Null &&
                    mapping.GetProperty("memoryVersionId").ValueKind == JsonValueKind.Null &&
                    Text(mapping, "timingUnit") == "enabledEdges" &&
                    mapping.GetProperty("startCycle").GetInt32() == start &&
                    mapping.GetProperty("latencyCycles").GetInt32() == latency &&
                    mapping.GetProperty("occupancyCycles").GetInt32() == occupancy &&
                    mapping.GetProperty("issueIntervalCycles").GetInt32() == interval);
                rows.Add(new(v4 ? pathPin : rootId, source, file, span, length, sourcePin, Text(mapping, "physicalResourceId"),
                    null, resource, null, rootId, "enabledEdges", start, latency, occupancy, interval)
                    { PhysicalNodeId = physicalNode, RootId = rootId, CertifiedResourceId = certifiedResource,
                        CertifiedResourceInstance = certifiedLane });
            }
        }
        Require(arms.Count == 0 && rows.Count == mappings.GetArrayLength() &&
            (v4 ? seenOperations.Concat(derivedRouteOperations).ToHashSet(StringComparer.Ordinal).SetEquals(operations.Keys) &&
                !seenOperations.Overlaps(derivedRouteOperations) &&
                derivedRouteOperations.Count == composition.GetProperty("conditionalUnits").EnumerateArray()
                    .Sum(unit => unit.GetProperty("operands").GetArrayLength())
                : seenOperations.SetEquals(operations.Keys)));
        if (v4)
        {
            // A shared physical node must have one direct, independently issued representative.
            // Every alias must agree with that representative's actual timing and certified class.
            JsonElement[] all = bindings.GetProperty("operations").EnumerateArray().ToArray();
            Dictionary<string, JsonElement> byLogical = all.ToDictionary(op => Text(op, "logicalValue"), StringComparer.Ordinal);
            HashSet<(string Resource, int Instance)> slots = new HashSet<(string Resource, int Instance)>();
            foreach (JsonElement op in all)
            {
                string logical = Text(op, "logicalValue"), physical = Text(op, "physicalNode");
                JsonElement issue = op.GetProperty("issue");
                JsonElement unit = op.GetProperty("unit");
                Require(byLogical.TryGetValue(physical, out JsonElement rep) && Text(rep, "physicalNode") == physical);
                JsonElement repIssue = rep.GetProperty("issue");
                JsonElement repUnit = rep.GetProperty("unit");
                JsonElement assignment = assignments[Text(op, "operationId")];
                Require(Text(assignment, "resourceId") == Text(unit, "resourceId"));
                JsonElement repAssignment = assignments[Text(rep, "operationId")];
                int certifiedInstance = assignment.GetProperty("resourceInstance").GetInt32();
                int issueStart = issue.GetProperty("startCycle").GetInt32();
                Require(Text(assignment, "resourceId") == Text(unit, "resourceId") && issueStart >= 0 &&
                    Text(issue, "operationId") == Text(op, "operationId") && JsonElement.DeepEquals(issue, assignment) &&
                    op.GetProperty("readyCycle").GetInt64() == (long)issueStart + unit.GetProperty("resultLatency").GetInt32() &&
                    JsonElement.DeepEquals(unit, repUnit) &&
                    issue.GetProperty("startCycle").GetInt32() == repIssue.GetProperty("startCycle").GetInt32() &&
                    op.GetProperty("readyCycle").GetInt64() == rep.GetProperty("readyCycle").GetInt64() &&
                    Text(assignment, "resourceId") == Text(repAssignment, "resourceId") &&
                    certifiedInstance >= 0 && certifiedInstance < unit.GetProperty("capacity").GetInt32() &&
                    slots.Add((Text(assignment, "resourceId"), certifiedInstance)));
                if (logical == physical)
                {
                    Require(certifiedInstance == unit.GetProperty("instance").GetInt32());
                }
                if (derivedRouteOperations.Contains(Text(op, "operationId")))
                    Require(logical != physical || Text(op, "signature").StartsWith("Select:", StringComparison.Ordinal));
            }
        }
        return new(sha256, request, snapshot, bir, certificatePin, rows.AsReadOnly())
        { RootOutputs = rootOutputs.AsReadOnly(), ReportedHwirSha256 = hwirPin, ReportedInstancePathId = pathPin, IsV4 = v4 };
    }
}


