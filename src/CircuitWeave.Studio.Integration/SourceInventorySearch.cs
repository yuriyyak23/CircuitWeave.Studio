namespace CircuitWeave.Studio.Integration;

/// <summary>Searches source-only inventory identities, preserving assembly and overload identity.</summary>
public static class SourceInventorySearch
{
    public sealed record Match(StudioSourceInventorySymbol Symbol, bool TypeMatches, int MatchingMembers);

    public static IReadOnlyList<Match> Find(IReadOnlyList<StudioSourceInventorySymbol> symbols, string? query)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        string term = (query ?? "").Trim();
        List<Match> result = new List<Match>();
        foreach (StudioSourceInventorySymbol symbol in symbols)
        {
            bool typeMatches = term.Length == 0 || symbol.Symbol.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                symbol.Assembly.Contains(term, StringComparison.OrdinalIgnoreCase);
            int memberMatches = term.Length == 0 ? 0 : symbol.Members?.Count(m => m.Id.Contains(term, StringComparison.OrdinalIgnoreCase)) ?? 0;
            if (typeMatches || memberMatches != 0) result.Add(new(symbol, typeMatches, memberMatches));
        }
        return result;
    }
}
