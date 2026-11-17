using System.Collections.ObjectModel;
using System.Text.Json;
using CircuitWeave.Studio.Contracts;

namespace CircuitWeave.Studio.Integration;

/// <summary>Consumes pinned semantic shards as unqualified source observations.</summary>
internal static class StudioSemanticShardReader
{
    internal sealed record Result(StudioSemanticReplaySummary Summary,
        IReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>> Dependencies);

    internal static async Task<Result?> ReadAsync(IReadOnlyList<StudioArtifactInspection> artifacts,
        IReadOnlyDictionary<string, string> pinned, StudioSourceInventory? inventory, string? inventorySha,
        CancellationToken token)
    {
        StudioArtifactInspection[] semantic = artifacts.Where(a => a.Artifact.Id == "csc-semantic-index" || a.Artifact.Id == "csc-semantic-comparison" ||
            a.Artifact.Id.StartsWith("csc-semantic-types-", StringComparison.Ordinal)).ToArray();
        if (semantic.Length == 0) return null;
        if (inventory is null || inventorySha is null || semantic.Any(x => !x.HasDeclaredDigest || x.Artifact.Kind != StudioArtifactKind.CandidateRunProvenance))
            throw new InvalidDataException("Semantic replay requires a digest-qualified source inventory and artifacts.");
        StudioArtifactInspection One(string id) => semantic.SingleOrDefault(x => x.Artifact.Id == id) ?? throw new InvalidDataException("Missing semantic replay artifact: " + id);
        async Task<JsonDocument> Read(StudioArtifactInspection item, int limit)
        {
            if (item.ActualSize is < 1 || item.ActualSize > limit || !pinned.TryGetValue(item.Artifact.Id, out string? path))
                throw new InvalidDataException("Semantic replay artifact exceeds limits.");
            byte[] bytes = await File.ReadAllBytesAsync(path, token).ConfigureAwait(false);
            if (bytes.LongLength != item.ActualSize) throw new InvalidDataException("Pinned semantic artifact changed.");
            JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 64 });
            try { StudioWorkspaceLoader.RejectDuplicateSourceMapProperties(document.RootElement, token); return document; }
            catch { document.Dispose(); throw; }
        }
        static string Field(JsonElement obj, string name, int max = 8192)
        {
            string? text = obj.GetProperty(name).GetString();
            if (string.IsNullOrWhiteSpace(text) || text.Length > max || StudioWorkspaceLoader.UnsafeSourceMapText(text))
                throw new InvalidDataException("Invalid semantic replay field: " + name);
            return text;
        }
        using JsonDocument indexDoc = await Read(One("csc-semantic-index"), 4 * 1024 * 1024).ConfigureAwait(false);
        using JsonDocument compareDoc = await Read(One("csc-semantic-comparison"), 4 * 1024 * 1024).ConfigureAwait(false);
        JsonElement index = indexDoc.RootElement; JsonElement comparison = compareDoc.RootElement;
        string reportHash = Field(index, "reportSha256", 64);
        if (reportHash.Length != 64 || reportHash.Any(c => !char.IsAsciiHexDigit(c)) ||
            Field(index, "schema") != "hardwarebridge.csc-semantic-shards/v1" || Field(index, "disposition") != "isolated-unqualified" ||
            Field(comparison, "schema") != "hardwarebridge.semantic-inventory-comparison/v1" || Field(comparison, "disposition") != "diagnostic-unqualified" ||
            !string.Equals(Field(comparison, "priorInventorySha256", 64), inventorySha, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Field(comparison, "replayInventorySha256", 64), reportHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Semantic replay and source inventory identities differ.");
        Dictionary<string, string> projectAssemblies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement project in index.GetProperty("projects").EnumerateArray())
        {
            string projectPath = Field(project, "project", 4096); string assembly = Field(project, "assembly", 4096).Split(',', 2)[0].Trim();
            if (!Path.IsPathFullyQualified(projectPath) || assembly.Length == 0 || !projectAssemblies.TryAdd(projectPath, assembly) || projectAssemblies.Count > 100)
                throw new InvalidDataException("Invalid semantic replay project.");
        }
        Dictionary<(string, string Symbol), StudioSourceInventorySymbol> knownTypes = inventory.Symbols.ToDictionary(s => (s.Assembly.ToUpperInvariant(), s.Symbol));
        HashSet<(string Assembly, string Symbol)> seenTypes = new HashSet<(string Assembly, string Symbol)>(); HashSet<string> covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, IReadOnlyList<StudioObservedDependency>> result = new Dictionary<string, IReadOnlyList<StudioObservedDependency>>(StringComparer.Ordinal); int members = 0, edges = 0;
        JsonElement shards = index.GetProperty("shards");
        if (shards.ValueKind != JsonValueKind.Array || shards.GetArrayLength() is < 1 or > 64 || semantic.Length != shards.GetArrayLength() + 2)
            throw new InvalidDataException("Invalid semantic replay shard count.");
        HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonElement shard in shards.EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); string name = Field(shard, "file", 128);
            if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^semantic-types-[0-9]{3}\\.json$", System.Text.RegularExpressions.RegexOptions.CultureInvariant) || !seenNames.Add(name))
                throw new InvalidDataException("Invalid semantic shard filename.");
            StudioArtifactInspection item = One("csc-" + Path.GetFileNameWithoutExtension(name));
            if (!string.Equals(Path.GetFileName(item.Artifact.RelativePath), name, StringComparison.Ordinal) || item.ActualSize != shard.GetProperty("length").GetInt64() ||
                !string.Equals(item.ActualSha256, Field(shard, "sha256", 64), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Semantic shard identity differs from index.");
            using JsonDocument shardDoc = await Read(item, 24 * 1024 * 1024).ConfigureAwait(false); JsonElement root = shardDoc.RootElement;
            string projectPath = Field(root, "project", 4096);
            if (Field(root, "schema") != "hardwarebridge.csc-semantic-types/v1" ||
                !string.Equals(projectPath, Field(shard, "project", 4096), StringComparison.OrdinalIgnoreCase) ||
                !projectAssemblies.TryGetValue(projectPath, out string? assembly)) throw new InvalidDataException("Semantic shard project differs.");
            covered.Add(projectPath); JsonElement types = root.GetProperty("types");
            if (types.ValueKind != JsonValueKind.Array || types.GetArrayLength() != shard.GetProperty("typeCount").GetInt32()) throw new InvalidDataException("Semantic shard type count differs.");
            foreach (JsonElement type in types.EnumerateArray())
            {
                string symbol = Field(type, "symbol"); string actualAssembly = Field(type, "assembly", 4096).Split(',', 2)[0].Trim();
                (string, string symbol) key = (assembly.ToUpperInvariant(), symbol);
                if (!string.Equals(actualAssembly, assembly, StringComparison.OrdinalIgnoreCase) || !seenTypes.Add(key) || !knownTypes.TryGetValue(key, out StudioSourceInventorySymbol? known))
                    throw new InvalidDataException("Semantic type is duplicated or absent from source inventory.");
                HashSet<string> knownMembers = (known.Members ?? Array.Empty<StudioSourceInventoryMember>()).Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
                HashSet<string> seenMembers = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonElement member in type.GetProperty("members").EnumerateArray())
                {
                    string id = Field(member, "id"); if (!knownMembers.Contains(id) || !seenMembers.Add(id) || ++members > 100_000) throw new InvalidDataException("Semantic member differs from source inventory.");
                    List<StudioObservedDependency> dependencies = new List<StudioObservedDependency>();
                    foreach (JsonElement edge in member.GetProperty("dependencies").EnumerateArray())
                    {
                        if (++edges > 1_000_000) throw new InvalidDataException("Semantic dependency budget exceeded.");
                        string kind = Field(edge, "kind", 64); if (kind is not ("invocation" or "construction" or "member-reference")) throw new InvalidDataException("Unknown semantic dependency kind.");
                        string target = Field(edge, "target"); string targetAssembly = Field(edge, "targetAssembly", 4096); JsonElement location = edge.GetProperty("firstLocation");
                        string file = Field(location, "file", 4096); int line = location.GetProperty("line").GetInt32(); int column = location.GetProperty("column").GetInt32();
                        if (line < 1 || column < 1) throw new InvalidDataException("Invalid semantic dependency coordinate.");
                        dependencies.Add(new(kind, target, targetAssembly, file, line, column));
                    }
                    if (dependencies.Count > 0) result.Add(known.Assembly + "|" + known.Symbol + "|" + id, Array.AsReadOnly(dependencies.ToArray()));
                }
                if (!knownMembers.SetEquals(seenMembers)) throw new InvalidDataException("Semantic type member set is incomplete.");
            }
        }
        if (!covered.SetEquals(projectAssemblies.Keys) || seenTypes.Count != knownTypes.Count ||
            seenTypes.Count != comparison.GetProperty("replayTypes").GetInt32() || members != comparison.GetProperty("comparedMembers").GetInt32())
            throw new InvalidDataException("Semantic replay does not cover source inventory.");
        return new(new(reportHash, seenTypes.Count, members, edges), new ReadOnlyDictionary<string, IReadOnlyList<StudioObservedDependency>>(result));
    }
}
