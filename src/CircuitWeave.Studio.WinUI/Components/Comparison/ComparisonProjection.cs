using CircuitWeave.Studio.Contracts;
using CircuitWeave.Studio.Integration;
using System.Text;

namespace CircuitWeave.Studio.WinUI.Components.Comparison;

/// <summary>
/// UI-only observations over TWO sessions admitted by StudioWorkspaceLoader.
/// No caller may use these observations as equivalence, verification or signoff.
/// The source-map origin is the only cross-publication node correspondence.
/// </summary>
internal static class ComparisonProjection
{
    public const int MaxItemsPerSide = 12_000;
    public const int PageSize = 48;

    public static ComparisonReport Build(StudioWorkspaceSession primary,
        StudioWorkspaceSession comparison, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(comparison);
        token.ThrowIfCancellationRequested();

        // A source-map key by itself is not a cross-snapshot identity. Only
        // equal, validated source digests may authorize paired navigation.
        bool provenanceCompatible = CompatibleSourceIdentity(primary, comparison);
        bool scope = provenanceCompatible && SameSourceScope(primary, comparison);
        string scopeReason = scope
            ? "Matching source SHA-256 and complete unique source maps; structural record comparison only."
            : provenanceCompatible
                ? "Source digest agrees but source-map coverage is incomplete/ambiguous; only unique exact keys may pair; no Added/Removed claims."
                : "No trusted common source identity: display separate unrelated inventories. Name and mapping-key coincidence do not authorize a pair.";
        string ppa = "NoComparableData — session APIs do not expose a validated tuple of target, PDK, corner, constraints, units and run identity. No inferred PPA delta.";
        int sizeA = primary.Graph.Nodes.Count + primary.Graph.Edges.Count + primary.Artifacts.Count;
        int sizeB = comparison.Graph.Nodes.Count + comparison.Graph.Edges.Count + comparison.Artifacts.Count;
        if (sizeA > MaxItemsPerSide || sizeB > MaxItemsPerSide)
            return new(primary.Graph.Nodes.Count, comparison.Graph.Nodes.Count,
                primary.Graph.Edges.Count, comparison.Graph.Edges.Count,
                primary.Artifacts.Count, comparison.Artifacts.Count, false,
                "OverBudget — exact comparison disabled; raw inventory counts only.",
                ppa, Array.Empty<ComparisonEntry>(), true)
            {
                PrimaryModules = primary.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module),
                ComparisonModules = comparison.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module)
            };

        List<ComparisonEntry> rows = new List<ComparisonEntry>(sizeA + sizeB);
        CompareNodes(primary, comparison, provenanceCompatible, scope, rows, token);
        CompareEdges(primary, comparison, scope, rows, token);
        CompareArtifacts(primary, comparison, scope, rows, token);
        rows.Sort((a, b) =>
        {
            int kind = StringComparer.Ordinal.Compare(a.Kind, b.Kind);
            if (kind != 0) return kind;
            int status = StringComparer.Ordinal.Compare(a.Status, b.Status);
            return status != 0 ? status : StringComparer.Ordinal.Compare(a.Identity, b.Identity);
        });
        return new(primary.Graph.Nodes.Count, comparison.Graph.Nodes.Count,
            primary.Graph.Edges.Count, comparison.Graph.Edges.Count,
            primary.Artifacts.Count, comparison.Artifacts.Count,
            scope, scopeReason, ppa, rows.AsReadOnly(), false)
        {
            PrimaryModules = primary.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module),
            ComparisonModules = comparison.Graph.Nodes.Count(n => n.Kind == StudioGraphNodeKind.Module)
        };
    }

    private static bool Sha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static bool CompatibleSourceIdentity(StudioWorkspaceSession a, StudioWorkspaceSession b) =>
        a.Graph.Trust != StudioDocumentTrust.Untrusted &&
        b.Graph.Trust != StudioDocumentTrust.Untrusted &&
        a.SourceMap is not null && b.SourceMap is not null &&
        a.SourceMap.SchemaVersion == StudioContractVersions.SourceMap &&
        b.SourceMap.SchemaVersion == StudioContractVersions.SourceMap &&
        a.Graph.SchemaVersion == StudioContractVersions.Graph &&
        b.Graph.SchemaVersion == StudioContractVersions.Graph &&
        string.Equals(a.SourceMap.SnapshotId, a.Project.ProjectId, StringComparison.Ordinal) &&
        string.Equals(b.SourceMap.SnapshotId, b.Project.ProjectId, StringComparison.Ordinal) &&
        Sha(a.Graph.Provenance?.SourceDigest) &&
        Sha(b.Graph.Provenance?.SourceDigest) &&
        string.Equals(a.Graph.Provenance!.SourceDigest, b.Graph.Provenance!.SourceDigest,
            StringComparison.OrdinalIgnoreCase);

    private static bool SameSourceScope(StudioWorkspaceSession a, StudioWorkspaceSession b) =>
        CompatibleSourceIdentity(a, b) &&
        string.Equals(a.SourceMap!.Completeness, "complete", StringComparison.OrdinalIgnoreCase) &&
        string.Equals(b.SourceMap!.Completeness, "complete", StringComparison.OrdinalIgnoreCase) &&
        HasCompleteUniqueNodeMap(a) && HasCompleteUniqueNodeMap(b);

    // Only a complete, unique source-map scope permits Added/Removed labels.
    // Missing/duplicate mappings force unrelated lists even when IDs look similar.
    private static bool HasCompleteUniqueNodeMap(StudioWorkspaceSession s)
    {
        if (s.SourceMap is null || s.SourceMap.Mappings.Count != s.Graph.Nodes.Count)
            return false;
        HashSet<string> nodes = s.Graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        HashSet<string> seenNodes = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioImportedSourceMapping m in s.SourceMap.Mappings)
        {
            string? key = ExactSourceKey(m);
            if (key is null || !nodes.Contains(m.GraphNodeId) ||
                !seenNodes.Add(m.GraphNodeId) || !keys.Add(key))
                return false;
        }
        return true;
    }

    // Length-prefix each field: delimiters inside valid source strings cannot collide.
    private static string Encode(string value) => value.Length + ":" + value;
    private static string? ExactSourceKey(StudioImportedSourceMapping m)
    {
        if (!Sha(m.SourceIdentityDigest) || string.IsNullOrWhiteSpace(m.Assembly) ||
            string.IsNullOrWhiteSpace(m.Role) || string.IsNullOrWhiteSpace(m.Source.Repository) ||
            string.IsNullOrWhiteSpace(m.Source.Commit) || string.IsNullOrWhiteSpace(m.Source.RelativePath))
            return null;
        return string.Concat(
            Encode(m.SourceIdentityDigest.ToLowerInvariant()), Encode(m.Assembly),
            Encode(m.Role), Encode(m.Source.Repository), Encode(m.Source.Commit),
            Encode(m.Source.RelativePath), Encode(m.Source.Symbol ?? ""),
            Encode(m.HwirNodeId ?? ""));
    }

    private static Dictionary<string, string?> KeysByNode(StudioWorkspaceSession s)
    {
        HashSet<string> known = s.Graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        Dictionary<string, string?> result = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (s.SourceMap is null) return result;
        foreach (IGrouping<string, StudioImportedSourceMapping> group in s.SourceMap.Mappings.Where(m => known.Contains(m.GraphNodeId))
                     .GroupBy(m => m.GraphNodeId, StringComparer.Ordinal))
        {
            string?[] keys = group.Select(ExactSourceKey).Distinct(StringComparer.Ordinal).ToArray();
            // Duplicate/conflicting graph-node associations are not an accepted mapping.
            result[group.Key] = group.Count() == 1 && keys.Length == 1 ? keys[0] : null;
        }
        return result;
    }

    private static Dictionary<string, List<StudioGraphNode>> ByKey(
        StudioWorkspaceSession s, Dictionary<string, string?> keys)
    {
        Dictionary<string, List<StudioGraphNode>> index = new Dictionary<string, List<StudioGraphNode>>(StringComparer.Ordinal);
        foreach (StudioGraphNode node in s.Graph.Nodes)
            if (keys.TryGetValue(node.Id, out string? key) && key is not null)
            {
                if (!index.TryGetValue(key, out List<StudioGraphNode>? list))
                    index[key] = list = new List<StudioGraphNode>();
                list.Add(node);
            }
        return index;
    }

    private static string NodeText(StudioGraphNode n)
    {
        // The row must reveal why Changed was reported. Bound property output
        // independently of the graph's importer limits.
        string props = n.Properties is null ? "—" :
            string.Join("; ", n.Properties.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Take(8).Select(p => p.Key + "=" +
                    ((p.Value ?? "").Length > 80 ? (p.Value ?? "")[..80] + "…" : p.Value ?? "")));
        return n.Id + " | " + n.Kind + " | " + n.DisplayName +
            " | module " + (n.ModuleId ?? "—") + " | width " + (n.Width ?? "—") +
            " | source " + (n.Source?.RelativePath ?? "—") + ":" +
            (n.Source?.Line?.ToString() ?? "—") +
            " | properties " + (n.Properties?.Count ?? 0) + " [" + props + "]";
    }

    private static bool SameNode(StudioGraphNode a, StudioGraphNode b) =>
        a.Kind == b.Kind && a.ModuleId == b.ModuleId && a.Width == b.Width &&
        a.DisplayName == b.DisplayName &&
        a.Source == b.Source &&
        (a.Properties?.Count ?? 0) == (b.Properties?.Count ?? 0) &&
        (a.Properties is null || a.Properties.All(p => b.Properties is not null &&
            b.Properties.TryGetValue(p.Key, out string? value) && value == p.Value));

    private static void CompareNodes(StudioWorkspaceSession a, StudioWorkspaceSession b,
        bool provenanceCompatible, bool completeScope, List<ComparisonEntry> rows, CancellationToken token)
    {
        if (!provenanceCompatible)
        {
            // Even coincident source-map keys cannot pair across different or
            // missing source digests. Preserve the two inventories separately.
            foreach (StudioGraphNode node in a.Graph.Nodes)
            {
                token.ThrowIfCancellationRequested();
                rows.Add(new("Node", "Unmapped", "primary node " + node.Id,
                    NodeText(node), "Unrelated source identity", node.Id));
            }
            foreach (StudioGraphNode node in b.Graph.Nodes)
            {
                token.ThrowIfCancellationRequested();
                rows.Add(new("Node", "Unmapped", "comparison node " + node.Id,
                    "Unrelated source identity", NodeText(node), null, node.Id));
            }
            return;
        }
        Dictionary<string, string?> aKeys = KeysByNode(a);
        Dictionary<string, string?> bKeys = KeysByNode(b);
        Dictionary<string, List<StudioGraphNode>> ai = ByKey(a, aKeys);
        Dictionary<string, List<StudioGraphNode>> bi = ByKey(b, bKeys);
        int i = 0;
        foreach (StudioGraphNode n in a.Graph.Nodes)
        {
            if ((++i & 255) == 0) token.ThrowIfCancellationRequested();
            aKeys.TryGetValue(n.Id, out string? key);
            if (key is null)
            {
                rows.Add(new("Node", "Unmapped", "primary node " + n.Id, NodeText(n), "—", n.Id));
                continue;
            }
            if (ai[key].Count != 1 || (bi.TryGetValue(key, out List<StudioGraphNode>? opposite) && opposite.Count != 1))
            {
                rows.Add(new("Node", "Ambiguous", "source identity " + n.Id,
                    NodeText(n), "1:N or duplicate identity; no paired selection", n.Id));
                continue;
            }
            if (bi.TryGetValue(key, out opposite))
            {
                StudioGraphNode right = opposite[0];
                rows.Add(new("Node", SameNode(n, right) ? "Unchanged" : "Changed",
                    "exact source identity " + n.Id, NodeText(n), NodeText(right), n.Id, right.Id));
            }
            else
                rows.Add(new("Node", completeScope ? "Removed" : "Unmapped",
                    "source identity " + n.Id, NodeText(n), "No exact mapping on comparison side", n.Id));
        }
        foreach (StudioGraphNode n in b.Graph.Nodes)
        {
            if ((++i & 255) == 0) token.ThrowIfCancellationRequested();
            bKeys.TryGetValue(n.Id, out string? key);
            if (key is not null && bi[key].Count == 1 && ai.TryGetValue(key, out List<StudioGraphNode>? matched) && matched.Count == 1)
                continue;
            string status = key is not null && (bi[key].Count > 1 ||
                (ai.TryGetValue(key, out List<StudioGraphNode>? clashes) && clashes.Count > 1)) ? "Ambiguous" :
                key is not null && completeScope ? "Added" : "Unmapped";
            rows.Add(new("Node", status, "comparison node " + n.Id,
                "No unique exact mapping on primary side", NodeText(n), null, n.Id));
        }
    }

    private static void CompareEdges(StudioWorkspaceSession a, StudioWorkspaceSession b,
        bool completeScope, List<ComparisonEntry> rows, CancellationToken token)
    {
        // The contract exposes an edge ID within a graph, but no cross-snapshot
        // edge stable-ID guarantee or endpoint identity relation. Never name-match.
        int i = 0;
        foreach (StudioGraphEdge e in a.Graph.Edges)
        {
            if ((++i & 255) == 0) token.ThrowIfCancellationRequested();
            rows.Add(new("Edge", "Unmapped", e.Id,
                e.FromId + " → " + e.ToId + " | " + e.Kind, "No accepted cross-snapshot edge map"));
        }
        foreach (StudioGraphEdge e in b.Graph.Edges)
        {
            if ((++i & 255) == 0) token.ThrowIfCancellationRequested();
            rows.Add(new("Edge", "Unmapped", e.Id,
                "No accepted cross-snapshot edge map", e.FromId + " → " + e.ToId + " | " + e.Kind));
        }
    }

    private static bool DigestAdmitted(StudioArtifactInspection item) =>
        item.HasDeclaredDigest && Sha(item.Artifact.Sha256) && Sha(item.ActualSha256) &&
        string.Equals(item.Artifact.Sha256, item.ActualSha256,
            StringComparison.OrdinalIgnoreCase) &&
        (item.Artifact.ByteLength is null || item.Artifact.ByteLength == item.ActualSize);

    private static void CompareArtifacts(StudioWorkspaceSession a, StudioWorkspaceSession b,
        bool completeScope, List<ComparisonEntry> rows, CancellationToken token)
    {
        // An artifact ID is unique only within its manifest. Exact matching across
        // publications requires the same project identity AND complete source scope.
        bool idsComparable = completeScope && a.Project.ProjectId == b.Project.ProjectId;
        Dictionary<string, StudioArtifactInspection>? byId = idsComparable ? b.Artifacts.ToDictionary(
            x => x.Artifact.Kind + ":" + x.Artifact.Id, StringComparer.Ordinal) : null;
        HashSet<string> paired = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioArtifactInspection item in a.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            string id = item.Artifact.Kind + ":" + item.Artifact.Id;
            string left = DescribeArtifact(item);
            if (byId is not null && DigestAdmitted(item) && byId.TryGetValue(id, out StudioArtifactInspection? other) &&
                DigestAdmitted(other))
            {
                paired.Add(id);
                bool sameBytesAndMetadata = string.Equals(item.ActualSha256, other.ActualSha256,
                    StringComparison.OrdinalIgnoreCase) &&
                    item.ActualSize == other.ActualSize &&
                    string.Equals(item.Artifact.RelativePath, other.Artifact.RelativePath,
                        StringComparison.Ordinal) &&
                    string.Equals(item.Artifact.MediaType, other.Artifact.MediaType,
                        StringComparison.Ordinal) &&
                    item.Artifact.ByteLength == other.Artifact.ByteLength;
                rows.Add(new("Artifact", sameBytesAndMetadata ? "Unchanged" : "Changed",
                    id, left, DescribeArtifact(other)));
            }
            else
                rows.Add(new("Artifact", "Unmapped", id, left,
                    "No stable manifest correspondence; no guessed artifact match"));
        }
        foreach (StudioArtifactInspection item in b.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            string id = item.Artifact.Kind + ":" + item.Artifact.Id;
            if (!paired.Contains(id))
                rows.Add(new("Artifact", "Unmapped", id,
                    "No stable manifest correspondence", DescribeArtifact(item)));
        }
    }

    internal static string DescribeArtifact(StudioArtifactInspection a) =>
        a.Artifact.Id + " | " + a.Artifact.Kind + " | " + a.ActualSize +
        " bytes | path " + a.Artifact.RelativePath + " | media " +
        (a.Artifact.MediaType ?? "Unavailable") +
        " | " + (a.HasDeclaredDigest ? "declared SHA-256 " : "UNPINNED observed SHA-256 ") +
        a.ActualSha256;

    public static string Provenance(StudioWorkspaceSession s) =>
        "Project ID: " + s.Project.ProjectId +
        "\nManifest: " + s.ProjectPath + " (manifest SHA unavailable from session API)" +
        "\nGraph: " + s.Graph.SnapshotId + " | trust " + s.Graph.Trust +
        "\nSource digest: " + (s.Graph.Provenance?.SourceDigest ?? "Unavailable") +
        "\nHWIR digest: " + (s.Graph.Provenance?.HwirDigest ?? "Unavailable") +
        "\nBridge source identity: " + (s.BridgeProvenance?.OriginalSourceSha256 ?? "Unavailable") +
        "\nArtifacts: " + s.Artifacts.Count + " inspected | byte integrity is not independent verification" +
        "\nTarget / PDK / corner / units: Unavailable via session API" +
        "\nRead-only | evidence status is not inferred";
}

internal sealed record ComparisonEntry(string Kind, string Status, string Identity,
    string Primary, string Comparison, string? PrimaryNodeId = null, string? ComparisonNodeId = null)
{
    public ComparisonEntry Swap() => new(Kind, Status switch
        {
            "Added" => "Removed",
            "Removed" => "Added",
            _ => Status
        }, Identity, Comparison, Primary, ComparisonNodeId, PrimaryNodeId);
}

internal sealed record ComparisonReport(
    int PrimaryNodes, int ComparisonNodes, int PrimaryEdges, int ComparisonEdges,
    int PrimaryArtifacts, int ComparisonArtifacts, bool HasCompleteSharedSourceScope,
    string ScopeReason, string PpaReason, IReadOnlyList<ComparisonEntry> Entries, bool OverBudget)
{
    public int PrimaryModules { get; init; }
    public int ComparisonModules { get; init; }

    public ComparisonReport Swap() => new(ComparisonNodes, PrimaryNodes,
        ComparisonEdges, PrimaryEdges, ComparisonArtifacts, PrimaryArtifacts,
        HasCompleteSharedSourceScope, ScopeReason, PpaReason,
        Entries.Select(r => r.Swap()).ToArray(), OverBudget)
    {
        PrimaryModules = ComparisonModules,
        ComparisonModules = PrimaryModules
    };

    public string ExportSummary(StudioWorkspaceSession a, StudioWorkspaceSession b,
        string? primaryWarning = null, string? comparisonWarning = null)
    {
        StringBuilder text = new StringBuilder("CircuitWeave Studio UX15 | UI-DERIVED read-only comparison\n");
        text.AppendLine("NOT VERIFICATION; NOT EQUIVALENCE; no hardware proof or physical signoff.");
        text.AppendLine("PRIMARY\n" + ComparisonProjection.Provenance(a));
        text.AppendLine("COMPARISON\n" + ComparisonProjection.Provenance(b));
        text.AppendLine("PRIMARY snapshot state: " + (primaryWarning is null ?
            "Captured at loader acceptance; current disk state not revalidated" :
            "STALE / WARNING: " + primaryWarning));
        text.AppendLine("COMPARISON snapshot state: " + (comparisonWarning is null ?
            "Captured at loader acceptance; current disk state not revalidated" :
            "STALE / WARNING: " + comparisonWarning));
        text.AppendLine(ScopeReason);
        text.AppendLine($"Modules {PrimaryModules} / {ComparisonModules}; nodes {PrimaryNodes} / {ComparisonNodes}; edges {PrimaryEdges} / {ComparisonEdges}; artifacts {PrimaryArtifacts} / {ComparisonArtifacts}");
        text.AppendLine(PpaReason);
        text.AppendLine(OverBudget ? "OverBudget: detail rows unavailable." : "Status counts (structural records only):");
        foreach (IGrouping<string, ComparisonEntry>? group in Entries.GroupBy(e => e.Kind + " / " + e.Status).OrderBy(g => g.Key, StringComparer.Ordinal))
            text.AppendLine(group.Key + ": " + group.Count());
        text.AppendLine("Root cause and behavioral equivalence unavailable without independent scope-bound evidence.");
        // Explicit clipboard export only; no automatic writes or untrusted paths.
        return text.ToString();
    }
}

/// <summary>Comparison state belongs only to accepted captured sessions/revision.</summary>
internal sealed record ComparisonPair(long Revision, StudioWorkspaceSession? Primary,
    StudioWorkspaceSession? Comparison, ComparisonReport? Report,
    string? PrimaryNodeId, string? ComparisonNodeId, string? PrimaryWarning, string? ComparisonWarning,
    string? PrimaryCodeArtifactId = null, string? ComparisonCodeArtifactId = null)
{
    public static ComparisonPair Empty { get; } = new(0, null, null, null, null, null, null, null);

    public ComparisonPair PinPrimary(StudioWorkspaceSession primary) =>
        new(checked(Revision + 1), primary, null, null, null, null, null, null);

    public ComparisonPair Attach(long expectedRevision, StudioWorkspaceSession comparison, ComparisonReport report) =>
        Revision == expectedRevision && Primary is not null && PrimaryWarning is null
            ? this with { Revision = checked(Revision + 1), Comparison = comparison,
                Report = report, ComparisonNodeId = null,
                ComparisonCodeArtifactId = null, ComparisonWarning = null }
            : this;

    public ComparisonPair Swap() =>
        Primary is not null && Comparison is not null && Report is not null
            ? new(checked(Revision + 1), Comparison, Primary, Report.Swap(),
                ComparisonNodeId, PrimaryNodeId, ComparisonWarning, PrimaryWarning,
                ComparisonCodeArtifactId, PrimaryCodeArtifactId)
            : this;

    public ComparisonPair Clear() => Empty with { Revision = checked(Revision + 1) };

    public bool IsStale => PrimaryWarning is not null || ComparisonWarning is not null;

    public ComparisonPair WarnFor(StudioWorkspaceSession old, string warning) =>
        ReferenceEquals(old, Primary) && PrimaryWarning is null
            ? this with { Revision = checked(Revision + 1), PrimaryWarning = warning } :
        ReferenceEquals(old, Comparison) && ComparisonWarning is null
            ? this with { Revision = checked(Revision + 1), ComparisonWarning = warning } : this;

    public ComparisonPair SelectCode(bool onPrimary, string artifactId, long expectedRevision)
    {
        if (expectedRevision != Revision || Report is null || string.IsNullOrWhiteSpace(artifactId))
            return this;
        StudioWorkspaceSession? source = onPrimary ? Primary : Comparison;
        if (source is null || !(
            (source.RtlPreviews?.Any(p => string.Equals(p.ArtifactId, artifactId, StringComparison.Ordinal)) ?? false) ||
            (source.MlirPreviews?.Any(p => string.Equals(p.ArtifactId, artifactId, StringComparison.Ordinal)) ?? false)))
            return this;
        return onPrimary ? this with { PrimaryCodeArtifactId = artifactId } :
            this with { ComparisonCodeArtifactId = artifactId };
    }

    public ComparisonPair Select(bool onPrimary, string nodeId, bool pair, long expectedRevision)
    {
        if (Revision != expectedRevision || Report is null) return this;
        ComparisonEntry? match = Report.Entries.FirstOrDefault(e => e.Kind == "Node" &&
            (onPrimary ? e.PrimaryNodeId : e.ComparisonNodeId) == nodeId);
        if (match is null) return this;
        if (pair && (IsStale || match.PrimaryNodeId is null || match.ComparisonNodeId is null ||
            match.Status is "Ambiguous" or "Unmapped" or "Added" or "Removed"))
            return this;
        if (pair) return this with { PrimaryNodeId = match.PrimaryNodeId, ComparisonNodeId = match.ComparisonNodeId };
        return onPrimary ? this with { PrimaryNodeId = nodeId } : this with { ComparisonNodeId = nodeId };
    }
}
