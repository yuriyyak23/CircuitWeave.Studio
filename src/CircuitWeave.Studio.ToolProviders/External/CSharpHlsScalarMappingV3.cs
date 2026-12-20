using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Studio.ToolProviders.External;

public sealed record FixedMappingRow(string InstancePathId, string LogicalNodeId, string FileId,
    int SpanStart, int SpanLength, string SourceSha256, string PhysicalResourceId, string? PortId,
    string BackingId, string? MemoryVersionId, string SelectionId, string TimingUnit,
    int StartCycle, int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);

public sealed record FixedMappingObservation(string Sha256, string RequestSha256, string SnapshotSha256,
    string BirSha256, string CertificateSha256, IReadOnlyList<FixedMappingRow> Rows);

internal sealed record FixedMappingSourcePin(string RootId, string FileId, string SourceSha256,
    int DeclarationStart, int DeclarationEnd);

internal static class CSharpHlsScalarMappingV3
{
    internal static FixedMappingObservation? Read(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<CSharpHlsStageKey> keys,
        IReadOnlyList<FixedMappingSourcePin> approvedRoots) =>
        ReadCore(composition, sha256, request, snapshot, bir, keys,
            approvedRoots ?? throw new ArgumentNullException(nameof(approvedRoots)));

    // Historical inspection can verify the retained mapping structure, but
    // lacks the live request and schedule bytes that pin source provenance.
    internal static FixedMappingObservation? ReadHistorical(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<CSharpHlsStageKey> keys) =>
        ReadCore(composition, sha256, request, snapshot, bir, keys, null);

    private static FixedMappingObservation? ReadCore(JsonElement composition, string sha256, string request,
        string snapshot, string bir, IReadOnlyList<CSharpHlsStageKey> keys,
        IReadOnlyList<FixedMappingSourcePin>? approvedRoots)
    {
        static void Require(bool ok)
        {
            if (!ok) throw new InvalidDataException("Invalid fixed mapping v3 identity or assignment.");
        }
        static string Text(JsonElement row, string name)
        {
            var value = row.GetProperty(name).GetString();
            return value is { Length: > 0 and <= 256 } && value.Trim() == value && !value.Any(char.IsControl)
                ? value : throw new InvalidDataException("Invalid fixed mapping field " + name);
        }
        static string Pin(JsonElement row, string name)
        {
            var value = Text(row, name);
            Require(value.Length == 64 && value.All(char.IsAsciiHexDigitLower));
            return value;
        }
        static void Fields(JsonElement row, params string[] names)
        {
            Require(row.ValueKind == JsonValueKind.Object &&
                row.EnumerateObject().Count() == names.Length &&
                row.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(names));
        }
        if (Text(composition, "schema") != "circuitweave.fixed-bindings/v3") return null;
        Fields(composition, "schema", "bindings", "roots", "conditionalUnits", "scope", "requestSha256",
            "snapshotSha256", "birSha256", "certificateSha256", "certificate", "mappings");
        Require(Text(composition, "scope") == "StandaloneScalarRoots" &&
            Pin(composition, "requestSha256") == request && Pin(composition, "snapshotSha256") == snapshot &&
            Pin(composition, "birSha256") == bir);
        var certificate = composition.GetProperty("certificate");
        Fields(certificate, "problemDigest", "assignments");
        string certificatePin = Pin(composition, "certificateSha256");
        Require(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(certificate.GetRawText()))) == certificatePin);
        var bindings = composition.GetProperty("bindings");
        Fields(bindings, "architectureStageSha256", "scheduleStageSha256", "problemDigest", "latencyEnabledEdges",
            "initiationIntervalEnabledEdges", "clock", "reset", "enable", "dedicatedForwarding", "operations",
            "dependencies", "forwarding", "outputValues");
        Require(keys.Count >= 4 && Pin(bindings, "architectureStageSha256") == keys[2].Sha256 &&
            Pin(bindings, "scheduleStageSha256") == keys[3].Sha256 &&
            Pin(certificate, "problemDigest") == Pin(bindings, "problemDigest"));
        var operations = bindings.GetProperty("operations").EnumerateArray()
            .ToDictionary(op => Text(op, "operationId"), StringComparer.Ordinal);
        var assignments = certificate.GetProperty("assignments").EnumerateArray()
            .ToDictionary(a => Text(a, "operationId"), StringComparer.Ordinal);
        Require(assignments.Count == operations.Count);
        var roots = composition.GetProperty("roots");
        var mappings = composition.GetProperty("mappings");
        Require(roots.GetArrayLength() is >= 1 and <= 16 &&
            (approvedRoots is null || roots.GetArrayLength() == approvedRoots.Count) &&
            mappings.GetArrayLength() == roots.EnumerateArray().Sum(root => root.GetProperty("operations").GetArrayLength()));
        var seenRoots = new HashSet<string>(StringComparer.Ordinal);
        var seenNodes = new HashSet<(string, string)>();
        var seenOperations = new HashSet<string>(StringComparer.Ordinal);
        var arms = new Dictionary<string, (string Selector, bool Side, string Result)>(StringComparer.Ordinal);
        foreach (var unit in composition.GetProperty("conditionalUnits").EnumerateArray())
        {
            string selector = Text(unit, "selectorValue"), result = Text(unit, "resultValue");
            Require(arms.TryAdd(Text(unit, "trueValue"), (selector, true, result)) &&
                arms.TryAdd(Text(unit, "falseValue"), (selector, false, result)));
        }
        var rows = new List<FixedMappingRow>();
        int rootIndex = 0;
        foreach (var root in roots.EnumerateArray())
        {
            string rootId = Text(root.GetProperty("interface"), "rootId");
            FixedMappingSourcePin? expected = approvedRoots?[rootIndex];
            Require((expected is null || rootId == expected.RootId) && seenRoots.Add(rootId));
            string scope = roots.GetArrayLength() == 1 ? "" : FormattableString.Invariant($"res{rootIndex}_");
            rootIndex++;
            foreach (var op in root.GetProperty("operations").EnumerateArray())
            {
                Require(rows.Count < mappings.GetArrayLength());
                string scheduled = Text(op, "scheduledOperationId"), source = Text(op, "sourceOperationId");
                seenOperations.Add(scheduled);
                Require(seenNodes.Add((rootId, source)));
                var bound = operations[scheduled];
                var assignment = assignments[scheduled];
                var unit = bound.GetProperty("unit");
                var issue = bound.GetProperty("issue");
                string sourceValue = scope + Text(op, "sourceValueId");
                var selector = op.GetProperty("selector");
                var selectedWhen = op.GetProperty("selectedWhen");
                if (arms.Remove(sourceValue, out var arm))
                    Require(selector.ValueKind == JsonValueKind.String && Text(op, "selector") == arm.Selector &&
                        selectedWhen.GetBoolean() == arm.Side && Text(bound, "logicalValue") == arm.Result);
                else
                    Require(selector.ValueKind == JsonValueKind.Null && selectedWhen.ValueKind == JsonValueKind.Null &&
                        Text(bound, "logicalValue") == sourceValue);
                var mapping = mappings[rows.Count];
                Fields(mapping, "instancePathId", "logicalNodeId", "sourceOrigin", "physicalResourceId", "portId",
                    "backingId", "memoryVersionId", "selectionId", "timingUnit", "startCycle", "latencyCycles",
                    "occupancyCycles", "issueIntervalCycles");
                Require(Text(mapping, "instancePathId") == rootId && Text(mapping, "selectionId") == rootId &&
                    Text(mapping, "logicalNodeId") == source && Text(bound, "physicalNode") == Text(op, "physicalNode") &&
                    Text(issue, "operationId") == scheduled && JsonElement.DeepEquals(issue, assignment));
                var origin = mapping.GetProperty("sourceOrigin");
                Fields(origin, "fileId", "spanStart", "spanLength", "sourceSha256");
                string file = Text(origin, "fileId"), sourcePin = Pin(origin, "sourceSha256");
                int span = origin.GetProperty("spanStart").GetInt32(), length = origin.GetProperty("spanLength").GetInt32();
                string resource = Text(unit, "resourceId");
                int lane = unit.GetProperty("instance").GetInt32(), start = issue.GetProperty("startCycle").GetInt32(),
                    latency = unit.GetProperty("resultLatency").GetInt32(), occupancy = unit.GetProperty("occupancy").GetInt32(),
                    interval = unit.GetProperty("issueInterval").GetInt32();
                long end = (long)span + length;
                Require((expected is null || file == expected.FileId && sourcePin == expected.SourceSha256 &&
                    span >= expected.DeclarationStart && end <= expected.DeclarationEnd) &&
                    span >= 0 && length > 0 && end <= int.MaxValue &&
                    lane >= 0 && lane < unit.GetProperty("capacity").GetInt32() && start >= 0 && latency >= 0 &&
                    occupancy > 0 && interval > 0 && unit.GetProperty("feasible").GetBoolean() &&
                    bound.GetProperty("readyCycle").GetInt64() == (long)start + latency &&
                    Text(assignment, "resourceId") == resource && assignment.GetProperty("resourceInstance").GetInt32() == lane &&
                    assignment.GetProperty("startCycle").GetInt32() == start &&
                    Text(mapping, "physicalResourceId") == FormattableString.Invariant($"{resource}#{lane}") &&
                    Text(mapping, "backingId") == resource && mapping.GetProperty("portId").ValueKind == JsonValueKind.Null &&
                    mapping.GetProperty("memoryVersionId").ValueKind == JsonValueKind.Null &&
                    Text(mapping, "timingUnit") == "enabledEdges" &&
                    mapping.GetProperty("startCycle").GetInt32() == start &&
                    mapping.GetProperty("latencyCycles").GetInt32() == latency &&
                    mapping.GetProperty("occupancyCycles").GetInt32() == occupancy &&
                    mapping.GetProperty("issueIntervalCycles").GetInt32() == interval);
                rows.Add(new(rootId, source, file, span, length, sourcePin, Text(mapping, "physicalResourceId"),
                    null, resource, null, rootId, "enabledEdges", start, latency, occupancy, interval));
            }
        }
        Require(arms.Count == 0 && rows.Count == mappings.GetArrayLength() && seenOperations.SetEquals(operations.Keys));
        return new(sha256, request, snapshot, bir, certificatePin, rows.AsReadOnly());
    }
}


