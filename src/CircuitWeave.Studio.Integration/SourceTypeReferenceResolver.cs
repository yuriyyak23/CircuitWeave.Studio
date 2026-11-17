namespace CircuitWeave.Studio.Integration;

/// <summary>Exact source-inventory lookup only; no hardware or semantic-closure claim.</summary>
public sealed class SourceTypeReferenceResolver
{
    private readonly Dictionary<string, StudioSourceInventorySymbol[]> _symbols;
    private readonly Dictionary<(string Assembly, string Member), StudioSourceInventorySymbol[]> _members;

    public SourceTypeReferenceResolver(IEnumerable<StudioSourceInventorySymbol> symbols)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        StudioSourceInventorySymbol[] all = symbols.ToArray();
        _symbols = all.GroupBy(s => s.Symbol, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        _members = all.SelectMany(s => (s.Members ?? Array.Empty<StudioSourceInventoryMember>())
                .Select(m => (s.Assembly, m.Id, Owner: s)))
            .GroupBy(x => (x.Assembly, x.Id))
            .ToDictionary(g => g.Key, g => g.Select(x => x.Owner).ToArray());
    }

    /// <summary>Ambiguous names are never silently bound to an assembly.</summary>
    public IReadOnlyList<StudioSourceInventorySymbol> Resolve(string sourceTypeReference) =>
        _symbols.TryGetValue(sourceTypeReference, out StudioSourceInventorySymbol[]? matches)
            ? Array.AsReadOnly(matches) : Array.Empty<StudioSourceInventorySymbol>();

    /// <summary>Report assembly display names are matched by simple name only; this is not assembly version qualification.</summary>
    public IReadOnlyList<StudioSourceInventorySymbol> ResolveMember(string assemblyDisplayName, string memberId)
    {
        string simpleName = assemblyDisplayName.Split(',', 2)[0].Trim();
        return _members.TryGetValue((simpleName, memberId), out StudioSourceInventorySymbol[]? matches)
            ? Array.AsReadOnly(matches) : Array.Empty<StudioSourceInventorySymbol>();
    }
}
