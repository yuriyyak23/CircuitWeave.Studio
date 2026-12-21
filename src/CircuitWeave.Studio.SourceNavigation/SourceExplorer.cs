using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.SourceNavigation;

/// <summary>Navigation is never independent evidence of C# to RTL equivalence.</summary>
public enum SourceExplorerStatus { Absent, Partial, Ambiguous, Unqualified, Stale, Blocked }
public enum SourceExplorerSort { PathLine, SymbolId, GraphNodeId }

/// <summary>Original producer fields, including a non-attested candidate RTL name.</summary>
public sealed record SourceExplorerOrigin(
    string Repository, string Commit, string RelativePath, int? Line, int? Column,
    string? SymbolText, string? SymbolId, string Assembly, string Role,
    string SourceIdentityDigest, string? HwirNodeId, string? CandidateRtlSignal);

public sealed record SourceExplorerNode(
    string GraphNodeId, string DisplayName, StudioGraphNodeKind Kind,
    SourceExplorerOrigin? Origin, SourceExplorerStatus Status, string Diagnostic);

public sealed record SourceExplorerFilter(
    string? RelativePath = null, int? Line = null, string? SymbolId = null,
    string? GraphNodeId = null, string? SearchText = null,
    SourceExplorerSort Sort = SourceExplorerSort.PathLine, bool Descending = false,
    int Offset = 0, int PageSize = 50);

public sealed record SourceExplorerPage(
    IReadOnlyList<SourceExplorerNode> Items, int Total, int Offset, int PageSize);

/// <summary>
/// An unqualified single candidate is useful for data inspection, but not a verified mapping.
/// Ambiguous selections never return a target, even when candidates have the same visible name.
/// </summary>
public sealed record SourceExplorerSelection(
    SourceExplorerStatus Status, SourceExplorerNode? Unique,
    IReadOnlyList<SourceExplorerNode> Candidates);

/// <summary>
/// Immutable read-only projection of graph and source map v1. No source is read and no
/// executable, plug-in, URI handler, or compiler tool is invoked.
/// </summary>
public sealed class SourceExplorerIndex
{
    private const int MaxItems = 100_000;
    private const long MaxProjectionChars = 16 * 1024 * 1024;
    private readonly record struct SourceIdentityKey(
        string? Repository, string? Commit, string? RelativePath,
        int? Line, int? Column, string? Symbol);
    private readonly IReadOnlyList<SourceExplorerNode> _nodes;
    private readonly Dictionary<string, IReadOnlyList<SourceExplorerNode>> _paths;
    private readonly Dictionary<string, IReadOnlyList<SourceExplorerNode>> _symbols;
    private readonly Dictionary<string, IReadOnlyList<SourceExplorerNode>> _graphNodes;
    private readonly Dictionary<(string Path, int Line), IReadOnlyList<SourceExplorerNode>> _lines;

    public IReadOnlyList<SourceExplorerNode> Nodes => _nodes;
    public bool SourceMapPartial { get; }

    private SourceExplorerIndex(SourceExplorerNode[] nodes, bool partial)
    {
        _nodes = Array.AsReadOnly(nodes);
        SourceMapPartial = partial;
        _paths = Group(nodes.Where(n => n.Origin is not null), n => NormalizePath(n.Origin!.RelativePath));
        _symbols = Group(nodes.Where(n => n.Origin?.SymbolId is not null), n => n.Origin!.SymbolId!);
        _graphNodes = Group(nodes, n => n.GraphNodeId);
        _lines = nodes.Where(n => n.Origin?.Line is > 0)
            .GroupBy(n => (NormalizePath(n.Origin!.RelativePath), n.Origin.Line!.Value))
            .ToDictionary(g => g.Key,
                g => (IReadOnlyList<SourceExplorerNode>)Array.AsReadOnly(g.ToArray()));
    }

    public static SourceExplorerIndex Project(
        StudioGraphSnapshot graph, StudioImportedSourceMap? map, string projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);
        if (graph.SchemaVersion != StudioContractVersions.Graph ||
            graph.Nodes is null || graph.Nodes.Count > MaxItems)
            throw new ArgumentException("Unsupported graph schema or graph size.", nameof(graph));
        if (map is not null &&
            (map.SchemaVersion != StudioContractVersions.SourceMap ||
             map.SnapshotId != projectId ||
             map.Completeness is not ("partial" or "complete") ||
             map.Mappings is null || map.Mappings.Count > MaxItems))
            throw new ArgumentException("Source map schema, snapshot or size mismatch.", nameof(map));

        StudioGraphNode[] graphNodes = graph.Nodes.ToArray();
        StudioImportedSourceMapping[] mappings = map?.Mappings.ToArray() ?? [];
        ValidateBoundedInput(graphNodes, mappings, cancellationToken);

        Dictionary<string, StudioGraphNode[]> graphById = graphNodes.GroupBy(n => n.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        Dictionary<string, StudioImportedSourceMapping[]> mapById = mappings.GroupBy(m => m.GraphNodeId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

        // No case folding of paths or symbol identities: both are exact, case-sensitive data.
        (StudioImportedSourceMapping Mapping, SourceIdentityKey Identity)[] origins = mappings.Select(m => (Mapping: m, Identity: Identity(m))).ToArray();
        HashSet<SourceIdentityKey> duplicateOriginKeys = origins.GroupBy(x => x.Identity)
            .Where(g => g.Count() > 1).Select(g => g.Key)
            .ToHashSet();
        HashSet<(string Repository, string Commit, string? Symbol)> repeatedNames = mappings.Where(m => !IsQualifiedSymbolId(m.Source?.Symbol))
            .Where(m => !string.IsNullOrWhiteSpace(m.Source?.Symbol))
            .GroupBy(m => (m.Source.Repository, m.Source.Commit, m.Source.Symbol))
            .Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet();

        List<SourceExplorerNode> result = new List<SourceExplorerNode>(graphNodes.Length + mappings.Length);
        foreach (StudioGraphNode? node in graphNodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!mapById.TryGetValue(node.Id, out StudioImportedSourceMapping[]? matches))
            {
                EnsureCapacity(result);
                result.Add(new(node.Id, node.DisplayName, node.Kind, null,
                    SourceExplorerStatus.Absent, "No source-map entry for this graph node."));
                continue;
            }
            foreach (StudioImportedSourceMapping mapping in matches)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsureCapacity(result);
                result.Add(Describe(mapping, node,
                    graphById[node.Id].Length > 1 || matches.Length > 1 ||
                    duplicateOriginKeys.Contains(Identity(mapping)) ||
                    (!IsQualifiedSymbolId(mapping.Source?.Symbol) &&
                     mapping.Source is not null &&
                     repeatedNames.Contains((mapping.Source.Repository,
                         mapping.Source.Commit, mapping.Source.Symbol)))));
            }
        }

        // Preserve unmatched producer entries instead of silently linking them by name.
        foreach (StudioImportedSourceMapping? mapping in mappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (graphById.ContainsKey(mapping.GraphNodeId)) continue;
            EnsureCapacity(result);
            SourceExplorerOrigin? origin = ToOrigin(mapping);
            result.Add(new(mapping.GraphNodeId, mapping.Source?.Symbol ?? mapping.GraphNodeId,
                StudioGraphNodeKind.Unknown, origin, SourceExplorerStatus.Absent,
                "Source-map graphNodeId does not exist in the imported graph."));
        }

        return new SourceExplorerIndex(result.ToArray(), map?.Completeness == "partial");
    }

    private static SourceExplorerNode Describe(
        StudioImportedSourceMapping mapping, StudioGraphNode graph, bool duplicate)
    {
        SourceExplorerOrigin? origin = ToOrigin(mapping);
        if (mapping.Source is null || !IsSafeRelativePath(mapping.Source.RelativePath))
            return new(mapping.GraphNodeId, graph.DisplayName, graph.Kind, origin,
                SourceExplorerStatus.Blocked, "Unsafe or missing source path.");
        if (duplicate)
            return new(mapping.GraphNodeId, graph.DisplayName, graph.Kind, origin,
                SourceExplorerStatus.Ambiguous, "Duplicate graph/source identity or overloaded display-only symbol.");
        if (graph.Source is { } declared &&
            (!string.Equals(declared.Repository, mapping.Source.Repository, StringComparison.Ordinal) ||
             !string.Equals(declared.Commit, mapping.Source.Commit, StringComparison.Ordinal) ||
             !string.Equals(NormalizePath(declared.RelativePath), NormalizePath(mapping.Source.RelativePath),
                 StringComparison.Ordinal) ||
             (declared.Symbol is not null &&
              !string.Equals(declared.Symbol, mapping.Source.Symbol, StringComparison.Ordinal)) ||
             (declared.Line is not null && declared.Line != mapping.Source.Line) ||
             (declared.Column is not null && declared.Column != mapping.Source.Column)))
            return new(mapping.GraphNodeId, graph.DisplayName, graph.Kind, origin,
                SourceExplorerStatus.Ambiguous,
                "Graph and source-map origins disagree (path, commit, symbol, line or column).");
        if (string.IsNullOrWhiteSpace(mapping.Source.Repository) ||
            !IsFullCommit(mapping.Source.Commit) ||
            mapping.Source.Line is null or <= 0 ||
            mapping.Source.Column is null or <= 0 ||
            origin?.SymbolId is null)
            return new(mapping.GraphNodeId, graph.DisplayName, graph.Kind, origin,
                SourceExplorerStatus.Partial, "No authoritative overload identity, commit or line/column location.");
        return new(mapping.GraphNodeId, graph.DisplayName, graph.Kind, origin,
            SourceExplorerStatus.Unqualified,
            "Exact candidate symbol and source location; no independent provenance authority (UNQUALIFIED).");
    }

    private static SourceExplorerOrigin? ToOrigin(StudioImportedSourceMapping mapping)
    {
        if (mapping.Source is null) return null;
        StudioSourceLocation s = mapping.Source;
        return new(s.Repository, s.Commit, s.RelativePath, s.Line, s.Column,
            s.Symbol, IsQualifiedSymbolId(s.Symbol) ? s.Symbol : null,
            mapping.Assembly, mapping.Role, mapping.SourceIdentityDigest,
            mapping.HwirNodeId, mapping.RtlSignal);
    }

    private static SourceIdentityKey Identity(StudioImportedSourceMapping m)
    {
        StudioSourceLocation? s = m.Source;
        return new(s?.Repository, s?.Commit, NormalizePath(s?.RelativePath),
            s?.Line, s?.Column, s?.Symbol);
    }

    private static string NormalizePath(string? path) =>
        path?.Replace('\\', '/') ?? string.Empty;

    private static void EnsureCapacity(List<SourceExplorerNode> nodes)
    {
        if (nodes.Count >= MaxItems)
            throw new ArgumentException("Source Explorer projected node count exceeds 100,000.");
    }

    private static void ValidateBoundedInput(
        StudioGraphNode[] graphNodes, StudioImportedSourceMapping[] mappings,
        CancellationToken cancellationToken)
    {
        long chars = 0;
        foreach (StudioGraphNode? node in graphNodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (node is null || string.IsNullOrWhiteSpace(node.Id) ||
                node.Id.Length > 1024 || node.DisplayName is null ||
                node.DisplayName.Length > 4096)
                throw new ArgumentException("Invalid or oversized graph node identity.");
            chars += node.Id.Length + node.DisplayName.Length +
                (node.Source?.Repository?.Length ?? 0) +
                (node.Source?.Commit?.Length ?? 0) +
                (node.Source?.RelativePath?.Length ?? 0) +
                (node.Source?.Symbol?.Length ?? 0);
            if (chars > MaxProjectionChars)
                throw new ArgumentException("Graph/source metadata exceeds 16 Mi characters.");
        }
        foreach (StudioImportedSourceMapping? mapping in mappings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (mapping is null || string.IsNullOrWhiteSpace(mapping.GraphNodeId) ||
                mapping.GraphNodeId.Length > 1024 ||
                (mapping.Source?.RelativePath?.Length ?? 0) > 4096 ||
                (mapping.Source?.Symbol?.Length ?? 0) > 1024)
                throw new ArgumentException("Invalid or oversized source-map identity.");
            chars += mapping.GraphNodeId.Length +
                (mapping.Source?.Repository?.Length ?? 0) +
                (mapping.Source?.Commit?.Length ?? 0) +
                (mapping.Source?.RelativePath?.Length ?? 0) +
                (mapping.Source?.Symbol?.Length ?? 0) +
                (mapping.Assembly?.Length ?? 0) +
                (mapping.SourceIdentityDigest?.Length ?? 0) +
                (mapping.Role?.Length ?? 0) +
                (mapping.HwirNodeId?.Length ?? 0) +
                (mapping.RtlSignal?.Length ?? 0);
            if (chars > MaxProjectionChars)
                throw new ArgumentException("Graph/source metadata exceeds 16 Mi characters.");
        }
    }

    /// <summary>Signature-bearing C# documentation IDs are candidate identities, not attestation.</summary>
    public static bool IsQualifiedSymbolId(string? symbol)
    {
        if (string.IsNullOrEmpty(symbol) || !symbol.StartsWith("M:", StringComparison.Ordinal) ||
            symbol.Length > 1024 || symbol.Any(char.IsWhiteSpace)) return false;
        int open = symbol.IndexOf('(');
        return open > 2 && open < symbol.Length - 1 &&
            symbol[^1] == ')' && symbol.IndexOf(')', open) == symbol.Length - 1 &&
            symbol.IndexOf('(', open + 1) == -1;
    }

    public static bool IsFullCommit(string? commit) =>
        commit is { Length: 40 or 64 } && commit.All(Uri.IsHexDigit);

    /// <summary>
    /// Portable lexical confinement: refuse Windows device aliases even when inspected on Unix.
    /// OS path checks and reparse checks are still required when the file is opened.
    /// </summary>
    public static bool IsSafeRelativePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 ||
            path[0] is '/' or '\\' || path.Contains(':') || path.Contains('%') ||
            path.Any(char.IsControl)) return false;
        string[] parts = path.Replace('\\', '/').Split('/');
        return parts.All(segment =>
        {
            if (segment is "" or "." or ".." || segment.Length > 255 ||
                segment.EndsWith(' ') || segment.EndsWith('.') ||
                string.Equals(segment, ".git", StringComparison.OrdinalIgnoreCase) ||
                segment.Any(c => char.IsControl(c) ||
                    c is '<' or '>' or '"' or '|' or '?' or '*'))
                return false;

            string stem = segment.Split('.')[0].ToUpperInvariant();
            if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$")
                return false;
            return !(stem.Length == 4 &&
                (stem.StartsWith("COM", StringComparison.Ordinal) ||
                 stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                (stem[3] is >= '1' and <= '9' or '¹' or '²' or '³'));
        });
    }

    private static Dictionary<string, IReadOnlyList<SourceExplorerNode>> Group(
        IEnumerable<SourceExplorerNode> nodes, Func<SourceExplorerNode, string> key) =>
        nodes.GroupBy(key, StringComparer.Ordinal)
            .ToDictionary(g => g.Key,
                g => (IReadOnlyList<SourceExplorerNode>)Array.AsReadOnly(g.ToArray()),
                StringComparer.Ordinal);

    public SourceExplorerSelection ByGraphNodeId(string graphNodeId) =>
        Select(_graphNodes.GetValueOrDefault(graphNodeId, []));
    public SourceExplorerSelection BySymbolId(string exactSymbolId) =>
        IsQualifiedSymbolId(exactSymbolId)
            ? Select(_symbols.GetValueOrDefault(exactSymbolId, []))
            : Select([]);
    public SourceExplorerSelection ByPath(string relativePath) =>
        Select(_paths.GetValueOrDefault(NormalizePath(relativePath), []));
    public SourceExplorerSelection ByPathLine(string relativePath, int line) =>
        Select(_lines.GetValueOrDefault((NormalizePath(relativePath), line), []));

    private static SourceExplorerSelection Select(IReadOnlyList<SourceExplorerNode> nodes) =>
        nodes.Count switch
        {
            0 => new(SourceExplorerStatus.Absent, null, nodes),
            > 1 => new(SourceExplorerStatus.Ambiguous, null, nodes),
            _ when nodes[0].Status == SourceExplorerStatus.Ambiguous =>
                new(SourceExplorerStatus.Ambiguous, null, nodes),
            _ => new(nodes[0].Status, nodes[0], nodes)
        };

    public SourceExplorerPage Search(SourceExplorerFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        if (filter.Offset < 0 || filter.Offset > MaxItems || filter.PageSize is < 1 or > 200 ||
            filter.SearchText?.Length > 256 || filter.RelativePath?.Length > 4096 ||
            filter.SymbolId?.Length > 1024 || filter.GraphNodeId?.Length > 1024 ||
            filter.Line is <= 0)
            throw new ArgumentOutOfRangeException(nameof(filter), "Invalid search bounds.");
        cancellationToken.ThrowIfCancellationRequested();
        string? selectedPath = filter.RelativePath is null ? null : NormalizePath(filter.RelativePath);
        IEnumerable<SourceExplorerNode> query = _nodes;
        if (filter.GraphNodeId is not null)
            query = _graphNodes.GetValueOrDefault(filter.GraphNodeId, []);
        else if (filter.SymbolId is not null)
            query = _symbols.GetValueOrDefault(filter.SymbolId, []);
        else if (filter.RelativePath is not null && filter.Line is int line)
            query = _lines.GetValueOrDefault((selectedPath!, line), []);
        else if (filter.RelativePath is not null)
            query = _paths.GetValueOrDefault(selectedPath!, []);

        List<SourceExplorerNode> found = new List<SourceExplorerNode>();
        foreach (SourceExplorerNode n in query)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (selectedPath is not null &&
                    NormalizePath(n.Origin?.RelativePath) != selectedPath ||
                filter.Line is int selectedLine && n.Origin?.Line != selectedLine ||
                filter.SymbolId is not null && n.Origin?.SymbolId != filter.SymbolId ||
                filter.GraphNodeId is not null && n.GraphNodeId != filter.GraphNodeId) continue;
            if (filter.SearchText is { Length: > 0 } term &&
                !(n.DisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                  n.GraphNodeId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                  (n.Origin?.RelativePath.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                  (n.Origin?.SymbolText?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)))
                continue;
            found.Add(n);
        }

        IOrderedEnumerable<SourceExplorerNode> ordered = filter.Sort switch
        {
            SourceExplorerSort.SymbolId => found.OrderBy(n => n.Origin?.SymbolId,
                StringComparer.Ordinal).ThenBy(n => n.GraphNodeId, StringComparer.Ordinal),
            SourceExplorerSort.GraphNodeId => found.OrderBy(n => n.GraphNodeId,
                StringComparer.Ordinal).ThenBy(n => n.Origin?.RelativePath, StringComparer.Ordinal),
            _ => found.OrderBy(n => NormalizePath(n.Origin?.RelativePath), StringComparer.Ordinal)
                .ThenBy(n => n.Origin?.Line ?? int.MaxValue)
                .ThenBy(n => n.GraphNodeId, StringComparer.Ordinal)
        };
        IEnumerable<SourceExplorerNode> sorted = filter.Descending ? ordered.Reverse() : ordered;
        return new SourceExplorerPage(Array.AsReadOnly(
            sorted.Skip(filter.Offset).Take(filter.PageSize).ToArray()),
            found.Count, filter.Offset, filter.PageSize);
    }
}
