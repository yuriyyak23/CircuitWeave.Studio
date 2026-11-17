using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Finds source-map associations, not proof that the source was elaborated correctly.</summary>
public static class SourceMappedNodes
{
    public static IReadOnlyList<StudioGraphNode> ForMember(StudioWorkspaceSession workspace, StudioSourceInventorySymbol type, StudioSourceInventoryMember member)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(member);
        if (workspace.SourceInventory is not { } inventory || workspace.SourceMap is not { } map || !member.Id.StartsWith("M:", StringComparison.Ordinal))
            return Array.Empty<StudioGraphNode>();
        int parameters = member.Id.IndexOf('(');
        if (parameters < 3) return Array.Empty<StudioGraphNode>();
        string symbol = member.Id[2..parameters];
        (StudioSourceInventorySymbol Type, StudioSourceInventoryMember Member, StudioSourceInventoryMemberLocation Location)[] candidates = inventory.Symbols.SelectMany(t => (t.Members ?? Array.Empty<StudioSourceInventoryMember>())
            .Where(m => m.Id.StartsWith("M:" + symbol + "(", StringComparison.Ordinal))
            .SelectMany(m => m.Locations.Select(l => (Type: t, Member: m, Location: l)))).ToArray();
        HashSet<string> nodeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioImportedSourceMapping mapping in map.Mappings)
        {
            StudioSourceLocation source = mapping.Source;
            if (source.Symbol != symbol || source.Line is null ||
                Path.IsPathRooted(source.RelativePath) || source.RelativePath.Contains(':') ||
                source.RelativePath.Replace('\\', '/').Split('/').Any(part => part is "" or "." or "..")) continue;
            string suffix = "/" + source.RelativePath.Replace('\\', '/');
            (StudioSourceInventorySymbol Type, StudioSourceInventoryMember Member, StudioSourceInventoryMemberLocation Location)[] matches = candidates.Where(c => c.Location.Line == source.Line && c.Location.File.Replace('\\', '/').EndsWith(suffix, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length == 1 && matches[0].Type.Assembly == type.Assembly && matches[0].Type.Symbol == type.Symbol && matches[0].Member.Id == member.Id)
                nodeIds.Add(mapping.GraphNodeId);
        }
        return workspace.Graph.Nodes.Where(n => nodeIds.Contains(n.Id)).ToArray();
    }
}
