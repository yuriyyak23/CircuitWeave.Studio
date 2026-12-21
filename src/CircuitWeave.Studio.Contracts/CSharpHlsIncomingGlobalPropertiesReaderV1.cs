using System.Text.Json;

namespace CircuitWeave.Studio.Contracts;

public sealed record CSharpHlsIncomingGlobalPropertyV1(string Name, string Value);

public sealed record CSharpHlsIncomingProjectEdgeV1(
    string? ParentProjectId, string ProjectId, string ProjectSha256, string TargetFramework,
    IReadOnlyList<string> RemovedProperties, IReadOnlyList<CSharpHlsIncomingGlobalPropertyV1> Properties);

// Portable projection of the Core/HB incoming-edge wire contract only.
// Not a project evaluator, compiler profile authorization or proof of capture.
public static class CSharpHlsIncomingGlobalPropertiesReaderV1
{
    public const int MaximumChildDepth = 6;
    public const int MaximumChildNodes = 64;
    public const int MaximumProperties = 8;
    private const string Field = "globalPropertiesToAdd";

    // Capture v11 requires at least one non-empty edge. Request v17 requires
    // explicit non-null arrays on all child nodes; a root field is never legal.
    public static IReadOnlyList<CSharpHlsIncomingProjectEdgeV1> Read(
        JsonElement envelope, bool requireNonemptyEdge)
    {
        if (envelope.ValueKind != JsonValueKind.Object ||
            !envelope.TryGetProperty("snapshot", out JsonElement snapshot) ||
            snapshot.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Missing project snapshot.");
        List<CSharpHlsIncomingProjectEdgeV1> edges = new List<CSharpHlsIncomingProjectEdgeV1>();
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        Visit(snapshot, null, 0, edges, ids);
        if (edges.Count == 0 || requireNonemptyEdge && !edges.Any(e => e.Properties.Count != 0))
            throw new InvalidDataException("Versioned incoming project graph has no required edge.");
        // Count all exact occurrences, including null and unsupported positions.
        // This rejects shadow fields even inside otherwise opaque payloads.
        int occurrences = 0;
        CountFields(envelope, ref occurrences, 0);
        if (occurrences != edges.Count)
            throw new InvalidDataException("Incoming global property field appears outside its project edge.");
        return edges.AsReadOnly();
    }

    private static void Visit(JsonElement node, string? parent, int depth,
        List<CSharpHlsIncomingProjectEdgeV1> edges, HashSet<string> ids)
    {
        if (depth > MaximumChildDepth || node.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Incoming project graph depth or node shape is invalid.");
        Unique(node);
        string? id = null;
        if (depth == 0)
        {
            if (node.TryGetProperty(Field, out _))
                throw new InvalidDataException("Root snapshot cannot carry incoming global properties.");
        }
        else
        {
            id = Text(node, "projectId", 4096);
            string projectSha = Text(node, "projectSha256", 64);
            string tfm = Text(node, "targetFramework", 64);
            if (edges.Count >= MaximumChildNodes || !ids.Add(id) ||
                projectSha.Length != 64 || !projectSha.All(Uri.IsHexDigit) ||
                tfm is not ("net10.0" or "net11.0" or "netstandard2.0"))
                throw new InvalidDataException("Incoming project edge identity is invalid or duplicated.");
            if (!node.TryGetProperty(Field, out JsonElement properties) ||
                properties.ValueKind != JsonValueKind.Array || properties.GetArrayLength() > MaximumProperties)
                throw new InvalidDataException("Every versioned child requires a bounded non-null incoming property array.");
            List<CSharpHlsIncomingGlobalPropertyV1> rows = new List<CSharpHlsIncomingGlobalPropertyV1>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string? previous = null;
            foreach (JsonElement property in properties.EnumerateArray())
            {
                if (property.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Incoming property must be a typed object.");
                Unique(property);
                if (property.EnumerateObject().Count() != 2)
                    throw new InvalidDataException("Unexpected incoming property fields.");
                string name = Text(property, "name", 128);
                string value = Text(property, "value", 512);
                // Core additionally permits canonical DefineConstants; the pinned HB
                // adapter/builder do not. This pair uses the common allowlist.
                bool allowed = name switch
                {
                    "LangVersion" => value is "13.0" or "15.0",
                    "Nullable" or "ImplicitUsings" => value is "disable" or "enable",
                    "OutputType" => value is "Library" or "Exe",
                    _ => false
                };
                if (!allowed || !names.Add(name) ||
                    previous is not null && StringComparer.Ordinal.Compare(previous, name) >= 0)
                    throw new InvalidDataException("Incoming property rows must be ordinal sorted, unique and in the typed v1 allowlist.");
                rows.Add(new(name, value));
                previous = name;
            }
            if (!node.TryGetProperty("globalPropertiesToRemove", out JsonElement removals) ||
                removals.ValueKind != JsonValueKind.Array || removals.GetArrayLength() > 32)
                throw new InvalidDataException("Incoming project edge removal array is missing or oversized.");
            string[] removed = removals.EnumerateArray().Select(value =>
            {
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= 128 } name ||
                    !(char.IsAsciiLetter(name[0]) || name[0] == '_') ||
                    name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                    throw new InvalidDataException("Invalid removed incoming property name.");
                return name;
            }).ToArray();
            if (!removed.SequenceEqual(removed.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
                removed.Distinct(StringComparer.OrdinalIgnoreCase).Count() != removed.Length)
                throw new InvalidDataException("Removed incoming properties must be sorted and unique.");
            edges.Add(new(parent, id, projectSha, tfm, Array.AsReadOnly(removed), rows.AsReadOnly()));
        }
        if (!node.TryGetProperty("projectReferences", out JsonElement children) ||
            children.ValueKind != JsonValueKind.Array || children.GetArrayLength() > MaximumChildNodes)
            throw new InvalidDataException("Versioned project node requires an explicit bounded child array.");
        foreach (JsonElement child in children.EnumerateArray())
            Visit(child, id, depth + 1, edges, ids);
    }

    private static void CountFields(JsonElement element, ref int count, int depth)
    {
        if (depth > 32) throw new InvalidDataException("Incoming property location exceeds JSON depth bound.");
        if (element.ValueKind == JsonValueKind.Object)
        {
            Unique(element);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.NameEquals(Field) && ++count > MaximumChildNodes)
                    throw new InvalidDataException("Too many incoming property fields.");
                CountFields(property.Value, ref count, depth + 1);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray())
                CountFields(item, ref count, depth + 1);
    }

    private static void Unique(JsonElement element)
    {
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!seen.Add(property.Name)) throw new InvalidDataException("Duplicate incoming-edge property.");
    }
    private static string Text(JsonElement element, string key, int limit)
    {
        if (!element.TryGetProperty(key, out JsonElement field) ||
            field.ValueKind != JsonValueKind.String || field.GetString() is not { } value ||
            string.IsNullOrWhiteSpace(value) || value.Length > limit || value.Any(char.IsControl))
            throw new InvalidDataException("Missing or invalid incoming project field: " + key);
        return value;
    }
}
