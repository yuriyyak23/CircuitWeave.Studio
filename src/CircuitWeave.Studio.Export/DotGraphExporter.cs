using System.Text;
using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Model;

namespace CircuitWeave.Studio.Export;

/// <summary>Deterministic read-only DOT exporter, no Graphviz process invocation.</summary>
public sealed class DotGraphExporter : IStudioGraphExporter
{
    public string Format => "dot";

    public string Export(StudioGraphSnapshot snapshot)
    {
        StudioSnapshotValidator.ThrowIfInvalid(snapshot);
        StringBuilder result = new StringBuilder("digraph circuitweave {\n");
        result.AppendLine("  graph [rankdir=LR];");
        result.AppendLine("  node [shape=box];");
        foreach (StudioGraphNode? node in snapshot.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            result.Append("  ").Append(Quoted(node.Id));
            result.Append(" [label=").Append(Quoted(node.DisplayName));
            result.AppendLine("];");
        }
        foreach (StudioGraphEdge? edge in snapshot.Edges.OrderBy(e => e.Id, StringComparer.Ordinal))
        {
            result.Append("  ").Append(Quoted(edge.FromId));
            result.Append(" -> ").Append(Quoted(edge.ToId));
            result.Append(" [label=").Append(Quoted(edge.Label ?? edge.Kind.ToString()));
            result.AppendLine("];");
        }
        return result.AppendLine("}").ToString();
    }

    private static string Quoted(string input) =>
        "\"" + input.Replace("\\", "\\\\", StringComparison.Ordinal)
                     .Replace("\"", "\\\"", StringComparison.Ordinal)
                     .Replace("\r", "\\r", StringComparison.Ordinal)
                     .Replace("\n", "\\n", StringComparison.Ordinal) + "\"";
}
