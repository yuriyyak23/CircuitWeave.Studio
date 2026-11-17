using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;

namespace CircuitWeave.Studio.Export.GraphLayouts;

/// <summary>
/// Canonical candidate-only DOT for a validated cwstudio.graph/v1 snapshot.
/// This is separate from the legacy DotGraphExporter so its output remains byte-stable.
/// </summary>
public sealed class DeterministicGraphLayout
{
    public const string FormatVersion = "cwstudio.s07.dot/v1";
    public const int MaximumNodes = 10_000;
    public const int MaximumEdges = 100_000;
    public const int MaximumInputLabelChars = 4_096;
    public const int MaximumLabelRunes = 160;
    public const int MaximumDotBytes = 16 * 1024 * 1024;
    private const int MaximumDepth = 128;

    public GraphLayoutDocument Create(
        StudioGraphSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        cancellationToken.ThrowIfCancellationRequested();
        if (snapshot.Nodes is null || snapshot.Edges is null ||
            snapshot.Nodes.Count > MaximumNodes || snapshot.Edges.Count > MaximumEdges)
            throw new InvalidDataException("Graph exceeds the S07 node/edge budget.");
        // A consumer cannot independently assert VerifiedEvidence, even with a digest.
        if (snapshot.Trust == StudioDocumentTrust.VerifiedEvidence)
            throw new InvalidDataException("VerifiedEvidence requires an external evidence authority.");
        StudioSnapshotValidator.ThrowIfInvalid(snapshot);

        StudioGraphNode[] ordered = snapshot.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
        Dictionary<string, StudioGraphNode> modules = ordered.Where(n => n.Kind == StudioGraphNodeKind.Module)
            .ToDictionary(n => n.Id, StringComparer.Ordinal);
        Dictionary<string, List<StudioGraphNode>> children = modules.Keys.ToDictionary(
            id => id, _ => new List<StudioGraphNode>(), StringComparer.Ordinal);
        Dictionary<string, List<string>> moduleChildren = modules.Keys.ToDictionary(
            id => id, _ => new List<string>(), StringComparer.Ordinal);
        Dictionary<string, string> moduleParents = new Dictionary<string, string>(StringComparer.Ordinal);
        List<StudioGraphNode> ungrouped = new List<StudioGraphNode>();

        string? ResolveModule(string? raw)
        {
            if (raw is null) return null;
            if (modules.ContainsKey(raw)) return raw;
            string importedId = "module:" + raw; // hwir/v0.1 importer uses a bare module ID.
            if (modules.ContainsKey(importedId)) return importedId;
            throw new InvalidDataException("A graph node refers to an unknown module.");
        }

        foreach (StudioGraphNode? node in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckId(node.Id);
            if (node.DisplayName is null || node.DisplayName.Length > MaximumInputLabelChars)
                throw new InvalidDataException("Node label exceeds the input budget.");
            if (node.Kind == StudioGraphNodeKind.Module)
            {
                string? parent = ResolveModule(node.ModuleId);
                if (parent is not null)
                {
                    if (parent == node.Id)
                        throw new InvalidDataException("Self-containing module.");
                    moduleParents.Add(node.Id, parent);
                    moduleChildren[parent].Add(node.Id);
                }
            }
            else
            {
                string? parent = ResolveModule(node.ModuleId);
                if (parent is null) ungrouped.Add(node);
                else children[parent].Add(node);
            }
        }

        foreach (StudioGraphEdge edge in snapshot.Edges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CheckId(edge.Id);
            if (edge.Label is { Length: > MaximumInputLabelChars })
                throw new InvalidDataException("Edge label exceeds the input budget.");
        }

        StringBuilder sb = new StringBuilder(Math.Min(MaximumDotBytes, ordered.Length * 100 + 256));
        sb.Append("digraph circuitweave_layout {\n");
        sb.Append("  graph [rankdir=LR, compound=true];\n");
        sb.Append("  node [shape=box];\n");
        HashSet<string> emitted = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> visiting = new HashSet<string>(StringComparer.Ordinal);

        void EmitNode(StudioGraphNode node, int indent)
        {
            sb.Append(' ', indent).Append(Quote(node.Id)).Append(" [label=")
              .Append(Quote(BoundedLabel(node.DisplayName))).Append("];\n");
        }

        void EmitModule(string id, int depth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (depth > MaximumDepth || !visiting.Add(id))
                throw new InvalidDataException("Module hierarchy is cyclic or too deep.");
            StudioGraphNode node = modules[id];
            int pad = (depth + 1) * 2;
            // Cluster identifiers are hashes, never untrusted labels or paths.
            string cluster = Digest("cluster:" + id);
            sb.Append(' ', pad).Append("subgraph cluster_").Append(cluster).Append(" {\n");
            sb.Append(' ', pad + 2).Append("label=")
              .Append(Quote(BoundedLabel(node.DisplayName))).Append(";\n");
            EmitNode(node, pad + 2);
            foreach (StudioGraphNode? child in children[id].OrderBy(n => n.Id, StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (child.Kind == StudioGraphNodeKind.Instance)
                {
                    sb.Append(' ', pad + 2).Append("subgraph cluster_")
                      .Append(Digest("instance:" + child.Id)).Append(" {\n");
                    sb.Append(' ', pad + 4).Append("label=")
                      .Append(Quote(BoundedLabel(child.DisplayName))).Append(";\n");
                    EmitNode(child, pad + 4);
                    sb.Append(' ', pad + 2).Append("}\n");
                }
                else EmitNode(child, pad + 2);
            }
            foreach (string? nested in moduleChildren[id].OrderBy(x => x, StringComparer.Ordinal))
                EmitModule(nested, depth + 1);
            sb.Append(' ', pad).Append("}\n");
            visiting.Remove(id);
            emitted.Add(id);
        }

        foreach (string? moduleId in modules.Keys.OrderBy(x => x, StringComparer.Ordinal))
            if (!moduleParents.ContainsKey(moduleId))
                EmitModule(moduleId, 0);
        if (emitted.Count != modules.Count)
            throw new InvalidDataException("Unreachable/cyclic module containment.");
        foreach (StudioGraphNode node in ungrouped)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmitNode(node, 2);
        }
        foreach (StudioGraphEdge? edge in snapshot.Edges.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            sb.Append("  ").Append(Quote(edge.FromId)).Append(" -> ")
              .Append(Quote(edge.ToId)).Append(" [label=")
              .Append(Quote(BoundedLabel(edge.Label ?? edge.Kind.ToString())))
              .Append("];\n");
        }
        sb.Append("}\n");
        string dot = sb.ToString();
        if (Encoding.UTF8.GetByteCount(dot) > MaximumDotBytes)
            throw new InvalidDataException("DOT exceeds the S07 output budget.");
        return new GraphLayoutDocument(
            dot, Digest(dot), Digest(FormatVersion + "\n" + dot),
            ordered.Length, snapshot.Edges.Count, snapshot.Trust);
    }

    private static void CheckId(string id)
    {
        if (id.Length > 256 || id.Any(c => char.IsControl(c) || char.IsSurrogate(c)))
            throw new InvalidDataException("Graph IDs must be bounded and single-line.");
    }

    private static string BoundedLabel(string value)
    {
        StringBuilder result = new StringBuilder();
        int runes = 0;
        foreach (Rune rune in value.EnumerateRunes())
        {
            if (runes++ == MaximumLabelRunes)
            {
                result.Append('…');
                break;
            }
            result.Append(Rune.IsControl(rune) ? " " : rune.ToString());
        }
        return result.ToString();
    }

    private static string Quote(string value)
    {
        StringBuilder sb = new StringBuilder(value.Length + 2).Append('"');
        foreach (char ch in value)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(char.IsControl(ch) ? ' ' : ch); break;
            }
        }
        return sb.Append('"').ToString();
    }

    private static string Digest(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            .ToLowerInvariant();
}

/// <summary>
/// Structural layout data only. SHA-256 is a cache/integrity identity, never hardware proof.
/// </summary>
public sealed record GraphLayoutDocument(
    string Dot, string DotSha256, string CacheIdentity,
    int NodeCount, int EdgeCount, StudioDocumentTrust InputTrust);
