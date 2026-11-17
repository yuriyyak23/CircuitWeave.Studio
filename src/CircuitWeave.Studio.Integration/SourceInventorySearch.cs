namespace CircuitWeave.Studio.Integration;

/// <summary>Searches source-only inventory identities, preserving assembly and overload identity.</summary>
public static class SourceInventorySearch
{
    public sealed record Match(StudioSourceInventorySymbol Symbol, bool TypeMatches, int MatchingMembers);

    public static IReadOnlyList<Match> Find(IReadOnlyList<StudioSourceInventorySymbol> symbols, string? query)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        var term = (query ?? "").Trim();
        var result = new List<Match>();
        foreach (var symbol in symbols)
        {
            var typeMatches = term.Length == 0 || symbol.Symbol.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                symbol.Assembly.Contains(term, StringComparison.OrdinalIgnoreCase);
            var memberMatches = term.Length == 0 ? 0 : symbol.Members?.Count(m => m.Id.Contains(term, StringComparison.OrdinalIgnoreCase)) ?? 0;
            if (typeMatches || memberMatches != 0) result.Add(new(symbol, typeMatches, memberMatches));
        }
        return result;
    }
}
