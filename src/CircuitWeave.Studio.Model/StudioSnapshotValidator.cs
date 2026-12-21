using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Model;

/// <summary>
/// Structural graph checks only. Neither a digest nor a claimed status is an
/// independently authenticated Golden-to-RTL proof or a provenance admission.
/// </summary>
public static class StudioSnapshotValidator
{
    public static IReadOnlyList<string> Validate(StudioGraphSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        List<string> errors = new List<string>();
        void Error(string message)
        {
            if (errors.Count < 64) errors.Add(message);
        }

        if (snapshot.SchemaVersion is not (StudioContractVersions.Graph or StudioContractVersions.GraphV2))
            Error("Unsupported graph schema.");
        if (snapshot.SchemaVersion == StudioContractVersions.Graph && snapshot.Hierarchy is not null)
            Error("Graph v1 cannot contain hierarchy.");
        if (snapshot.SchemaVersion == StudioContractVersions.GraphV2 &&
            (snapshot.Hierarchy is not { Scope: "StructuralOnly" } hierarchy ||
             !ValidText(hierarchy.TopInstancePathId, 256) ||
             hierarchy.Instances is not { Count: > 0 and <= 4096 } ||
             hierarchy.PortBindings is not { Count: <= 65536 } || hierarchy.Channels is not { Count: <= 65536 }))
            Error("Graph v2 requires bounded structural hierarchy.");
        else if (snapshot.SchemaVersion == StudioContractVersions.GraphV2 && snapshot.Hierarchy is { } validHierarchy &&
            !ValidHierarchy(validHierarchy, snapshot.TopModuleId, cancellationToken))
            Error("Graph hierarchy has invalid occurrence, port, or channel identities.");
        if (!ValidText(snapshot.SnapshotId, 256))
            Error("SnapshotId must be nonempty and bounded.");
        if (!ValidText(snapshot.TopModuleId, 256))
            Error("TopModuleId must be nonempty and bounded.");
        if (!ValidText(snapshot.Title, 4096))
            Error("Title must be nonempty and bounded.");

        // A JSON declaration has no authority to attest itself. External gates
        // are not part of this package, even if verificationDigest is present.
        if (snapshot.Trust is StudioDocumentTrust.VerifiedEvidence or
                              StudioDocumentTrust.ProvenanceValidated)
            Error("Unqualified: structural JSON cannot establish attested provenance or VerifiedEvidence.");
        if (!Enum.IsDefined(snapshot.Trust))
            Error("Unknown document trust value.");
        if (snapshot.Notice is { } notice && !SafeContent(notice, 16_384))
            Error("Notice contains unsafe Unicode or exceeds its limit.");
        if (snapshot.Provenance is { } provenance &&
            new[] { provenance.SourceDigest, provenance.BindingsLockDigest,
                provenance.HwirDigest, provenance.RtlDigest, provenance.ToolchainDigest,
                provenance.VerificationDigest }
                .Any(value => value is not null && !SafeContent(value, 256)))
            Error("Provenance contains unsafe Unicode or exceeds its limit.");
        if (snapshot.Nodes is null || snapshot.Edges is null)
        {
            Error("Nodes and edges are required.");
            return errors;
        }
        if (snapshot.Nodes.Count > 500_000 || snapshot.Edges.Count > 1_500_000)
        {
            Error("Graph exceeds node/edge limits.");
            return errors;
        }

        Dictionary<string, StudioGraphNode> nodes = new Dictionary<string, StudioGraphNode>(StringComparer.Ordinal);
        int nodeCount = 0;
        foreach (StudioGraphNode? node in snapshot.Nodes)
        {
            if ((++nodeCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (node is null || !ValidText(node.Id, 256))
            {
                Error("Node ID is absent or malformed.");
                continue;
            }
            if (!nodes.TryAdd(node.Id, node))
                Error("Duplicate graph node ID: " + node.Id);
            if (!Enum.IsDefined(node.Kind))
                Error("Unknown graph node kind: " + node.Id);
            if (!SafeContent(node.DisplayName, 4096))
                Error("Invalid node display name: " + node.Id);
            if (node.Width is not null && !ValidWidth(node.Width))
                Error("Invalid node width: " + node.Id);
            if (node.Properties is { Count: > 512 } ||
                node.Properties?.Any(p => !ValidText(p.Key, 256) ||
                    !SafeContent(p.Value, 4096)) == true)
                Error("Invalid node property map: " + node.Id);
            if (node.Source is { } source &&
                (!ValidText(source.Repository, 4096) ||
                 !ValidText(source.Commit, 256) ||
                 !ValidText(source.RelativePath, 4096) ||
                 (source.Symbol is not null && !SafeContent(source.Symbol, 4096)) ||
                 source.Line is <= 0 || source.Column is <= 0))
                Error("Invalid source location: " + node.Id);
        }

        if (!nodes.TryGetValue(snapshot.TopModuleId ?? "", out StudioGraphNode? top) ||
            top.Kind != StudioGraphNodeKind.Module)
            Error("TopModuleId must refer to a Module node.");
        if (top is not null && top.ModuleId is not null)
            Error("Top module must not have a parent.");

        Dictionary<string, string> parents = new Dictionary<string, string>(StringComparer.Ordinal);
        int ownerCount = 0;
        foreach (StudioGraphNode node in nodes.Values)
        {
            if ((++ownerCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (node.ModuleId is null) continue;
            StudioGraphNode? owner = ResolveModule(nodes, node.ModuleId, out bool ambiguous);
            if (ambiguous)
                Error("Ambiguous ModuleId alias: " + node.Id);
            else if (owner is null || owner.Kind != StudioGraphNodeKind.Module ||
                     owner.Id == node.Id)
                Error("ModuleId must reference a distinct Module node: " + node.Id);
            else
                parents.Add(node.Id, owner.Id);
        }

        // A module containment cycle breaks hierarchical navigation. Check it
        // iteratively so adversarial inputs cannot exhaust the C# call stack.
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        int chainCount = 0;
        foreach (string id in parents.Keys)
        {
            if ((++chainCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (visited.Contains(id)) continue;
            HashSet<string> chain = new HashSet<string>(StringComparer.Ordinal);
            string cursor = id;
            int traversed = 0;
            while (parents.TryGetValue(cursor, out string? parent) && !visited.Contains(cursor))
            {
                if ((++traversed & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                if (!chain.Add(cursor))
                {
                    Error("Cyclic module containment: " + cursor);
                    break;
                }
                cursor = parent;
            }
            visited.UnionWith(chain);
        }

        HashSet<string> edgeIds = new HashSet<string>(StringComparer.Ordinal);
        int edgeCount = 0;
        foreach (StudioGraphEdge? edge in snapshot.Edges)
        {
            if ((++edgeCount & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
            if (edge is null || !ValidText(edge.Id, 256))
            {
                Error("Edge ID is absent or malformed.");
                continue;
            }
            if (!edgeIds.Add(edge.Id))
                Error("Duplicate graph edge ID: " + edge.Id);
            if (!Enum.IsDefined(edge.Kind))
                Error("Unknown graph edge kind: " + edge.Id);
            if (edge.Label is { } label && !SafeContent(label, 4096))
                Error("Edge label contains unsafe Unicode or exceeds its limit: " + edge.Id);
            if (!nodes.TryGetValue(edge.FromId ?? "", out StudioGraphNode? from) ||
                !nodes.TryGetValue(edge.ToId ?? "", out _))
            {
                Error("Dangling edge endpoint: " + edge.Id);
                continue;
            }
            if (edge.Kind == StudioGraphEdgeKind.Instantiates &&
                (edge.FromId == edge.ToId ||
                 from.Kind is not (StudioGraphNodeKind.Module or StudioGraphNodeKind.Instance)))
                Error("Invalid instantiation edge: " + edge.Id);
        }
        return errors;
    }

    private static StudioGraphNode? ResolveModule(
        Dictionary<string, StudioGraphNode> nodes, string moduleId,
        out bool ambiguous)
    {
        nodes.TryGetValue(moduleId, out StudioGraphNode? exact);
        // HWIR v0.1 adapter emits bare module ownership IDs while the
        // generated graph nodes are prefixed with "module:".
        nodes.TryGetValue("module:" + moduleId, out StudioGraphNode? prefixed);
        ambiguous = exact is not null && prefixed is not null;
        return ambiguous ? null : exact ?? prefixed;
    }

    private static bool ValidHierarchy(StudioHierarchy hierarchy, string topModuleId, CancellationToken token)
    {
        if (topModuleId is null || !topModuleId.StartsWith("module:", StringComparison.Ordinal)) return false;
        Dictionary<string, StudioHierarchyInstance> instances = new Dictionary<string, StudioHierarchyInstance>(StringComparer.Ordinal);
        string? previous = null;
        foreach (StudioHierarchyInstance? row in hierarchy.Instances)
        {
            token.ThrowIfCancellationRequested();
            if (row is null || !ValidText(row.InstancePathId, 256) || !ValidText(row.ModuleId, 256) ||
                previous is not null && StringComparer.Ordinal.Compare(previous, row.InstancePathId) >= 0 ||
                !instances.TryAdd(row.InstancePathId, row)) return false;
            previous = row.InstancePathId;
        }
        if (!instances.TryGetValue(hierarchy.TopInstancePathId, out StudioHierarchyInstance? root) ||
            root.ParentInstancePathId is not null || root.InstanceId is not null || root.IpBindingId is not null ||
            root.ModuleId != topModuleId[7..]) return false;
        foreach (StudioHierarchyInstance row in instances.Values)
        {
            token.ThrowIfCancellationRequested();
            List<string> segments = new List<string>();
            StudioHierarchyInstance cursor = row;
            while (cursor.ParentInstancePathId is { } parent)
            {
                if (segments.Count >= 127 || !ValidText(cursor.InstanceId, 1024) ||
                    cursor.IpBindingId is not null && !ValidText(cursor.IpBindingId, 256) ||
                    !instances.TryGetValue(parent, out StudioHierarchyInstance? next) || next.IpBindingId is not null) return false;
                segments.Add(cursor.InstanceId!);
                cursor = next;
            }
            if (cursor != root) return false;
            segments.Add(root.ModuleId);
            segments.Reverse();
            if (segments.Any(s => Encoding.UTF8.GetByteCount(s) > 1024) ||
                "instance-path:" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(segments))) !=
                row.InstancePathId) return false;
        }
        if ((long)hierarchy.PortBindings.Count + hierarchy.Channels.Count > 65536) return false;
        (string Path, string Port)? previousPort = null;
        foreach (StudioHierarchyPortBinding? port in hierarchy.PortBindings)
        {
            token.ThrowIfCancellationRequested();
            if (port is null || !ValidText(port.InstancePathId, 256) || !ValidText(port.ParentInstancePathId, 256) ||
                !ValidText(port.PortId, 256) || !ValidText(port.ParentSignalId, 256) ||
                !instances.TryGetValue(port.InstancePathId, out StudioHierarchyInstance? child) ||
                child.ParentInstancePathId != port.ParentInstancePathId ||
                !instances.TryGetValue(port.ParentInstancePathId, out StudioHierarchyInstance? parent) ||
                !IsSignal(port.ParentSignalId, parent.ModuleId) ||
                previousPort is { } pp && Compare(pp, (port.InstancePathId, port.PortId)) >= 0) return false;
            if (child.IpBindingId is not null)
            {
                if (port.Disposition != "ExternalContractUnavailable" || port.Direction is not null ||
                    port.Width is not null || port.Signedness is not null || port.FourState is not null ||
                    port.SignalKind is not null) return false;
            }
            else if (port.Disposition != "Bound" || port.Direction is not ("Input" or "Output" or "InOut") ||
                port.Width is not (>= 1 and <= 1_000_000) || port.Signedness is not ("Unsigned" or "Signed" or "Mixed") ||
                port.FourState is null || port.SignalKind is not ("Data" or "Clock" or "Reset" or "Channel" or "Memory"))
                return false;
            previousPort = (port.InstancePathId, port.PortId);
        }
        (string Path, string Node)? previousChannel = null;
        foreach (StudioHierarchyChannel? channel in hierarchy.Channels)
        {
            token.ThrowIfCancellationRequested();
            if (channel is null || !ValidText(channel.InstancePathId, 256) ||
                !instances.TryGetValue(channel.InstancePathId, out StudioHierarchyInstance? owner) || owner.IpBindingId is not null ||
                !ValidText(channel.LogicalNodeId, 256) || !channel.LogicalNodeId.StartsWith("hwir:" + owner.ModuleId + ":", StringComparison.Ordinal) ||
                !ValidText(channel.ValidSignalId, 256) || !ValidText(channel.ReadySignalId, 256) ||
                !IsSignal(channel.ValidSignalId, owner.ModuleId) || !IsSignal(channel.ReadySignalId, owner.ModuleId) ||
                channel.ValidSignalId == channel.ReadySignalId || !ValidText(channel.ClockDomain, 256) ||
                channel.PayloadWidth is < 1 or > 1_000_000 || channel.Signedness is not ("Unsigned" or "Signed" or "Mixed") ||
                previousChannel is { } pc && Compare(pc, (channel.InstancePathId, channel.LogicalNodeId)) >= 0) return false;
            previousChannel = (channel.InstancePathId, channel.LogicalNodeId);
        }
        return true;

        static bool IsSignal(string id, string module) =>
            id.StartsWith("port:" + module + ":", StringComparison.Ordinal) ||
            id.StartsWith("hwir:" + module + ":", StringComparison.Ordinal);
        static int Compare((string First, string Second) a, (string First, string Second) b)
        {
            int first = StringComparer.Ordinal.Compare(a.First, b.First);
            return first != 0 ? first : StringComparer.Ordinal.Compare(a.Second, b.Second);
        }
    }

    private static bool SafeContent(string? value, int max) =>
        value is not null && value.Length <= max && !StudioJson.HasUnsafeUnicode(value);

    private static bool ValidText(string? value, int max) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= max &&
        !StudioJson.HasUnsafeUnicode(value) && !value.Any(char.IsControl);

    private static bool ValidWidth(string width)
    {
        if (string.IsNullOrWhiteSpace(width) || width.Length > 256 ||
            width.Any(char.IsControl) || StudioJson.HasUnsafeUnicode(width))
            return false;
        if (width.StartsWith("-", StringComparison.Ordinal) ||
            width.StartsWith("+", StringComparison.Ordinal))
            return false;
        // Width may be symbolic in graph/v1. Literal decimal widths must
        // be strictly positive and bounded; do not evaluate expressions.
        if (width.All(c => c is >= '0' and <= '9'))
            return long.TryParse(width, NumberStyles.None, CultureInfo.InvariantCulture,
                out long number) && number is >= 1 and <= 1_048_576;
        return true;
    }

    public static void ThrowIfInvalid(StudioGraphSnapshot snapshot)
    {
        IReadOnlyList<string> errors = Validate(snapshot);
        if (errors.Count != 0)
            throw new InvalidDataException(string.Join("; ", errors));
    }
}
