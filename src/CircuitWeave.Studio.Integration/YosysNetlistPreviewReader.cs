using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>A bounded structural summary of exact captured Yosys JSON bytes.</summary>
public sealed record StudioYosysNetlistPreview(string ArtifactId, string Sha256, long Size,
    long? Modules, long? Ports, long? Cells, string? UnavailableReason)
{
    public bool HasSummary => UnavailableReason is null &&
        Size is > 0 and <= YosysNetlistPreviewReader.MaximumBytes &&
        Modules is >= 0 and <= YosysNetlistPreviewReader.MaximumModules &&
        Ports is >= 0 and <= YosysNetlistPreviewReader.MaximumPorts &&
        Cells is >= 0 and <= YosysNetlistPreviewReader.MaximumCells;
}

/// <summary>
/// Counts only module, port and cell entries from the standard Yosys JSON shape.
/// It does not infer synthesis quality, target compatibility, timing, or equivalence.
/// </summary>
public static class YosysNetlistPreviewReader
{
    public const int MaximumBytes = 2 * 1024 * 1024;
    public const int MaximumDepth = 32;
    public const int MaximumModules = 16_384;
    public const long MaximumPorts = 1_000_000;
    public const long MaximumCells = 1_000_000;

    public static StudioYosysNetlistPreview Read(string artifactId, string sha256,
        ReadOnlyMemory<byte> bytes)
    {
        if (string.IsNullOrWhiteSpace(artifactId) || !IsSha256(sha256))
            return Unavailable(artifactId, sha256, bytes.Length, "Missing exact artifact ID or SHA-256.");
        if (bytes.Length is 0 or > MaximumBytes)
            return Unavailable(artifactId, sha256, bytes.Length,
                "Yosys JSON preview is limited to 2 MiB; integrity remains separately inspected.");

        try
        {
            using JsonDocument document = JsonDocument.Parse(bytes,
                new JsonDocumentOptions { MaxDepth = MaximumDepth });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Unavailable(artifactId, sha256, bytes.Length, "Yosys JSON root is not an object.");

            JsonElement modules = default;
            int modulesProperties = 0;
            foreach (JsonProperty property in root.EnumerateObject())
                if (property.NameEquals("modules"))
                {
                    modules = property.Value;
                    modulesProperties++;
                }
            if (modulesProperties != 1 || modules.ValueKind != JsonValueKind.Object)
                return Unavailable(artifactId, sha256, bytes.Length,
                    "Yosys JSON must contain one modules object.");

            long moduleCount = 0;
            long portCount = 0;
            long cellCount = 0;
            HashSet<string> moduleNames = new(StringComparer.Ordinal);
            foreach (JsonProperty module in modules.EnumerateObject())
            {
                if (++moduleCount > MaximumModules || !moduleNames.Add(module.Name) ||
                    module.Value.ValueKind != JsonValueKind.Object)
                    return Unavailable(artifactId, sha256, bytes.Length,
                        "Module inventory is duplicated, malformed, or above its bound.");

                JsonElement ports = default;
                JsonElement cells = default;
                int portsProperties = 0;
                int cellsProperties = 0;
                foreach (JsonProperty member in module.Value.EnumerateObject())
                {
                    if (member.NameEquals("ports")) { ports = member.Value; portsProperties++; }
                    if (member.NameEquals("cells")) { cells = member.Value; cellsProperties++; }
                }
                // Yosys write_json emits both maps for every module, including
                // empty designs. Do not treat a partial, unrelated JSON object
                // as a structurally inspected netlist.
                if (portsProperties != 1 || cellsProperties != 1 ||
                    ports.ValueKind != JsonValueKind.Object ||
                    cells.ValueKind != JsonValueKind.Object)
                    return Unavailable(artifactId, sha256, bytes.Length,
                        "Module ports or cells field is missing, duplicated, or malformed.");

                if (portsProperties == 1 &&
                    !TryCountMembers(ports, MaximumPorts, ref portCount))
                    return Unavailable(artifactId, sha256, bytes.Length,
                        "Port inventory is duplicated, malformed, or above its bound.");
                if (cellsProperties == 1 &&
                    !TryCountMembers(cells, MaximumCells, ref cellCount))
                    return Unavailable(artifactId, sha256, bytes.Length,
                        "Cell inventory is duplicated, malformed, or above its bound.");
            }

            return new(artifactId, sha256.ToLowerInvariant(), bytes.Length,
                moduleCount, portCount, cellCount, null);
        }
        catch (JsonException)
        {
            return Unavailable(artifactId, sha256, bytes.Length, "Yosys JSON is malformed or too deeply nested.");
        }
        catch (OverflowException)
        {
            return Unavailable(artifactId, sha256, bytes.Length, "Yosys structural counts overflow their bounds.");
        }
    }

    private static StudioYosysNetlistPreview Unavailable(string artifactId, string sha256,
        long size, string reason) => new(artifactId, sha256, size, null, null, null, reason);

    private static bool TryCountMembers(JsonElement map, long maximumCount, ref long count)
    {
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (JsonProperty member in map.EnumerateObject())
        {
            if (!names.Add(member.Name) || member.Value.ValueKind != JsonValueKind.Object ||
                count >= maximumCount)
                return false;
            count++;
        }
        return true;
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(char.IsAsciiHexDigit);
}
