using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.UIv2.Performance;

namespace CircuitWeave.Studio.UIv2.Panels;

/// <summary>Presentation only. Search never infers an artifact/source relation or changes selection.</summary>
internal static class ProjectExplorerProjection
{
    internal const int MaxQueryLength = 128;
    internal const int MaxIndexedNodes = 100_000;
    internal const int PageSize = ViewportBudget.MaxExplorerNodes;

    internal sealed record Page(
        IReadOnlyList<StudioGraphNode> Nodes, int TotalMatches,
        int ExcludedIdentities, int Index, bool OverBudget)
    {
        public int PageCount => TotalMatches == 0 ? 0 : 1 + (TotalMatches - 1) / PageSize;
    }

    internal static string BoundQuery(string? query) =>
        string.IsNullOrEmpty(query) ? "" : query[..Math.Min(query.Length, MaxQueryLength)];

    internal static Page Read(IReadOnlyList<StudioGraphNode> nodes, string? query,
        int page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        cancellationToken.ThrowIfCancellationRequested();
        // Refuse the whole projection rather than infer uniqueness from a prefix.
        if (nodes.Count > MaxIndexedNodes)
            return new([], 0, 0, 0, true);

        string filter = BoundQuery(query).Trim();
        int requested = Math.Max(0, page);
        long offset = (long)requested * PageSize;
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        foreach (StudioGraphNode node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node is not null && !string.IsNullOrWhiteSpace(node.Id))
                counts[node.Id] = counts.GetValueOrDefault(node.Id) + 1;
        }

        // Stable publication order. Only allocate visible rows, not every match.
        List<StudioGraphNode> visible = new(PageSize);
        int matched = 0, excluded = 0;
        foreach (StudioGraphNode node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node is null || string.IsNullOrWhiteSpace(node.Id) ||
                counts[node.Id] != 1 || !Enum.IsDefined(node.Kind))
            {
                excluded++;
                continue;
            }

            if (filter.Length != 0 &&
                !Contains(node.Id, filter) && !Contains(node.DisplayName, filter) &&
                !Contains(node.ModuleId, filter) && !Contains(node.Kind.ToString(), filter))
                continue;
            if (matched >= offset && visible.Count < PageSize)
                visible.Add(node);
            matched++;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new(visible.ToArray(), matched, excluded, requested, false);
    }

    private static bool Contains(string? value, string query) =>
        value?.Contains(query, StringComparison.OrdinalIgnoreCase) == true;
}
