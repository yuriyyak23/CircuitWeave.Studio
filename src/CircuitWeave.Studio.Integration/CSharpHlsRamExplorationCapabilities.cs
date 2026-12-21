using System.Collections.Immutable;
using System.Text.Json;

namespace CircuitWeave.Studio.Integration;

/// <summary>Capabilities advertised by Core csharp-hls ram-capabilities.</summary>
public sealed record CSharpHlsRamExplorationCapabilities(int MaximumPairs, ImmutableArray<string> BaseSelections,
    string DefaultChannels, string BudgetScope, bool BudgetPublication, string Timing, string BudgetResponseSchema)
{
    public static CSharpHlsRamExplorationCapabilities Read(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is < 1 or > 4096)
            throw new InvalidDataException("RAM capabilities exceed the supported envelope size.");
        using JsonDocument document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 3 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 11 ||
            !Matches("schema", "circuitweave.ram-exploration-capabilities/v1") ||
            !root.TryGetProperty("maximumPairs", out JsonElement maximum) || maximum.ValueKind != JsonValueKind.Number ||
            !maximum.TryGetInt32(out int pairs) || pairs is < 1 or > 256 ||
            !root.TryGetProperty("baseSelections", out JsonElement selections) || selections.ValueKind != JsonValueKind.Array ||
            selections.GetArrayLength() != 3 ||
            !Matches("defaultChannels", "add2,mul2") || !Matches("channelPattern", "addN,mulM") ||
            !Matches("searchPattern", "auto:addMin-addMax,mulMin-mulMax") ||
            !Matches("operatorBudgetPattern", "addN,mulM") || !Matches("budgetScope", "allHwirAddMulOperators") ||
            !root.TryGetProperty("budgetPublication", out JsonElement publication) || publication.ValueKind != JsonValueKind.False ||
            !Matches("timing", "maximumEnabledEdges") || !Matches("budgetResponseSchema", "circuitweave.ram-budget-exploration/v1"))
            throw new InvalidDataException("Unsupported Core RAM exploration capabilities.");

        ImmutableArray<string> basis = selections.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String
            ? item.GetString()! : throw new InvalidDataException("Invalid RAM base selection.")).ToImmutableArray();
        if (!basis.SequenceEqual(["dedicated", "add,mul", "mul3"], StringComparer.Ordinal))
            throw new InvalidDataException("Unsupported Core RAM base selection order.");
        return new(pairs, basis, Text("defaultChannels"), Text("budgetScope"), publication.GetBoolean(),
            Text("timing"), Text("budgetResponseSchema"));

        string Text(string name) => root.GetProperty(name).GetString()!;
        bool Matches(string name, string expected) => root.TryGetProperty(name, out JsonElement value) &&
            value.ValueKind == JsonValueKind.String && value.ValueEquals(expected);
    }
}