using System.Collections.ObjectModel;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Reads a compact, pinned Roslyn observation; it never confers hardware proof.</summary>
internal static class StudioCompactSemanticReader
{
    internal static async Task<StudioSemanticShardReader.Result?> ReadAsync(IReadOnlyList<StudioArtifactInspection> artifacts,
        IReadOnlyDictionary<string, string> pinned, StudioSourceInventory? inventory, string? inventorySha, CancellationToken token)
    {
        StudioArtifactInspection[] matches = artifacts.Where(x => x.Artifact.Id == "csc-compact-dependencies").ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length != 1 || inventory is null || inventorySha is null) throw new InvalidDataException("Compact semantic replay requires one source inventory.");
        StudioArtifactInspection One(string id)
        {
            StudioArtifactInspection[] all = artifacts.Where(x => x.Artifact.Id == id).ToArray();
            if (all.Length != 1 || !all[0].HasDeclaredDigest || all[0].Artifact.Kind != StudioArtifactKind.CandidateRunProvenance)
                throw new InvalidDataException("Missing digest-qualified compact replay artifact: " + id);
            return all[0];
        }
        async Task<JsonDocument> Read(StudioArtifactInspection item, long limit)
        {
            if (item.ActualSize is < 1 || item.ActualSize > limit || !pinned.TryGetValue(item.Artifact.Id, out string? path)) throw new InvalidDataException("Compact replay artifact exceeds limits.");
            byte[] bytes = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
            if (bytes.LongLength != item.ActualSize) throw new InvalidDataException("Pinned compact replay artifact changed.");
            JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            try { StudioWorkspaceLoader.RejectDuplicateSourceMapProperties(doc.RootElement, token); return doc; }
            catch { doc.Dispose(); throw; }
        }
        static string Field(JsonElement obj, string property, int max = 8192)
        {
            string? value = obj.GetProperty(property).GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > max || StudioWorkspaceLoader.UnsafeSourceMapText(value)) throw new InvalidDataException("Invalid compact replay field: " + property);
            return value;
        }
        StudioArtifactInspection indexItem = One("csc-compact-dependencies"); StudioArtifactInspection compareItem = One("csc-semantic-comparison");
        using JsonDocument indexDoc = await Read(indexItem, 24 * 1024 * 1024).ConfigureAwait(false);
        using JsonDocument compareDoc = await Read(compareItem, 4 * 1024 * 1024).ConfigureAwait(false);
        using JsonDocument graphDoc = await Read(One("evaluated-graph-audit"), 4 * 1024 * 1024).ConfigureAwait(false);
        using JsonDocument cscDoc = await Read(One("isolated-csc-audit"), 4 * 1024 * 1024).ConfigureAwait(false);
        JsonElement index = indexDoc.RootElement; JsonElement compare = compareDoc.RootElement;
        string replaySha = Field(index, "replayInventorySha256", 64);
        if (replaySha.Length != 64 || replaySha.Any(c => !char.IsAsciiHexDigit(c)) ||
            Field(index, "schema") != "hardwarebridge.csc-compact-dependencies/v1" || Field(index, "disposition") != "isolated-unqualified" ||
            Field(compare, "schema") != "hardwarebridge.semantic-inventory-comparison/v1" || Field(compare, "disposition") != "diagnostic-unqualified" ||
            !string.Equals(Field(index, "priorInventorySha256", 64), inventorySha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Field(compare, "priorInventorySha256", 64), inventorySha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Field(compare, "replayInventorySha256", 64), replaySha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Field(index, "comparisonSha256", 64), compareItem.ActualSha256, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Field(index, "graphSha256", 64), Field(graphDoc.RootElement, "graphSha256", 64), StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Field(index, "cscAuditSha256", 64), Field(cscDoc.RootElement, "auditSha256", 64), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Compact semantic replay identities differ.");
        if (compare.GetProperty("differences").EnumerateObject().Any(p => p.Value.GetInt32() != 0)) throw new InvalidDataException("Compact semantic replay requires matching inventory identities.");
        Dictionary<(string Assembly, string Symbol, string Member), StudioSourceInventoryMember> known = new Dictionary<(string Assembly, string Symbol, string Member), StudioSourceInventoryMember>();
        foreach (StudioSourceInventorySymbol type in inventory.Symbols)
            foreach (StudioSourceInventoryMember member in type.Members ?? Array.Empty<StudioSourceInventoryMember>())
                if (!known.TryAdd((type.Assembly, type.Symbol, member.Id), member) || known.Count > 100_000) throw new InvalidDataException("Duplicate or excessive source inventory members.");
        if (index.GetProperty("typeCount").GetInt32() != inventory.Symbols.Count || index.GetProperty("memberCount").GetInt32() != known.Count ||
            compare.GetProperty("replayTypes").GetInt32() != inventory.Symbols.Count || compare.GetProperty("comparedMembers").GetInt32() != known.Count)
            throw new InvalidDataException("Compact semantic replay coverage differs from inventory.");
        JsonElement strings = index.GetProperty("strings"); JsonElement rows = index.GetProperty("members");
        if (strings.ValueKind != JsonValueKind.Array || strings.GetArrayLength() > 1_000_000 || rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 100_000)
            throw new InvalidDataException("Compact semantic replay exceeds limits.");
        string Text(JsonElement item)
        {
            int n = item.GetInt32(); if (n < 0 || n >= strings.GetArrayLength()) throw new InvalidDataException("Invalid compact replay string index.");
            string? value = strings[n].GetString();
            if (string.IsNullOrWhiteSpace(value) || value.Length > 8192 || StudioWorkspaceLoader.UnsafeSourceMapText(value)) throw new InvalidDataException("Invalid compact replay text.");
            return value;
        }
        Dictionary<string, IReadOnlyList<StudioObservedDependency>> result = new Dictionary<string, IReadOnlyList<StudioObservedDependency>>(StringComparer.Ordinal); HashSet<(string, string, string)> seen = new HashSet<(string, string, string)>(); int edges = 0;
        foreach (JsonElement row in rows.EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); if (row.GetArrayLength() != 4) throw new InvalidDataException("Invalid compact replay member row.");
            string assembly = Text(row[0]); string symbol = Text(row[1]); string member = Text(row[2]); (string assembly, string symbol, string member) key = (assembly, symbol, member);
            if (!seen.Add(key) || !known.TryGetValue(key, out StudioSourceInventoryMember? prior)) throw new InvalidDataException("Unknown compact replay member.");
            List<StudioObservedDependency> list = new List<StudioObservedDependency>();
            foreach (JsonElement edge in row[3].EnumerateArray())
            {
                if (edge.GetArrayLength() != 6 || ++edges > 1_000_000) throw new InvalidDataException("Invalid compact replay edge.");
                string kind = Text(edge[0]); if (kind is not ("invocation" or "construction" or "member-reference")) throw new InvalidDataException("Unknown compact replay edge kind.");
                string target = Text(edge[1]); string targetAssembly = Text(edge[2]); string file = Text(edge[3]); int line = edge[4].GetInt32(); int column = edge[5].GetInt32();
                if (line < 1 || column < 1) throw new InvalidDataException("Invalid compact replay coordinate.");
                list.Add(new(kind, target, targetAssembly, file, line, column));
            }
            if (list.Count == 0 || prior.ObservedDependencyCount != list.Count) throw new InvalidDataException("Compact replay member dependency count differs.");
            result.Add(assembly + "|" + symbol + "|" + member, Array.AsReadOnly(list.ToArray()));
        }
        if (edges != index.GetProperty("edgeCount").GetInt32() || known.Any(k => k.Value.ObservedDependencyCount is > 0 && !seen.Contains(k.Key)))
            throw new InvalidDataException("Compact semantic replay dependencies are incomplete.");
        return new(new(replaySha, inventory.Symbols.Count, known.Count, edges), new ReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>>(result));
    }
}
